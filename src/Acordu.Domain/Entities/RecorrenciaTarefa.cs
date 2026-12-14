using Acordu.Domain.Common;
using Acordu.Domain.Enums;
using Acordu.Domain.Exceptions;
using Acordu.Domain.Services;
using Acordu.Domain.ValueObjects;

namespace Acordu.Domain.Entities;

/// <summary>
/// Tarefa recorrente (modelo de domínio §4.9). O alvo é um cliente (<see cref="ClienteId"/>, com o contrato pelo
/// <see cref="ContratoId"/>) ou uma etiqueta (<see cref="Etiqueta"/>, com o contrato pelo <see cref="TipoContrato"/> em
/// cada cliente), exatamente um dos dois, fixado na criação (F18, design D1; convenção "Raiz com cliente opcional").
/// <see cref="GerarDevidas"/>, <see cref="ProximaDevida"/> e <see cref="ConcluirOcorrencia"/> são puros; quem cria as
/// tarefas, no mesmo commit, é a Application. A idempotência (RF-REC-03) tem duas camadas: <see cref="ProximaData"/> avança
/// junto com a criação, e o índice único (RecorrenciaId, DataReferencia, ClienteId) em Tarefa barra duplicata numa corrida.
/// </summary>
public sealed class RecorrenciaTarefa : EntidadeBase
{
    /// <summary>Teto de ocorrências por chamada (agendador parado por muito tempo numa regra semanal, por exemplo).</summary>
    public const int MaximoOcorrenciasPorChamada = 100;

    private RecorrenciaTarefa(Guid id, Guid tenantId, ModeloTarefa modelo, RegraRecorrencia regra)
        : base(id, tenantId)
    {
        Modelo = modelo;
        Regra = regra;
        Status = StatusRecorrencia.Ativa;
    }

    /// <summary>Usado só pela materialização do EF Core.</summary>
    private RecorrenciaTarefa()
    {
        Modelo = null!;
        Regra = null!;
    }

    /// <summary>Cliente do alvo; nulo na recorrência por etiqueta. Definido na criação e imutável.</summary>
    public Guid? ClienteId { get; private set; }

    /// <summary>Etiqueta do alvo (normalizada como a do cliente); nula na recorrência por cliente.</summary>
    public string? Etiqueta { get; private set; }

    /// <summary>Contrato das tarefas geradas, só na recorrência por cliente.</summary>
    public Guid? ContratoId { get; private set; }

    /// <summary>
    /// Tipo do contrato que as horas consomem em cada cliente, só na recorrência por etiqueta; nulo = sem contrato.
    /// </summary>
    public TipoContrato? TipoContrato { get; private set; }

    /// <summary>Alvo etiqueta (todos os clientes ativos com a etiqueta no momento da geração).</summary>
    public bool PorEtiqueta => ClienteId is null;

    public ModeloTarefa Modelo { get; private set; }

    public RegraRecorrencia Regra { get; private set; }

    /// <summary>Próxima data de referência a gerar; nula quando a regra não tem mais ocorrências.</summary>
    public DateOnly? ProximaData { get; private set; }

    public StatusRecorrencia Status { get; private set; }

    /// <summary>
    /// A Application garante que o contrato, se houver, é do mesmo cliente. A primeira ocorrência é a primeira ≥ início e
    /// ≥ <paramref name="hoje"/>: um início no passado só ancora o ciclo, sem gerar tarefas retroativas.
    /// </summary>
    public static RecorrenciaTarefa Criar(
        Guid id,
        Guid tenantId,
        Guid clienteId,
        Guid? contratoId,
        ModeloTarefa modelo,
        RegraRecorrencia regra,
        DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(modelo);
        ArgumentNullException.ThrowIfNull(regra);
        var recorrencia = new RecorrenciaTarefa(id, tenantId, modelo, regra)
        {
            ClienteId = Ids.Obrigatorio(clienteId, nameof(clienteId)),
            ContratoId = Ids.Opcional(contratoId, nameof(contratoId)),
        };
        recorrencia.DefinirPrimeira(hoje);
        return recorrencia;
    }

    /// <summary>
    /// Recorrência por etiqueta: sem cliente, com a etiqueta normalizada e o tipo de contrato (nulo = sem contrato). A
    /// primeira ocorrência segue a mesma regra de <see cref="Criar"/>.
    /// </summary>
    public static RecorrenciaTarefa CriarPorEtiqueta(
        Guid id,
        Guid tenantId,
        string etiqueta,
        TipoContrato? tipoContrato,
        ModeloTarefa modelo,
        RegraRecorrencia regra,
        DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(modelo);
        ArgumentNullException.ThrowIfNull(regra);
        var recorrencia = new RecorrenciaTarefa(id, tenantId, modelo, regra)
        {
            Etiqueta = Etiquetas.Obrigatoria(etiqueta, nameof(etiqueta)),
            TipoContrato = ValidarTipo(tipoContrato),
        };
        recorrencia.DefinirPrimeira(hoje);
        return recorrencia;
    }

    /// <summary>
    /// Ocorrências cuja geração já é devida em <paramref name="hoje"/> (data de referência − antecedência ≤ hoje), a partir
    /// de <see cref="ProximaData"/>, avançando-a. Fora de ATIVA não gera nada. Esgotar a regra encerra a recorrência.
    /// </summary>
    public IReadOnlyList<DateOnly> GerarDevidas(DateOnly hoje)
    {
        if (Status != StatusRecorrencia.Ativa)
            return [];

        var devidas = new List<DateOnly>();
        while (ProximaData is { } data
            && data.AddDays(-Regra.AntecedenciaDias) <= hoje
            && devidas.Count < MaximoOcorrenciasPorChamada)
        {
            devidas.Add(data);
            DefinirProxima(GeradorDeDatas.Proxima(Regra, data.AddDays(1)));
        }

        return devidas;
    }

