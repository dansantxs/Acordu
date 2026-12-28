using System.Text;
using Acordu.Application.Common.Csv;

namespace Acordu.Application.UnitTests.Common.Csv;

/// <summary>Leitura do CSV (convenções §3, "Importação CSV"; design do F21, D4 e D11) e a ida e volta com o escritor.</summary>
public sealed class LeitorCsvTests
{
    private static List<RegistroCsv> Ler(string texto, char separador = ';')
    {
        var leitor = new LeitorCsv(texto, separador);
        var registros = new List<RegistroCsv>();
        while (leitor.Ler() is { } registro)
            registros.Add(registro);
        return registros;
    }

    [Theory]
    [InlineData("a;b\r\nc;d\r\n")]
    [InlineData("a;b\nc;d")]
    [InlineData("a;b\rc;d\r")]
    public void Ler_QualquerQuebraDeLinha_MesmosRegistros(string texto)
    {
        var registros = Ler(texto);

        registros.Should().HaveCount(2);
        registros[0].Campos.Should().Equal("a", "b");
        registros[1].Campos.Should().Equal("c", "d");
        registros.Select(r => r.Numero).Should().Equal(1, 2);
    }

    [Theory] // F21-08
    [InlineData("\"Silva; Souza\";x", "Silva; Souza")]
    [InlineData("\"Padaria \"\"Bom Grão\"\"\";x", "Padaria \"Bom Grão\"")]
    [InlineData("\"Linha um\r\nLinha dois\";x", "Linha um\r\nLinha dois")]
    [InlineData("\"\";x", "")]
    [InlineData("Padaria \"Bom Grão\";x", "Padaria \"Bom Grão\"")]
    [InlineData("\"Padaria\" Ltda;x", "Padaria Ltda")]
    public void Ler_CampoComAspas_LidoInteiroEOSeguinteNoLugar(string texto, string esperado) =>
        Ler(texto).Should().ContainSingle().Which.Campos.Should().Equal(esperado, "x");

    [Fact] // F21-08, F21-09: um campo com quebra ocupa uma linha da planilha, e o registro em branco também conta
    public void Ler_QuebraNoCampoELinhaEmBranco_NumeroDaPlanilha()
    {
        var registros = Ler("a\r\n\"b\r\nb\r\nb\"\r\n\r\nc");

        registros.Select(r => (r.Numero, r.Campos[0])).Should().Equal((1, "a"), (2, "b\r\nb\r\nb"), (3, ""), (4, "c"));
    }

    [Fact]
    public void Ler_SeparadorNoFim_UltimoCampoVazio() =>
        Ler("a;\r\n;").Select(r => r.Campos.Count).Should().Equal(2, 2);

    [Fact] // F21-75
    public void Ler_AspasNuncaFechadas_ParaEDizALinhaEmQueAbrem()
    {
        var leitor = new LeitorCsv("a;b\r\n\"c\nc\";d\r\ne;\"f\r\ng;h\r\n", ';');

        leitor.Ler()!.Numero.Should().Be(1);
        leitor.Ler()!.Numero.Should().Be(2);
        leitor.LinhaDasAspasAbertas.Should().BeNull();
        leitor.Ler().Should().BeNull();
        leitor.LinhaDasAspasAbertas.Should().Be(3);
        leitor.Ler().Should().BeNull();
    }

    [Theory] // D11
    [InlineData("'=SOMA(1)", "=SOMA(1)")]
    [InlineData("'+5511999990000", "+5511999990000")]
    [InlineData("'-Loja", "-Loja")]
    [InlineData("'@Loja", "@Loja")]
    [InlineData("''=x", "''=x")]
    [InlineData("'Kombi", "'Kombi")]
    [InlineData("'s-Hertogenbosch", "'s-Hertogenbosch")]
    [InlineData("'", "'")]
    public void Ler_Apostrofo_SaiSoAntesDeInicioDeFormula(string campo, string esperado) =>
        Ler(campo).Should().ContainSingle().Which.Campos.Should().Equal(esperado);

    [Fact] // D4: o que o escritor grava, o leitor devolve igual
    public void Ler_ArquivoDoEscritor_DevolveOsValoresOriginais()
    {
        string[][] linhas =
        [
            ["Nome", "Observações", "Telefone"],
            ["Padaria \"Bom Grão\"; filial", "Linha um\r\nLinha dois\nLinha três", "+55 11 99999-0000"],
            ["=SOMA(1;2)", "@todos", "-1"],
            ["\tcom tabulação", "\rcom retorno", "'Kombi"],
            ["", "a, b", "\""],
            ["''=x", " espaços ", ""],
        ];
        var csv = new EscritorCsv();
        foreach (var linha in linhas)
        {
            foreach (var campo in linha)
                csv.Texto(campo);
            csv.FimDaLinha();
        }

        var registros = Ler(DecodificadorCsv.Ler(csv.ParaBytes())!);

        registros.Should().HaveCount(linhas.Length);
        for (var i = 0; i < linhas.Length; i++)
            registros[i].Campos.Should().Equal(linhas[i]);
    }
}
