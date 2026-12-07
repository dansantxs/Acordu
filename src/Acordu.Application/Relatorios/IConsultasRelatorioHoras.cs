namespace Acordu.Application.Relatorios;

/// <summary>Somas do relatório de horas no tenant do contexto (read side §6b), uma consulta por pedido.</summary>
public interface IConsultasRelatorioHoras
{
    /// <summary>
    /// Faturável e não faturável dos apontamentos com data em <c>[de, ate]</c>, por grupo, ordenados pelo total
    /// (maior primeiro), depois pelo nome (os sem cliente pelo rótulo <see cref="LeituraRelatorioHoras.RotuloSemCliente"/>)
    /// e pelo Id. Só grupos com apontamento no período.
    /// </summary>
    Task<IReadOnlyList<SomaHorasGrupo>> SomarAsync(
        AgrupamentoHoras agrupamento, DateOnly de, DateOnly ate, CancellationToken cancellationToken = default);
}
