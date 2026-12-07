using Acordu.Application.EntradaEmail;
using Acordu.Domain.Enums;

namespace Acordu.Application.UnitTests.EntradaEmail;

/// <summary>Design do F15, D12 (F15-90 a F15-92): as janelas, o que conta em cada limite e a hora do aviso no sino.</summary>
public sealed class LimitesDeEntradaTests
{
    [Theory]
    [InlineData(9, 10, false)]
    [InlineData(10, 10, true)]
    [InlineData(11, 10, true)]
    [InlineData(0, 1, false)]
    [InlineData(1, 1, true)]
    public void Atingido_ContagemEMaximo_RetemAPartirDoMaximo(int contagem, int maximo, bool esperado)
    {
        LimitesDeEntrada.Atingido(contagem, maximo).Should().Be(esperado);
    }

    [Fact]
    public void InicioDaHora_InstanteEmOutroFuso_HoraCheiaEmUtc()
    {
        var agora = new DateTimeOffset(2026, 10, 6, 10, 59, 59, 999, TimeSpan.FromHours(-3));

        LimitesDeEntrada.InicioDaHora(agora).Should().Be(new DateTimeOffset(2026, 10, 6, 13, 0, 0, TimeSpan.Zero));
        LimitesDeEntrada.InicioDaHora(agora).Offset.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void InicioDaHora_NaHoraCheia_ElaMesma()
    {
        var agora = new DateTimeOffset(2026, 10, 6, 14, 0, 0, TimeSpan.Zero);

        LimitesDeEntrada.InicioDaHora(agora).Should().Be(agora);
    }

    [Fact]
    public void Janelas_HoraEDia()
    {
        LimitesDeEntrada.Hora.Should().Be(TimeSpan.FromHours(1));
        LimitesDeEntrada.Dia.Should().Be(TimeSpan.FromHours(24));
    }

    [Fact] // o que foi criado conta; descarte e retido, não
    public void ContamNaEmpresa_SoOQueCriouAlgo()
    {
        LimitesDeEntrada.ContamNaEmpresa.Should().BeEquivalentTo(
            [ResultadoEntradaEmail.Solicitacao, ResultadoEntradaEmail.Mensagem, ResultadoEntradaEmail.Triagem]);
    }

    [Fact] // o e-mail novo: abriu solicitação ou foi à triagem
    public void ContamNoRemetente_SolicitacaoETriagem()
    {
        LimitesDeEntrada.ContamNoRemetente.Should().BeEquivalentTo(
            [ResultadoEntradaEmail.Solicitacao, ResultadoEntradaEmail.Triagem]);
    }
}
