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
}
