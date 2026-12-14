using Acordu.Application.Abstractions;
using Acordu.Application.Common;
using Acordu.Domain.Acesso;
using Acordu.Domain.Enums;

namespace Acordu.Application.Recorrencias;

/// <summary>
/// Leituras da recorrência por etiqueta (F18f; design do F18, D5; contrato §10; read side §8f): os clientes no alvo de uma
/// recorrência, a prévia do alvo de uma etiqueta ainda não salva e o histórico das ocorrências. Ordem das conferências:
/// permissão (<c>403</c>: <c>recorrencia.ver</c> nas três, também <c>tarefa.ver</c> no histórico) → recorrência de outra
/// empresa ou inexistente (<c>404</c>) → parâmetros (<c>400</c> no campo) → cliente do filtro do histórico (<c>404</c>).
/// Os clientes no alvo e a prévia saem da mesma montagem: <c>temContrato</c> sempre, <c>contrato</c> só com
/// <c>contrato.ver</c> (F18-75), o contrato pela <see cref="ContratoDaOcorrencia"/> com a data de hoje e o responsável pela
/// <see cref="ResponsavelDaOcorrencia"/>, as mesmas regras da geração e do apontamento. Só lê: segue no só leitura.
/// </summary>
public sealed class LeituraRecorrencias
{
    private readonly ITenantContext _contexto;
    private readonly IConsultasRecorrencia _consultas;
    private readonly RelogioDoTenant _relogio;

