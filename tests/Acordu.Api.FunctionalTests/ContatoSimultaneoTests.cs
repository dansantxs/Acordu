using System.Net;
using System.Net.Http.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// A versão própria do contato (F22a; design do F22, D5; contrato §2, §4.1 e §4.2): duas gravações do mesmo contato ao mesmo
/// tempo dão <c>409</c> à segunda, também sem <c>If-Match</c>, e nada dela fica pela metade.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class ContatoSimultaneoTests(ApiFixture api)
{
    [Theory]
    [InlineData("editar", true)]
    [InlineData("inativar", true)]
    [InlineData("reativar", true)]
    [InlineData("revogar o acesso", true)]
    [InlineData("inativar o cliente", true)]
    [InlineData("aceitar o convite", true)]
    [InlineData("editar", false)]
    [InlineData("inativar o cliente", false)]
    public async Task GravarContato_OutraGravacaoDoMesmoNoMeio_409SemNadaPelaMetade(string rota, bool gravou)
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var contatos = $"/api/v1/clientes/{cliente}/contatos";
        Guid contato;
        var email = $"contato-{Guid.NewGuid():N}@bomgrao.com.br";
        if (rota is "reativar" or "aceitar o convite")
        {
            contato = Cenarios.Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, contatos, new { nome = "Marina Souza", email }));
            if (rota == "reativar")
                await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"{contatos}/{contato}");
            else
                await equipe.EsperarAsync(
                    HttpStatusCode.Accepted, HttpMethod.Post, $"{contatos}/{contato}/acesso-portal", new { escopoPortal = "PROPRIAS" });
        }
        else
        {
            contato = (await ContatosDoPortal.CriarAsync(api, equipe, cliente)).Id;
        }

        var antes = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/clientes/{cliente}")).GetProperty("ativo").GetBoolean();
        var vinculosAntes = await VinculosAsync(equipe, cliente);

        var (status, corpo) = await ContatoEmDisputa.ComOutraGravacaoAsync(api, equipe, gravou, () => rota switch
        {
            "editar" => equipe.EnviarAsync(HttpMethod.Patch, $"{contatos}/{contato}", new { nome = "Outra", email }),
            "inativar" => equipe.EnviarAsync(HttpMethod.Delete, $"{contatos}/{contato}"),
            "reativar" => equipe.EnviarAsync(HttpMethod.Post, $"{contatos}/{contato}/reativacao"),
            "revogar o acesso" => equipe.EnviarAsync(HttpMethod.Delete, $"{contatos}/{contato}/acesso-portal"),
            "inativar o cliente" => equipe.EnviarAsync(HttpMethod.Delete, $"/api/v1/clientes/{cliente}"),
            _ => AceitarAsync(email),
        }, outra => outra.Database.ExecuteSqlAsync($"UPDATE contatos SET cargo = 'Da outra pessoa' WHERE id = {contato}"));

        if (!gravou)
        {
            ((int)status).Should().BeInRange(200, 299, "a outra desistiu: {0}", corpo);
            return;
        }

        status.Should().Be(HttpStatusCode.Conflict, "corpo: {0}", corpo);
        corpo!.Value.GetProperty("type").GetString().Should().EndWith("/conflito-versao");
        var depois = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/clientes/{cliente}");
        depois.GetProperty("ativo").GetBoolean().Should().Be(antes);
        var ficou = depois.GetProperty("contatos").EnumerateArray().Single(c => Cenarios.Id(c) == contato);
        ficou.GetProperty("nome").GetString().Should().Be("Marina Souza");
        ficou.GetProperty("cargo").GetString().Should().Be("Da outra pessoa");
        ficou.GetProperty("ativo").GetBoolean().Should().Be(rota != "reativar");
        (await VinculosAsync(equipe, cliente)).Should().Be(vinculosAntes, "o acesso não muda pela metade");
    }

    [Fact] // design D5: a versão é de cada contato; a disputa por um colega não recusa nada, e o e-mail repetido segue 422
    public async Task GravarContato_OutraGravacaoDeUmColegaNoMeio_PassaEEmailRepetidoContinua422()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var contatos = $"/api/v1/clientes/{cliente}/contatos";
        var marina = (await ContatosDoPortal.CriarAsync(api, equipe, cliente)).Id;
        var colega = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: "Rita Alves");
        var email = $"nova-{Guid.NewGuid():N}@bomgrao.com.br";
        await using var outra = api.DaEquipe(equipe.TenantId);
        await outra.Database.BeginTransactionAsync();
        await outra.Database.ExecuteSqlAsync($"UPDATE contatos SET cargo = 'Da outra pessoa' WHERE id = {colega.Id}");

        using var edicao = await equipe.EnviarAsync(HttpMethod.Patch, $"{contatos}/{marina}", new { nome = "Marina Prado", email });
        using var repetido = await equipe.EnviarAsync(HttpMethod.Patch, $"{contatos}/{marina}", new { nome = "Marina Prado", email = colega.Email });
        await outra.Database.CommitTransactionAsync();

        ((int)edicao.StatusCode).Should().BeInRange(200, 299, "corpo: {0}", await edicao.Content.ReadAsStringAsync());
        repetido.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, "corpo: {0}", await repetido.Content.ReadAsStringAsync());
    }

    private async Task<HttpResponseMessage> AceitarAsync(string email)
    {
        using var http = api.NovoHttp();
        return await http.PostAsJsonAsync(
            new Uri("/api/v1/auth/portal/convite", UriKind.Relative),
            new { token = api.Emails.TokenDoConvite(email), senha = ContatosDoPortal.Senha });
    }

    private async Task<int> VinculosAsync(Equipe equipe, Guid cliente)
    {
        await using var db = api.DaEquipe(equipe.TenantId);
        return await db.Vinculos.CountAsync(v => v.ClienteId == cliente);
    }
}
