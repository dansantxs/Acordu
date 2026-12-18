using Acordu.Application.Common.Csv;

namespace Acordu.Application.UnitTests.Common.Csv;

/// <summary>
/// Escolha das colunas pelo <c>?coluna=</c> e escrita do arquivo (design do F19, D4 e §1.2): coluna desconhecida recusada em
/// <c>errors.coluna</c> com as aceitas (F19-102), a fixa sempre no arquivo, só cabeçalho sem linhas (F19-34).
/// </summary>
public sealed class CatalogoCsvTests
{
    private sealed record Linha(int Numero, string Nome, string Cor);

    private static readonly CatalogoCsv<Linha> Catalogo = new("teste", "nome",
    [
        new("numero", ["#"], (csv, l, _) => csv.Numero(l.Numero)),
        new("nome", ["Nome", "Apelido"], (csv, l, _) => csv.Texto(l.Nome).Texto(l.Nome.ToUpperInvariant())),
        new("cor", ["Cor"], (csv, l, _) => csv.Valor(l.Cor)),
    ]);

    private static readonly ContextoCsv Contexto = new(TimeZoneInfo.Utc);

    private static string Ids(IEnumerable<ColunaCsv<Linha>> colunas) => string.Join(",", colunas.Select(c => c.Id));

    [Fact]
    public void Escolher_SemColuna_TodasNaOrdemDaTela()
    {
        Ids(Catalogo.Escolher(null)).Should().Be("numero,nome,cor");
        Ids(Catalogo.Escolher([])).Should().Be("numero,nome,cor");
    }

    [Fact]
    public void Escolher_ColunasValidas_NaOrdemDoPedidoSemRepetir() =>
        Ids(Catalogo.Escolher(["cor", "nome", "cor"])).Should().Be("cor,nome");

    [Theory]
    [InlineData("cor", "nome,cor")]
    [InlineData("numero", "numero,nome")]
    [InlineData("numero|cor", "numero,nome,cor")]
    public void Escolher_SemAFixa_AFixaEntraNaPosicaoDaTela(string pedidas, string esperado) =>
        Ids(Catalogo.Escolher(pedidas.Split('|'))).Should().Be(esperado);

    [Theory] // F19-102
    [InlineData("xyz")]
    [InlineData("nome|xyz|cor")]
    [InlineData("Nome")]
    [InlineData("")]
    public void Escolher_ColunaDesconhecidaSozinhaOuComValidas_ErroEmColunaComAsAceitas(string pedidas)
    {
        var acao = () => Catalogo.Escolher(pedidas.Split('|'));

        acao.Should().Throw<ArgumentException>()
            .Where(e => e.ParamName == "coluna")
            .WithMessage("*Aceitas: numero, nome, cor.*");
    }

    [Fact] // F19-34
    public void Escrever_SemLinhas_SoOCabecalho() =>
        Catalogo.Escrever(Catalogo.Colunas, [], Contexto).ToString().Should().Be("#;Nome;Apelido;Cor\r\n");

    [Fact]
    public void Escrever_ColunasEscolhidas_SoOsCamposDelasNaOrdem() =>
        Catalogo.Escrever(Catalogo.Escolher(["cor", "nome"]), [new Linha(7, "=Ana", "Azul")], Contexto).ToString()
            .Should().Be("Cor;Nome;Apelido\r\nAzul;'=Ana;'=ANA\r\n");

    [Fact]
    public void Construir_IdRepetidoOuFixaFora_Recusa()
    {
        var repetido = () => new CatalogoCsv<Linha>("x", "a", [new("a", ["A"], (_, _, _) => { }), new("a", ["B"], (_, _, _) => { })]);
        var semFixa = () => new CatalogoCsv<Linha>("x", "b", [new("a", ["A"], (_, _, _) => { })]);

        repetido.Should().Throw<ArgumentException>();
        semFixa.Should().Throw<ArgumentException>();
    }
}
