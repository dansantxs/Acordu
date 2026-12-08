using Acordu.Application.Contratos;
using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.UnitTests.Contratos;

/// <summary>Read side §3 e convenções §1: a fórmula única do consumo de contrato (F16c, D2), por tipo, sem banco.</summary>
public sealed class CalculoConsumoTests
{
    private static readonly Guid Contrato = Guid.NewGuid();
    private static readonly MesReferencia Outubro = new(2026, 10);

    private static SomasConsumo Somas(
        int consumido = 0, int naoFaturavel = 0, int acumulado = 0, int ajustesNoPeriodo = 0, int ajustesAcumulados = 0) =>
        new(consumido, naoFaturavel, acumulado, ajustesNoPeriodo, ajustesAcumulados);

    [Fact]
    public void Calcular_MensalFixoComFranquia_SaldoEPercentualDoMes()
    {
        var consumo = CalculoConsumo.Calcular(
            Contrato, TipoContrato.MensalFixo, Outubro, 600, Somas(consumido: 450, naoFaturavel: 30, acumulado: 9000, ajustesAcumulados: 900));

        consumo.Should().Be(new ConsumoContratoDto(
            Contrato, TipoContrato.MensalFixo, Outubro, 600, 450, 30, 0, null, 150, 75, false),
            "franquia não acumula: só o mês conta, e o acumulado e os ajustes de outros meses ficam fora");
    }

    [Fact]
    public void Calcular_MensalFixoComAjusteNoMes_AjusteEntraNoSaldoENaBase()
    {
        var consumo = CalculoConsumo.Calcular(
            Contrato, TipoContrato.MensalFixo, Outubro, 600, Somas(consumido: 600, ajustesNoPeriodo: 120, ajustesAcumulados: 500));

        consumo.AjustesMinutos.Should().Be(120);
        consumo.SaldoMinutos.Should().Be(120);
        consumo.Percentual.Should().Be(83, "100 × 600 / 720 = 83,3, arredondado para baixo");
    }

    [Fact]
    public void Calcular_MensalFixoExcedente_SaldoNegativoEPercentualAcimaDeCem()
    {
        var consumo = CalculoConsumo.Calcular(Contrato, TipoContrato.MensalFixo, Outubro, 600, Somas(consumido: 690));

        consumo.SaldoMinutos.Should().Be(-90);
        consumo.Percentual.Should().Be(115);
    }

    [Fact]
    public void Calcular_MensalFixoSemFranquia_SemSaldoNemPercentual()
    {
        var consumo = CalculoConsumo.Calcular(
            Contrato, TipoContrato.MensalFixo, Outubro, null, Somas(consumido: 300, naoFaturavel: 60, ajustesNoPeriodo: 60));

        consumo.Should().Be(new ConsumoContratoDto(
            Contrato, TipoContrato.MensalFixo, Outubro, null, 300, 60, 60, null, null, null, false));
    }

    [Fact]
    public void Calcular_MensalFixoAjusteZeraABase_SemPercentual()
    {
        var consumo = CalculoConsumo.Calcular(
            Contrato, TipoContrato.MensalFixo, Outubro, 600, Somas(consumido: 30, ajustesNoPeriodo: -600));

        consumo.SaldoMinutos.Should().Be(-30);
        consumo.Percentual.Should().BeNull("base zero (franquia estornada) não tem percentual");
    }

    [Fact]
    public void Calcular_BancoDeHorasPositivo_SaldoEPercentualAcumulados()
    {
        var consumo = CalculoConsumo.Calcular(
            Contrato, TipoContrato.BancoHoras, Outubro, 1200,
            Somas(consumido: 200, naoFaturavel: 45, acumulado: 700, ajustesNoPeriodo: 300, ajustesAcumulados: 600));

        consumo.Should().Be(new ConsumoContratoDto(
            Contrato, TipoContrato.BancoHoras, Outubro, 1200, 200, 45, 600, 700, 1100, 38, false),
            "saldo = 1200 + 600 − 700 e percentual = 100 × 700 / 1800 = 38,8, para baixo; os ajustes exibidos são os acumulados");
    }

    [Fact]
    public void Calcular_BancoDeHorasNegativo_SaldoNegativoEPercentualAcimaDeCem()
    {
        var consumo = CalculoConsumo.Calcular(
            Contrato, TipoContrato.BancoHoras, Outubro, 600, Somas(consumido: 100, acumulado: 900));

        consumo.SaldoMinutos.Should().Be(-300);
        consumo.Percentual.Should().Be(150);
    }

