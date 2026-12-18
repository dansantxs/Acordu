using Acordu.Application.Common.Csv;

namespace Acordu.Application.UnitTests.Common.Csv;

/// <summary>Datas, instantes no fuso da empresa, tempo e documento como a tela os mostra (F19-31; RNF-LOC-01).</summary>
public sealed class FormatoCsvTests
{
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    [Fact] // F19-31
    public void Instante_UtcPertoDaMeiaNoite_DiaEHoraNoFusoDaEmpresa() =>
        FormatoCsv.Instante(new DateTimeOffset(2026, 10, 7, 1, 30, 0, TimeSpan.Zero), SaoPaulo).Should().Be("06/10/2026 22:30");

    [Fact] // F19-31
    public void Data_DataCivil_DiaMesAno()
    {
        FormatoCsv.Data(new DateOnly(2026, 9, 1)).Should().Be("01/09/2026");
        FormatoCsv.Data((DateOnly?)null).Should().BeNull();
    }

    [Fact] // F19-31: minutos inteiros e hh:mm, dois campos; sem tempo, dois vazios
    public void Tempo_MinutosOuNulo_MinutosEHorasOuDoisVazios() =>
        new EscritorCsv().Tempo(1290).Tempo(null).Valor("fim").ToString().Should().Be("1290;21:30;;;fim");

    [Theory]
    [InlineData("52998224725", "529.982.247-25")]
    [InlineData("11222333000181", "11.222.333/0001-81")]
    [InlineData("12ABC34501DE35", "12.ABC.345/01DE-35")]
    [InlineData(null, null)]
    [InlineData("", null)]
    public void Documento_Guardado_ComAPontuacaoDaTela(string? guardado, string? esperado) =>
        FormatoCsv.Documento(guardado).Should().Be(esperado);
}
