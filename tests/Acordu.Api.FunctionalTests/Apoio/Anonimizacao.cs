using System.Net;
using System.Text.Json;
using Acordu.Api.Operacao;
using Acordu.Domain.Entities;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Seguranca;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;

namespace Acordu.Api.FunctionalTests.Apoio;

/// <summary>A anonimização de um contato pela rota (F22b) e o que os testes dela conferem no banco e no log.</summary>
internal static class Anonimizacao
{
    public const string Rotulo = "Contato removido 1";

    public static string Rota(Guid cliente, Guid contato) => $"/api/v1/clientes/{cliente}/contatos/{contato}/anonimizacao";

    public static async Task<JsonElement> AnonimizarAsync(Equipe equipe, Guid cliente, Guid contato)
    {
        var resposta = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, Rota(cliente, contato));
        resposta.GetProperty("anonimizadoEm").ValueKind.Should().Be(JsonValueKind.String);
        return resposta;
    }

    public static Task<HttpResponseMessage> PedirAsync(HttpClient http, string token, Guid cliente, Guid contato) =>
        EnviarAsync(http, HttpMethod.Post, Rota(cliente, contato), token);

    public static async Task<HttpResponseMessage> EnviarAsync(HttpClient http, HttpMethod metodo, string rota, string token, object? corpo = null)
    {
        using var pedido = new HttpRequestMessage(metodo, new Uri(rota, UriKind.Relative));
        pedido.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        if (corpo is not null)
            pedido.Content = System.Net.Http.Json.JsonContent.Create(corpo);
        return await http.SendAsync(pedido);
    }

    /// <summary>
    /// Tudo o que a anonimização pode tocar na empresa e nas contas dadas, com a versão de cada linha: igual antes e depois, nada
    /// foi gravado, nem de volta com o mesmo valor.
    /// </summary>
    public static Task<string> FotoAsync(ApiFixture api, Guid tenantId, params Guid[] contas) => FotoAsync(api, null, tenantId, contas);

    /// <param name="conexao">De uma cópia do banco; nula, o dos testes.</param>
    public static async Task<string> FotoAsync(ApiFixture api, string? conexao, Guid tenantId, params Guid[] contas)
    {
        await using var db = api.DaEquipe(tenantId, conexao);
        return string.Join('\n', await db.Database.SqlQuery<string>($"""
            SELECT linha AS "Value" FROM (
                SELECT 'cliente ' || to_jsonb(t)::text || t.xmin::text AS linha FROM clientes t WHERE tenant_id = {tenantId}
                UNION ALL SELECT 'contato ' || to_jsonb(t)::text || t.xmin::text FROM contatos t JOIN clientes c ON c.id = t.cliente_id WHERE c.tenant_id = {tenantId}
                UNION ALL SELECT 'convite ' || to_jsonb(t)::text || t.xmin::text FROM convites_portal t WHERE tenant_id = {tenantId}
                UNION ALL SELECT 'link ' || to_jsonb(t)::text || t.xmin::text FROM acessos_portal t WHERE tenant_id = {tenantId}
                UNION ALL SELECT 'vinculo ' || to_jsonb(t)::text || t.xmin::text FROM vinculos t WHERE tenant_id = {tenantId}
                UNION ALL SELECT 'solicitacao ' || to_jsonb(t)::text || t.xmin::text FROM solicitacoes t WHERE tenant_id = {tenantId}
                UNION ALL SELECT 'trilha ' || to_jsonb(t)::text || t.xmin::text FROM auditoria t WHERE tenant_id = {tenantId}
                UNION ALL SELECT 'outbox ' || to_jsonb(t)::text || t.xmin::text FROM outbox_mensagens t WHERE tenant_id = {tenantId}
                UNION ALL SELECT 'conta ' || to_jsonb(t)::text || t.xmin::text FROM usuarios t WHERE id = ANY({contas})
                UNION ALL SELECT 'sessao ' || to_jsonb(t)::text || t.xmin::text FROM sessoes_conta t WHERE usuario_id = ANY({contas})
                UNION ALL SELECT 'refresh ' || to_jsonb(t)::text || t.xmin::text FROM refresh_tokens t WHERE usuario_id = ANY({contas})
                UNION ALL SELECT 'token ' || to_jsonb(t)::text || t.xmin::text FROM tokens_conta t WHERE usuario_id = ANY({contas})
                UNION ALL SELECT 'troca ' || to_jsonb(t)::text || t.xmin::text FROM trocas_email t WHERE usuario_id = ANY({contas})
                UNION ALL SELECT 'codigo ' || to_jsonb(t)::text || t.xmin::text FROM codigos_recuperacao t WHERE usuario_id = ANY({contas})
                UNION ALL SELECT 'fator ' || to_jsonb(t)::text || t.xmin::text FROM segundos_fatores t WHERE usuario_id = ANY({contas})
                UNION ALL SELECT 'claim ' || to_jsonb(t)::text || t.xmin::text FROM usuario_claims t WHERE user_id = ANY({contas})
                UNION ALL SELECT 'login ' || to_jsonb(t)::text || t.xmin::text FROM usuario_logins t WHERE user_id = ANY({contas})
                UNION ALL SELECT 'identity ' || to_jsonb(t)::text || t.xmin::text FROM usuario_tokens t WHERE user_id = ANY({contas})
            ) x ORDER BY linha
            """).ToListAsync());
    }

    /// <summary>As linhas da conta (só ela e as tabelas dela) numa <see cref="FotoAsync(ApiFixture, Guid, Guid[])"/> sem empresa.</summary>
    public static Task<string> FotoDaContaAsync(ApiFixture api, Guid conta, string? conexao = null) =>
        FotoAsync(api, conexao, Guid.NewGuid(), conta);

    /// <summary>
    /// Liga a conta a tudo o que é dela e a cadeia normal não cria: segundo fator com códigos, link de redefinição, pedido de troca
    /// de e-mail e as tabelas do Identity.
    /// </summary>
    public static async Task EncherContaAsync(ApiFixture api, Guid conta)
    {
        var agora = api.Relogio.Agora.ToUniversalTime();
        await using var db = api.DaEquipe(Guid.NewGuid());
        var fator = SegundoFator.Novo(conta);
        fator.PedirAtivacao([1, 2, 3], agora);
        fator.Ligar(agora, passo: 0);
        db.Add(fator);
        db.Add(TokenConta.Emitir(conta, FinalidadeTokenConta.RedefinicaoSenha, agora, TimeSpan.FromHours(1)).Item1);
        db.AddRange(CodigoRecuperacao.Gerar(conta, agora).Item1);
        db.Add(TrocaEmail.Pedir(conta, $"novo-{Guid.NewGuid():N}@bomgrao.com.br", true, true, agora).Item1);
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlAsync($"INSERT INTO usuario_claims (user_id, claim_type, claim_value) VALUES ({conta}, 'x', 'y')");
        await db.Database.ExecuteSqlAsync($"INSERT INTO usuario_tokens (user_id, login_provider, name, value) VALUES ({conta}, 'x', 'y', 'z')");
        await db.Database.ExecuteSqlAsync($"INSERT INTO usuario_logins (user_id, login_provider, provider_key) VALUES ({conta}, 'x', {conta.ToString()})");
    }

    public static async Task<int> TrilhasAsync(Equipe equipe) =>
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auditoria?acao=contato.anonimizacao")).GetProperty("total").GetInt32();

    public static async Task<Contato> ContatoAsync(ApiFixture api, Equipe equipe, Guid cliente, Guid contato)
    {
        await using var db = api.DaEquipe(equipe.TenantId);
        return (await db.Clientes.AsNoTracking().SingleAsync(c => c.Id == cliente)).Contatos.Single(c => c.Id == contato);
    }

    /// <summary>
    /// Outra Api sobre o mesmo banco em que <paramref name="acao"/> roda uma vez, no primeiro <c>SaveChanges</c> que atenda a
    /// <paramref name="quando"/>: depois de o caso de uso ler e decidir, e antes de gravar.
    /// </summary>
    public static async Task<(WebApplication App, LogsCapturados Logs)> ApiQueParaAoGravarAsync(
        ApiFixture api, Func<DbContext, bool> quando, Func<DbContext, Task> acao)
    {
        var logs = new LogsCapturados(LogLevel.Debug);
        var aoGravar = new AoGravar(quando, acao);
        var app = await api.NovaApiAsync(
            new Dictionary<string, string?> { ["Logs:Formato"] = "json" },
            servicos: s =>
            {
                s.AddSingleton<ILoggerProvider>(logs);
                s.ConfigureDbContext<AcorduDbContext>((_, opcoes) => opcoes.AddInterceptors(aoGravar));
            });
        logs.Formatador = app.Services.GetServices<ConsoleFormatter>().OfType<FormatadorLogJson>().Single();
        return (app, logs);
    }

    /// <summary>As linhas de log da anonimização, só a mensagem.</summary>
    public static List<string> Linhas(LogsCapturados logs) =>
        [.. logs.Linhas.Where(l => l.GetProperty("eventId").GetInt32() == 700).Select(l => l.GetProperty("message").GetString()!)];

    public static bool GravaContato(DbContext db) => db.ChangeTracker.Entries<Contato>().Any(e => e.State == EntityState.Modified);

    private sealed class AoGravar(Func<DbContext, bool> quando, Func<DbContext, Task> acao) : SaveChangesInterceptor
    {
        private int _rodou;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (quando(eventData.Context!) && Interlocked.Exchange(ref _rodou, 1) == 0)
                await acao(eventData.Context!);
            return result;
        }
    }
}
