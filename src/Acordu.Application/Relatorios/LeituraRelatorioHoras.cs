using System.Globalization;
using Acordu.Application.Abstractions;
using Acordu.Application.Common;
using Acordu.Application.Contratos;
using Acordu.Domain.Acesso;
using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.Relatorios;

/// <summary>
/// Relatório de horas da equipe (contrato §11g, read side §6b; RF-REL-01). Período padrão: o mês corrente no fuso da
/// empresa, até 366 dias, como o Panorama. Os parâmetros chegam como texto para o erro sair no campo
/// (<c>errors.de</c>, <c>errors.ate</c>, <c>errors.agrupamento</c>): um <c>DateOnly?</c> inválido na query viraria um
/// <c>400</c> sem campo. Filtros (F16b) por cliente, etiqueta e responsável interno do cliente, combinados. Ordem das
/// conferências: permissão (<c>403</c>) → <c>clienteId</c> que não é da empresa (<c>404</c>) → parâmetros (<c>400</c>).
/// No agrupamento por contrato (F16d), com <c>contrato.ver</c>, cada linha de contrato com franquia ou saldo traz a
/// comparação com o contratado pelo <see cref="CalculoConsumo"/> (design do F16, D2 a D4): MENSAL_FIXO, uma por mês civil
/// que o período toca e que cai na vigência; BANCO_HORAS, o acumulado até o menor entre <c>ate</c> e hoje.
/// Só lê: nada de <c>If-Match</c>, e a empresa só leitura responde normalmente (ADR 0015).
/// </summary>
public sealed class LeituraRelatorioHoras
{
    public const int MaximoDias = 366;

    /// <summary>Nome da linha dos apontamentos sem cliente na ordem do relatório (o front e o CSV usam o mesmo rótulo).</summary>
    public const string RotuloSemCliente = "Sem cliente";

    private const string FormatoData = "yyyy-MM-dd";

    private readonly ITenantContext _contexto;
    private readonly IConsultasRelatorioHoras _consultas;
    private readonly RelogioDoTenant _relogio;

