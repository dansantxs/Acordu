namespace Acordu.Application.Contratos;

/// <summary>
/// Somas de um contrato num mês, em minutos, como as consultas as leem (read side §3): faturáveis e não faturáveis do mês,
/// faturáveis acumulados até o corte (BANCO_HORAS) e ajustes do mês e acumulados até o corte.
/// </summary>
public sealed record SomasConsumo(
    int Consumido,
    int NaoFaturavel,
    int ConsumidoAcumulado,
    int AjustesNoPeriodo,
    int AjustesAcumulados);