    public LeituraRecorrencias(ITenantContext contexto, IConsultasRecorrencia consultas, RelogioDoTenant relogio)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(consultas);
        ArgumentNullException.ThrowIfNull(relogio);
        _contexto = contexto;
        _consultas = consultas;
        _relogio = relogio;
    }

    /// <summary>
    /// Clientes no alvo hoje (F18-18 a F18-23). Na por etiqueta, os ativos com a etiqueta, com o contrato do tipo dela; na
    /// por cliente, o cliente dela se ativo, com o contrato escolhido nela se vigente hoje e não SUSPENSO.
    /// </summary>
    public async Task<ClientesNoAlvoDto> ClientesNoAlvoAsync(Guid id, CancellationToken cancellationToken = default)
    {
        _contexto.Exigir(Permissoes.RecorrenciaVer);
        var recorrencia = await _consultas.DetalharAsync(id, cancellationToken)
            ?? throw new NaoEncontradoException("Recorrência não encontrada.");
        var alvo = recorrencia.TipoAlvo == TipoAlvoRecorrencia.Etiqueta
            ? Alvo.DaEtiqueta(recorrencia.Etiqueta!, recorrencia.TipoContrato, recorrencia.Modelo.ResponsavelId)
            : Alvo.DoCliente(recorrencia.ClienteId!.Value, recorrencia.ContratoId, recorrencia.Modelo.ResponsavelId);
        return await MontarAsync(alvo, cancellationToken);
    }

    /// <summary>
    /// Prévia do alvo de uma etiqueta ainda não salva (F18-71 a F18-74): a mesma resposta, sem gravar nada. A etiqueta é
    /// normalizada como na criação (vazia, só espaços ou acima de 30 caracteres → <c>errors.etiqueta</c>);
    /// <c>tipoContrato</c> vazio ou ausente = sem contrato, desconhecido → <c>errors.tipoContrato</c>;
    /// <c>responsavelId</c> fora da equipe conta como sem responsável da recorrência, e malformado →
    /// <c>errors.responsavelId</c>.
    /// </summary>
    public async Task<ClientesNoAlvoDto> PreviaDoAlvoAsync(
        string? etiqueta, string? tipoContrato, string? responsavelId, CancellationToken cancellationToken = default)
    {
        _contexto.Exigir(Permissoes.RecorrenciaVer);
        var normalizada = CamposRecorrencia.Etiqueta(etiqueta);
        var tipo = string.IsNullOrWhiteSpace(tipoContrato) ? null : CamposRecorrencia.TipoContrato(tipoContrato);
        var responsavel = Id(responsavelId, "responsavelId");
        return await MontarAsync(Alvo.DaEtiqueta(normalizada, tipo, responsavel), cancellationToken);
    }

    /// <summary>
    /// Histórico das ocorrências (F18-52, F18-68 a F18-70): as tarefas geradas, da data mais recente, filtradas por
    /// <paramref name="clienteId"/> quando informado. Cliente de outra empresa ou que não existe → <c>404</c>, a mesma
    /// resposta (F18-69); cliente da empresa sem tarefa dela → página vazia.
    /// </summary>
    public async Task<ResultadoPaginado<TarefaDaRecorrenciaDto>> TarefasAsync(
        Guid id, string? clienteId, int? pagina, int? tamanhoPagina, CancellationToken cancellationToken = default)
    {
        _contexto.Exigir(Permissoes.RecorrenciaVer);
        _contexto.Exigir(Permissoes.TarefaVer);
        if (!await _consultas.ExisteAsync(id, cancellationToken))
            throw new NaoEncontradoException("Recorrência não encontrada.");
        var cliente = Id(clienteId, "clienteId");
        if (cliente is { } doFiltro && !await _consultas.ClienteExisteAsync(doFiltro, cancellationToken))
            throw new NaoEncontradoException("Cliente não encontrado.");
        return await _consultas.TarefasAsync(id, cliente, new Paginacao(pagina, tamanhoPagina), cancellationToken);
    }

    private async Task<ClientesNoAlvoDto> MontarAsync(Alvo alvo, CancellationToken cancellationToken)
    {
        var clientes = await _consultas.ClientesDoAlvoAsync(alvo.Etiqueta, alvo.ClienteId, cancellationToken);
        if (clientes.Count == 0)
            return new ClientesNoAlvoDto(0, []);

        var hoje = await _relogio.HojeAsync(cancellationToken);
        var contratos = await ContratosAsync(alvo, clientes, hoje, cancellationToken);
        var equipe = (await _consultas.EquipeAsync(cancellationToken)).ToDictionary(p => p.Id);
        var verContrato = _contexto.Permissoes.Contains(Permissoes.ContratoVer);
        return new ClientesNoAlvoDto(
            clientes.Count,
            [.. clientes.Select(c =>
            {
                var contrato = contratos.GetValueOrDefault(c.Id);
                // Na por cliente vale só o da recorrência (pergunta 2 do F18), como na geração.
                var responsavel = ResponsavelDaOcorrencia.Escolher(
                    alvo.Etiqueta is null ? null : c.ResponsavelId, alvo.ResponsavelId, equipe.ContainsKey);
                return new ClienteNoAlvoDto(
                    new Referencia(c.Id, c.Nome),
                    contrato is not null,
                    verContrato && contrato is not null
                        ? new ContratoNoAlvoDto(contrato.Id, contrato.Tipo, contrato.Inicio, contrato.Fim)
                        : null,
                    responsavel is { } pessoa ? equipe[pessoa] : null);
            })]);
    }

    /// <summary>O contrato que as horas de cada cliente consumiriam hoje; sem entrada = horas avulsas.</summary>
    private async Task<IReadOnlyDictionary<Guid, ContratoDoAlvo>> ContratosAsync(
        Alvo alvo, IReadOnlyList<ClienteDoAlvo> clientes, DateOnly hoje, CancellationToken cancellationToken)
    {
        if (alvo.Etiqueta is not null)
        {
            if (alvo.TipoContrato is not { } tipo)
                return new Dictionary<Guid, ContratoDoAlvo>();
            var candidatos = await _consultas.ContratosDoTipoAsync([.. clientes.Select(c => c.Id)], tipo, hoje, cancellationToken);
            var porId = candidatos.ToDictionary(c => c.Id);
            return candidatos
                .GroupBy(c => c.ClienteId)
                .Select(g => ContratoDaOcorrencia.Escolher(g.Select(c => new Contratos.ContratoDoTipo(c.Id, c.Status, c.Inicio))))
                .OfType<Guid>()
                .Select(id => porId[id])
                .ToDictionary(c => c.ClienteId);
        }

        // Por cliente: o escolhido na recorrência, se vigente hoje e não SUSPENSO (a regra do apontamento, §9).
        if (alvo.ContratoId is not { } contratoId
            || await _consultas.ContratoAsync(contratoId, cancellationToken) is not { } contrato
            || contrato.Status == StatusContrato.Suspenso
            || contrato.Inicio > hoje
            || contrato.Fim is { } fim && fim < hoje)
            return new Dictionary<Guid, ContratoDoAlvo>();
        return new Dictionary<Guid, ContratoDoAlvo> { [contrato.ClienteId] = contrato };
    }

    private static Guid? Id(string? valor, string campo)
    {
        if (string.IsNullOrWhiteSpace(valor))
            return null;
        return Guid.TryParse(valor.Trim(), out var id) && id != Guid.Empty
            ? id
            : throw ErroDeCampo.Criar(campo, "Identificador inválido.");
    }

    /// <summary>Etiqueta com o tipo de contrato, ou cliente com o contrato; e o responsável da recorrência.</summary>
    private sealed record Alvo(string? Etiqueta, TipoContrato? TipoContrato, Guid? ClienteId, Guid? ContratoId, Guid? ResponsavelId)
    {
        public static Alvo DaEtiqueta(string etiqueta, TipoContrato? tipo, Guid? responsavel) =>
            new(etiqueta, tipo, null, null, responsavel);

        public static Alvo DoCliente(Guid clienteId, Guid? contratoId, Guid? responsavel) =>
            new(null, null, clienteId, contratoId, responsavel);
    }
}
