using Acordu.Application.Common;

namespace Acordu.Application.UnitTests.Common;

/// <summary>A regra de "mesmo nome" da importação (design do F21, D6).</summary>
public sealed class ChaveDeNomeTests
{
    [Theory]
    [InlineData("Padaria São João", "PADARIA SAO JOAO")]
    [InlineData("  padaria   são\tjoão ", "PADARIA SAO JOAO")]
    [InlineData("Padaria\u00A0Sa\u0303o Joa\u0303o", "PADARIA SAO JOAO")]
    [InlineData("Inscrição estadual", "INSCRICAO ESTADUAL")]
    [InlineData("E-mail", "E-MAIL")]
    [InlineData("", "")]
    [InlineData(" \t ", "")]
    [InlineData(null, "")]
    public void De_MaiusculasAcentosEEspacos_MesmaChave(string? nome, string esperada) =>
        ChaveDeNome.De(nome).Should().Be(esperada);

    [Fact]
    public void De_NomesDiferentes_ChavesDiferentes() =>
        ChaveDeNome.De("Bar do Zé").Should().NotBe(ChaveDeNome.De("Bar do Zeca"));

    [Fact] // no texto inteiro, o Normalize levaria minutos para reordenar estas marcas
    public void De_CelulaEnormeSoDeMarcas_MesmaChave() =>
        ChaveDeNome.De("Jo" + string.Concat(Enumerable.Repeat("\u0301\u0323", 500_000)) + "ão").Should().Be("JOAO");

    [Fact] // um nome cadastrado pela API pode ter o caractere que o Normalize não aceita
    public void De_CaractereQueNaoSeNormaliza_NaoLanca() =>
        ChaveDeNome.De("Padária\uFFFE").Should().Be("PADARIA\uFFFD");

    [Theory] // a chave sai caractere a caractere e tem de ser a mesma do texto inteiro
    [InlineData("Jos\u00e9 \u00c7\u00e3", "JOSE CA")]
    [InlineData("Jose\u0301 C\u0327a\u0303", "JOSE CA")]
    [InlineData("a\u0301\u0323", "A")]
    [InlineData("a\u0323\u0301", "A")]
    [InlineData("\ufb01\u00a0\uff21\u3000", "\ufb01 \uff21")]
    [InlineData("\ud55c", "\u1112\u1161\u11ab")]
    [InlineData("\U0001F468\u200D\U0001F469", "\U0001F468\u200D\U0001F469")]
    [InlineData("\U00010428\U000E0100", "\U00010400")] // fora do BMP também vale sem maiúsculas e sem marcas
    public void De_FormasDoUnicode_ChaveEsperada(string nome, string chave) => ChaveDeNome.De(nome).Should().Be(chave);

    [Fact]
    public void De_SubstitutoSolto_NaoLanca() => ChaveDeNome.De("a" + '\ud800' + "b").Should().Be("A\uFFFDB");
}
