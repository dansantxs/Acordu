using Acordu.Domain.ValueObjects;

namespace Acordu.Application.Relatorios;

/// <summary>Somas do relatório de horas no tenant do contexto (read side §6b), uma consulta por pedido.</summary>
public interface IConsultasRelatorioHoras
{
    /// <summary>
    /// Faturável e não faturável dos apontamentos com data em <c>[de, ate]</c> que passam no <paramref name="filtro"/>,
    /// por grupo, ordenados pelo total (maior primeiro), depois pelo nome (os sem cliente pelo rótulo
    /// <see cref="LeituraRelatorioHoras.RotuloSemCliente"/>) e pelo Id. Só grupos com apontamento no período. No
    /// agrupamento por contrato, o grupo é o contrato congelado no apontamento (ADR 0004) e, sem contrato, o cliente; o
    /// empate pelo nome do cliente segue pelo início da vigência (mais recente primeiro, "Sem contrato" depois).
    /// </summary>
    Task<IReadOnlyList<SomaHorasGrupo>> SomarAsync(
        AgrupamentoHoras agrupamento,
        DateOnly de,
        DateOnly ate,
        FiltroRelatorioHoras? filtro = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// O cliente existe na empresa do contexto (ativo ou inativo). Falso para o de outra empresa e para o que não existe,
    /// sem distinguir os dois (RNF-SEG-01).
    /// </summary>
    Task<bool> ClienteExisteAsync(Guid clienteId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Somas da comparação com o contratado (read side §6b; design do F16, D2), em duas consultas agrupadas, só para os
    /// contratos pedidos: faturáveis e ajustes por contrato e mês civil de <paramref name="primeiroMes"/> a
    /// <paramref name="ultimoMes"/> para os <paramref name="mensais"/>; acumulados com data até <paramref name="corte"/>
    /// para os <paramref name="bancos"/>.
    /// </summary>
    Task<SomasComparacao> SomarComparacaoAsync(
        IReadOnlyCollection<Guid> mensais,
        IReadOnlyCollection<Guid> bancos,
        MesReferencia primeiroMes,
        MesReferencia ultimoMes,
        DateOnly corte,
        CancellationToken cancellationToken = default);
}
