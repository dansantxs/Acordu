using Acordu.Application.Common;
using Acordu.Application.Common.Csv;

namespace Acordu.Application.UnitTests.Common.Csv;

/// <summary><c>Exportacao__MaximoLinhas</c> (design do F19, D4; F19-103): padrão 10.000, valor inválido impede a subida.</summary>
public sealed class OpcoesExportacaoTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void DaConfiguracao_SemValor_DezMil(string? valor) =>
        OpcoesExportacao.DaConfiguracao(valor).MaximoLinhas.Should().Be(10_000);

    [Fact]
    public void DaConfiguracao_Inteiro_OProprio() => OpcoesExportacao.DaConfiguracao(" 3 ").MaximoLinhas.Should().Be(3);

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("dez mil")]
    [InlineData("10.000")]
    public void DaConfiguracao_Invalido_ImpedeASubida(string valor)
    {
        var acao = () => OpcoesExportacao.DaConfiguracao(valor);

        acao.Should().Throw<InvalidOperationException>().WithMessage("Exportacao__MaximoLinhas*");
    }

    [Fact] // F19-103: o limite e o pedido para filtrar, com o milhar como na tela
    public void Mensagem_LimitePadrao_PedeParaFiltrar()
    {
        var excecao = new ExportacaoGrandeDemaisException(10_000);

        excecao.Limite.Should().Be(10_000);
        excecao.Message.Should().Be("A lista passou de 10.000 linhas. Filtre para exportar.");
    }
}
