using Acordu.Application.Common;
using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.Contratos;

/// <summary>Leituras de contratos e consumo (read side §3). Nulo quando o contrato não existe ou não é visível no contexto.</summary>
public interface IConsultasContrato
{
    /// <param name="hoje">Data de hoje no fuso do tenant: limita o saldo acumulado do banco de horas no período corrente.</param>
    Task<ConsumoContratoDto?> ConsumoAsync(
        Guid contratoId, MesReferencia periodo, DateOnly hoje, CancellationToken cancellationToken = default);

    /// <summary>
    /// Somas da evolução do consumo (read side §3.6; design do F19, D6): o contrato e, das duas consultas agrupadas por mês
    /// (apontamentos e ajustes), cada mês com alguma soma até o fim de <paramref name="ultimoMes"/>. Nulo quando o contrato
    /// não existe ou não é visível no contexto. A conta é do <see cref="LeituraEvolucaoConsumo"/>, pelo <see cref="CalculoConsumo"/>.
    /// </summary>
    /// <param name="hoje">Data de hoje no fuso do tenant: corta os acumulados do banco de horas, como no <see cref="ConsumoAsync"/>.</param>
    Task<SomasEvolucaoConsumo?> SomasEvolucaoAsync(
        Guid contratoId, MesReferencia ultimoMes, DateOnly hoje, CancellationToken cancellationToken = default);

    /// <param name="ordem">
    /// <see cref="OrdensDasListagens.Contratos"/> (<c>-</c> para decrescente); nula, a padrão (nome do cliente, início desc, Id).
    /// </param>
    Task<ResultadoPaginado<ContratoResumoDto>> ListarAsync(
        Guid? clienteId, StatusContrato? status, string? ordem, Paginacao paginacao, CancellationToken cancellationToken = default);

    /// <summary>Contrato com SLA e o consumo do mês de <paramref name="hoje"/>.</summary>
    Task<ContratoDto?> DetalharAsync(Guid id, DateOnly hoje, CancellationToken cancellationToken = default);

    /// <summary>
    /// RF-CTR-02: existe outro contrato ATIVO do mesmo tipo para o cliente com vigência que cruza <paramref name="vigencia"/>?
    /// </summary>
    Task<bool> ExisteAtivoSobrepostoAsync(
        Guid clienteId, TipoContrato tipo, Periodo vigencia, Guid? ignorar, CancellationToken cancellationToken = default);

    /// <summary>Contratos ATIVOS do cliente vigentes em <paramref name="hoje"/> (para escolher o contrato da solicitação).</summary>
    Task<IReadOnlyList<Guid>> VigentesDoClienteAsync(Guid clienteId, DateOnly hoje, CancellationToken cancellationToken = default);

    /// <summary>
    /// Contratos do cliente do <paramref name="tipo"/> cuja vigência contém <paramref name="data"/> e que não estão SUSPENSOS
    /// (ATIVOS e ENCERRADOS, que contam até o fim da vigência), para o contrato das horas da tarefa gerada por etiqueta
    /// (F18, D4). Pelos filtros globais: cliente de outra empresa → vazio.
    /// </summary>
    Task<IReadOnlyList<ContratoDoTipo>> DoTipoNaDataAsync(
        Guid clienteId, TipoContrato tipo, DateOnly data, CancellationToken cancellationToken = default);
}
