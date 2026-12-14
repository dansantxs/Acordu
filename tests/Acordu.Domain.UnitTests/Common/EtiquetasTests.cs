using Acordu.Domain.Common;

namespace Acordu.Domain.UnitTests.Common;

public sealed class EtiquetasTests
{
    [Theory]
    [InlineData("condomínio", "condomínio")]
    [InlineData("  condomínio ", "condomínio")]
    [InlineData("Condomínio   residencial", "Condomínio residencial")]
    [InlineData(" a  b   c ", "a b c")]
    public void Normalizar_EspacosNasPontasERepetidos_AparaESimplifica(string bruta, string esperada)
    {
        Etiquetas.Normalizar(bruta).Should().Be(esperada);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("    ")]
    public void Normalizar_Vazia_DevolveVazia(string? bruta)
    {
        Etiquetas.Normalizar(bruta).Should().BeEmpty();
    }

    [Fact]
    public void Normalizar_GrafiaDiferente_NaoUnifica()
    {
        Etiquetas.Normalizar("Condomínio").Should().NotBe(Etiquetas.Normalizar("condominio"));
    }

    [Fact]
    public void Normalizar_NoLimite_Aceita()
    {
        Etiquetas.Normalizar(new string('a', LimitesTexto.Etiqueta)).Should().HaveLength(LimitesTexto.Etiqueta);
    }

    [Fact]
    public void Normalizar_AcimaDoLimite_LancaNoParametro()
    {
        var acao = () => Etiquetas.Normalizar(new string('a', LimitesTexto.Etiqueta + 1), "etiquetas");

        acao.Should().Throw<ArgumentException>().WithParameterName("etiquetas");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void Obrigatoria_Vazia_LancaNoParametro(string? bruta)
    {
        var acao = () => Etiquetas.Obrigatoria(bruta);

        acao.Should().Throw<ArgumentException>().WithParameterName("etiqueta");
    }

    [Fact]
    public void Obrigatoria_ComEspacos_DevolveNormalizada()
    {
        Etiquetas.Obrigatoria("  condomínio  residencial ").Should().Be("condomínio residencial");
    }
}
