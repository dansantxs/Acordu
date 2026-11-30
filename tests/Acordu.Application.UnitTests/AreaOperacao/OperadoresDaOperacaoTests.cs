using Acordu.Application.AreaOperacao;

namespace Acordu.Application.UnitTests.AreaOperacao;

/// <summary>ADR 0014, item 1 (F14k): quem é operador vem só de <c>Operacao__Operadores</c>.</summary>
public sealed class OperadoresDaOperacaoTests
{
    [Theory] // F14-63: sem a variável, ninguém é operador e a área inteira responde 404
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void DaConfiguracao_AusenteOuVazia_NinguemEOperador(string? valor)
    {
        var operadores = OperadoresDaOperacao.DaConfiguracao(valor);

        operadores.Vazia.Should().BeTrue();
        operadores.Contem("operacao@fornecedor.com.br").Should().BeFalse();
    }

    [Fact]
    public void DaConfiguracao_ListaComVirgulaEPontoEVirgula_NormalizaOsEmails()
    {
        var operadores = OperadoresDaOperacao.DaConfiguracao(" Operacao@Fornecedor.com.br , daniel@fornecedor.com.br;outra@fornecedor.com.br,");

        operadores.Emails.Should().BeEquivalentTo(["operacao@fornecedor.com.br", "daniel@fornecedor.com.br", "outra@fornecedor.com.br"]);
    }

    [Theory]
    [InlineData("operacao@fornecedor.com.br")]
    [InlineData("  OPERACAO@fornecedor.com.br ")]
    public void Contem_MesmoEmailEmOutraCaixa_Reconhece(string email)
    {
        OperadoresDaOperacao.DaConfiguracao("operacao@fornecedor.com.br").Contem(email).Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("dono@empresa.com.br")]
    [InlineData("nao-e-email")]
    public void Contem_ForaDaLista_NaoReconhece(string? email)
    {
        OperadoresDaOperacao.DaConfiguracao("operacao@fornecedor.com.br").Contem(email).Should().BeFalse();
    }

    [Fact]
    public void DaConfiguracao_ItemQueNaoEEmail_ApiNaoSobeSemExporOValor()
    {
        var subir = () => OperadoresDaOperacao.DaConfiguracao("operacao@fornecedor.com.br,segredo-digitado-errado");

        subir.Should().Throw<InvalidOperationException>()
            .Which.Message.Should().Contain(OperadoresDaOperacao.Chave).And.NotContain("segredo-digitado-errado");
    }
}