    public LeituraRelatorioHoras(ITenantContext contexto, IConsultasRelatorioHoras consultas, RelogioDoTenant relogio)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(consultas);
        ArgumentNullException.ThrowIfNull(relogio);
        _contexto = contexto;
        _consultas = consultas;
        _relogio = relogio;
    }

    /// <param name="de">Início (<c>yyyy-MM-dd</c>, inclusive); vazio = primeiro dia do mês corrente.</param>
    /// <param name="ate">Fim (<c>yyyy-MM-dd</c>, inclusive); vazio = último dia do mês corrente.</param>
    /// <param name="agrupamento"><c>PESSOA</c> (padrão), <c>CLIENTE</c> ou <c>CONTRATO</c>, sem diferenciar maiúsculas.</param>
    /// <param name="clienteId">Só os apontamentos deste cliente; de outra empresa ou inexistente → <c>404</c>.</param>
    /// <param name="etiqueta">Só os clientes com esta etiqueta, pela grafia exata (aparada, como a lista de clientes).</param>
    /// <param name="responsavelId">Só os clientes de que esta pessoa é a responsável interna; sem cliente assim, vazio.</param>
    public async Task<RelatorioHorasDto> ObterAsync(
        string? de,
        string? ate,
        string? agrupamento,
        string? clienteId = null,
        string? etiqueta = null,
        string? responsavelId = null,
        CancellationToken cancellationToken = default)
    {
        _contexto.Exigir(Permissoes.ApontamentoVer);
        var cliente = Id(clienteId, "clienteId");
        if (cliente is { } id && !await _consultas.ClienteExisteAsync(id, cancellationToken))
            throw new NaoEncontradoException("Cliente não encontrado.");

        var dataInicial = Data(de, "de");
        var dataFinal = Data(ate, "ate");
        var porGrupo = Agrupamento(agrupamento);
        var responsavel = Id(responsavelId, "responsavelId");
        var filtro = new FiltroRelatorioHoras(cliente, string.IsNullOrWhiteSpace(etiqueta) ? null : etiqueta.Trim(), responsavel);

        var hoje = await _relogio.HojeAsync(cancellationToken);
        var primeiroDoMes = new DateOnly(hoje.Year, hoje.Month, 1);
        var inicio = dataInicial ?? primeiroDoMes;
        var fim = dataFinal ?? primeiroDoMes.AddMonths(1).AddDays(-1);
        if (fim < inicio)
            throw ErroDeCampo.Criar("ate", "O fim do período não pode ser anterior ao início.");
        if (fim.DayNumber - inicio.DayNumber + 1 > MaximoDias)
            throw ErroDeCampo.Criar("ate", $"O período vai até {MaximoDias} dias.");

        var somas = await _consultas.SomarAsync(porGrupo, inicio, fim, filtro, cancellationToken);
        var comparar = porGrupo == AgrupamentoHoras.Contrato && _contexto.Permissoes.Contains(Permissoes.ContratoVer);
        var comparacoes = comparar
            ? await CompararAsync(somas, inicio, fim, hoje, cancellationToken)
            : new Dictionary<Guid, IReadOnlyList<ComparacaoContratoDto>>();
        var linhas = somas.Select(s => Linha(porGrupo, s, comparacoes)).ToList();
        var total = new TotaisHorasDto(
            linhas.Sum(l => l.TotalMinutos), linhas.Sum(l => l.FaturavelMinutos), linhas.Sum(l => l.NaoFaturavelMinutos));
        return new RelatorioHorasDto(inicio, fim, porGrupo, total, comparar, linhas);
    }

    private static LinhaRelatorioHorasDto Linha(
        AgrupamentoHoras agrupamento, SomaHorasGrupo soma, IReadOnlyDictionary<Guid, IReadOnlyList<ComparacaoContratoDto>> comparacoes)
    {
        var referencia = soma.Id is { } id ? new Referencia(id, soma.Nome ?? string.Empty) : null;
        var contrato = agrupamento == AgrupamentoHoras.Contrato ? soma.Contrato : null;
        var doContrato = contrato is not null && comparacoes.TryGetValue(contrato.Id, out var lista) ? lista : null;
        return new LinhaRelatorioHorasDto(
            agrupamento == AgrupamentoHoras.Pessoa ? referencia : null,
            agrupamento is AgrupamentoHoras.Cliente or AgrupamentoHoras.Contrato ? referencia : null,
            contrato is null ? null : new ContratoDaLinhaDto(contrato.Id, contrato.Tipo, contrato.Inicio),
            soma.FaturavelMinutos + soma.NaoFaturavelMinutos,
            soma.FaturavelMinutos,
            soma.NaoFaturavelMinutos,
            doContrato?.Any(c => c.Passou),
            doContrato);
    }

    /// <summary>
    /// Comparação de cada contrato das linhas que tem franquia (MENSAL_FIXO) ou saldo (BANCO_HORAS), com as somas das duas
    /// consultas agrupadas e a conta do <see cref="CalculoConsumo"/> (convenções §1). AVULSO e MENSAL_FIXO sem franquia
    /// ficam fora (sem comparação).
    /// </summary>
    private async Task<IReadOnlyDictionary<Guid, IReadOnlyList<ComparacaoContratoDto>>> CompararAsync(
        IReadOnlyList<SomaHorasGrupo> somas, DateOnly inicio, DateOnly fim, DateOnly hoje, CancellationToken cancellationToken)
    {
        var contratos = somas.Select(s => s.Contrato).OfType<ContratoDaSoma>().DistinctBy(c => c.Id).ToList();
        var mensais = contratos.Where(c => c.Tipo == TipoContrato.MensalFixo && c.FranquiaMinutos is not null).ToList();
        var bancos = contratos.Where(c => c.Tipo == TipoContrato.BancoHoras).ToList();
        var resultado = new Dictionary<Guid, IReadOnlyList<ComparacaoContratoDto>>();
        if (mensais.Count == 0 && bancos.Count == 0)
            return resultado;

        var primeiroMes = MesReferencia.De(inicio);
        var ultimoMes = MesReferencia.De(fim);
        var corte = fim < hoje ? fim : hoje;
        var lidas = await _consultas.SomarComparacaoAsync(
            [.. mensais.Select(c => c.Id)], [.. bancos.Select(c => c.Id)], primeiroMes, ultimoMes, corte, cancellationToken);

        var porMes = lidas.Meses.ToDictionary(m => (m.ContratoId, m.Mes));
        foreach (var contrato in mensais)
        {
            resultado[contrato.Id] = [.. Meses(primeiroMes, ultimoMes)
                .Where(m => NaVigencia(contrato, m))
                .Select(m =>
                {
                    var soma = porMes.GetValueOrDefault((contrato.Id, m));
                    var consumo = CalculoConsumo.Calcular(
                        contrato.Id, contrato.Tipo, m, contrato.FranquiaMinutos,
                        new SomasConsumo(soma?.ConsumidoMinutos ?? 0, 0, 0, soma?.AjustesMinutos ?? 0, 0));
                    return Comparacao(ReferenciaComparacao.Mes, m.ToString(), null, consumo);
                })];
        }

        var acumulados = lidas.Acumulados.ToDictionary(a => a.ContratoId);
        foreach (var contrato in bancos)
        {
            var soma = acumulados.GetValueOrDefault(contrato.Id);
            var consumo = CalculoConsumo.Calcular(
                contrato.Id, contrato.Tipo, MesReferencia.De(corte), contrato.FranquiaMinutos,
                new SomasConsumo(0, 0, soma?.ConsumidoMinutos ?? 0, 0, soma?.AjustesMinutos ?? 0));
            resultado[contrato.Id] = [Comparacao(ReferenciaComparacao.Acumulado, null, corte, consumo)];
        }

        return resultado;
    }

    private static ComparacaoContratoDto Comparacao(
        ReferenciaComparacao referencia, string? mes, DateOnly? ate, ConsumoContratoDto consumo)
    {
        return new ComparacaoContratoDto(
            referencia, mes, ate, CalculoConsumo.Contratado(consumo) ?? 0, CalculoConsumo.ConsumidoDoSaldo(consumo),
            consumo.SaldoMinutos ?? 0, consumo.Percentual, CalculoConsumo.Passou(consumo));
    }

    private static IEnumerable<MesReferencia> Meses(MesReferencia primeiro, MesReferencia ultimo)
    {
        for (var mes = primeiro; mes <= ultimo; mes = MesReferencia.De(mes.PrimeiroDia.AddMonths(1)))
            yield return mes;
    }

    /// <summary>O mês tem algum dia na vigência do contrato (a franquia é cheia mesmo no mês parcial, read side §3.1).</summary>
    private static bool NaVigencia(ContratoDaSoma contrato, MesReferencia mes) =>
        mes.UltimoDia >= contrato.Inicio && (contrato.Fim is not { } fimVigencia || mes.PrimeiroDia <= fimVigencia);

    private static DateOnly? Data(string? valor, string campo)
    {
        if (string.IsNullOrWhiteSpace(valor))
            return null;
        return DateOnly.TryParseExact(valor.Trim(), FormatoData, CultureInfo.InvariantCulture, DateTimeStyles.None, out var data)
            ? data
            : throw ErroDeCampo.Criar(campo, "Data inválida.");
    }

    /// <summary>Identificador opcional; o que não é um Guid sai no campo, sem consultar nada.</summary>
    private static Guid? Id(string? valor, string campo)
    {
        if (string.IsNullOrWhiteSpace(valor))
            return null;
        return Guid.TryParse(valor.Trim(), out var id) && id != Guid.Empty
            ? id
            : throw ErroDeCampo.Criar(campo, "Identificador inválido.");
    }

    private static AgrupamentoHoras Agrupamento(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor))
            return AgrupamentoHoras.Pessoa;
        return valor.Trim().ToUpperInvariant() switch
        {
            "PESSOA" => AgrupamentoHoras.Pessoa,
            "CLIENTE" => AgrupamentoHoras.Cliente,
            "CONTRATO" => AgrupamentoHoras.Contrato,
            _ => throw ErroDeCampo.Criar("agrupamento", "Agrupe por pessoa, cliente ou contrato."),
        };
    }
}
