using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Domain.Entities;
using Acordu.Infrastructure.Persistence.Auditoria;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using static Acordu.Api.FunctionalTests.Apoio.Anonimizacao;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F22, F22b (RF-CLI-12; design D3, D5 e D7; contrato §4.2; segurança §8): anonimizar um contato pela rota, o corte do
/// acesso, dos links e dos convites, as recusas, a trilha e a linha de log.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class AnonimizarContatoTests(ApiFixture api)
{
    private const string Nome = "Marina Souza";
    private const string Telefone = "11 98888-7777";
    private const string Cargo = "Gerente de compras";
    private const string Portal = "/api/v1/portal";

    private static string NovoEmail() => $"marina-{Guid.NewGuid():N}@bomgrao.com.br";

    private static async Task<Guid> ContatoAsync(Equipe equipe, Guid cliente, string email, string nome = Nome) =>
        Id(await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos",
            new { nome, email, telefone = Telefone, cargo = Cargo }));

    private static Task<JsonElement> ClienteAsync(Equipe equipe, Guid cliente) =>
        equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/clientes/{cliente}");

    private static JsonElement DoContato(JsonElement cliente, Guid contato) =>
        cliente.GetProperty("contatos").EnumerateArray().Single(c => Id(c) == contato);

    private static async Task<Guid> ContaAsync(Equipe equipe, string token) =>
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu", token: token)).GetProperty("usuarioId").GetGuid();

    private async Task<HttpResponseMessage> PublicaAsync(string rota, object? corpo, string? refresh = null)
    {
        using var http = api.NovoHttp();
        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri(rota, UriKind.Relative));
        if (corpo is not null)
            pedido.Content = JsonContent.Create(corpo);
        if (refresh is not null)
            pedido.Headers.Add("Cookie", $"acordu_refresh={refresh}");
        return await http.SendAsync(pedido);
    }

    /// <summary>O link da solicitação para o contato: o token e, se aberto, a sessão dele.</summary>
    private static async Task<string> LinkAsync(Equipe equipe, Guid solicitacao, Guid contato)
    {
        var emitido = await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/acessos-portal", new { contatoId = contato });
        return emitido.GetProperty("link").GetString()!.Split('/')[^1];
    }

    private async Task<string> AbrirLinkAsync(string token)
    {
        using var troca = await PublicaAsync("/api/v1/auth/portal/link", new { token });
        troca.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await Equipe.JsonAsync(troca)).GetProperty("accessToken").GetString()!;
    }

    private async Task SituacaoAsync(Guid tenantId, string situacao)
    {
        var desde = api.Relogio.Agora.ToUniversalTime();
        await using var db = api.DaEquipe(tenantId);
        await db.Database.ExecuteSqlAsync(
            $"UPDATE tenants SET situacao = {situacao}, somente_leitura_desde = {desde} WHERE id = {tenantId}");
    }

    [Theory] // F22-01, F22-02, F22-03
    [InlineData("ativo")]
    [InlineData("inativo")]
    [InlineData("de cliente inativo")]
    public async Task Anonimizar_ContatoComDados_ApagadosDoBancoEInativoComRotuloEData(string qual)
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var email = NovoEmail();
        var contato = await ContatoAsync(equipe, cliente, email);
        if (qual == "inativo")
            await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{cliente}/contatos/{contato}");
        if (qual == "de cliente inativo")
            await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{cliente}");

        var resposta = await AnonimizarAsync(equipe, cliente, contato);

        var depois = await ClienteAsync(equipe, cliente);
        depois.GetProperty("ativo").GetBoolean().Should().Be(qual != "de cliente inativo");
        resposta.GetRawText().Should().Be(DoContato(depois, contato).GetRawText(), "a resposta é o contato como a ficha o mostra");
        Id(resposta).Should().Be(contato);
        resposta.GetProperty("nome").GetString().Should().Be(Rotulo);
        resposta.GetProperty("email").GetString().Should().BeEmpty();
        resposta.GetProperty("telefone").ValueKind.Should().Be(JsonValueKind.Null);
        resposta.GetProperty("cargo").ValueKind.Should().Be(JsonValueKind.Null);
        resposta.GetProperty("ativo").GetBoolean().Should().BeFalse();
        resposta.GetProperty("temConta").GetBoolean().Should().BeFalse();
        resposta.GetProperty("acessoPortal").ValueKind.Should().Be(JsonValueKind.Null);
        resposta.GetProperty("anonimizadoEm").GetDateTimeOffset().Should().Be(api.Relogio.Agora);
        (await FotoAsync(api, equipe.TenantId)).Should()
            .NotContain(Nome).And.NotContain(email).And.NotContain(Telefone).And.NotContain(Cargo);
    }

    [Fact] // F22-04
    public async Task Anonimizar_ContatoDeClienteDeExemplo_FuncionaEApagarOsExemplosOLeva()
    {
        const string Exemplos = "/api/v1/configuracoes/exemplos";
        var equipe = await Equipe.CriarAsync(api);
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Post, Exemplos);
        var cliente = Id((await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/clientes")).GetProperty("itens")[0]);
        var contato = Id((await ClienteAsync(equipe, cliente)).GetProperty("contatos")[0]);

        (await AnonimizarAsync(equipe, cliente, contato)).GetProperty("nome").GetString().Should().Be(Rotulo);
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, Exemplos);

        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM contatos WHERE id = {contato}").SingleAsync()).Should().Be(0);
    }

    [Fact] // F22-05, F22-06
    public async Task Anonimizar_UmDepoisDoOutro_CadaUmOSeuNumeroEOColegaNaoMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var primeiro = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: Nome);
        var segundo = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: "João Prado");
        var colega = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: "Rita Alves");
        var solicitacao = Id(await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"{Portal}/solicitacoes", new { titulo = "Forno parou" }, colega.Token));
        foreach (var contato in new[] { primeiro, segundo })
            await equipe.EsperarAsync(
                HttpStatusCode.Created, HttpMethod.Post, $"{Portal}/solicitacoes/{solicitacao}/interacoes", new { texto = "Oi" }, contato.Token);
        var antes = await ClienteAsync(equipe, cliente);

        await AnonimizarAsync(equipe, cliente, primeiro.Id);
        await AnonimizarAsync(equipe, cliente, segundo.Id);

        var conversa = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/solicitacoes/{solicitacao}/interacoes");
        conversa.EnumerateArray().Select(i => i.GetProperty("autor").GetProperty("nome").GetString())
            .Should().Equal("Contato removido 1", "Contato removido 2");
        var depois = await ClienteAsync(equipe, cliente);
        DoContato(depois, colega.Id).GetRawText().Should().Be(DoContato(antes, colega.Id).GetRawText());
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Portal}/eu", token: colega.Token);
        static string DoCadastro(JsonElement c) => string.Join('\n', c.EnumerateObject()
            .Where(p => p.Name is not ("contatos" or "versao")).Select(p => $"{p.Name}={p.Value.GetRawText()}"));
        DoCadastro(depois).Should().Be(DoCadastro(antes), "os dados do cliente não mudam");
    }

    [Theory] // F22-07
    [InlineData(null)]
    [InlineData("1")]
    public async Task Anonimizar_JaAnonimizado_200ComOMesmoESemGravar(string? versao)
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var contato = await ContatoAsync(equipe, cliente, NovoEmail());
        var primeira = await AnonimizarAsync(equipe, cliente, contato);
        var antes = await FotoAsync(api, equipe.TenantId);
        api.Relogio.Agora = api.Relogio.Agora.AddMinutes(5);

        var segunda = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, Rota(cliente, contato), ifMatch: versao);

        segunda.GetRawText().Should().Be(primeira.GetRawText());
        (await FotoAsync(api, equipe.TenantId)).Should().Be(antes);
        (await TrilhasAsync(equipe)).Should().Be(1);
    }

    [Theory] // F22-07 com F22-43: o já anonimizado não grava nada, então a empresa só leitura não o recusa
    [InlineData("VENCIDA")]
    [InlineData("CANCELADA")]
    public async Task Anonimizar_JaAnonimizadoEmEmpresaSoLeitura_200SemGravar(string situacao)
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var contato = await ContatoAsync(equipe, cliente, NovoEmail());
        var primeira = await AnonimizarAsync(equipe, cliente, contato);
        await SituacaoAsync(equipe.TenantId, situacao);
        var antes = await FotoAsync(api, equipe.TenantId);

        var segunda = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, Rota(cliente, contato));

        segunda.GetRawText().Should().Be(primeira.GetRawText());
        (await FotoAsync(api, equipe.TenantId)).Should().Be(antes);
    }

    [Fact] // F22-20 e F22-22, com o convite já aceito e a conta usada em outra empresa: acaba só o acesso a esta
    public async Task Anonimizar_ContaComAcessoEmOutraEmpresa_ConviteAceitoNaoReabreELaNadaMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var aqui = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: Nome);
        var convite = api.Emails.TokenDoConvite(aqui.Email);
        var outra = await Equipe.CriarAsync(api);
        var la = await ContatosDoPortal.CriarAsync(api, outra, await Cenarios.ClienteAsync(outra), nome: Nome, email: aqui.Email);
        var antes = await FotoAsync(api, outra.TenantId);

        await AnonimizarAsync(equipe, cliente, aqui.Id);

        using (var consulta = await PublicaAsync("/api/v1/auth/portal/convite/consulta", new { token = convite }))
            consulta.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using (var aceite = await PublicaAsync("/api/v1/auth/portal/convite", new { token = convite, nome = Nome, senha = ContatosDoPortal.Senha }))
            aceite.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await equipe.EsperarAsync(HttpStatusCode.Unauthorized, HttpMethod.Get, $"{Portal}/eu", token: aqui.Token);
        using (var renovacao = await PublicaAsync("/api/v1/auth/refresh", null, aqui.Refresh))
            renovacao.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await FotoAsync(api, outra.TenantId)).Should().Be(antes);
        await outra.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Portal}/eu", token: la.Token);
        using var renovada = await PublicaAsync("/api/v1/auth/refresh", null, la.Refresh);
        renovada.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Theory] // F22-08
    [InlineData("editar", 422, "transicao-invalida")]
    [InlineData("reativar", 422, "transicao-invalida")]
    [InlineData("convidar", 422, "transicao-invalida")]
    [InlineData("link", 400, "validacao")]
    [InlineData("solicitacao", 400, "validacao")]
    public async Task UsarOContato_JaAnonimizado_RecusadoSemGravar(string acao, int status, string tipo)
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var contato = await ContatoAsync(equipe, cliente, NovoEmail());
        var solicitacao = await SolicitacaoAsync(equipe, cliente);
        await AnonimizarAsync(equipe, cliente, contato);
        var antes = await FotoAsync(api, equipe.TenantId);
        var doContato = $"/api/v1/clientes/{cliente}/contatos/{contato}";

        var recusa = await equipe.EsperarAsync((HttpStatusCode)status, acao == "editar" ? HttpMethod.Patch : HttpMethod.Post, acao switch
        {
            "editar" => doContato,
            "reativar" => doContato + "/reativacao",
            "convidar" => doContato + "/acesso-portal",
            "link" => $"/api/v1/solicitacoes/{solicitacao}/acessos-portal",
            _ => "/api/v1/solicitacoes",
        }, acao switch
        {
            "editar" => new { nome = Nome, email = NovoEmail() },
            "reativar" => null,
            "convidar" => new { escopoPortal = "PROPRIAS" },
            "link" => new { contatoId = contato },
            _ => new { clienteId = cliente, contatoId = contato, titulo = "Outra", prioridade = "MEDIA" },
        });

        recusa.GetProperty("type").GetString().Should().EndWith("/" + tipo);
        if (status == 400)
            recusa.GetProperty("errors").TryGetProperty("contatoId", out _).Should().BeTrue();
        (await FotoAsync(api, equipe.TenantId)).Should().Be(antes);
    }

    [Fact] // F22-09, F22-52: o banco recusa a trilha, no fim da gravação, com a conta sem outro uso a apagar (F22c)
    public async Task Anonimizar_FalhaNoMeioDaGravacao_NadaGravadoNemNoLog()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: Nome);
        await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Patch, $"/api/v1/clientes/{cliente}/contatos/{contato.Id}",
            new { nome = Nome, email = contato.Email, telefone = Telefone, cargo = Cargo });
        await LinkAsync(equipe, await SolicitacaoAsync(equipe, cliente), contato.Id);
        var conta = await ContaAsync(equipe, contato.Token);
        await EncherContaAsync(api, conta);
        var antes = await FotoAsync(api, equipe.TenantId, conta);
        var (app, logs) = await ApiQueParaAoGravarAsync(api, GravaContato, db =>
        {
            db.ChangeTracker.Entries<RegistroAuditoria>().Single().Property(r => r.Acao).CurrentValue = new string('x', 200);
            return Task.CompletedTask;
        });
        await using var _ = app;
        using var http = app.GetTestClient();

        using var resposta = await PedirAsync(http, equipe.Dono, cliente, contato.Id);

        resposta.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        (await FotoAsync(api, equipe.TenantId, conta)).Should().Be(antes);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Portal}/eu", token: contato.Token);
        logs.Linhas.Select(l => l.GetRawText()).Should().Contain(l => l.Contains("22001", StringComparison.Ordinal), "a falha é do banco");
        Linhas(logs).Should().BeEmpty("só o que foi gravado é registrado");
        SemDadoPessoal(logs, contato.Email);
        (await resposta.Content.ReadAsStringAsync()).Should().NotContain(Nome).And.NotContain(contato.Email);

        // Passou a falha: o mesmo pedido, de novo, conclui.
        using var outra = await PedirAsync(http, equipe.Dono, cliente, contato.Id);
        outra.StatusCode.Should().Be(HttpStatusCode.OK);
        Linhas(logs).Should().ContainSingle();
        (await FotoDaContaAsync(api, conta)).Should().BeEmpty();
    }

    [Fact] // F22-20
    public async Task Anonimizar_ComSessaoNoPortal_RecusadaNaRequisicaoSeguinteESemRenovar()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: Nome);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Portal}/eu", token: contato.Token);

        await AnonimizarAsync(equipe, cliente, contato.Id);

        await equipe.EsperarAsync(HttpStatusCode.Unauthorized, HttpMethod.Get, $"{Portal}/eu", token: contato.Token);
        await equipe.EsperarAsync(
            HttpStatusCode.Unauthorized, HttpMethod.Post, $"{Portal}/solicitacoes", new { titulo = "Ainda aqui" }, contato.Token);
        using var renovacao = await PublicaAsync("/api/v1/auth/refresh", null, contato.Refresh);
        renovacao.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.Vinculos.AnyAsync(v => v.ClienteId == cliente)).Should().BeFalse();
    }

    [Fact] // F22-21
    public async Task Anonimizar_ComLinks_NenhumAbreEASessaoDeLinkCai()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var contato = await ContatoAsync(equipe, cliente, NovoEmail());
        var aberto = await LinkAsync(equipe, await SolicitacaoAsync(equipe, cliente), contato);
        var fechado = await LinkAsync(equipe, await SolicitacaoAsync(equipe, cliente), contato);
        var sessao = await AbrirLinkAsync(aberto);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Portal}/eu", token: sessao);

        await AnonimizarAsync(equipe, cliente, contato);

        await equipe.EsperarAsync(HttpStatusCode.Unauthorized, HttpMethod.Get, $"{Portal}/eu", token: sessao);
        foreach (var token in new[] { aberto, fechado })
        {
            using var troca = await PublicaAsync("/api/v1/auth/portal/link", new { token });
            troca.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }
    }

    [Fact] // F22-22
    public async Task Anonimizar_ComConvitePendente_MesmaRecusaDoVencido()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var (email, emailVencido) = (NovoEmail(), NovoEmail());
        var contato = await ContatoAsync(equipe, cliente, email);
        var doVencido = await ContatoAsync(equipe, cliente, emailVencido, "Rita Alves");
        foreach (var id in new[] { contato, doVencido })
            await equipe.EsperarAsync(
                HttpStatusCode.Accepted, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos/{id}/acesso-portal", new { escopoPortal = "PROPRIAS" });

        await AnonimizarAsync(equipe, cliente, contato);

        var doAnonimizado = await RecusasAsync(api.Emails.TokenDoConvite(email));
        var agora = api.Relogio.Agora;
        api.Relogio.Agora = agora.AddDays(8);
        try
        {
            doAnonimizado.Should().Equal(await RecusasAsync(api.Emails.TokenDoConvite(emailVencido)));
        }
        finally
        {
            api.Relogio.Agora = agora;
        }

        async Task<List<string>> RecusasAsync(string token)
        {
            var recusas = new List<string>();
            foreach (var (rota, corpo) in new (string, object)[]
                     {
                         ("/api/v1/auth/portal/convite/consulta", new { token }),
                         ("/api/v1/auth/portal/convite", new { token, nome = Nome, senha = ContatosDoPortal.Senha }),
                     })
            {
                using var resposta = await PublicaAsync(rota, corpo);
                resposta.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
                recusas.Add(SemRastro(await Equipe.JsonAsync(resposta)));
            }

            return recusas;
        }
    }

    [Fact] // F22-40, F22-41
    public async Task Anonimizar_LeitorOuContatoDoPortal_403SemMudarNada()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: Nome);
        var leitor = await equipe.ComPapelAsync(Papel.NomeLeitor);
        var link = await AbrirLinkAsync(await LinkAsync(equipe, await SolicitacaoAsync(equipe, cliente), contato.Id));
        var conta = await ContaAsync(equipe, contato.Token);
        var antes = await FotoAsync(api, equipe.TenantId, conta);

        foreach (var token in new[] { leitor, contato.Token, link })
        {
            var recusa = await equipe.EsperarAsync(HttpStatusCode.Forbidden, HttpMethod.Post, Rota(cliente, contato.Id), token: token);
            recusa.GetProperty("type").GetString().Should().EndWith("/sem-permissao");
        }

        (await FotoAsync(api, equipe.TenantId, conta)).Should().Be(antes);
    }

    [Fact] // F22-42 (isolamento entre empresas e entre clientes)
    public async Task Anonimizar_DeOutraEmpresaOuDeOutroCliente_404IgualAoInexistente()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var outroCliente = await Cenarios.ClienteAsync(equipe, "Oficina do Zé");
        var deOutroCliente = await ContatoAsync(equipe, outroCliente, NovoEmail());
        var outra = await Equipe.CriarAsync(api);
        var clienteDeLa = await Cenarios.ClienteAsync(outra);
        var deLa = await ContatosDoPortal.CriarAsync(api, outra, clienteDeLa);
        var contaDeLa = await ContaAsync(outra, deLa.Token);
        var (aqui, la) = (await FotoAsync(api, equipe.TenantId), await FotoAsync(api, outra.TenantId, contaDeLa));

        var clienteInexistente = await RecusaAsync(Guid.NewGuid(), Guid.NewGuid());
        var contatoInexistente = await RecusaAsync(cliente, Guid.NewGuid());

        (await RecusaAsync(clienteDeLa, deLa.Id)).Should().Be(clienteInexistente);
        (await RecusaAsync(cliente, deLa.Id)).Should().Be(contatoInexistente);
        (await RecusaAsync(cliente, deOutroCliente)).Should().Be(contatoInexistente);
        (await FotoAsync(api, equipe.TenantId)).Should().Be(aqui);
        (await FotoAsync(api, outra.TenantId, contaDeLa)).Should().Be(la);

        async Task<string> RecusaAsync(Guid c, Guid contato) =>
            SemRastro(await equipe.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Post, Rota(c, contato)));
    }

    [Theory] // F22-43, com a conta sem outro uso (F22c)
    [InlineData("VENCIDA")]
    [InlineData("CANCELADA")]
    public async Task Anonimizar_EmpresaSoLeitura_422SemMudarNemOAcesso(string situacao)
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: Nome);
        var conta = await ContaAsync(equipe, contato.Token);
        await EncherContaAsync(api, conta);
        await SituacaoAsync(equipe.TenantId, situacao);
        var antes = await FotoAsync(api, equipe.TenantId, conta);

        var recusa = await equipe.EsperarAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Post, Rota(cliente, contato.Id));

        recusa.GetProperty("type").GetString().Should().EndWith("/empresa-somente-leitura");
        (await FotoAsync(api, equipe.TenantId, conta)).Should().Be(antes);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Portal}/eu", token: contato.Token);
    }

    [Fact] // F22-44, F22-45
    public async Task Anonimizar_VersaoVelhaOuMalformada_RecusadoSemMudarNadaEAAtualPassa()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: Nome);
        var conta = await ContaAsync(equipe, contato.Token);
        var velha = (await ClienteAsync(equipe, cliente)).GetProperty("versao").GetString();
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Patch, $"/api/v1/clientes/{cliente}", new { nome = "Padaria Bom Grão Ltda" });
        var antes = await FotoAsync(api, equipe.TenantId, conta);

        var conflito = await equipe.EsperarAsync(HttpStatusCode.Conflict, HttpMethod.Post, Rota(cliente, contato.Id), ifMatch: velha);
        var invalida = await equipe.EsperarAsync(HttpStatusCode.BadRequest, HttpMethod.Post, Rota(cliente, contato.Id), ifMatch: "abc");

        conflito.GetProperty("type").GetString().Should().EndWith("/conflito-versao");
        invalida.GetProperty("type").GetString().Should().EndWith("/validacao");
        invalida.GetProperty("errors").GetProperty("If-Match").GetArrayLength().Should().Be(1);
        (await FotoAsync(api, equipe.TenantId, conta)).Should().Be(antes);
        var atual = (await ClienteAsync(equipe, cliente)).GetProperty("versao").GetString();
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, Rota(cliente, contato.Id), ifMatch: atual);
        (await ClienteAsync(equipe, cliente)).GetProperty("versao").GetString().Should().NotBe(atual, "quem tem a ficha aberta relê");
    }

    [Fact] // F22-50
    public async Task Auditoria_ContatoAnonimizado_UmRegistroSoComIdentificadores()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: Nome);
        var conta = await ContaAsync(equipe, contato.Token);
        var dono = await ContaAsync(equipe, equipe.Dono);
        var antes = (await TrilhaAsync()).Count;

        await AnonimizarAsync(equipe, cliente, contato.Id);

        var depois = await TrilhaAsync();
        depois.Should().HaveCount(antes + 1, "o acesso cortado junto não gera registro à parte");
        var registro = depois.Single(r => r.GetProperty("acao").GetString() == "contato.anonimizacao");
        registro.GetProperty("usuario").GetProperty("id").GetGuid().Should().Be(dono);
        registro.GetProperty("ocorridoEm").GetDateTimeOffset().Should().Be(api.Relogio.Agora);
        registro.GetProperty("alvoTipo").GetString().Should().Be("contato");
        registro.GetProperty("alvoId").GetGuid().Should().Be(contato.Id);
        registro.GetProperty("frase").GetString().Should().Be("anonimizou um contato");
        registro.GetProperty("dados").EnumerateObject().Select(p => (p.Name, p.Value.GetString())).Should().Equal(("clienteId", cliente.ToString()));
        registro.GetRawText().Should().NotContain(Nome).And.NotContain(contato.Email).And.NotContain(conta.ToString());

        async Task<List<JsonElement>> TrilhaAsync() =>
            [.. (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auditoria?tamanhoPagina=100")).GetProperty("itens").EnumerateArray()];
    }

    [Fact] // F22-52, F22-67 (a retenção maior que a do backup é aceite manual do F22c)
    public async Task Log_FeitaRepetidaERecusada_UmaLinhaComOsSeisCamposESemDadoPessoal()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: Nome);
        await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Patch, $"/api/v1/clientes/{cliente}/contatos/{contato.Id}",
            new { nome = Nome, email = contato.Email, telefone = Telefone, cargo = Cargo });
        var dono = await ContaAsync(equipe, equipe.Dono);
        var leitor = await equipe.ComPapelAsync(Papel.NomeLeitor);
        var (app, logs) = await ApiQueParaAoGravarAsync(api, _ => false, _ => Task.CompletedTask);
        await using var _ = app;
        using var http = app.GetTestClient();

        using (var recusa = await PedirAsync(http, leitor, cliente, contato.Id))
            recusa.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using (var velha = new HttpRequestMessage(HttpMethod.Post, new Uri(Rota(cliente, contato.Id), UriKind.Relative)))
        {
            velha.Headers.Authorization = new("Bearer", equipe.Dono);
            velha.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
            using var recusa = await http.SendAsync(velha);
            recusa.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }

        Linhas(logs).Should().BeEmpty("nada mudou ainda");
        for (var i = 0; i < 2; i++)
        {
            using var feita = await PedirAsync(http, equipe.Dono, cliente, contato.Id);
            feita.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        Linhas(logs).Should().Equal(
            $"Contato anonimizado: empresa={equipe.TenantId} cliente={cliente} contato={contato.Id} autor={dono} numero=1 em={api.Relogio.Agora:O}");
        logs.Linhas.Single(l => l.GetProperty("eventId").GetInt32() == 700).GetProperty("severity").GetString().Should().Be("INFO");
        SemDadoPessoal(logs, contato.Email);
    }

    private static void SemDadoPessoal(LogsCapturados logs, string email)
    {
        logs.Linhas.Should().NotBeEmpty();
        logs.Linhas.Select(l => l.GetRawText()).Should().NotContain(l =>
            l.Contains(Nome, StringComparison.OrdinalIgnoreCase) || l.Contains(email, StringComparison.OrdinalIgnoreCase)
            || l.Contains(Telefone, StringComparison.Ordinal) || l.Contains(Cargo, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>O problema sem o identificador da requisição, para comparar duas recusas.</summary>
    private static string SemRastro(JsonElement problema) =>
        string.Join('\n', problema.EnumerateObject().Where(p => p.Name is not ("traceId" or "instance")).Select(p => $"{p.Name}={p.Value.GetRawText()}"));
}
