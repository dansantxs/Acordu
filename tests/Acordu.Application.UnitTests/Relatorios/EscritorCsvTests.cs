using System.Text;
using Acordu.Application.Relatorios;

namespace Acordu.Application.UnitTests.Relatorios;

/// <summary>Formato fixo do CSV (convenções §3; design do F16, D5): RFC 4180, apóstrofo contra fórmula, BOM, <c>hh:mm</c>.</summary>
public sealed class EscritorCsvTests
{
    [Fact] // F16-47
    public void ParaBytes_Arquivo_Utf8ComBomSeparadorPontoEVirgulaEQuebraCrLf()
    {
        var bytes = new EscritorCsv().Valor("Pessoa").Valor("Não faturável").FimDaLinha().Texto("José Conceição").Numero(90).FimDaLinha()
            .ParaBytes();

        bytes.Take(3).Should().Equal(0xEF, 0xBB, 0xBF);
        Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3).Should().Be("Pessoa;Não faturável\r\nJosé Conceição;90\r\n");
    }

    [Theory] // F16-49
    [InlineData("Silva; Souza", "\"Silva; Souza\"")]
    [InlineData("Padaria \"Bom Grão\"", "\"Padaria \"\"Bom Grão\"\"\"")]
    [InlineData("Linha um\nLinha dois", "\"Linha um\nLinha dois\"")]
    [InlineData("Linha um\r\nLinha dois", "\"Linha um\r\nLinha dois\"")]
    [InlineData("Padaria Bom Grão", "Padaria Bom Grão")]
    public void Texto_SeparadorAspasOuQuebra_EntreAspasComAsAspasDuplicadas(string valor, string esperado)
    {
        new EscritorCsv().Texto(valor).ToString().Should().Be(esperado);
    }

    [Theory] // F16-48
    [InlineData("=SOMA(1;2)", "\"'=SOMA(1;2)\"")]
    [InlineData("+5511999990000", "'+5511999990000")]
    [InlineData("-Loja", "'-Loja")]
    [InlineData("@Loja", "'@Loja")]
    [InlineData("\tLoja", "'\tLoja")]
    [InlineData("\rLoja", "\"'\rLoja\"")]
    [InlineData("Loja =1", "Loja =1")]
    public void Texto_ComecaPorCaractereDeFormula_GanhaApostrofoNaFrente(string valor, string esperado)
    {
        new EscritorCsv().Texto(valor).ToString().Should().Be(esperado);
    }

    [Fact] // F16-48: número e hora gerados pela API não passam pela regra da fórmula
    public void ValorENumero_Negativos_SemApostrofo()
    {
        new EscritorCsv().Numero(-60).Valor("-01:00").ToString().Should().Be("-60;-01:00");
    }

    [Fact] // F16-49: com o campo citado, as colunas seguintes não se deslocam
    public void Campos_TextoCitadoNoMeio_ColunasSeguintesNoLugar()
    {
        var texto = new EscritorCsv().Texto("a;b\"c\nd").Numero(1).FimDaLinha().Numero(2).Numero(3).FimDaLinha().ToString();

        texto.Should().Be("\"a;b\"\"c\nd\";1\r\n2;3\r\n");
    }

    [Fact]
    public void Vazios_EntreCampos_MantemAsColunas()
    {
        new EscritorCsv().Valor("Total").Vazios(2).Numero(null).Numero(5).ToString().Should().Be("Total;;;;5");
    }

    [Theory] // F16-46
    [InlineData(0, "00:00")]
    [InlineData(5, "00:05")]
    [InlineData(90, "01:30")]
    [InlineData(1440, "24:00")]
    [InlineData(9150, "152:30")]
    [InlineData(-60, "-01:00")]
    [InlineData(-5, "-00:05")]
    public void HorasEMinutos_Minutos_HorasSemLimiteDe24ESinalNoNegativo(int minutos, string esperado)
    {
        EscritorCsv.HorasEMinutos(minutos).Should().Be(esperado);
    }
}