    [Fact]
    public void Calcular_BancoDeHorasSemFranquia_FranquiaZeroEBaseSoDosAjustes()
    {
        var semAjuste = CalculoConsumo.Calcular(Contrato, TipoContrato.BancoHoras, Outubro, null, Somas(consumido: 60, acumulado: 60));
        var comRecarga = CalculoConsumo.Calcular(
            Contrato, TipoContrato.BancoHoras, Outubro, null, Somas(acumulado: 60, ajustesAcumulados: 240));

        semAjuste.FranquiaMinutos.Should().Be(0);
        semAjuste.SaldoMinutos.Should().Be(-60);
        semAjuste.Percentual.Should().BeNull("base zero não tem percentual");
        comRecarga.SaldoMinutos.Should().Be(180);
        comRecarga.Percentual.Should().Be(25);
    }

    [Fact]
    public void Calcular_Avulso_SoConsumidoENaoFaturavel()
    {
        var consumo = CalculoConsumo.Calcular(
            Contrato, TipoContrato.Avulso, Outubro, 600,
            Somas(consumido: 90, naoFaturavel: 15, acumulado: 500, ajustesNoPeriodo: 60, ajustesAcumulados: 60));

        consumo.Should().Be(new ConsumoContratoDto(
            Contrato, TipoContrato.Avulso, Outubro, null, 90, 15, 0, null, null, null, false));
    }

    [Theory]
    [InlineData(0, 600, 0)]
    [InlineData(1, 600, 0)]
    [InlineData(479, 600, 79)]
    [InlineData(480, 600, 80)]
    [InlineData(599, 600, 99)]
    [InlineData(600, 600, 100)]
    [InlineData(2, 3, 66)]
    public void Percentual_BasePositiva_ArredondaParaBaixo(int consumido, int contratado, int esperado) =>
        CalculoConsumo.Percentual(consumido, contratado).Should().Be(esperado);

    [Theory]
    [InlineData(0)]
    [InlineData(-60)]
    public void Percentual_BaseZeroOuNegativa_Nulo(int contratado) =>
        CalculoConsumo.Percentual(30, contratado).Should().BeNull();

    [Fact]
    public void Percentual_MinutosGrandes_NaoEstouraNaMultiplicacao() =>
        CalculoConsumo.Percentual(int.MaxValue / 50, int.MaxValue / 100).Should().Be(200);

    [Fact]
    public void Calcular_MensalFixoAjusteNegativoMaiorQueAFranquia_BaseNegativaSemPercentual()
    {
        var consumo = CalculoConsumo.Calcular(
            Contrato, TipoContrato.MensalFixo, Outubro, 600, Somas(consumido: 0, ajustesNoPeriodo: -700));

        consumo.SaldoMinutos.Should().Be(-100);
        consumo.Percentual.Should().BeNull("base negativa não tem percentual");
    }

    [Fact]
    public void Calcular_MensalFixoAjusteNegativoMenorQueAFranquia_BaseReduzida()
    {
        var consumo = CalculoConsumo.Calcular(
            Contrato, TipoContrato.MensalFixo, Outubro, 600, Somas(consumido: 200, ajustesNoPeriodo: -300));

        consumo.SaldoMinutos.Should().Be(100);
        consumo.Percentual.Should().Be(66, "100 × 200 / 300 = 66,6, para baixo");
    }

    [Fact]
    public void Calcular_MensalFixoFranquiaZeroComConsumo_SaldoNegativoSemPercentual()
    {
        var consumo = CalculoConsumo.Calcular(Contrato, TipoContrato.MensalFixo, Outubro, 0, Somas(consumido: 45));

        consumo.SaldoMinutos.Should().Be(-45);
        consumo.Percentual.Should().BeNull();
    }

    [Fact]
    public void Calcular_BancoDeHorasAjusteNegativoMaiorQueAFranquia_BaseNegativaSemPercentual()
    {
        var consumo = CalculoConsumo.Calcular(
            Contrato, TipoContrato.BancoHoras, Outubro, 600, Somas(acumulado: 0, ajustesAcumulados: -900));

        consumo.SaldoMinutos.Should().Be(-300);
        consumo.Percentual.Should().BeNull();
        consumo.AjustesMinutos.Should().Be(-900);
    }

    [Fact]
    public void Calcular_BancoDeHorasSemConsumo_SaldoEhAFranquiaMaisAjustesEPercentualZero()
    {
        var consumo = CalculoConsumo.Calcular(
            Contrato, TipoContrato.BancoHoras, Outubro, 600, Somas(ajustesAcumulados: 60));

        consumo.SaldoMinutos.Should().Be(660);
        consumo.Percentual.Should().Be(0);
        consumo.ConsumidoAcumuladoMinutos.Should().Be(0);
    }

