using System.Net;
using Acordu.Api.FunctionalTests.Apoio;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;

namespace Acordu.Api.FunctionalTests;

/// <summary>Testes de aceite do testador para a confirmação da importação de contatos (F21e).</summary>
public sealed partial class ImportacaoClientesTests
{
    [Fact] // F21-42, F21-53: cliente renomeado, cliente cadastrado e contato inativado depois da prévia
    public async Task ConfirmarContatos_CadastroMudouDepoisDaPrevia_LigaPeloQueVale()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        var padaria = await CadastrarAsync(equipe, new { nome = "Padaria", documento = "11222333000181" });
        var oficina = await CadastrarAsync(equipe, new { nome = "Oficina" });
        var davi = await ContatoAsync(equipe, oficina, "davi@x.com");
        var arquivo = Contatos(
            ";Padaria;Ana;ana@x.com", "11222333000181;Padaria;Bia;bia@x.com", ";Mercado;Caio;caio@x.com", ";Oficina;Davi;davi@x.com");
        var previa = await PreviaDeContatosAsync(equipe, arquivo);
        Linhas(previa).Select(l => l.Item3).Should().Equal("NOVA", "NOVA", "COM_ERRO", "JA_EXISTE");

        await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Patch, $"{Clientes}/{padaria}", new { nome = "Panificadora", documento = "11222333000181" });
        var mercado = await CadastrarAsync(equipe, new { nome = "Mercado" });
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"{Clientes}/{oficina}/contatos/{davi}");

        var resultado = await ImportarContatosAsync(equipe, arquivo);

        Contagem(resultado).Should().Equal(3, 0, 1);
        Linhas(resultado).Should().Equal((2, "Ana", "COM_ERRO"), (3, "Bia", "GRAVADA"), (4, "Caio", "GRAVADA"), (5, "Davi", "GRAVADA"));
        UnicoErro(LinhaDe(resultado, "Ana")).Mensagem.Should().Be("Cliente não encontrado. Importe os clientes antes.");
        ClienteLigado(LinhaDe(resultado, "Bia")).Should().Be("Panificadora");
        (await ContatosDaAsync(equipe, padaria)).Select(c => c.Email).Should().Equal("bia@x.com");
        (await ContatosDaAsync(equipe, mercado)).Select(c => c.Email).Should().Equal("caio@x.com");
        (await ContatosDaAsync(equipe, oficina)).Select(c => (c.Email, c.Ativo)).Should()
            .BeEquivalentTo([("davi@x.com", false), ("davi@x.com", true)]);
        var daOutra = await outra.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auditoria?acao=cliente.importacao");
        daOutra.GetProperty("itens").EnumerateArray().Should().BeEmpty("a trilha é da empresa que importou");
    }
}
