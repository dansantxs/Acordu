using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.Contratos;

/// <summary>
/// Fórmula única do consumo de contrato (read side §3; convenções §1, "Consumo do contrato numa fórmula só"; F16, D2):
/// saldo, percentual e contratado de cada tipo a partir das somas. Função pura: as consultas só somam, a conta é esta.
/// </summary>
public static class CalculoConsumo
{
    /// <summary>
    /// Consumo do contrato no período. MENSAL_FIXO: saldo e percentual do mês, nulos sem franquia;
    /// BANCO_HORAS: saldo e percentual acumulados (sem franquia vale zero); AVULSO: só consumido e não faturável.
    /// <see cref="ConsumoContratoDto.PeriodoFechado"/> sai falso: quem lê o contrato preenche.
    /// </summary>
    public static ConsumoContratoDto Calcular(
        Guid contratoId, TipoContrato tipo, MesReferencia periodo, int? franquiaMinutos, SomasConsumo somas)
    {
        ArgumentNullException.ThrowIfNull(somas);
        return tipo switch
        {
            TipoContrato.MensalFixo => Mensal(contratoId, periodo, franquiaMinutos, somas),
            TipoContrato.BancoHoras => BancoDeHoras(contratoId, periodo, franquiaMinutos ?? 0, somas),
            _ => new ConsumoContratoDto(
                contratoId, tipo, periodo, null, somas.Consumido, somas.NaoFaturavel, 0, null, null, null, false),
        };
    }

    /// <summary>
    /// Contratado do consumo: franquia + ajustes (os do mês no MENSAL_FIXO, os acumulados no BANCO_HORAS); nulo no
    /// MENSAL_FIXO sem franquia e no AVULSO, que não têm saldo.
    /// </summary>
    public static int? Contratado(ConsumoContratoDto consumo)
    {
        ArgumentNullException.ThrowIfNull(consumo);
        return consumo.SaldoMinutos is not null && consumo.FranquiaMinutos is { } franquia ? franquia + consumo.AjustesMinutos : null;
    }

    /// <summary>Consumido que entra no saldo: o acumulado no BANCO_HORAS, o do mês nos demais.</summary>
    public static int ConsumidoDoSaldo(ConsumoContratoDto consumo)
    {
        ArgumentNullException.ThrowIfNull(consumo);
        return consumo.ConsumidoAcumuladoMinutos ?? consumo.ConsumidoMinutos;
    }

    /// <summary>
    /// O contrato passou do contratado: saldo negativo (franquia do mês no MENSAL_FIXO, saldo acumulado no BANCO_HORAS).
    /// Sem saldo (AVULSO, MENSAL_FIXO sem franquia), nunca passou.
    /// </summary>
    public static bool Passou(ConsumoContratoDto consumo)
    {
        ArgumentNullException.ThrowIfNull(consumo);
        return consumo.SaldoMinutos < 0;
    }

    /// <summary>Arredonda para baixo; base zero ou negativa (franquia estornada) não tem percentual.</summary>
    public static int? Percentual(int consumido, int contratado) =>
        contratado > 0 ? (int)(consumido * 100L / contratado) : null;

    private static ConsumoContratoDto Mensal(Guid id, MesReferencia periodo, int? franquia, SomasConsumo somas)
    {
        var ajustes = somas.AjustesNoPeriodo;
        int? saldo = franquia is { } f ? f + ajustes - somas.Consumido : null;
        int? percentual = franquia is { } g ? Percentual(somas.Consumido, g + ajustes) : null;
        return new ConsumoContratoDto(
            id, TipoContrato.MensalFixo, periodo, franquia, somas.Consumido, somas.NaoFaturavel, ajustes, null, saldo, percentual, false);
    }

    private static ConsumoContratoDto BancoDeHoras(Guid id, MesReferencia periodo, int franquia, SomasConsumo somas)
    {
        var contratado = franquia + somas.AjustesAcumulados;
        return new ConsumoContratoDto(
            id,
            TipoContrato.BancoHoras,
            periodo,
            franquia,
            somas.Consumido,
            somas.NaoFaturavel,
            somas.AjustesAcumulados,
            somas.ConsumidoAcumulado,
            contratado - somas.ConsumidoAcumulado,
            Percentual(somas.ConsumidoAcumulado, contratado),
            false);
    }
}
