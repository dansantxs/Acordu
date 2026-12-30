using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Api.Jobs;
using Acordu.Application.Abstractions;
using Acordu.Infrastructure.Persistence.Outbox;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Acordu.Api.FunctionalTests.Apoio.Anonimizacao;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F22, F22b, F22-30 a F22-39 (perguntas 5, 7 e 8): as solicitações em aberto, os avisos, a entrada por e-mail e a
/// triagem depois da anonimização, e o mesmo e-mail cadastrado de novo.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class AnonimizarContatoEmailsTests(ApiFixture api)
{
    private const string Nome = "Marina Souza";
    private const string Portal = "/api/v1/portal";
    private const string Triagem = "/api/v1/triagem-email";

    private static string NovoEmail() => $"marina-{Guid.NewGuid():N}@bomgrao.com.br";

    private static async Task<Guid> ContatoAsync(Equipe equipe, Guid cliente, string email, string nome = Nome) =>
        Id(await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos", new { nome, email }));

    private static async Task<Guid> PedidoAsync(Equipe equipe, Guid cliente, Guid contato) =>
        Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/solicitacoes", new
        {
            clienteId = cliente, contatoId = contato, titulo = "Trocar a logo do site", prioridade = "MEDIA",
        }));

    private static Task<JsonElement> ObterAsync(Equipe equipe, string rota, string? token = null) =>
        equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, rota, token: token);

    private static async Task<List<JsonElement>> NaTriagemAsync(Equipe equipe) =>
        [.. (await ObterAsync(equipe, Triagem)).GetProperty("itens").EnumerateArray()];

    private async Task EscreverAsync(Equipe equipe, string email, string? destino = null, string? autenticidade = EntradaPorEmail.Autenticado)
    {
        destino ??= await EntradaPorEmail.EnderecoAsync(api, equipe.TenantId);
        await EntradaPorEmail.EntregarAsync(
            api, destino, EntradaPorEmail.Mime(email, "Re: Trocar a logo do site", EntradaPorEmail.NovoMessageId(), para: destino), email, autenticidade);
    }

    private async Task<JsonElement> JobAsync(string job)
    {
        using var http = api.NovoHttp();
        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri($"/internal/jobs/{job}", UriKind.Relative));
        pedido.Headers.Add(JobsEndpoints.CabecalhoToken, ApiFixture.TokenJobs);
        using var resposta = await http.SendAsync(pedido);
        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        return await Equipe.JsonAsync(resposta);
    }

    [Fact] // F22-30, F22-31
    public async Task Solicitacao_ContatoAnonimizado_SeguePelaEquipeSemAvisarNinguem()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var email = NovoEmail();
        var contato = await ContatoAsync(equipe, cliente, email);
        var solicitacao = await PedidoAsync(equipe, cliente, contato);
        var rota = $"/api/v1/solicitacoes/{solicitacao}";
        var status = (await ObterAsync(equipe, rota)).GetProperty("status").GetString();

        await AnonimizarAsync(equipe, cliente, contato);

        (await ObterAsync(equipe, rota)).GetProperty("status").GetString().Should().Be(status);
        var antes = api.Emails.Para(email).Count;
        antes.Should().BePositive("a abertura o avisou");
        await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"{rota}/interacoes", new { texto = "Segue a prévia", visibilidade = "EXTERNA" });
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"{rota}/aguardando-cliente");
        var resolvida = await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Post, $"{rota}/resolucao", new { solucao = new { texto = "Logo trocada" } });

        resolvida.GetProperty("status").GetString().Should().Be("RESOLVIDA");
        api.Emails.Para(email).Should().HaveCount(antes);
        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.AcessosPortal.AsNoTracking().Where(a => a.ContatoId == contato).ToListAsync())
            .Should().NotBeEmpty().And.OnlyContain(a => a.RevogadoEm != null, "nenhum link novo");
        (await db.Set<MensagemOutbox>().AsNoTracking().Where(m => m.TenantId == equipe.TenantId).ToListAsync())
            .Should().OnlyContain(m => m.ProcessadaEm != null, "nenhum aviso ficou falhando na fila")
            .And.NotContain(m => m.Conteudo.Contains(Nome, StringComparison.Ordinal) || m.Conteudo.Contains(email, StringComparison.Ordinal));
    }

    [Fact] // F22-30, F22-31 (pergunta 8): sem o contato, o colega com acesso a todas responde e a resolvida fecha no prazo
    public async Task Solicitacao_ContatoAnonimizado_ColegaRespondeEAResolvidaFechaSozinha()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var email = NovoEmail();
        var contato = await ContatoAsync(equipe, cliente, email);
        var colega = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: "Rita Alves");
        var solicitacao = await PedidoAsync(equipe, cliente, contato);
        var rota = $"/api/v1/solicitacoes/{solicitacao}";
        await AnonimizarAsync(equipe, cliente, contato);
        var antes = api.Emails.Para(email).Count;

        await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"{Portal}/solicitacoes/{solicitacao}/interacoes", new { texto = "Eu acompanho" },
            colega.Token);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"{rota}/resolucao", new { solucao = new { texto = "Logo trocada" } });
        var inicio = api.Relogio.Agora;
        api.Relogio.Agora = inicio.AddDays(6);
        try
        {
            await JobAsync("fechamento-automatico");
        }
        finally
        {
            api.Relogio.Agora = inicio;
        }

        (await ObterAsync(equipe, rota)).GetProperty("status").GetString().Should().Be("FECHADA");
        api.Emails.Para(email).Should().HaveCount(antes);
    }

    [Theory] // F22-08: escolher o anonimizado numa solicitação também pela triagem
    [InlineData("conversao")]
    [InlineData("juncao")]
    public async Task Triagem_EscolherOContatoAnonimizado_400SemGravar(string acao)
    {
        var equipe = await Equipe.CriarAsync(api);
        await EntradaPorEmail.LigarAsync(equipe);
        var cliente = await ClienteAsync(equipe);
        var contato = await ContatoAsync(equipe, cliente, NovoEmail());
        var solicitacao = await PedidoAsync(equipe, cliente, contato);
        await AnonimizarAsync(equipe, cliente, contato);
        await EscreverAsync(equipe, NovoEmail());
        var item = Id((await NaTriagemAsync(equipe)).Single());
        var antes = await FotoAsync(api, equipe.TenantId);

        var recusa = await equipe.EsperarAsync(HttpStatusCode.BadRequest, HttpMethod.Post, $"{Triagem}/{item}/{acao}",
            acao == "conversao" ? new { clienteId = cliente, contatoId = contato } : new { solicitacaoId = solicitacao, contatoId = contato });

        recusa.GetProperty("errors").TryGetProperty("contatoId", out _).Should().BeTrue();
        (await FotoAsync(api, equipe.TenantId)).Should().Be(antes);
        (await NaTriagemAsync(equipe)).Should().ContainSingle();
    }

    [Fact] // F22-32: o provedor de e-mail estava fora do ar na abertura
    public async Task Aviso_NaFilaQuandoOContatoEAnonimizado_NaoSaiENenhumLinkNovo()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var email = NovoEmail();
        var contato = await ContatoAsync(equipe, cliente, email);
        await using (var app = await api.NovaApiAsync(
            new Dictionary<string, string?>(), servicos: s => s.AddSingleton<IEnviadorEmail>(new ForaDoAr())))
        {
            using var http = app.GetTestClient();
            using var aberta = await EnviarAsync(http, HttpMethod.Post, "/api/v1/solicitacoes", equipe.Dono, new
            {
                clienteId = cliente, contatoId = contato, titulo = "Trocar a logo do site", prioridade = "MEDIA",
            });
            aberta.StatusCode.Should().Be(HttpStatusCode.Created);
        }

        var naFila = await PendentesAsync();
        naFila.Should().NotBeEmpty("o aviso espera a próxima tentativa");
        var links = await LinksAsync();

        await AnonimizarAsync(equipe, cliente, contato);
        api.Relogio.Agora = naFila.Max(m => m.ProximaTentativaEm).AddSeconds(1);
        await JobAsync("tick");

        (await PendentesAsync()).Should().BeEmpty("a fila andou");
        api.Emails.Para(email).Should().BeEmpty();
        (await LinksAsync()).Should().Be(links);

        async Task<List<MensagemOutbox>> PendentesAsync()
        {
            await using var db = api.DaEquipe(equipe.TenantId);
            return await db.Set<MensagemOutbox>().AsNoTracking().Where(m => m.TenantId == equipe.TenantId && m.ProcessadaEm == null).ToListAsync();
        }

        async Task<int> LinksAsync()
        {
            await using var db = api.DaEquipe(equipe.TenantId);
            return await db.AcessosPortal.CountAsync(a => a.ContatoId == contato);
        }
    }

    [Fact] // F22-33, F22-34
    public async Task Email_DoContatoAnonimizado_VaiATriagemENaoEntraNaConversa()
    {
        var equipe = await Equipe.CriarAsync(api);
        await EntradaPorEmail.LigarAsync(equipe);
        var cliente = await ClienteAsync(equipe);
        var email = NovoEmail();
        var contato = await ContatoAsync(equipe, cliente, email);
        var solicitacao = await PedidoAsync(equipe, cliente, contato);
        var conversa = api.Emails.Para(email)[^1].ResponderPara;
        conversa.Should().Contain("+", "o aviso responde pela conversa da solicitação");
        await AnonimizarAsync(equipe, cliente, contato);

        await EscreverAsync(equipe, email);
        await EscreverAsync(equipe, email, conversa);

        var itens = await NaTriagemAsync(equipe);
        itens.Select(i => i.GetProperty("motivo").GetString()).Should().BeEquivalentTo("DESCONHECIDO", "NAO_CONTATO_DA_SOLICITACAO");
        var novo = await ObterAsync(equipe, $"{Triagem}/{Id(itens.Single(i => i.GetProperty("motivo").GetString() == "DESCONHECIDO"))}");
        novo.GetProperty("solicitacaoRespondida").ValueKind.Should().Be(JsonValueKind.Null);
        novo.GetProperty("clientesPossiveis").GetArrayLength().Should().Be(0);
        novo.GetRawText().Should().NotContain(contato.ToString()).And.NotContain(Rotulo);
        (await ObterAsync(equipe, $"/api/v1/solicitacoes/{solicitacao}/interacoes")).GetArrayLength().Should().Be(0);
        (await ObterAsync(equipe, "/api/v1/solicitacoes")).GetProperty("total").GetInt32().Should().Be(1);
    }

    [Fact] // F22-35
    public async Task Triagem_ItensDeAntesDaAnonimizacao_FicamAteTratarOuTrintaDias()
    {
        var equipe = await Equipe.CriarAsync(api);
        await EntradaPorEmail.LigarAsync(equipe);
        var cliente = await ClienteAsync(equipe);
        var email = NovoEmail();
        var contato = await ContatoAsync(equipe, cliente, email);
        for (var i = 0; i < 3; i++)
            await EscreverAsync(equipe, email, autenticidade: "fail");
        var ids = (await NaTriagemAsync(equipe)).Select(Id).ToList();
        ids.Should().HaveCount(3);

        await AnonimizarAsync(equipe, cliente, contato);

        (await NaTriagemAsync(equipe)).Should().OnlyContain(i => i.GetProperty("remetenteEmail").GetString() == email)
            .And.HaveCount(3);
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"{Triagem}/{ids[0]}");
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            var (velho, recente) = (api.Relogio.Agora.AddDays(-30).AddMinutes(-1), api.Relogio.Agora.AddDays(-29));
            await db.Database.ExecuteSqlAsync($"UPDATE itens_triagem_email SET recebido_em = {velho} WHERE id = {ids[1]}");
            await db.Database.ExecuteSqlAsync($"UPDATE itens_triagem_email SET recebido_em = {recente} WHERE id = {ids[2]}");
        }

        await JobAsync("diario");

        (await NaTriagemAsync(equipe)).Select(Id).Should().Equal(ids[2]);
    }

    [Theory] // F22-36
    [InlineData("à mão")]
    [InlineData("pela triagem")]
    [InlineData("pela importação")]
    public async Task CadastrarOMesmoEmail_DepoisDeAnonimizar_ContatoNovoEOAntigoNaoMuda(string como)
    {
        var equipe = await Equipe.CriarAsync(api);
        await EntradaPorEmail.LigarAsync(equipe);
        var cliente = await ClienteAsync(equipe);
        var email = NovoEmail();
        var contato = await ContatoAsync(equipe, cliente, email);
        var solicitacao = await PedidoAsync(equipe, cliente, contato);
        var antigo = (await AnonimizarAsync(equipe, cliente, contato)).GetRawText();
        var historico = (await ObterAsync(equipe, $"/api/v1/solicitacoes/{solicitacao}")).GetRawText();

        switch (como)
        {
            case "à mão":
                await ContatoAsync(equipe, cliente, email);
                break;
            case "pela triagem":
                await EscreverAsync(equipe, email);
                await equipe.EsperarAsync(
                    HttpStatusCode.Created, HttpMethod.Post, $"{Triagem}/{Id((await NaTriagemAsync(equipe)).Single())}/conversao",
                    new { clienteId = cliente, cadastrarRemetente = true });
                break;
            default:
                using (var http = api.NovoHttp())
                using (var arquivo = new MultipartFormDataContent
                       {
                           { new ByteArrayContent(Encoding.UTF8.GetBytes($"Cliente;Nome do contato;E-mail\r\nPadaria Bom Grão;{Nome};{email}")), "arquivo", "c.csv" },
                       })
                {
                    http.DefaultRequestHeaders.Authorization = new("Bearer", equipe.Dono);
                    using var importacao = await http.PostAsync(new Uri("/api/v1/importacoes/contatos", UriKind.Relative), arquivo);
                    importacao.StatusCode.Should().Be(HttpStatusCode.OK, await importacao.Content.ReadAsStringAsync());
                }

                break;
        }

        var contatos = (await ObterAsync(equipe, $"/api/v1/clientes/{cliente}")).GetProperty("contatos").EnumerateArray().ToList();
        contatos.Should().HaveCount(2);
        contatos.Single(c => Id(c) == contato).GetRawText().Should().Be(antigo);
        var novo = contatos.Single(c => Id(c) != contato);
        novo.GetProperty("email").GetString().Should().Be(email);
        novo.GetProperty("ativo").GetBoolean().Should().BeTrue();
        (await ObterAsync(equipe, $"/api/v1/solicitacoes/{solicitacao}")).GetRawText().Should().Be(historico);
    }

    [Theory] // F22-37, F22-38
    [InlineData("conta que ficou")]
    [InlineData("conta nova, a antiga apagada")]
    [InlineData("conta nova, sem conta antes")]
    public async Task ContatoNovo_ComAcessoAoPortal_ConversaAntigaComORotuloEForaDoAlcanceDele(string conta)
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        ContatoComAcesso? comConta = null;
        Guid contato, solicitacao;
        string email;
        if (conta != "conta nova, sem conta antes")
        {
            comConta = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: Nome);
            if (conta == "conta que ficou")
            {
                // Uso em outra empresa: a conta não é apagada (F22-25).
                var outra = await Equipe.CriarAsync(api);
                await ContatosDoPortal.CriarAsync(api, outra, await ClienteAsync(outra), email: comConta.Email);
            }

            (contato, email) = (comConta.Id, comConta.Email);
            solicitacao = Id(await equipe.EsperarAsync(
                HttpStatusCode.Created, HttpMethod.Post, $"{Portal}/solicitacoes", new { titulo = "Forno parou" }, comConta.Token));
        }
        else
        {
            email = NovoEmail();
            contato = await ContatoAsync(equipe, cliente, email);
            solicitacao = await PedidoAsync(equipe, cliente, contato);
        }

        await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"{Portal}/solicitacoes/{solicitacao}/interacoes", new { texto = "Oi" },
            comConta?.Token ?? await SessaoDeLinkAsync(equipe, solicitacao, contato));
        await AnonimizarAsync(equipe, cliente, contato);
        api.Relogio.Agora = api.Relogio.Agora.AddMinutes(1);

        var novo = await ContatosDoPortal.CriarAsync(api, equipe, cliente, escopo: "PROPRIAS", nome: Nome, email: email);
        var comTudo = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: "Rita Alves");

        (await ObterAsync(equipe, $"/api/v1/solicitacoes/{solicitacao}/interacoes"))[0].GetProperty("autor").GetProperty("nome").GetString()
            .Should().Be(Rotulo);
        (await ObterAsync(equipe, $"{Portal}/solicitacoes/{solicitacao}/interacoes", comTudo.Token))[0].GetProperty("autorNome").GetString()
            .Should().Be(Rotulo);
        (await ObterAsync(equipe, $"{Portal}/solicitacoes", novo.Token)).GetProperty("total").GetInt32().Should().Be(0);
        await equipe.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Get, $"{Portal}/solicitacoes/{solicitacao}", token: novo.Token);
        await equipe.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Get, $"{Portal}/solicitacoes/{solicitacao}/interacoes", token: novo.Token);
    }

    [Fact] // F22-39
    public async Task Anonimizar_MesmaPessoaEmOutroCliente_OOutroCadastroEOAcessoDeleNaoMudam()
    {
        var equipe = await Equipe.CriarAsync(api);
        var (um, outro) = (await ClienteAsync(equipe), await ClienteAsync(equipe, "Oficina do Zé"));
        var doOutro = await ContatosDoPortal.CriarAsync(api, equipe, outro, nome: Nome);
        var contato = await ContatoAsync(equipe, um, doOutro.Email);
        var antes = (await ObterAsync(equipe, $"/api/v1/clientes/{outro}")).GetRawText();

        await AnonimizarAsync(equipe, um, contato);

        (await ObterAsync(equipe, $"/api/v1/clientes/{outro}")).GetRawText().Should().Be(antes);
        await ObterAsync(equipe, $"{Portal}/eu", doOutro.Token);
        using var http = api.NovoHttp();
        using var renovacao = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/v1/auth/refresh", UriKind.Relative));
        renovacao.Headers.Add("Cookie", $"acordu_refresh={doOutro.Refresh}");
        using var renovada = await http.SendAsync(renovacao);
        renovada.StatusCode.Should().Be(HttpStatusCode.OK);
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

    private sealed class ForaDoAr : IEnviadorEmail
    {
        public Task EnviarAsync(MensagemEmail mensagem, CancellationToken cancellationToken = default) =>
            throw new HttpRequestException("Provedor fora do ar.");
    }
}