    /// <summary>
    /// Próxima data de referência já devida em <paramref name="hoje"/> (data − antecedência ≤ hoje), ou nula fora de ATIVA,
    /// com a regra esgotada ou sem nada devido. Não muda nada: a data só avança em <see cref="ConcluirOcorrencia"/>.
    /// </summary>
    public DateOnly? ProximaDevida(DateOnly hoje) =>
        Status == StatusRecorrencia.Ativa
            && ProximaData is { } data
            && data.AddDays(-Regra.AntecedenciaDias) <= hoje
            ? data
            : null;

    /// <summary>
    /// Dá a ocorrência <paramref name="data"/> por gerada: a próxima data passa à ocorrência seguinte, e a regra esgotada
    /// encerra a recorrência. Recusa data diferente de <see cref="ProximaData"/> e recorrência encerrada.
    /// </summary>
    public void ConcluirOcorrencia(DateOnly data)
    {
        GarantirNaoEncerrada(nameof(ConcluirOcorrencia));
        if (ProximaData != data)
            throw new ArgumentException("A ocorrência concluída tem de ser a próxima data da recorrência.", nameof(data));
        DefinirProxima(GeradorDeDatas.Proxima(Regra, data.AddDays(1)));
    }

    public void AlterarModelo(ModeloTarefa modelo)
    {
        ArgumentNullException.ThrowIfNull(modelo);
        GarantirNaoEncerrada(nameof(AlterarModelo));
        Modelo = modelo;
    }

    /// <summary>Troca o contrato das próximas tarefas (apontamentos delas); a Application garante que é do mesmo cliente.</summary>
    public void AlterarContrato(Guid? contratoId)
    {
        GarantirNaoEncerrada(nameof(AlterarContrato));
        GarantirAlvo(porEtiqueta: false, nameof(AlterarContrato));
        ContratoId = Ids.Opcional(contratoId, nameof(contratoId));
    }

    /// <summary>Troca a etiqueta do alvo (só na recorrência por etiqueta); vale a partir da próxima ocorrência.</summary>
    public void AlterarEtiqueta(string etiqueta)
    {
        GarantirNaoEncerrada(nameof(AlterarEtiqueta));
        GarantirAlvo(porEtiqueta: true, nameof(AlterarEtiqueta));
        Etiqueta = Etiquetas.Obrigatoria(etiqueta, nameof(etiqueta));
    }

    /// <summary>Troca o tipo de contrato (só na recorrência por etiqueta); nulo = sem contrato.</summary>
    public void AlterarTipoContrato(TipoContrato? tipoContrato)
    {
        GarantirNaoEncerrada(nameof(AlterarTipoContrato));
        GarantirAlvo(porEtiqueta: true, nameof(AlterarTipoContrato));
        TipoContrato = ValidarTipo(tipoContrato);
    }

    /// <summary>Troca a regra; a próxima data passa a ser a primeira ocorrência da nova regra a partir de hoje.</summary>
    public void AlterarRegra(RegraRecorrencia regra, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(regra);
        GarantirNaoEncerrada(nameof(AlterarRegra));
        Regra = regra;
        DefinirProxima(GeradorDeDatas.Proxima(regra, hoje));
    }

    public void Pausar()
    {
        if (Status != StatusRecorrencia.Ativa)
            throw Transicao(nameof(Pausar));
        Status = StatusRecorrencia.Pausada;
    }

    /// <summary>Volta a gerar a partir da primeira ocorrência ≥ hoje: o período pausado não gera tarefas retroativas (RF-REC-05).</summary>
    public void Retomar(DateOnly hoje)
    {
        if (Status != StatusRecorrencia.Pausada)
            throw Transicao(nameof(Retomar));
        Status = StatusRecorrencia.Ativa;
        DefinirProxima(GeradorDeDatas.Proxima(Regra, hoje));
    }

    public void Encerrar()
    {
        GarantirNaoEncerrada(nameof(Encerrar));
        Status = StatusRecorrencia.Encerrada;
    }

    private void DefinirPrimeira(DateOnly hoje) =>
        DefinirProxima(GeradorDeDatas.Proxima(Regra, Regra.Inicio > hoje ? Regra.Inicio : hoje));

    private static TipoContrato? ValidarTipo(TipoContrato? tipoContrato) =>
        tipoContrato is null || Enum.IsDefined(tipoContrato.Value)
            ? tipoContrato
            : throw new ArgumentException("Tipo de contrato desconhecido.", nameof(tipoContrato));

    /// <summary>O tipo do alvo é fixo depois de criada (F18, pergunta 5): a Application valida antes de chamar.</summary>
    private void GarantirAlvo(bool porEtiqueta, string operacao)
    {
        if (PorEtiqueta != porEtiqueta)
            throw new InvalidOperationException(
                $"A operação {operacao} não é permitida para recorrência por {(PorEtiqueta ? "etiqueta" : "cliente")}.");
    }

    private void DefinirProxima(DateOnly? proxima)
    {
        ProximaData = proxima;
        if (proxima is null)
            Status = StatusRecorrencia.Encerrada;
    }

    private void GarantirNaoEncerrada(string operacao)
    {
        if (Status == StatusRecorrencia.Encerrada)
            throw Transicao(operacao);
    }

    private TransicaoInvalidaException Transicao(string operacao) =>
        new($"A operação {operacao} não é permitida para recorrência {Status}.");
}
