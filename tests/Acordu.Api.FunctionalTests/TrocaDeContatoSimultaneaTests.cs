using System.Net;
using System.Net.Http.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;
using static Acordu.Api.FunctionalTests.Apoio.TrocaDeContato;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F23, F23a (F23-75 a F23-79; design D7; convenções §1, "Trava da solicitação"): a troca do contato ao mesmo tempo
/// que outra coisa, com duas conexões de verdade e nas duas ordens.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class TrocaDeContatoSimultaneaTests(ApiFixture api)
{
    private const string Erros = "https://acordu.app.br/erros/";

    private static bool GravaTroca(DbContext db) =>
        db.ChangeTracker.Entries<Solicitacao>().Any(e => e.Property(s => s.ContatoId).IsModified);

    private static bool GravaLink(DbContext db) => db.ChangeTracker.Entries<AcessoPortal>().Any(e => e.State == EntityState.Added);

    private static bool GravaMensagem(DbContext db) => db.ChangeTracker.Entries<Interacao>().Any(e => e.State == EntityState.Added);

    private static bool GravaDecisao(DbContext db) =>
        db.ChangeTracker.Entries<Solicitacao>().Any(e => e.Property(s => s.Status).IsModified);

    private static bool GravaContato(DbContext db) => db.ChangeTracker.Entries<Contato>().Any(e => e.State == EntityState.Modified);

    private static Func<HttpClient, Task<Resposta>> Trocar(Equipe equipe, Guid solicitacao, Guid contato, string? versao = null) =>
        http => PedirAsync(http, HttpMethod.Put, Rota(solicitacao), equipe.Dono, new { contatoId = contato }, versao);

    private async Task<List<Interacao>> MensagensAsync(Equipe equipe, Guid solicitacao)
    {
        await using var db = api.DaEquipe(equipe.TenantId);
        return await db.Interacoes.AsNoTracking().Where(i => i.SolicitacaoId == solicitacao).ToListAsync();
    }

    [Fact] // F23-75
    public async Task Trocar_VersaoVelha_409ENadaMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var antigo = await ContatoAsync(equipe, cliente, "Carlos Prado");
        var novo = await ContatoAsync(equipe, cliente, "Bia Lima");
        var solicitacao = await SolicitacaoDeAsync(equipe, cliente, antigo.Id);
        await LinkAsync(api, equipe, solicitacao, antigo.Id);
        var vista = await VersaoAsync(equipe, solicitacao);
        await PorEmAsync(equipe, solicitacao, StatusSolicitacao.EmAndamento);
        var antes = await Anonimizacao.FotoAsync(api, equipe.TenantId);

        using var http = api.NovoHttp();
        var recusada = await Trocar(equipe, solicitacao, novo.Id, vista)(http);

        recusada.Status.Should().Be(HttpStatusCode.Conflict);
        recusada.Tipo.Should().Be(Erros + "conflito-versao");
        (await Anonimizacao.FotoAsync(api, equipe.TenantId)).Should().Be(antes);
        var atual = await VersaoAsync(equipe, solicitacao);
        (await Trocar(equipe, solicitacao, novo.Id, atual)(http)).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact] // F23-76
    public async Task Trocar_DuasPessoasDaMesmaVersao_UmaValeEAOutraRecebe409()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var antigo = await ContatoAsync(equipe, cliente, "Carlos Prado");
        var primeiro = await ContatoAsync(equipe, cliente, "Bia Lima");
        var segundo = await ContatoAsync(equipe, cliente, "Davi Rocha");
        var solicitacao = await SolicitacaoDeAsync(equipe, cliente, antigo.Id);
        await LinkAsync(api, equipe, solicitacao, antigo.Id);
        await LinkAsync(api, equipe, solicitacao, primeiro.Id);
        var versao = await VersaoAsync(equipe, solicitacao);

        await using var pausa = await PausaAntesDoCommit.CriarAsync(api, GravaTroca);
        var (valeu, perdeu) = await pausa.CorrerAsync(
            Trocar(equipe, solicitacao, primeiro.Id, versao), Trocar(equipe, solicitacao, segundo.Id, versao));

        valeu.Status.Should().Be(HttpStatusCode.OK);
        perdeu.Status.Should().Be(HttpStatusCode.Conflict);
        perdeu.Tipo.Should().Be(Erros + "conflito-versao");
        ContatoDe(await DetalheAsync(equipe, solicitacao)).Should().Be(primeiro.Id);
        var links = await LinksAsync(api, equipe, solicitacao);
        links.Where(l => l.ContatoId == antigo.Id).Should().OnlyContain(l => l.Revogado);
        links.Should().ContainSingle(l => !l.Revogado, "a troca que perdeu não revoga o link de quem ficou")
            .Which.ContatoId.Should().Be(primeiro.Id);
        var registro = (await TrilhaAsync(equipe)).Should().ContainSingle().Subject.GetProperty("dados");
        registro.GetProperty("de").GetGuid().Should().Be(antigo.Id);
        registro.GetProperty("para").GetGuid().Should().Be(primeiro.Id);
        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM outbox_mensagens
            WHERE tenant_id = {equipe.TenantId} AND tipo LIKE '%SolicitacaoContatoAlterado%'
            """).SingleAsync()).Should().Be(1, "o evento, de onde sai o aviso, é só da que valeu");
    }

    [Theory] // F23-77, a resposta antes: a troca espera e vale, ou recebe 409 com a versão de antes da resposta
    [InlineData(false)]
    [InlineData(true)]
    public async Task ResponderETrocar_RespostaGravaAntes_MensagemInteiraETrocaValeOuRecebe409(bool comVersao)
    {
        var c = await ComContaAsync(StatusSolicitacao.AguardandoCliente);
        var versao = comVersao ? await VersaoAsync(c.Equipe, c.Solicitacao) : null;

        await using var pausa = await PausaAntesDoCommit.CriarAsync(api, GravaMensagem);
        using var corpo = ComAnexo("Segue a logo");
        var (resposta, troca) = await pausa.CorrerAsync(
            http => PedirAsync(http, HttpMethod.Post, $"{Portal}/solicitacoes/{c.Solicitacao}/interacoes", c.Antigo.Token, corpo),
            Trocar(c.Equipe, c.Solicitacao, c.Novo, versao));

        resposta.Status.Should().Be(HttpStatusCode.Created);
        troca.Status.Should().Be(comVersao ? HttpStatusCode.Conflict : HttpStatusCode.OK);
        var mensagem = (await MensagensAsync(c.Equipe, c.Solicitacao)).Should().ContainSingle().Subject;
        mensagem.Texto.Should().Be("Segue a logo");
        api.Arquivos.Existe(mensagem.Anexos.Should().ContainSingle().Subject.ChaveArmazenamento).Should().BeTrue();
        var depois = await DetalheAsync(c.Equipe, c.Solicitacao);
        depois.GetProperty("status").GetString().Should().Be("EM_ANDAMENTO");
        ContatoDe(depois).Should().Be(comVersao ? c.Antigo.Id : c.Novo);
    }

    [Theory] // F23-77, a troca antes, em espera: a resposta também grava a solicitação, e é recusada sem deixar nada
    [InlineData(true)]
    [InlineData(false)]
    public async Task ResponderETrocar_TrocaGravaAntesEmEspera_RespostaRecusadaSemGravarNada(bool comAnexo)
    {
        var c = await ComContaAsync(StatusSolicitacao.AguardandoCliente);

        await using var pausa = await PausaAntesDoCommit.CriarAsync(api, GravaTroca);
        using HttpContent corpo = comAnexo ? ComAnexo("Segue a logo") : JsonContent.Create(new { texto = "Segue a logo" });
        var (troca, resposta) = await pausa.CorrerAsync(
            Trocar(c.Equipe, c.Solicitacao, c.Novo),
            http => PedirAsync(http, HttpMethod.Post, $"{Portal}/solicitacoes/{c.Solicitacao}/interacoes", c.Antigo.Token, corpo));

        troca.Status.Should().Be(HttpStatusCode.OK);
        resposta.Status.Should().Be(HttpStatusCode.Conflict);
        (await MensagensAsync(c.Equipe, c.Solicitacao)).Should().BeEmpty();
        api.Arquivos.ComPrefixo($"{c.Equipe.TenantId}/").Should().Be(0, "o anexo que subiu é descartado");
        var depois = await DetalheAsync(c.Equipe, c.Solicitacao);
        depois.GetProperty("status").GetString().Should().Be("AGUARDANDO_CLIENTE");
        ContatoDe(depois).Should().Be(c.Novo);
    }

    [Fact] // F23-77, a troca antes, fora da espera: a resposta só inclui a mensagem, não espera a trava e entra
    public async Task ResponderETrocar_TrocaEmAndamentoForaDaEspera_RespostaEntraEATrocaVale()
    {
        var c = await ComContaAsync(StatusSolicitacao.EmAndamento);

        await using var pausa = await PausaAntesDoCommit.CriarAsync(api, GravaTroca);
        using var corpo = ComAnexo("Segue a logo");
        var (troca, resposta) = await pausa.CorrerAsync(
            Trocar(c.Equipe, c.Solicitacao, c.Novo),
            http => PedirAsync(http, HttpMethod.Post, $"{Portal}/solicitacoes/{c.Solicitacao}/interacoes", c.Antigo.Token, corpo),
            espera: false);

        troca.Status.Should().Be(HttpStatusCode.OK);
        resposta.Status.Should().Be(HttpStatusCode.Created);
        var mensagem = (await MensagensAsync(c.Equipe, c.Solicitacao)).Should().ContainSingle().Subject;
        api.Arquivos.Existe(mensagem.Anexos.Should().ContainSingle().Subject.ChaveArmazenamento).Should().BeTrue();
        ContatoDe(await DetalheAsync(c.Equipe, c.Solicitacao)).Should().Be(c.Novo);
    }

    [Theory] // F23-78, a decisão antes
    [InlineData("aprovacao", HttpStatusCode.UnprocessableEntity, "FECHADA")]
    [InlineData("reprovacao", HttpStatusCode.OK, "EM_ANDAMENTO")]
    public async Task DecidirETrocar_DecisaoGravaAntes_TrocaSegueOStatusNovo(string acao, HttpStatusCode daTroca, string status)
    {
        var c = await ComContaAsync(StatusSolicitacao.Resolvida);

        await using var pausa = await PausaAntesDoCommit.CriarAsync(api, GravaDecisao);
        var (decisao, troca) = await pausa.CorrerAsync(
            Decidir(c.Solicitacao, acao, c.Antigo.Token), Trocar(c.Equipe, c.Solicitacao, c.Novo));

        decisao.Status.Should().Be(HttpStatusCode.OK);
        troca.Status.Should().Be(daTroca);
        var depois = await DetalheAsync(c.Equipe, c.Solicitacao);
        depois.GetProperty("status").GetString().Should().Be(status);
        ContatoDe(depois).Should().Be(daTroca == HttpStatusCode.OK ? c.Novo : c.Antigo.Id);
        if (daTroca != HttpStatusCode.OK)
            troca.Tipo.Should().Be(Erros + "transicao-invalida");
    }

    [Theory] // F23-78, a troca antes: quem passou pela conferência de acesso e o perdeu recebe 404; com todas do cliente, decide
    [InlineData("aprovacao", "conta", HttpStatusCode.NotFound)]
    [InlineData("reprovacao", "conta", HttpStatusCode.NotFound)]
    [InlineData("aprovacao", "link", HttpStatusCode.NotFound)]
    [InlineData("reprovacao", "link", HttpStatusCode.NotFound)]
    [InlineData("aprovacao", "todas", HttpStatusCode.OK)]
    public async Task DecidirETrocar_TrocaGravaAntes_QuemPerdeuOAcessoRecebe404(string acao, string acesso, HttpStatusCode daDecisao)
    {
        var c = await ComContaAsync(StatusSolicitacao.Resolvida, acesso == "todas" ? "TODAS_DO_CLIENTE" : "PROPRIAS");
        var token = acesso == "link" ? (await LinkAsync(api, c.Equipe, c.Solicitacao, c.Antigo.Id)).Sessao : c.Antigo.Token;

        await using var pausa = await PausaAntesDoCommit.CriarAsync(api, GravaTroca);
        var (troca, decisao) = await pausa.CorrerAsync(
            Trocar(c.Equipe, c.Solicitacao, c.Novo), Decidir(c.Solicitacao, acao, token));

        troca.Status.Should().Be(HttpStatusCode.OK);
        decisao.Status.Should().Be(daDecisao);
        var depois = await DetalheAsync(c.Equipe, c.Solicitacao);
        depois.GetProperty("status").GetString().Should().Be(daDecisao == HttpStatusCode.OK ? "FECHADA" : "RESOLVIDA");
        ContatoDe(depois).Should().Be(c.Novo);
    }

    [Theory] // F23-79: a troca não grava o cliente, então os dois passam, em qualquer ordem, e o contato fica como a outra ação deixou
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task TrocarEInativarOuAnonimizarONovo_ContatoSegueInativoESemLinkQueFuncione(bool anonimizar, bool trocaAntes)
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var antigo = await ContatoAsync(equipe, cliente, "Carlos Prado");
        var novo = await ContatoAsync(equipe, cliente, "Bia Lima");
        var solicitacao = await SolicitacaoDeAsync(equipe, cliente, antigo.Id);
        var (segredo, _) = await LinkAsync(api, equipe, solicitacao, novo.Id);
        var trocar = Trocar(equipe, solicitacao, novo.Id);
        Task<Resposta> Cortar(HttpClient http) => anonimizar
            ? PedirAsync(http, HttpMethod.Post, Anonimizacao.Rota(cliente, novo.Id), equipe.Dono)
            : PedirAsync(http, HttpMethod.Delete, $"/api/v1/clientes/{cliente}/contatos/{novo.Id}", equipe.Dono);

        await using var pausa = await PausaAntesDoCommit.CriarAsync(api, trocaAntes ? GravaTroca : GravaContato);
        var (primeiro, segundo) = trocaAntes
            ? await pausa.CorrerAsync(trocar, Cortar, espera: false)
            : await pausa.CorrerAsync(Cortar, trocar, espera: false);

        var (troca, corte) = trocaAntes ? (primeiro, segundo) : (segundo, primeiro);
        troca.Status.Should().Be(HttpStatusCode.OK);
        corte.Status.Should().Be(anonimizar ? HttpStatusCode.OK : HttpStatusCode.NoContent);
        ContatoDe(await DetalheAsync(equipe, solicitacao)).Should().Be(novo.Id);
        var gravado = await Anonimizacao.ContatoAsync(api, equipe, cliente, novo.Id);
        gravado.Ativo.Should().BeFalse("a troca nunca reativa o contato");
        (gravado.AnonimizadoEm is not null).Should().Be(anonimizar);
        await ComentarAsync(equipe, solicitacao, "Precisa de mais alguma coisa?");
        (await LinksAsync(api, equipe, solicitacao)).Should().OnlyContain(l => l.Revogado, "contato inativo não recebe link");
        (await AbrirLinkAsync(api, segredo)).Status.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact] // F23-79, com o corte já gravado: a troca é recusada
    public async Task Trocar_NovoInativadoAntes_400ENadaMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var antigo = await ContatoAsync(equipe, cliente, "Carlos Prado");
        var novo = await ContatoAsync(equipe, cliente, "Bia Lima");
        var solicitacao = await SolicitacaoDeAsync(equipe, cliente, antigo.Id);
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{cliente}/contatos/{novo.Id}");

        await equipe.EsperarAsync(HttpStatusCode.BadRequest, HttpMethod.Put, Rota(solicitacao), new { contatoId = novo.Id });

        ContatoDe(await DetalheAsync(equipe, solicitacao)).Should().Be(antigo.Id);
    }

    [Theory] // design D7: o link em emissão, por aviso ou à mão, quando a troca chega; ela espera e o revoga
    [InlineData("aviso")]
    [InlineData("à mão")]
    public async Task EmitirLinkETrocar_LinkGravaAntes_TrocaEsperaERevogaOLinkNovo(string como)
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var antigo = await ContatoAsync(equipe, cliente, "Carlos Prado");
        var novo = await ContatoAsync(equipe, cliente, "Bia Lima");
        var solicitacao = await SolicitacaoDeAsync(equipe, cliente, antigo.Id);

        await using var pausa = await PausaAntesDoCommit.CriarAsync(api, GravaLink);
        var (emissao, troca) = await pausa.CorrerAsync(
            http => como == "aviso"
                ? PedirAsync(http, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/interacoes", equipe.Dono,
                    new { texto = "Pode mandar a logo?", visibilidade = "EXTERNA" })
                : PedirAsync(http, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/acessos-portal", equipe.Dono,
                    new { contatoId = antigo.Id }),
            Trocar(equipe, solicitacao, novo.Id));

        emissao.Status.Should().Be(HttpStatusCode.Created);
        troca.Status.Should().Be(HttpStatusCode.OK);
        (await LinksAsync(api, equipe, solicitacao)).Should().HaveCount(2).And.OnlyContain(l => l.ContatoId == antigo.Id && l.Revogado);
    }

    [Fact] // design D7: o aviso que chega durante a troca relê o contato depois da trava e vai ao novo
    public async Task AvisarETrocar_TrocaGravaAntes_AvisoELinkSoParaONovo()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var antigo = await ContatoAsync(equipe, cliente, "Carlos Prado");
        var novo = await ContatoAsync(equipe, cliente, "Bia Lima");
        var solicitacao = await SolicitacaoDeAsync(equipe, cliente, antigo.Id);
        // A primeira resposta da equipe grava a solicitação (SLA); a segunda só inclui a mensagem e não disputa a linha.
        await ComentarAsync(equipe, solicitacao, "Recebido");
        var doAntigo = api.Emails.Para(antigo.Email).Count;

        await using var pausa = await PausaAntesDoCommit.CriarAsync(api, GravaTroca);
        var (troca, mensagem) = await pausa.CorrerAsync(
            Trocar(equipe, solicitacao, novo.Id),
            http => PedirAsync(http, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/interacoes", equipe.Dono,
                new { texto = "Pode mandar a logo?", visibilidade = "EXTERNA" }));

        troca.Status.Should().Be(HttpStatusCode.OK);
        mensagem.Status.Should().Be(HttpStatusCode.Created);
        api.Emails.Para(antigo.Email).Should().HaveCount(doAntigo);
        api.Emails.Para(novo.Email).Should().ContainSingle(m => m.Categoria == "aviso-mensagem");
        (await LinksAsync(api, equipe, solicitacao)).Should().ContainSingle(l => !l.Revogado).Which.ContatoId.Should().Be(novo.Id);
    }

    private static Func<HttpClient, Task<Resposta>> Decidir(Guid solicitacao, string acao, string token) =>
        http => PedirAsync(
            http, HttpMethod.Post, $"{Portal}/solicitacoes/{solicitacao}/{acao}", token,
            acao == "reprovacao" ? new { motivo = "Faltou o favicon" } : null);

    private sealed record Cenario(Equipe Equipe, Guid Solicitacao, ContatoComAcesso Antigo, Guid Novo);

    /// <summary>Solicitação no status, do antigo com conta e o escopo dado; o novo não tem conta.</summary>
    private async Task<Cenario> ComContaAsync(StatusSolicitacao status, string escopo = "PROPRIAS")
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var antigo = await ContatosDoPortal.CriarAsync(api, equipe, cliente, escopo);
        var novo = await ContatoAsync(equipe, cliente, "Bia Lima");
        var solicitacao = await SolicitacaoDeAsync(equipe, cliente, antigo.Id);
        await PorEmAsync(equipe, solicitacao, status);
        return new Cenario(equipe, solicitacao, antigo, novo.Id);
    }
}
