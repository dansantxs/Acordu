using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Domain.Entities;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using static Acordu.Api.FunctionalTests.Apoio.Anonimizacao;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F22, F22b, F22-46 a F22-49 (design D5): o que acontece no mesmo instante da anonimização. Um dos pedidos passa por
/// outra Api sobre o mesmo banco, que para depois de ler e antes de gravar, e o outro termina nesse intervalo.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class AnonimizarContatoSimultaneoTests(ApiFixture api)
{
    private const string Nome = "Marina Souza";
    private const string NaConta = "Mari da Padaria";

    private static async Task<(Guid Id, string Email)> ContatoAsync(Equipe equipe, Guid cliente, string nome = Nome)
    {
        var email = $"contato-{Guid.NewGuid():N}@bomgrao.com.br";
        return (Id(await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos", new { nome, email })), email);
    }

    private static async Task ConflitoAsync(HttpResponseMessage resposta)
    {
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.Conflict, "corpo: {0}", texto);
        JsonDocument.Parse(texto).RootElement.GetProperty("type").GetString().Should().EndWith("/conflito-versao");
    }

    [Fact] // F22-46
    public async Task Anonimizar_OMesmoContatoNoMeio_409EUmRotuloUmaTrilhaEUmaLinhaDeLog()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var (contato, _) = await ContatoAsync(equipe, cliente);
        var (app, logs) = await ApiQueParaAoGravarAsync(api, GravaContato, async _ => await AnonimizarAsync(equipe, cliente, contato));
        await using var _ = app;
        using var http = app.GetTestClient();

        using (var segunda = await PedirAsync(http, equipe.Dono, cliente, contato))
            await ConflitoAsync(segunda);

        Linhas(logs).Should().BeEmpty("a recusada não deixa registro para refazer");
        (await TrilhasAsync(equipe)).Should().Be(1);
        (await Anonimizacao.ContatoAsync(api, equipe, cliente, contato)).NumeroAnonimizacao.Should().Be(1);
        using var deNovo = await PedirAsync(http, equipe.Dono, cliente, contato);
        deNovo.StatusCode.Should().Be(HttpStatusCode.OK);
        (await TrilhasAsync(equipe)).Should().Be(1);
    }

    [Fact] // F22-46: com conta, as duas disputam também a trava dela
    public async Task Anonimizar_OMesmoContatoComContaVariasVezesJuntas_UmaSoVale()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente);

        var respostas = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => equipe.EnviarAsync(HttpMethod.Post, Rota(cliente, contato.Id))));

        respostas.Select(r => r.StatusCode).Should().Contain(HttpStatusCode.OK)
            .And.OnlyContain(s => s == HttpStatusCode.OK || s == HttpStatusCode.Conflict);
        foreach (var resposta in respostas)
            resposta.Dispose();
        (await TrilhasAsync(equipe)).Should().Be(1);
        (await Anonimizacao.ContatoAsync(api, equipe, cliente, contato.Id)).NumeroAnonimizacao.Should().Be(1);
    }

    [Fact] // F22-47
    public async Task Anonimizar_OutroContatoDoClienteNoMeio_409EDeNovoGanhaOProximoNumero()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var (marina, _) = await ContatoAsync(equipe, cliente);
        var joao = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: "João Prado");
        var (app, _) = await ApiQueParaAoGravarAsync(api, GravaContato, async _ => await AnonimizarAsync(equipe, cliente, marina));
        await using var _ = app;
        using var http = app.GetTestClient();

        using (var segunda = await PedirAsync(http, equipe.Dono, cliente, joao.Id))
            await ConflitoAsync(segunda);
        (await Anonimizacao.ContatoAsync(api, equipe, cliente, joao.Id)).Nome.Should().Be("João Prado");
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/portal/eu", token: joao.Token);

        using var deNovo = await PedirAsync(http, equipe.Dono, cliente, joao.Id);

        deNovo.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Equipe.JsonAsync(deNovo)).GetProperty("nome").GetString().Should().Be("Contato removido 2");
        (await Anonimizacao.ContatoAsync(api, equipe, cliente, marina)).Nome.Should().Be(Rotulo);
    }

    [Fact] // F22-47: a corrida no próprio banco, em que uma espera a linha do cliente que a outra segura
    public async Task Anonimizar_VariosContatosDoClienteJuntos_Nunca500ENumerosDiferentes()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var contatos = new List<Guid>();
        for (var i = 0; i < 5; i++)
            contatos.Add((await ContatoAsync(equipe, cliente, $"Pessoa {i}")).Id);

        var faltam = contatos;
        for (var rodada = 0; faltam.Count > 0; rodada++)
        {
            rodada.Should().BeLessThan(5, "a cada rodada ao menos uma passa");
            var respostas = await Task.WhenAll(faltam.Select(async c => (Contato: c, Resposta: await equipe.EnviarAsync(HttpMethod.Post, Rota(cliente, c)))));
            respostas.Select(r => r.Resposta.StatusCode).Should().Contain(HttpStatusCode.OK)
                .And.OnlyContain(s => s == HttpStatusCode.OK || s == HttpStatusCode.Conflict);
            faltam = [.. respostas.Where(r => r.Resposta.StatusCode == HttpStatusCode.Conflict).Select(r => r.Contato)];
            foreach (var (_, resposta) in respostas)
                resposta.Dispose();
        }

        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.Clientes.AsNoTracking().SingleAsync(c => c.Id == cliente)).Contatos.Select(c => c.NumeroAnonimizacao)
            .Should().BeEquivalentTo(new int?[] { 1, 2, 3, 4, 5 });
    }

    [Theory] // F22-48
    [InlineData("editar")]
    [InlineData("reativar")]
    [InlineData("aceitar com conta nova")]
    [InlineData("aceitar com conta existente")]
    public async Task GravarContato_AnonimizadoNoMeio_409ENemOsDadosNemOAcessoVoltam(string rota)
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var doContato = $"/api/v1/clientes/{cliente}/contatos";
        var email = $"contato-{Guid.NewGuid():N}@bomgrao.com.br";
        if (rota == "aceitar com conta existente")
        {
            var outra = await Equipe.CriarAsync(api);
            await ContatosDoPortal.CriarAsync(api, outra, await ClienteAsync(outra), email: email);
        }

        var contato = Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, doContato, new { nome = Nome, email }));
        if (rota == "reativar")
            await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"{doContato}/{contato}");
        if (rota.StartsWith("aceitar", StringComparison.Ordinal))
            await equipe.EsperarAsync(HttpStatusCode.Accepted, HttpMethod.Post, $"{doContato}/{contato}/acesso-portal", new { escopoPortal = "PROPRIAS" });
        var foto = string.Empty;
        var (app, _) = await ApiQueParaAoGravarAsync(api, GravaContato, async _ =>
        {
            await AnonimizarAsync(equipe, cliente, contato);
            foto = await FotoAsync(api, equipe.TenantId);
        });
        await using var _ = app;
        using var http = app.GetTestClient();

        using (var recusada = await GravarAsync())
            await ConflitoAsync(recusada);

        (await FotoAsync(api, equipe.TenantId)).Should().Be(foto).And.NotContain(Nome).And.NotContain(email);
        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.Vinculos.AnyAsync(v => v.ClienteId == cliente)).Should().BeFalse();
        // De novo, já lendo o contato anonimizado: a edição e a reativação são recusadas pela regra, e o convite não vale mais.
        using var deNovo = await GravarAsync();
        deNovo.StatusCode.Should().Be(rota is "editar" or "reativar" ? HttpStatusCode.UnprocessableEntity : HttpStatusCode.Unauthorized);

        Task<HttpResponseMessage> GravarAsync() => rota switch
        {
            "editar" => EnviarAsync(http, HttpMethod.Patch, $"{doContato}/{contato}", equipe.Dono, new { nome = Nome + " Prado", email }),
            "reativar" => EnviarAsync(http, HttpMethod.Post, $"{doContato}/{contato}/reativacao", equipe.Dono),
            _ => http.PostAsJsonAsync(
                new Uri("/api/v1/auth/portal/convite", UriKind.Relative),
                new { token = api.Emails.TokenDoConvite(email), nome = NaConta, senha = ContatosDoPortal.Senha }),
        };
    }

    [Fact] // F22-48, na outra ordem: o aceite termina primeiro e a anonimização, que não o viu, não deixa o acesso para trás
    public async Task Anonimizar_ConviteAceitoNoMeio_409EDeNovoCortaOAcessoNovo()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var (contato, email) = await ContatoAsync(equipe, cliente);
        await equipe.EsperarAsync(
            HttpStatusCode.Accepted, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos/{contato}/acesso-portal", new { escopoPortal = "PROPRIAS" });
        var sessao = string.Empty;
        var (app, _) = await ApiQueParaAoGravarAsync(api, GravaContato, async _ =>
        {
            using var publico = api.NovoHttp();
            using var aceite = await publico.PostAsJsonAsync(
                new Uri("/api/v1/auth/portal/convite", UriKind.Relative), new { token = api.Emails.TokenDoConvite(email), senha = ContatosDoPortal.Senha });
            aceite.StatusCode.Should().Be(HttpStatusCode.Created);
            sessao = (await Equipe.JsonAsync(aceite)).GetProperty("accessToken").GetString()!;
        });
        await using var _ = app;
        using var http = app.GetTestClient();

        using (var recusada = await PedirAsync(http, equipe.Dono, cliente, contato))
            await ConflitoAsync(recusada);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/portal/eu", token: sessao);
        await AnonimizarAsync(equipe, cliente, contato);

        await equipe.EsperarAsync(HttpStatusCode.Unauthorized, HttpMethod.Get, "/api/v1/portal/eu", token: sessao);
    }

    [Fact] // F22-48: revogar, inativar e renovar a sessão disputando de verdade no banco; nem 500 nem acesso de volta
    public async Task Anonimizar_JuntoDeRevogarInativarERenovar_Nunca500EOAcessoNaoVolta()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        for (var rodada = 0; rodada < 6; rodada++)
        {
            var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: Nome);
            var doContato = $"/api/v1/clientes/{cliente}/contatos/{contato.Id}";
            using var http = api.NovoHttp();
            using var renovacao = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/v1/auth/refresh", UriKind.Relative));
            renovacao.Headers.Add("Cookie", $"acordu_refresh={contato.Refresh}");

            var respostas = await Task.WhenAll(
                equipe.EnviarAsync(HttpMethod.Post, Rota(cliente, contato.Id)),
                equipe.EnviarAsync(HttpMethod.Delete, $"{doContato}/acesso-portal"),
                equipe.EnviarAsync(HttpMethod.Delete, doContato),
                http.SendAsync(renovacao));

            respostas.Select(r => r.StatusCode).Should().OnlyContain(s => (int)s < 500);
            foreach (var resposta in respostas)
                resposta.Dispose();
            var anonimizado = await AnonimizarAsync(equipe, cliente, contato.Id);
            anonimizado.GetProperty("email").GetString().Should().BeEmpty();
            (await Anonimizacao.ContatoAsync(api, equipe, cliente, contato.Id)).UsuarioId.Should().BeNull();
            await equipe.EsperarAsync(HttpStatusCode.Unauthorized, HttpMethod.Get, "/api/v1/portal/eu", token: contato.Token);
        }
    }

    [Theory] // F22-49
    [InlineData("portal")]
    [InlineData("link")]
    [InlineData("e-mail novo")]
    [InlineData("resposta por e-mail")]
    [InlineData("conversão da triagem")]
    public async Task EnviarMensagem_AnonimizadoNoMeio_EntraComORotuloESemReabrirOAcesso(string caminho)
    {
        var equipe = await Equipe.CriarAsync(api);
        await EntradaPorEmail.LigarAsync(equipe);
        var cliente = await ClienteAsync(equipe);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: Nome, nomeDaConta: NaConta);
        var solicitacao = Id(await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, "/api/v1/portal/solicitacoes", new { titulo = "Forno parou" }, contato.Token));
        var entrada = await EntradaPorEmail.EnderecoAsync(api, equipe.TenantId);
        var token = caminho == "link" ? await SessaoDeLinkAsync(equipe, solicitacao, contato.Id) : contato.Token;
        if (caminho == "conversão da triagem")
            await EntradaPorEmail.EntregarAsync(
                api, entrada, EntradaPorEmail.Mime(contato.Email, "Outro pedido", EntradaPorEmail.NovoMessageId()), contato.Email, "fail");
        var antes = await MensagensEPedidosAsync(equipe);
        var emails = 0;
        var (app, _) = await ApiQueParaAoGravarAsync(
            api, db => db.ChangeTracker.Entries().Any(e => e.State == EntityState.Added && e.Entity is Interacao or Solicitacao), async _ =>
            {
                await AnonimizarAsync(equipe, cliente, contato.Id);
                emails = api.Emails.Para(contato.Email).Count;
            });
        await using var _ = app;
        var http = app.GetTestClient();

        switch (caminho)
        {
            case "portal" or "link":
                using (var resposta = await EnviarAsync(
                    http, HttpMethod.Post, $"/api/v1/portal/solicitacoes/{solicitacao}/interacoes", token, new { texto = "No mesmo instante" }))
                    resposta.StatusCode.Should().Be(HttpStatusCode.Created);
                break;
            case "conversão da triagem":
                var item = Id((await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/triagem-email")).GetProperty("itens")[0]);
                using (var resposta = await EnviarAsync(
                    http, HttpMethod.Post, $"/api/v1/triagem-email/{item}/conversao", equipe.Dono, new { clienteId = cliente, contatoId = contato.Id }))
                    resposta.StatusCode.Should().Be(HttpStatusCode.Created);
                break;
            default:
                var destino = caminho == "e-mail novo" ? entrada : await ConversaAsync(equipe, solicitacao, entrada);
                await EntradaPorEmail.EntregarAsync(
                    api, destino, EntradaPorEmail.Mime(contato.Email, "Re: Forno parou", EntradaPorEmail.NovoMessageId(), para: destino), contato.Email, por: http);
                break;
        }

        emails.Should().BePositive("a anonimização aconteceu no meio");
        (await MensagensEPedidosAsync(equipe)).Should().Be(antes + 1, "a mensagem ou o pedido em andamento entrou");
        api.Emails.Para(contato.Email).Should().HaveCount(emails, "nada mais sai para ele");
        foreach (var pedido in (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/solicitacoes")).GetProperty("itens").EnumerateArray())
        {
            var detalhe = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/solicitacoes/{Id(pedido)}");
            var conversa = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/solicitacoes/{Id(pedido)}/interacoes");
            detalhe.GetProperty("contato").GetProperty("nome").GetString().Should().Be(Rotulo);
            conversa.EnumerateArray().Select(i => i.GetProperty("autor").GetProperty("nome").GetString()).Should().OnlyContain(n => n == Rotulo);
            (detalhe.GetRawText() + conversa.GetRawText()).Should().NotContain(Nome).And.NotContain(NaConta).And.NotContain(contato.Email);
        }

        (await Anonimizacao.ContatoAsync(api, equipe, cliente, contato.Id)).UsuarioId.Should().BeNull();
        await equipe.EsperarAsync(HttpStatusCode.Unauthorized, HttpMethod.Get, "/api/v1/portal/eu", token: token);
    }

    private async Task<string> SessaoDeLinkAsync(Equipe equipe, Guid solicitacao, Guid contato)
    {
        var emitido = await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/acessos-portal", new { contatoId = contato });
        using var http = api.NovoHttp();
        using var troca = await http.PostAsJsonAsync(
            new Uri("/api/v1/auth/portal/link", UriKind.Relative), new { token = emitido.GetProperty("link").GetString()!.Split('/')[^1] });
        return (await Equipe.JsonAsync(troca)).GetProperty("accessToken").GetString()!;
    }

    private async Task<string> ConversaAsync(Equipe equipe, Guid solicitacao, string entrada)
    {
        await using var db = api.DaEquipe(equipe.TenantId);
        var token = (await db.ConversasPorEmail.AsNoTracking().SingleAsync(x => x.SolicitacaoId == solicitacao)).Token;
        return entrada.Replace("@", $"+{token}@", StringComparison.Ordinal);
    }

    /// <summary>Quantas mensagens nos pedidos que já existiam mais quantos pedidos: cada caminho soma um.</summary>
    private async Task<int> MensagensEPedidosAsync(Equipe equipe)
    {
        await using var db = api.DaEquipe(equipe.TenantId);
        var primeira = await db.Solicitacoes.AsNoTracking().MinAsync(s => s.Numero);
        var id = await db.Solicitacoes.AsNoTracking().Where(s => s.Numero == primeira).Select(s => s.Id).SingleAsync();
        return await db.Solicitacoes.CountAsync() + await db.Interacoes.CountAsync(i => i.SolicitacaoId == id);
    }
}
