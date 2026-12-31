using System.Data.Common;
using System.Net;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Application.Abstractions;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Persistence.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;
using static Acordu.Api.FunctionalTests.Apoio.TrocaDeContato;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F23, F23b (F23-117, F23-118; design §1.4): o acerto dos links depois do envio falha no banco. A segunda tentativa
/// roda numa transação limpa e, se também falhar, não atrapalha o resto da mensagem nem repete o e-mail.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class LinkSubstituidoFalhaNoBancoTests(ApiFixture api)
{
    private const string Texto = "Pode mandar a logo?";

    private sealed record Cenario(Equipe Equipe, string Email, Guid Solicitacao, string Segredo);

    private async Task<Cenario> CenarioAsync()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var (contato, email) = await ContatoAsync(equipe, cliente, "Carlos Prado");
        var solicitacao = await SolicitacaoDeAsync(equipe, cliente, contato);
        await ComentarAsync(equipe, solicitacao, "Recebido");
        return new Cenario(equipe, email, solicitacao, SegredoDe(api.Emails.Para(email)[^1]));
    }

    private Task<EnvioControlado> ApiAsync(ErroNoBanco erro) => EnvioControlado.CriarAsync(
        api, servicos: s => s.ConfigureDbContext<AcorduDbContext>((_, opcoes) => opcoes.AddInterceptors(erro)));

    private static async Task AvisarAsync(EnvioControlado envio, Cenario c)
    {
        using var http = envio.NovoHttp();
        (await PedirAsync(http, HttpMethod.Post, $"/api/v1/solicitacoes/{c.Solicitacao}/interacoes", c.Equipe.Dono,
            new { texto = Texto, visibilidade = "EXTERNA" })).Status.Should().Be(HttpStatusCode.Created);
    }

    private async Task<HttpStatusCode> AbreAsync(string segredo) => (await AbrirLinkAsync(api, segredo)).Status;

    private string SegredoDoAviso(Cenario c) =>
        SegredoDe(api.Emails.Para(c.Email).Should().ContainSingle(m => m.Texto.Contains(Texto), "o e-mail sai uma vez só").Subject);

    private async Task<List<MensagemOutbox>> PendentesAsync(Cenario c)
    {
        await using var db = api.DaEquipe(c.Equipe.TenantId);
        return await db.Set<MensagemOutbox>().AsNoTracking()
            .Where(m => m.TenantId == c.Equipe.TenantId && m.ProcessadaEm == null).ToListAsync();
    }

    /// <summary>As linhas do feed: quem as grava roda depois do aviso, no mesmo escopo da mensagem.</summary>
    private async Task<int> NoFeedAsync(Cenario c)
    {
        await using var db = api.DaEquipe(c.Equipe.TenantId);
        return await db.Database.SqlQuery<int>(
            $"SELECT count(*)::int AS \"Value\" FROM atividades WHERE tenant_id = {c.Equipe.TenantId}").SingleAsync();
    }

    [Theory]
    [InlineData(Onde.Trava)]
    [InlineData(Onde.Leitura)]
    [InlineData(Onde.Gravacao)]
    [InlineData(Onde.Conexao)]
    public async Task Substituicao_ErroNaPrimeiraTentativa_ASegundaSubstitui(Onde onde)
    {
        var c = await CenarioAsync();
        var feed = await NoFeedAsync(c);
        var erro = new ErroNoBanco(onde, vezes: 1);
        await using var envio = await ApiAsync(erro);

        await AvisarAsync(envio, c);

        erro.Lancados.Should().Be(1);
        (await AbreAsync(SegredoDoAviso(c))).Should().Be(HttpStatusCode.OK);
        (await AbreAsync(c.Segredo)).Should().Be(HttpStatusCode.Unauthorized);
        (await PendentesAsync(c)).Should().BeEmpty();
        (await NoFeedAsync(c)).Should().Be(feed + 1);
    }

    [Theory]
    [InlineData(Onde.Trava)]
    [InlineData(Onde.Leitura)]
    [InlineData(Onde.Gravacao)]
    [InlineData(Onde.Conexao)]
    public async Task Substituicao_ErroNasDuasTentativas_MensagemConcluiEOLinkAnteriorSegue(Onde onde)
    {
        var c = await CenarioAsync();
        var feed = await NoFeedAsync(c);
        var erro = new ErroNoBanco(onde, vezes: 2);
        await using var envio = await ApiAsync(erro);

        await AvisarAsync(envio, c);

        erro.Lancados.Should().Be(2);
        (await PendentesAsync(c)).Should().BeEmpty("a falha do acerto não devolve a mensagem à outbox");
        (await NoFeedAsync(c)).Should().Be(feed + 1, "os manipuladores seguintes gravam");
        var doAviso = SegredoDoAviso(c);
        (await AbreAsync(doAviso)).Should().Be(HttpStatusCode.OK);
        (await AbreAsync(c.Segredo)).Should().Be(HttpStatusCode.OK, "nada do acerto que falhou foi gravado");

        // O aviso seguinte acerta o que sobrou.
        await ComentarAsync(c.Equipe, c.Solicitacao, "Conseguiu?");
        (await AbreAsync(doAviso)).Should().Be(HttpStatusCode.Unauthorized);
        (await AbreAsync(c.Segredo)).Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(Onde.Trava, 1)]
    [InlineData(Onde.Trava, 2)]
    [InlineData(Onde.Leitura, 1)]
    [InlineData(Onde.Leitura, 2)]
    [InlineData(Onde.Gravacao, 1)]
    [InlineData(Onde.Gravacao, 2)]
    [InlineData(Onde.Conexao, 1)]
    [InlineData(Onde.Conexao, 2)]
    public async Task Descarte_ErroNoBanco_AOutboxRepetePelaRecusa(Onde onde, int vezes)
    {
        var c = await CenarioAsync();
        var feed = await NoFeedAsync(c);
        var erro = new ErroNoBanco(onde, vezes);
        await using var envio = await ApiAsync(erro);
        envio.Erro = new EmailRecusadoException("Recusado.", HttpStatusCode.UnprocessableEntity);

        await AvisarAsync(envio, c);

        erro.Lancados.Should().Be(vezes);
        var pendente = (await PendentesAsync(c)).Should().ContainSingle().Subject;
        pendente.Erro.Should().StartWith(nameof(EmailRecusadoException), "a repetição é da recusa, e não do acerto");
        pendente.Tentativas.Should().Be(1);
        var recusado = SegredoDe(envio.Falhadas.Should().ContainSingle().Subject);
        (await AbreAsync(c.Segredo)).Should().Be(HttpStatusCode.OK);
        (await AbreAsync(recusado)).Should().Be(vezes == 1 ? HttpStatusCode.Unauthorized : HttpStatusCode.OK);

        envio.Erro = null;
        (await envio.Servicos.GetRequiredService<ProcessadorOutbox>().ProcessarAsync([pendente.Id])).Should().Be(1);

        (await PendentesAsync(c)).Should().BeEmpty();
        (await AbreAsync(SegredoDoAviso(c))).Should().Be(HttpStatusCode.OK);
        (await AbreAsync(c.Segredo)).Should().Be(HttpStatusCode.Unauthorized);
        (await AbreAsync(recusado)).Should().Be(HttpStatusCode.Unauthorized);
        (await NoFeedAsync(c)).Should().Be(feed + 1);
    }

    /// <summary>O comando do acerto que falha.</summary>
    public enum Onde
    {
        Trava,
        Leitura,
        Gravacao,

        /// <summary>A trava, com a conexão derrubada pelo servidor.</summary>
        Conexao,
    }

    /// <summary>
    /// Troca as primeiras execuções do comando, no acerto, por outra que falha no próprio Postgres: a transação fica abortada,
    /// ou a conexão cai, como num deadlock, num tempo esgotado ou numa queda de verdade.
    /// </summary>
    private sealed class ErroNoBanco(Onde onde, int vezes) : DbCommandInterceptor
    {
        // A primeira trava é a da emissão do link, antes do envio.
        private int _antesDoAcerto = onde is Onde.Trava or Onde.Conexao ? 1 : 0;

        public int Lancados { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (EDoAcerto(command.CommandText) && _antesDoAcerto-- <= 0 && Lancados < vezes)
            {
                Lancados++;
                command.Parameters.Clear();
                command.CommandText = onde == Onde.Conexao ? "SELECT pg_terminate_backend(pg_backend_pid())" : "SELECT 1 / 0";
            }

            return ValueTask.FromResult(result);
        }

        private bool EDoAcerto(string sql) => onde switch
        {
            Onde.Leitura => sql.Contains("FROM acessos_portal", StringComparison.Ordinal)
                && sql.Contains("revogado_em IS NULL", StringComparison.Ordinal),
            Onde.Gravacao => sql.Contains("UPDATE acessos_portal", StringComparison.Ordinal),
            _ => sql.Contains("FOR NO KEY UPDATE", StringComparison.Ordinal),
        };
    }
}
