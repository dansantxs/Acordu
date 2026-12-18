using Acordu.Application.Common;

namespace Acordu.Application.UnitTests.Common;

/// <summary>
/// <c>?ordem=</c> das listagens (F19, design §1.2; convenções §3, "Ordenação das listagens"): campo do DTO, <c>-</c> para
/// decrescente, sem valor a ordem padrão, e valor desconhecido recusado em <c>errors.ordem</c> com a lista aceita (F19-08).
/// </summary>
public sealed class OrdemDaListaTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Ler_SemValor_OrdemPadrao(string? valor) =>
        OrdemDaLista.Ler(valor, OrdensDasListagens.Clientes).Should().BeNull();

    [Theory]
    [InlineData("nome", "nome", false)]
    [InlineData("-nome", "nome", true)]
    [InlineData(" -prazo ", "prazo", true)]
    public void Ler_CampoAceito_CampoEDirecao(string valor, string campo, bool decrescente) =>
        OrdemDaLista.Ler(valor, OrdensDasListagens.Projetos).Should().Be(new OrdemDaLista(campo, decrescente));

    [Theory] // F19-08
    [InlineData("xyz")]
    [InlineData("-")]
    [InlineData("--nome")]
    [InlineData("Nome")]
    [InlineData("prazo")]
    public void Ler_CampoQueAListaNaoAceita_ErroEmOrdemComAListaAceita(string valor)
    {
        var ler = () => OrdemDaLista.Ler(valor, OrdensDasListagens.Clientes);

        ler.Should().Throw<ArgumentException>()
            .Where(e => e.ParamName == "ordem")
            .Which.Message.Should().StartWith("A ordem aceita nome (com - para decrescente).");
    }

    [Fact]
    public void Ler_Desconhecida_MensagemComTodasAsOrdensDaLista()
    {
        var ler = () => OrdemDaLista.Ler("titulo", OrdensDasListagens.Solicitacoes);

        ler.Should().Throw<ArgumentException>()
            .Which.Message.Should().StartWith("A ordem aceita abertaEm, numero, prioridade ou prazoResolucao (com - para decrescente).");
    }
}
