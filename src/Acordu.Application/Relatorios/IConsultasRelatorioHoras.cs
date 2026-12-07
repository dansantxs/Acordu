namespace Acordu.Application.Relatorios;

/// <summary>Somas do relatório de horas no tenant do contexto (read side §6b), uma consulta por pedido.</summary>
public interface IConsultasRelatorioHoras
{
    /// <summary>
    /// Faturável e não faturável dos apontamentos com data em <c>[de, ate]</c> que passam no <paramref name="filtro"/>,
    /// por grupo, ordenados pelo total (maior primeiro), depois pelo nome (os sem cliente pelo rótulo
    /// <see cref="LeituraRelatorioHoras.RotuloSemCliente"/>) e pelo Id. Só grupos com apontamento no período.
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
}
