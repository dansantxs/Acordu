using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.Contratos;

/// <summary>
/// O que a evolução do consumo lê de um contrato (read side §3.6; design do F19, D6): o tipo, a franquia, a vigência, os
/// meses fechados e as somas de cada mês até o último pedido, das duas consultas agrupadas por mês. A conta é do
/// <see cref="CalculoConsumo"/>.
/// </summary>
/// <param name="Meses">Só os meses com apontamento ou ajuste, de qualquer data até o último mês pedido, em qualquer ordem.</param>
public sealed record SomasEvolucaoConsumo(
    TipoContrato Tipo,
    int? FranquiaMinutos,
    DateOnly Inicio,
    DateOnly? Fim,
    IReadOnlyCollection<MesReferencia> PeriodosFechados,
    IReadOnlyList<SomasDoMes> Meses);

/// <summary>
/// Somas de um contrato num mês civil, em minutos: faturáveis e não faturáveis do mês, faturáveis até hoje (para o
/// acumulado do banco de horas, que para em hoje como no <see cref="IConsultasContrato.ConsumoAsync"/>), e os ajustes
/// do mês e os de até hoje.
/// </summary>
public sealed record SomasDoMes(
    MesReferencia Mes,
    int Consumido,
    int NaoFaturavel,
    int ConsumidoAteHoje,
    int Ajustes,
    int AjustesAteHoje);
