using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Application.Autenticacao;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Seguranca;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// F20-75 e F20-16 (F20d, rodada 3 da revisão): a troca ou a redefinição da senha e a confirmação da troca de e-mail ao
/// mesmo tempo, sem 40P01. Uma Api à parte faz a ação em teste com um interceptor que, logo antes do <c>UPDATE
/// trocas_email</c> dela (já com a conta travada), dispara a outra ação na Api principal e espera, pelo
/// <c>pg_blocking_pids</c>, que a outra fique presa numa trava da ação em teste; só então a ação em teste segue. Sem a ordem
/// única de travas (<c>TravaDaConta</c>), as duas primeiras dão impasse (uma das duas responde 500) e nas duas últimas a
/// outra ação não espera a conta.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed partial class TravaDaContaTests(ApiFixture api)
{
    private const string Confirmacao = "/api/v1/auth/conta/email/confirmacao";
    private const string TrocaDeSenha = "/api/v1/auth/conta/senha";
    private const string Redefinicao = "/api/v1/auth/senha/redefinir";
    private const string PedidoDeTroca = "/api/v1/auth/conta/email";
    private const string SenhaNova = "uma-senha-nova-comprida";
    private const string SenhaDaVitima = "a-senha-da-vitima-comprida";
    private const string SenhaDoInvasor = "a-senha-do-invasor-comprida";
    private const string NaoAutenticado = "https://acordu.app.br/erros/nao-autenticado";

    [Fact] // F20-75 (a confirmação chega entre a trava da conta e o cancelamento do pedido na troca de senha)
    public async Task TrocaDeSenha_ConfirmacaoDaTrocaDeEmailNoMeio_SenhaMudaEAConfirmacaoRecusaComoLinkInvalido()
    {
        var (equipe, novo, confirmacao) = await ComTrocaPendenteAsync();
        var outra = new OutraAcaoEntreAsTravas(this, equipe.TenantId, () => PostarAsync(api.NovoHttp(), Confirmacao, null, new { token = confirmacao }));
        await using var app = await ApiComAsync(outra);

        var senha = await PostarAsync(app.GetTestClient(), TrocaDeSenha, equipe.Dono, new { senhaAtual = Equipe.Senha, senhaNova = SenhaNova });
        var confirmada = await outra.ResultadoAsync();

        outra.Esperou.Should().BeTrue("a confirmação espera a trava da conta");
        senha.Status.Should().Be(HttpStatusCode.NoContent, "corpo: {0}", senha.Corpo);
        confirmada.Status.Should().Be(HttpStatusCode.Unauthorized, "corpo: {0}", confirmada.Corpo);
        Tipo(confirmada.Corpo).Should().Be(NaoAutenticado);
        (await FimAsync(equipe.TenantId, novo)).Should().Be(FinsTrocaEmail.Cancelada);
        (await LoginAsync(equipe.EmailDono, SenhaNova)).Should().Be(HttpStatusCode.OK, "a senha mudou e o e-mail continua o atual");
        (await LoginAsync(novo, SenhaNova)).Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact] // F20-75 (a confirmação chega entre a trava da conta e o cancelamento do pedido na redefinição)
    public async Task RedefinicaoDeSenha_ConfirmacaoDaTrocaDeEmailNoMeio_SenhaMudaEAConfirmacaoRecusaComoLinkInvalido()
    {
        var (equipe, novo, confirmacao) = await ComTrocaPendenteAsync();
        var redefinicao = await LinkDeRedefinicaoAsync(equipe);
        var outra = new OutraAcaoEntreAsTravas(this, equipe.TenantId, () => PostarAsync(api.NovoHttp(), Confirmacao, null, new { token = confirmacao }));
        await using var app = await ApiComAsync(outra);

        var redefinida = await PostarAsync(app.GetTestClient(), Redefinicao, null, new { token = redefinicao, novaSenha = SenhaNova });
        var confirmada = await outra.ResultadoAsync();

        outra.Esperou.Should().BeTrue("a confirmação espera a trava da conta");
        redefinida.Status.Should().Be(HttpStatusCode.NoContent, "corpo: {0}", redefinida.Corpo);
        confirmada.Status.Should().Be(HttpStatusCode.Unauthorized, "corpo: {0}", confirmada.Corpo);
        Tipo(confirmada.Corpo).Should().Be(NaoAutenticado);
        (await FimAsync(equipe.TenantId, novo)).Should().Be(FinsTrocaEmail.Cancelada);
        (await LoginAsync(equipe.EmailDono, SenhaNova)).Should().Be(HttpStatusCode.OK);
        (await LoginAsync(novo, SenhaNova)).Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact] // F20-75 e F20-13 (a troca de senha chega entre a trava da conta e a gravação na confirmação)
    public async Task ConfirmacaoDaTrocaDeEmail_TrocaDeSenhaNoMeio_EmailMudaEASenhaMudaDepois()
    {
        var (equipe, novo, confirmacao) = await ComTrocaPendenteAsync();
        var outra = new OutraAcaoEntreAsTravas(
            this, equipe.TenantId,
            () => PostarAsync(api.NovoHttp(), TrocaDeSenha, equipe.Dono, new { senhaAtual = Equipe.Senha, senhaNova = SenhaNova }));
        await using var app = await ApiComAsync(outra);

        var confirmada = await PostarAsync(app.GetTestClient(), Confirmacao, null, new { token = confirmacao });
        var senha = await outra.ResultadoAsync();

        outra.Esperou.Should().BeTrue("a troca de senha espera a trava da conta");
        confirmada.Status.Should().Be(HttpStatusCode.NoContent, "corpo: {0}", confirmada.Corpo);
        senha.Status.Should().Be(HttpStatusCode.NoContent, "a troca de senha relê a conta depois da trava; corpo: {0}", senha.Corpo);
        (await FimAsync(equipe.TenantId, novo)).Should().Be(FinsTrocaEmail.Confirmada);
        (await LoginAsync(novo, SenhaNova)).Should().Be(HttpStatusCode.OK, "o e-mail e a senha novos");
        api.Emails.Para(novo).Should().Contain(m => m.Categoria == MensagensDeConta.CategoriaSenhaTrocada, "o aviso vai ao e-mail da conta");
    }

    [Fact] // F20-75 e premissa 1 (a redefinição chega entre a trava da conta e a gravação na confirmação)
    public async Task ConfirmacaoDaTrocaDeEmail_RedefinicaoDeSenhaNoMeio_EmailMudaEOLinkDeRedefinicaoNaoVale()
    {
        var (equipe, novo, confirmacao) = await ComTrocaPendenteAsync();
        var redefinicao = await LinkDeRedefinicaoAsync(equipe);
        var outra = new OutraAcaoEntreAsTravas(
            this, equipe.TenantId,
            () => PostarAsync(api.NovoHttp(), Redefinicao, null, new { token = redefinicao, novaSenha = SenhaNova }));
        await using var app = await ApiComAsync(outra);

        var confirmada = await PostarAsync(app.GetTestClient(), Confirmacao, null, new { token = confirmacao });
        var redefinida = await outra.ResultadoAsync();

        outra.Esperou.Should().BeTrue("a redefinição espera a trava da conta");
        confirmada.Status.Should().Be(HttpStatusCode.NoContent, "corpo: {0}", confirmada.Corpo);
        redefinida.Status.Should().Be(HttpStatusCode.Unauthorized, "o link foi ao e-mail antigo e a confirmação o revogou; corpo: {0}", redefinida.Corpo);
        Tipo(redefinida.Corpo).Should().Be(NaoAutenticado);
        (await FimAsync(equipe.TenantId, novo)).Should().Be(FinsTrocaEmail.Confirmada);
        (await LoginAsync(novo, Equipe.Senha)).Should().Be(HttpStatusCode.OK, "a senha não mudou");
    }

    [Fact] // F20-01 e F20-75 (rodada 4: a redefinição faz commit entre a conferência da senha atual e a trava da conta)
    public async Task TrocaDeSenha_RedefinicaoAntesDaTrava_RecusaComoSenhaAtualIncorretaEFicaASenhaDaRedefinicao()
    {
        var equipe = await Equipe.CriarAsync(api);
        var redefinicao = await LinkDeRedefinicaoAsync(equipe);
        var outra = new OutraAcaoAntesDaTrava(() => PostarAsync(api.NovoHttp(), Redefinicao, null, new { token = redefinicao, novaSenha = SenhaDaVitima }));
        await using var app = await ApiComAsync(outra);

        var senha = await PostarAsync(app.GetTestClient(), TrocaDeSenha, equipe.Dono, new { senhaAtual = Equipe.Senha, senhaNova = SenhaDoInvasor });
        var redefinida = await outra.ResultadoAsync();

        redefinida.Status.Should().Be(HttpStatusCode.NoContent, "corpo: {0}", redefinida.Corpo);
        senha.Status.Should().Be(HttpStatusCode.BadRequest, "a senha conferida já não é a da conta; corpo: {0}", senha.Corpo);
        senha.Corpo.Should().Contain(MensagensDaTrocaDeSenha.SenhaAtualIncorreta);
        (await UsuarioDoBancoAsync(equipe.EmailDono)).AccessFailedCount.Should().Be(0, "a corrida não é tentativa errada");
        (await LoginAsync(equipe.EmailDono, SenhaDaVitima)).Should().Be(HttpStatusCode.OK, "fica a senha da redefinição");
        (await LoginAsync(equipe.EmailDono, SenhaDoInvasor)).Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact] // F20-75 e F20-17 (rodada 5: a redefinição faz commit entre a conferência da senha do pedido e a trava da conta)
    public async Task PedidoDeTrocaDeEmail_RedefinicaoAntesDaTrava_RecusaComoSenhaIncorretaSemGravarNemEnviar()
    {
        var equipe = await Equipe.CriarAsync(api);
        var redefinicao = await LinkDeRedefinicaoAsync(equipe);
        var novo = $"invasor-{Guid.NewGuid():N}@exemplo.com";
        var outra = new OutraAcaoAntesDaTrava(() => PostarAsync(api.NovoHttp(), Redefinicao, null, new { token = redefinicao, novaSenha = SenhaDaVitima }));
        await using var app = await ApiComAsync(outra);

        var pedido = await PostarAsync(app.GetTestClient(), PedidoDeTroca, equipe.Dono, new { email = novo, senha = Equipe.Senha });
        var redefinida = await outra.ResultadoAsync();

        redefinida.Status.Should().Be(HttpStatusCode.NoContent, "corpo: {0}", redefinida.Corpo);
        pedido.Status.Should().Be(HttpStatusCode.BadRequest, "a senha conferida já não é a da conta; corpo: {0}", pedido.Corpo);
        pedido.Corpo.Should().Contain(MensagensDaTrocaDeEmail.SenhaIncorreta);
        api.Emails.Para(novo).Should().BeEmpty("o pedido recusado não envia nada ao endereço novo");
        api.Emails.Para(equipe.EmailDono).Should().NotContain(m => m.Categoria == MensagensDeConta.CategoriaTrocaEmailPedido);
        await using (var db = api.DaEquipe(equipe.TenantId))
            (await db.Set<TrocaEmail>().AsNoTracking().AnyAsync(t => t.EmailNovo == novo)).Should().BeFalse("nada em trocas_email");
        (await UsuarioDoBancoAsync(equipe.EmailDono)).AccessFailedCount.Should().Be(0, "a corrida não é tentativa errada");
        (await LoginAsync(equipe.EmailDono, SenhaDaVitima)).Should().Be(HttpStatusCode.OK, "fica a senha da redefinição");
    }

    [Fact] // F20-01 (rodada 4: outra troca de senha faz commit entre a conferência da senha atual e a trava da conta)
    public async Task TrocaDeSenha_OutraTrocaAntesDaTrava_RecusaComoSenhaAtualIncorretaEFicaASenhaDaPrimeira()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = new OutraAcaoAntesDaTrava(
            () => PostarAsync(api.NovoHttp(), TrocaDeSenha, equipe.Dono, new { senhaAtual = Equipe.Senha, senhaNova = SenhaDaVitima }));
        await using var app = await ApiComAsync(outra);

        var senha = await PostarAsync(app.GetTestClient(), TrocaDeSenha, equipe.Dono, new { senhaAtual = Equipe.Senha, senhaNova = SenhaDoInvasor });
        var primeira = await outra.ResultadoAsync();

        primeira.Status.Should().Be(HttpStatusCode.NoContent, "corpo: {0}", primeira.Corpo);
        senha.Status.Should().Be(HttpStatusCode.BadRequest, "corpo: {0}", senha.Corpo);
        senha.Corpo.Should().Contain(MensagensDaTrocaDeSenha.SenhaAtualIncorreta);
        (await UsuarioDoBancoAsync(equipe.EmailDono)).AccessFailedCount.Should().Be(0, "a corrida não é tentativa errada");
        (await LoginAsync(equipe.EmailDono, SenhaDaVitima)).Should().Be(HttpStatusCode.OK, "fica a senha da primeira troca");
        (await LoginAsync(equipe.EmailDono, SenhaDoInvasor)).Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact] // F20-02 e ADR 0020 (rodada 4: a renovação de outra sessão chega com a conta travada pela troca de senha)
    public async Task TrocaDeSenha_RenovacaoDeOutraSessaoNoMeio_RenovacaoEsperaARecusa()
    {
        var equipe = await Equipe.CriarAsync(api);
        var (_, refresh) = await EntrarAsync(equipe.EmailDono, Equipe.Senha);
        var outra = new OutraAcaoEntreAsTravas(
            this, equipe.TenantId, () => PostarAsync(api.NovoHttp(), "/api/v1/auth/refresh", null, null, refresh));
        await using var app = await ApiComAsync(outra);

        var senha = await PostarAsync(app.GetTestClient(), TrocaDeSenha, equipe.Dono, new { senhaAtual = Equipe.Senha, senhaNova = SenhaNova });
        var renovada = await outra.ResultadoAsync();

        outra.Esperou.Should().BeTrue("a renovação trava a conta antes de gravar o refresh e a sessão");
        senha.Status.Should().Be(HttpStatusCode.NoContent, "corpo: {0}", senha.Corpo);
        renovada.Status.Should().Be(HttpStatusCode.Unauthorized, "a sessão foi encerrada pela senha nova; corpo: {0}", renovada.Corpo);
    }

    [Fact] // F20-02 e F20-26 (rodada 4: a troca de empresa de outra sessão chega com a conta travada pela troca de senha)
    public async Task TrocaDeSenha_TrocaDeEmpresaDeOutraSessaoNoMeio_TrocaDeEmpresaEsperaERecusa()
    {
        var equipe = await Equipe.CriarAsync(api);
        var (acesso, refresh) = await EntrarAsync(equipe.EmailDono, Equipe.Senha);
        var outra = new OutraAcaoEntreAsTravas(
            this, equipe.TenantId,
            () => PostarAsync(api.NovoHttp(), "/api/v1/auth/tenant-ativo", acesso, new { tenantId = equipe.TenantId }, refresh));
        await using var app = await ApiComAsync(outra);

        var senha = await PostarAsync(app.GetTestClient(), TrocaDeSenha, equipe.Dono, new { senhaAtual = Equipe.Senha, senhaNova = SenhaNova });
        var trocada = await outra.ResultadoAsync();

        outra.Esperou.Should().BeTrue("a troca de empresa trava a conta antes de gravar o refresh e a sessão");
        senha.Status.Should().Be(HttpStatusCode.NoContent, "corpo: {0}", senha.Corpo);
        trocada.Status.Should().Be(HttpStatusCode.Forbidden, "a sessão foi encerrada pela senha nova; corpo: {0}", trocada.Corpo);
    }

    private async Task<(Equipe Equipe, string Novo, string Confirmacao)> ComTrocaPendenteAsync()
    {
        var equipe = await Equipe.CriarAsync(api);
        var novo = $"trava-{Guid.NewGuid():N}@exemplo.com";
        var pedido = await PostarAsync(api.NovoHttp(), "/api/v1/auth/conta/email", equipe.Dono, new { email = novo, senha = Equipe.Senha });
        pedido.Status.Should().Be(HttpStatusCode.Accepted, "corpo: {0}", pedido.Corpo);
        return (equipe, novo, api.Emails.TokenDe(novo, MensagensDeConta.CategoriaTrocaEmailConfirmacao));
    }

    private async Task<string> LinkDeRedefinicaoAsync(Equipe equipe)
    {
        var esqueci = await PostarAsync(api.NovoHttp(), "/api/v1/auth/senha/esqueci", null, new { email = equipe.EmailDono });
        esqueci.Status.Should().Be(HttpStatusCode.Accepted);
        return api.Emails.TokenDe(equipe.EmailDono, "redefinicao-senha");
    }

    private async Task<WebApplication> ApiComAsync(DbCommandInterceptor outra) =>
        await api.NovaApiAsync(
            new Dictionary<string, string?>(),
            servicos: s => s.ConfigureDbContext<AcorduDbContext>((_, opcoes) => opcoes.AddInterceptors(outra)));

    private async Task<string?> FimAsync(Guid tenantId, string emailNovo)
    {
        await using var db = api.DaEquipe(tenantId);
        return await db.Set<TrocaEmail>().AsNoTracking().Where(t => t.EmailNovo == emailNovo).Select(t => t.Fim).SingleAsync();
    }

    /// <summary>Outra sessão da conta: o access token e o refresh (valor do cookie) do login.</summary>
    private async Task<(string Acesso, string Refresh)> EntrarAsync(string email, string senha)
    {
        using var http = api.NovoHttp();
        using var login = await http.PostAsJsonAsync(new Uri("/api/v1/auth/login", UriKind.Relative), new { email, senha });
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        var acesso = JsonDocument.Parse(await login.Content.ReadAsStringAsync()).RootElement.GetProperty("accessToken").GetString()!;
        var refresh = login.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("acordu_refresh=", StringComparison.Ordinal))
            .Split(';')[0]["acordu_refresh=".Length..];
        return (acesso, refresh);
    }

    private async Task<Usuario> UsuarioDoBancoAsync(string email)
    {
        await using var db = api.DaEquipe(Guid.NewGuid());
        var normalizado = email.ToUpperInvariant();
        return await db.Set<Usuario>().AsNoTracking().SingleAsync(u => u.NormalizedEmail == normalizado);
    }

    private async Task<HttpStatusCode> LoginAsync(string email, string senha) =>
        (await PostarAsync(api.NovoHttp(), "/api/v1/auth/login", null, new { email, senha })).Status;

    /// <summary>Alguma conexão está presa numa trava que a conexão <paramref name="pid"/> segura.</summary>
    private async Task<bool> PresaEmAsync(Guid tenantId, int pid)
    {
        await using var db = api.DaEquipe(tenantId);
        return await db.Database
            .SqlQuery<bool>($"SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE {pid} = ANY(pg_blocking_pids(pid))) AS \"Value\"")
            .SingleAsync();
    }

    private static string? Tipo(string corpo) =>
        string.IsNullOrEmpty(corpo) ? null : JsonDocument.Parse(corpo).RootElement.GetProperty("type").GetString();

    private static async Task<(HttpStatusCode Status, string Corpo)> PostarAsync(
        HttpClient http, string rota, string? token, object? corpo, string? refresh = null)
    {
        using (http)
        {
            using var requisicao = new HttpRequestMessage(HttpMethod.Post, new Uri(rota, UriKind.Relative))
            {
                Content = corpo is null ? null : JsonContent.Create(corpo),
            };
            if (token is not null)
                requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (refresh is not null)
                requisicao.Headers.Add("Cookie", $"acordu_refresh={refresh}");
            using var resposta = await http.SendAsync(requisicao);
            return (resposta.StatusCode, await resposta.Content.ReadAsStringAsync());
        }
    }

    [GeneratedRegex(@"UPDATE trocas_email\b", RegexOptions.CultureInvariant)]
    private static partial Regex UpdateDoPedido();

    /// <summary>
    /// No primeiro <c>SELECT … FOR UPDATE</c> dentro de uma transação (a trava da conta, antes de ela valer), faz a outra ação
    /// inteira: sem nada travado ainda pela ação em teste, a outra termina e faz commit no meio da ação em teste, entre o que
    /// ela conferiu antes da transação e a trava.
    /// </summary>
    private sealed class OutraAcaoAntesDaTrava(Func<Task<(HttpStatusCode, string)>> acao) : DbCommandInterceptor
    {
        private Task<(HttpStatusCode, string)>? _outra;

        public Task<(HttpStatusCode Status, string Corpo)> ResultadoAsync() =>
            _outra ?? throw new InvalidOperationException("A ação em teste não chegou à trava da conta.");

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (_outra is null && command.Transaction is not null && command.CommandText.Contains("FOR UPDATE", StringComparison.Ordinal))
            {
                _outra = Task.Run(acao);
                await _outra.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            }

            return result;
        }
    }

    /// <summary>
    /// No primeiro <c>UPDATE trocas_email</c> dentro de uma transação, dispara a outra ação e espera que ela fique presa numa
    /// trava desta conexão (ou termine sem esperar, o que o teste reprova pelo <see cref="Esperou"/>). A espera é pela
    /// condição no Postgres, não por tempo: o laço só relê o <c>pg_blocking_pids</c>, com um limite para não travar a suíte.
    /// </summary>
    private sealed class OutraAcaoEntreAsTravas(
        TravaDaContaTests testes, Guid tenantId, Func<Task<(HttpStatusCode, string)>> acao) : DbCommandInterceptor
    {
        private Task<(HttpStatusCode, string)>? _outra;

        public bool Esperou { get; private set; }

        public Task<(HttpStatusCode Status, string Corpo)> ResultadoAsync() =>
            _outra ?? throw new InvalidOperationException("A ação em teste não chegou ao UPDATE trocas_email.");

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            await NoMeioAsync(command);
            return result;
        }

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            await NoMeioAsync(command);
            return result;
        }

        private async Task NoMeioAsync(DbCommand command)
        {
            if (_outra is not null || command.Transaction is null || !UpdateDoPedido().IsMatch(command.CommandText))
                return;
            var pid = ((NpgsqlConnection)command.Connection!).ProcessID;
            _outra = Task.Run(acao);
            var limite = DateTimeOffset.UtcNow.AddSeconds(30);
            while (!_outra.IsCompleted)
            {
                if (await testes.PresaEmAsync(tenantId, pid))
                {
                    Esperou = true;
                    return;
                }

                if (DateTimeOffset.UtcNow > limite)
                    throw new TimeoutException("A outra ação não ficou presa nem terminou.");
                await Task.Yield();
            }
        }
    }
}
