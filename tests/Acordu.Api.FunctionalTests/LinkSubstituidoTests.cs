using System.Net;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Api.Seguranca;
using Acordu.Application.Abstractions;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Persistence.Outbox;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;
using static Acordu.Api.FunctionalTests.Apoio.TrocaDeContato;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F23, F23b (F23-114 a F23-118; design D1, D6, D7 e §1.4; segurança §5.3): o aviso novo ao contato sem conta
/// substitui o link anterior sem derrubar a sessão que ele já abriu.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class LinkSubstituidoTests(ApiFixture api)
{
    /// <summary>
    /// Solicitação com o link do primeiro aviso (o de recebida) já aberto: o segredo dele e a sessão. A equipe já respondeu
    /// uma vez, então a mensagem seguinte não grava a solicitação (SLA).
    /// </summary>
    private sealed record Cenario(Equipe Equipe, Guid Cliente, Guid Contato, string Email, Guid Solicitacao, string Segredo, string Sessao);

    private async Task<Cenario> CenarioAsync()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var (contato, email) = await ContatoAsync(equipe, cliente, "Carlos Prado");
        var solicitacao = await SolicitacaoDeAsync(equipe, cliente, contato);
        await ComentarAsync(equipe, solicitacao, "Recebido");
        var segredo = UltimoSegredo(email);
        return new Cenario(equipe, cliente, contato, email, solicitacao, segredo, await SessaoAsync(segredo));
    }

    private string UltimoSegredo(string email) => SegredoDe(api.Emails.Para(email)[^1]);

    private async Task<HttpStatusCode> AbreAsync(string segredo) => (await AbrirLinkAsync(api, segredo)).Status;

    private async Task<string> SessaoAsync(string segredo)
    {
        var (status, corpo) = await AbrirLinkAsync(api, segredo);
        status.Should().Be(HttpStatusCode.OK);
        return corpo.GetProperty("accessToken").GetString()!;
    }

    private async Task<HttpStatusCode> VerAsync(Cenario c, string sessao)
    {
        using var http = api.NovoHttp();
        return (await PedirAsync(http, HttpMethod.Get, $"{Portal}/solicitacoes/{c.Solicitacao}", sessao)).Status;
    }

    private async Task<Resposta> ResponderAsync(Cenario c, string sessao, string texto)
    {
        using var http = api.NovoHttp();
        using var corpo = ComAnexo(texto);
        return await PedirAsync(http, HttpMethod.Post, $"{Portal}/solicitacoes/{c.Solicitacao}/interacoes", sessao, corpo);
    }

    private static Task<Resposta> AvisarAsync(HttpClient http, Cenario c, string texto) =>
        PedirAsync(http, HttpMethod.Post, $"/api/v1/solicitacoes/{c.Solicitacao}/interacoes", c.Equipe.Dono, new { texto, visibilidade = "EXTERNA" });

    private async Task<List<Interacao>> MensagensAsync(Cenario c)
    {
        await using var db = api.DaEquipe(c.Equipe.TenantId);
        return await db.Interacoes.AsNoTracking().Where(i => i.SolicitacaoId == c.Solicitacao).ToListAsync();
    }

    private async Task<List<Guid>> AvisosPendentesAsync(Cenario c)
    {
        await using var db = api.DaEquipe(c.Equipe.TenantId);
        return await db.Database.SqlQuery<Guid>($"""
            SELECT id AS "Value" FROM outbox_mensagens
            WHERE tenant_id = {c.Equipe.TenantId} AND processada_em IS NULL
            """).ToListAsync();
    }

    // ---- a sessão segue, o link não abre ------------------------------------------------------------------------------

    [Theory] // F23-114
    [InlineData("mensagem")]
    [InlineData("aguardando")]
    public async Task AvisoNovo_SessaoAberta_SegueEARespostaComAnexoEntra(string aviso)
    {
        var c = await CenarioAsync();
        var emails = api.Emails.Para(c.Email).Count;

        if (aviso == "mensagem")
            await ComentarAsync(c.Equipe, c.Solicitacao, "Pode mandar a logo?");
        else
            await PorEmAsync(c.Equipe, c.Solicitacao, StatusSolicitacao.AguardandoCliente);

        api.Emails.Para(c.Email).Should().HaveCount(emails + 1);
        (await VerAsync(c, c.Sessao)).Should().Be(HttpStatusCode.OK);
        (await ResponderAsync(c, c.Sessao, "Segue a logo")).Status.Should().Be(HttpStatusCode.Created);
        var gravada = (await MensagensAsync(c)).Should().ContainSingle(m => m.Texto == "Segue a logo").Subject;
        gravada.AutorId.Should().Be(c.Contato);
        api.Arquivos.Existe(gravada.Anexos.Should().ContainSingle().Subject.ChaveArmazenamento).Should().BeTrue();
        (await DetalheAsync(c.Equipe, c.Solicitacao)).GetProperty("status").GetString()
            .Should().Be("EM_ANDAMENTO");
    }

    [Fact] // F23-114: no máximo 60 minutos desde que abriu (e a tolerância de relógio de toda sessão)
    public async Task AvisoNovo_SessaoAbertaNoMesmoInstante_DuraOsSessentaMinutosDela()
    {
        AcessoPortal.SobrevidaDaSessao.Should().BeGreaterThan(ConfiguracaoJwt.Validade + ConfiguracaoJwt.Tolerancia);
        var c = await CenarioAsync();
        await ComentarAsync(c.Equipe, c.Solicitacao, "Pode mandar a logo?");
        var inicio = api.Relogio.Agora;
        try
        {
            api.Relogio.Agora = inicio.AddMinutes(60);
            (await VerAsync(c, c.Sessao)).Should().Be(HttpStatusCode.OK);
            (await ResponderAsync(c, c.Sessao, "No último minuto")).Status.Should().Be(HttpStatusCode.Created);

            api.Relogio.Agora = inicio.AddMinutes(62);
            (await VerAsync(c, c.Sessao)).Should().Be(HttpStatusCode.Unauthorized);
        }
        finally
        {
            api.Relogio.Agora = inicio;
        }
    }

    [Fact] // F23-115
    public async Task AvisoNovo_LinkAnterior_MesmaRecusaDoRevogadoEODoAvisoNovoAbre()
    {
        var c = await CenarioAsync();
        var outro = await ContatoAsync(c.Equipe, c.Cliente, "Davi Rocha");
        var (revogado, _) = await LinkAsync(api, c.Equipe, c.Solicitacao, outro.Id);
        await LinkAsync(api, c.Equipe, c.Solicitacao, outro.Id);

        await ComentarAsync(c.Equipe, c.Solicitacao, "Pode mandar a logo?");

        var recusa = await AbrirLinkAsync(api, c.Segredo);
        recusa.Status.Should().Be(HttpStatusCode.Unauthorized);
        var doRevogado = await AbrirLinkAsync(api, revogado);
        doRevogado.Status.Should().Be(HttpStatusCode.Unauthorized);
        foreach (var campo in new[] { "type", "title", "detail" })
            recusa.Corpo.GetProperty(campo).GetString().Should().Be(doRevogado.Corpo.GetProperty(campo).GetString());

        (await VerAsync(c, await SessaoAsync(UltimoSegredo(c.Email)))).Should().Be(HttpStatusCode.OK);
        var listados = await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/solicitacoes/{c.Solicitacao}/acessos-portal");
        listados.EnumerateArray().Count(l => l.GetProperty("contatoId").GetGuid() == c.Contato)
            .Should().Be(1, "a equipe só vê o link que abre");
    }

    // ---- o corte na hora ------------------------------------------------------------------------------------------------

    [Theory] // F23-116
    [InlineData("revogar o atual")]
    [InlineData("revogar o substituído")]
    [InlineData("gerar outro")]
    [InlineData("trocar o contato")]
    [InlineData("inativar")]
    [InlineData("anonimizar")]
    public async Task Cortar_SessaoDeLinkSubstituido_CaiNaRequisicaoSeguinte(string corte)
    {
        var c = await CenarioAsync();
        await ComentarAsync(c.Equipe, c.Solicitacao, "Pode mandar a logo?");
        var segredoAtual = UltimoSegredo(c.Email);
        var sessaoAtual = await SessaoAsync(segredoAtual);
        (await VerAsync(c, c.Sessao)).Should().Be(HttpStatusCode.OK);
        var links = await LinksAsync(api, c.Equipe, c.Solicitacao);
        links.Select(l => l.Substituido).Should().Equal(true, true, false);
        var rotaLinks = $"/api/v1/solicitacoes/{c.Solicitacao}/acessos-portal";
        var rotaContato = $"/api/v1/clientes/{c.Cliente}/contatos/{c.Contato}";

        switch (corte)
        {
            case "revogar o atual":
                await c.Equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"{rotaLinks}/{links[2].Id}");
                break;
            case "revogar o substituído":
                await c.Equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"{rotaLinks}/{links[1].Id}");
                break;
            case "gerar outro":
                var (_, nova) = await LinkAsync(api, c.Equipe, c.Solicitacao, c.Contato);
                (await VerAsync(c, nova)).Should().Be(HttpStatusCode.OK);
                break;
            case "trocar o contato":
                await TrocarAsync(c.Equipe, c.Solicitacao, (await ContatoAsync(c.Equipe, c.Cliente, "Bia Lima")).Id);
                break;
            case "inativar":
                await c.Equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, rotaContato);
                break;
            case "anonimizar":
                await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, Anonimizacao.Rota(c.Cliente, c.Contato));
                break;
        }

        var mensagens = (await MensagensAsync(c)).Count;
        foreach (var sessao in new[] { c.Sessao, sessaoAtual })
        {
            (await VerAsync(c, sessao)).Should().Be(HttpStatusCode.Unauthorized);
            (await ResponderAsync(c, sessao, "Ainda estou aqui")).Status.Should().Be(HttpStatusCode.Unauthorized);
        }

        (await AbreAsync(segredoAtual)).Should().Be(HttpStatusCode.Unauthorized);
        (await MensagensAsync(c)).Should().HaveCount(mensagens);
        var antigos = links.Select(l => l.Id).ToHashSet();
        (await LinksAsync(api, c.Equipe, c.Solicitacao)).Where(l => antigos.Contains(l.Id))
            .Should().OnlyContain(l => l.Revogado, "reativar o contato não traz a sessão de volta");
    }

    [Fact] // F23-116: o corte é do par (solicitação, contato), e a trilha diz quais links caíram
    public async Task Revogar_PeloPar_NaoAtingeOutroContatoNemOutraSolicitacao()
    {
        var c = await CenarioAsync();
        await ComentarAsync(c.Equipe, c.Solicitacao, "Pode mandar a logo?");
        var outro = await ContatoAsync(c.Equipe, c.Cliente, "Davi Rocha");
        var outraSolicitacao = await SolicitacaoDeAsync(c.Equipe, c.Cliente, c.Contato);
        var doOutro = await LinkAsync(api, c.Equipe, c.Solicitacao, outro.Id);
        var daOutra = UltimoSegredo(c.Email);
        var doPar = (await LinksAsync(api, c.Equipe, c.Solicitacao)).Where(l => l.ContatoId == c.Contato).ToList();
        var rota = $"/api/v1/solicitacoes/{c.Solicitacao}/acessos-portal/{doPar[^1].Id}";

        await c.Equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, rota);

        (await VerAsync(c, doOutro.Sessao)).Should().Be(HttpStatusCode.OK);
        (await AbreAsync(doOutro.Segredo)).Should().Be(HttpStatusCode.OK);
        (await AbreAsync(daOutra)).Should().Be(HttpStatusCode.OK);
        (await LinksAsync(api, c.Equipe, outraSolicitacao)).Should().OnlyContain(l => !l.Revogado);
        (await RevogacoesAsync(c)).Should().ContainSingle().Which.Should().BeEquivalentTo(doPar.Where(l => !l.Revogado).Select(l => l.Id));

        // De novo pelo mesmo Id, já com outro link valendo: nada muda.
        var (segredo, _) = await LinkAsync(api, c.Equipe, c.Solicitacao, c.Contato);
        await c.Equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, rota);
        (await AbreAsync(segredo)).Should().Be(HttpStatusCode.OK);
    }

    private static async Task<List<List<Guid>>> RevogacoesAsync(Cenario c) =>
        [.. (await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auditoria?acao=portal.link.revogacao"))
            .GetProperty("itens").EnumerateArray()
            .Select(r => r.GetProperty("dados").GetProperty("revogados").EnumerateArray().Select(i => i.GetGuid()).ToList())];

    [Fact] // F23-116: inativar grava no meio da substituição; ela relê, e o aviso não se repete
    public async Task InativarDuranteASubstituicao_SessaoCaiEOAvisoSaiUmaVez()
    {
        var c = await CenarioAsync();

        await using var pausa = await PausaAntesDoCommit.CriarAsync(
            api, db => db.ChangeTracker.Entries<Contato>().Any(e => e.State == EntityState.Modified));
        var (inativacao, aviso) = await pausa.CorrerAsync(
            http => PedirAsync(http, HttpMethod.Delete, $"/api/v1/clientes/{c.Cliente}/contatos/{c.Contato}", c.Equipe.Dono),
            http => AvisarAsync(http, c, "Pode mandar a logo?"));

        inativacao.Status.Should().Be(HttpStatusCode.NoContent);
        aviso.Status.Should().Be(HttpStatusCode.Created);
        api.Emails.Para(c.Email).Should().ContainSingle(m => m.Texto.Contains("Pode mandar a logo?"));
        (await AvisosPendentesAsync(c)).Should().BeEmpty();
        (await VerAsync(c, c.Sessao)).Should().Be(HttpStatusCode.Unauthorized);
        (await AbreAsync(UltimoSegredo(c.Email))).Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact] // design §1.4: a substituição que esbarra noutra gravação relê os links e tenta mais uma vez
    public async Task Substituicao_LinkGravadoNoMeio_ReleESubstituiEOAvisoSaiUmaVez()
    {
        var c = await CenarioAsync();
        var conflito = new GravaNoMeio(() => api.DaEquipe(c.Equipe.TenantId));
        await using var app = await api.NovaApiAsync(
            new Dictionary<string, string?>(),
            servicos: s => s.ConfigureDbContext<AcorduDbContext>((_, opcoes) => opcoes.AddInterceptors(conflito)));
        using (var http = app.GetTestClient())
            (await AvisarAsync(http, c, "Pode mandar a logo?")).Status.Should().Be(HttpStatusCode.Created);

        conflito.Gravacoes.Should().Be(2, "a primeira falha e a segunda passa");
        api.Emails.Para(c.Email).Should().ContainSingle(m => m.Texto.Contains("Pode mandar a logo?"));
        (await AvisosPendentesAsync(c)).Should().BeEmpty();
        await SoAbreAsync(c, UltimoSegredo(c.Email));
    }

    /// <summary>Na primeira gravação da substituição, outra conexão muda a versão dos mesmos links antes dela.</summary>
    private sealed class GravaNoMeio(Func<AcorduDbContext> outra) : SaveChangesInterceptor
    {
        public int Gravacoes { get; private set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            var ids = eventData.Context!.ChangeTracker.Entries<AcessoPortal>()
                .Where(e => e.State == EntityState.Modified).Select(e => e.Entity.Id).ToArray();
            if (ids.Length > 0 && ++Gravacoes == 1)
            {
                await using var db = outra();
                await db.Database.ExecuteSqlAsync($"UPDATE acessos_portal SET expira_em = expira_em WHERE id = ANY({ids})", cancellationToken);
            }

            return result;
        }
    }

    // ---- dois avisos ao mesmo tempo -------------------------------------------------------------------------------------

    private async Task SoAbreAsync(Cenario c, string maisRecente, params string[] outros)
    {
        (await AbreAsync(maisRecente)).Should().Be(HttpStatusCode.OK);
        foreach (var segredo in outros.Append(c.Segredo))
            (await AbreAsync(segredo)).Should().Be(HttpStatusCode.Unauthorized);
        var links = await LinksAsync(api, c.Equipe, c.Solicitacao);
        links.Should().ContainSingle(l => !l.Substituido && !l.Revogado).Which.Id.Should().Be(links[^1].Id, "o último emitido");
        (await VerAsync(c, c.Sessao)).Should().Be(HttpStatusCode.OK, "nenhum aviso derruba a sessão");
    }

    [Theory] // F23-117: os dois links já existem, e os envios terminam em qualquer ordem, também com o relógio do segundo atrasado
    [InlineData(true, 0)]
    [InlineData(false, 0)]
    [InlineData(true, -5)]
    [InlineData(false, -5)]
    public async Task DoisAvisos_EnviosSeCruzam_SoAbreODoMaisRecente(bool primeiroTerminaAntes, int segundosDoSegundo)
    {
        var c = await CenarioAsync();
        await using var envio = await EnvioControlado.CriarAsync(api, parar: true);
        using var http = envio.NovoHttp();
        var inicio = api.Relogio.Agora;
        try
        {
            // Depois da abertura, para o relógio atrasado não cair antes dela.
            api.Relogio.Agora = inicio.AddSeconds(10);
            var primeiro = AvisarAsync(http, c, "Primeira");
            var emailPrimeiro = await envio.ProximaAsync();
            api.Relogio.Agora = inicio.AddSeconds(10 + segundosDoSegundo);
            var segundo = AvisarAsync(http, c, "Segunda");
            var emailSegundo = await envio.ProximaAsync();
            (await AbreAsync(c.Segredo)).Should().Be(HttpStatusCode.OK, "até um aviso sair, o anterior abre");

            foreach (var (email, pedido) in primeiroTerminaAntes
                ? new[] { (emailPrimeiro, primeiro), (emailSegundo, segundo) }
                : [(emailSegundo, segundo), (emailPrimeiro, primeiro)])
            {
                email.Soltar();
                (await pedido).Status.Should().Be(HttpStatusCode.Created);
            }

            await SoAbreAsync(c, SegredoDe(emailSegundo.Mensagem), SegredoDe(emailPrimeiro.Mensagem));
        }
        finally
        {
            api.Relogio.Agora = inicio;
        }
    }

    [Theory] // F23-117: o segundo chega com o primeiro ainda gravando o link, ou a substituição, e espera por ele
    [InlineData("emissão")]
    [InlineData("substituição")]
    public async Task DoisAvisos_GravacoesSeCruzam_OSegundoEsperaESoODeleAbre(string onde)
    {
        var c = await CenarioAsync();

        await using var pausa = await PausaAntesDoCommit.CriarAsync(api, db => db.ChangeTracker.Entries<AcessoPortal>()
            .Any(e => e.State == (onde == "emissão" ? EntityState.Added : EntityState.Modified)));
        var (primeiro, segundo) = await pausa.CorrerAsync(
            http => AvisarAsync(http, c, "Primeira"), http => AvisarAsync(http, c, "Segunda"));

        primeiro.Status.Should().Be(HttpStatusCode.Created);
        segundo.Status.Should().Be(HttpStatusCode.Created);
        string Do(string texto) => SegredoDe(api.Emails.Para(c.Email).Single(m => m.Texto.Contains(texto)));
        await SoAbreAsync(c, Do("Segunda"), Do("Primeira"));
    }

    [Fact] // F23-117, com seis de uma vez
    public async Task SeisAvisos_AoMesmoTempo_SoAbreUm()
    {
        var c = await CenarioAsync();
        var antes = api.Emails.Para(c.Email).Count;
        using var http = api.NovoHttp();

        var respostas = await Task.WhenAll(Enumerable.Range(1, 6).Select(n => AvisarAsync(http, c, $"Mensagem {n}")));

        respostas.Should().OnlyContain(r => r.Status == HttpStatusCode.Created);
        var segredos = api.Emails.Para(c.Email).Skip(antes).Select(SegredoDe).ToList();
        segredos.Should().HaveCount(6);
        var abrem = new List<string>();
        foreach (var segredo in segredos)
        {
            if (await AbreAsync(segredo) == HttpStatusCode.OK)
                abrem.Add(segredo);
        }

        await SoAbreAsync(c, abrem.Should().ContainSingle().Subject, [.. segredos.Except(abrem)]);
        (await LinksAsync(api, c.Equipe, c.Solicitacao))[^1].TokenHash.Should().Be(AcessoPortal.HashDoToken(abrem[0]));
    }

    [Fact] // F23-117 com o link à mão: gerado durante o envio de um aviso, é o mais recente e fica
    public async Task GerarLinkDuranteOEnvioDoAviso_FicaODaEquipe()
    {
        var c = await CenarioAsync();
        await using var envio = await EnvioControlado.CriarAsync(api, parar: true);
        using var http = envio.NovoHttp();
        var aviso = AvisarAsync(http, c, "Pode mandar a logo?");
        var email = await envio.ProximaAsync();

        var (segredo, _) = await LinkAsync(api, c.Equipe, c.Solicitacao, c.Contato);
        email.Soltar();
        (await aviso).Status.Should().Be(HttpStatusCode.Created);

        (await AbreAsync(segredo)).Should().Be(HttpStatusCode.OK);
        (await AbreAsync(SegredoDe(email.Mensagem))).Should().Be(HttpStatusCode.Unauthorized);
        (await VerAsync(c, c.Sessao)).Should().Be(HttpStatusCode.Unauthorized, "gerar outro à mão corta na hora");
    }

    // ---- o envio falha --------------------------------------------------------------------------------------------------

    [Theory] // F23-118: recusado, o link novo é descartado; sem saber se saiu, o novo também abre
    [InlineData("recusa", false)]
    [InlineData("erro do provedor", true)]
    [InlineData("tempo esgotado", true)]
    public async Task EnvioFalha_LinkAnteriorAbreAteUmAvisoSair(string falha, bool novoAbre)
    {
        var c = await CenarioAsync();
        await using var envio = await EnvioControlado.CriarAsync(api);
        envio.Erro = falha switch
        {
            "recusa" => new EmailRecusadoException("Recusado.", HttpStatusCode.UnprocessableEntity),
            "erro do provedor" => new HttpRequestException("Fora do ar.", null, HttpStatusCode.ServiceUnavailable),
            _ => new TimeoutException("Sem resposta."),
        };
        using (var http = envio.NovoHttp())
            (await AvisarAsync(http, c, "Pode mandar a logo?")).Status.Should().Be(HttpStatusCode.Created);

        var falhada = SegredoDe(envio.Falhadas.Should().ContainSingle().Subject);
        (await AbreAsync(c.Segredo)).Should().Be(HttpStatusCode.OK);
        (await VerAsync(c, c.Sessao)).Should().Be(HttpStatusCode.OK);
        (await AbreAsync(falhada)).Should().Be(novoAbre ? HttpStatusCode.OK : HttpStatusCode.Unauthorized);

        // A outbox repete o aviso, agora com o envio de volta: só o link que saiu abre.
        envio.Erro = null;
        var pendente = (await AvisosPendentesAsync(c)).Should().ContainSingle("a falha volta o aviso à outbox").Subject;
        (await envio.Servicos.GetRequiredService<ProcessadorOutbox>().ProcessarAsync([pendente])).Should().Be(1);
        await SoAbreAsync(c, UltimoSegredo(c.Email), falhada);
    }
}