    [Theory]
    [InlineData(TipoContrato.MensalFixo)]
    [InlineData(TipoContrato.BancoHoras)]
    [InlineData(TipoContrato.Avulso)]
    public void Calcular_QualquerTipo_PeriodoFechadoSaiFalsoEIdentificaContratoEPeriodo(TipoContrato tipo)
    {
        var consumo = CalculoConsumo.Calcular(Contrato, tipo, Outubro, 600, Somas(consumido: 10, acumulado: 10));

        consumo.PeriodoFechado.Should().BeFalse("quem lê o contrato preenche o fechamento");
        consumo.ContratoId.Should().Be(Contrato);
        consumo.Tipo.Should().Be(tipo);
        consumo.Periodo.Should().Be(Outubro);
    }

    [Fact]
    public void Calcular_SomasNulas_Lanca() =>
        FluentActions.Invoking(() => CalculoConsumo.Calcular(Contrato, TipoContrato.Avulso, Outubro, null, null!))
            .Should().Throw<ArgumentNullException>();

    [Fact]
    public void Percentual_ConsumidoNoLimiteDeInt_NaoEstouraComBaseUm() =>
        FluentActions.Invoking(() => CalculoConsumo.Percentual(int.MaxValue / 100, 1)).Should().NotThrow();

    [Fact] // F16d: contratado e consumido da comparação do relatório, MENSAL_FIXO pelo mês
    public void ContratadoEConsumidoDoSaldo_MensalFixo_FranquiaMaisAjustesDoMesEConsumidoDoMes()
    {
        var consumo = CalculoConsumo.Calcular(
            Contrato, TipoContrato.MensalFixo, Outubro, 600, Somas(consumido: 450, ajustesNoPeriodo: 120, ajustesAcumulados: 900));

        CalculoConsumo.Contratado(consumo).Should().Be(720);
        CalculoConsumo.ConsumidoDoSaldo(consumo).Should().Be(450);
    }

    [Fact] // F16d: BANCO_HORAS pelo acumulado
    public void ContratadoEConsumidoDoSaldo_BancoDeHoras_FranquiaMaisAjustesAcumuladosEConsumidoAcumulado()
    {
        var consumo = CalculoConsumo.Calcular(
            Contrato, TipoContrato.BancoHoras, Outubro, 1200, Somas(consumido: 100, acumulado: 1500, ajustesNoPeriodo: 60, ajustesAcumulados: 600));

        CalculoConsumo.Contratado(consumo).Should().Be(1800);
        CalculoConsumo.ConsumidoDoSaldo(consumo).Should().Be(1500);
        consumo.SaldoMinutos.Should().Be(CalculoConsumo.Contratado(consumo) - CalculoConsumo.ConsumidoDoSaldo(consumo));
    }

    [Theory] // F16-26: sem saldo, sem contratado
    [InlineData(TipoContrato.MensalFixo, null)]
    [InlineData(TipoContrato.Avulso, 600)]
    public void Contratado_SemSaldo_Nulo(TipoContrato tipo, int? franquia)
    {
        var consumo = CalculoConsumo.Calcular(Contrato, tipo, Outubro, franquia, Somas(consumido: 100, ajustesNoPeriodo: 60));

        CalculoConsumo.Contratado(consumo).Should().BeNull();
    }

    [Theory] // F16-20, F16-25, F16-26: passou = saldo negativo; sem saldo nunca passou
    [InlineData(TipoContrato.MensalFixo, 600, 601, 0, true)]
    [InlineData(TipoContrato.MensalFixo, 600, 600, 0, false)]
    [InlineData(TipoContrato.BancoHoras, 600, 0, 700, true)]
    [InlineData(TipoContrato.BancoHoras, 600, 0, 600, false)]
    [InlineData(TipoContrato.MensalFixo, null, 9000, 0, false)]
    [InlineData(TipoContrato.Avulso, null, 9000, 9000, false)]
    public void Passou_SaldoNegativo_SoQuandoHaSaldoAbaixoDeZero(
        TipoContrato tipo, int? franquia, int consumido, int acumulado, bool esperado)
    {
        var consumo = CalculoConsumo.Calcular(Contrato, tipo, Outubro, franquia, Somas(consumido: consumido, acumulado: acumulado));

        CalculoConsumo.Passou(consumo).Should().Be(esperado);
    }
}
