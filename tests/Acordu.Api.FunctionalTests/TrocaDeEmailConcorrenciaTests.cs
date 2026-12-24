using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Application.Auditoria;
using Acordu.Application.Autenticacao;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Persistence.Auditoria;
using Acordu.Infrastructure.Seguranca;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// F20-14, F20-15 e F20-16 (F20d, rodada 1 da revisão): as corridas da troca de e-mail. Uma Api à parte grava a ação em
/// teste com um interceptor que, logo antes do <c>SaveChanges</c> dela, faz a outra ação na Api principal até o commit; a
/// ação em teste perde a corrida e não grava por cima do que a outra gravou. Nos dois pedidos ao mesmo tempo, o outro pedido
/// faz commit antes da trava da conta do pedido em teste (rodada 5 da revisão).
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class TrocaDeEmailConcorrenciaTests(ApiFixture api)
{
    private const string Pedido = "/api/v1/auth/conta/email";
    private const string Cancelamento = "/api/v1/auth/conta/email/cancelamento";
    private const string Confirmacao = "/api/v1/auth/conta/email/confirmacao";
    private const string NaoFuiEu = "/api/v1/auth/conta/email/nao-fui-eu";
    private const string Erros = "https://acordu.app.br/erros/";

    [Fact] // F20-14 e F20-16 (o "não fui eu" gravou entre a leitura e a gravação da confirmação)
    public async Task Confirmacao_NaoFuiEuGravadoNoMeio_RecusaComoLinkInvalidoEOEmailNaoMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var novo = NovoEmail();
        await PedirAsync(equipe.Dono, novo);
        var confirmacao = api.Emails.TokenDe(novo, MensagensDeConta.CategoriaTrocaEmailConfirmacao);
        var naoFuiEu = api.Emails.TokenDe(equipe.EmailDono, MensagensDeConta.CategoriaTrocaEmailPedido);
        var outra = new OutraAcaoNoMeio(
            e => e.Entity.Fim == FinsTrocaEmail.Confirmada,
            () => EsperarAsync(HttpStatusCode.NoContent, NaoFuiEu, null, new { token = naoFuiEu }));
        await using var app = await ApiComAsync(outra);

        var (status, tipo) = await PostarEmAsync(app, Confirmacao, null, new { token = confirmacao });

        outra.Feita.Should().BeTrue("o \"não fui eu\" gravou no meio da confirmação");
        status.Should().Be(HttpStatusCode.Unauthorized);
        tipo.Should().Be(Erros + "nao-autenticado");
        (await StatusLoginAsync(equipe.EmailDono)).Should().Be(HttpStatusCode.OK, "o e-mail continua o atual");
        (await StatusLoginAsync(novo)).Should().Be(HttpStatusCode.Unauthorized);
        (await FimDoPedidoAsync(equipe.TenantId, novo)).Should().Be(FinsTrocaEmail.Cancelada);
        api.Emails.Para(equipe.EmailDono).Should().NotContain(m => m.Categoria == MensagensDeConta.CategoriaTrocaEmailConfirmada);
        (await TrilhaAsync(equipe.TenantId, AcoesAuditoria.ContaEmailConfirmacao, novo)).Should().Be(0);
    }

    [Fact] // F20-14 (a confirmação gravou entre a leitura e a gravação do "não fui eu")
    public async Task NaoFuiEu_ConfirmacaoGravadaNoMeio_401EOPedidoContinuaConfirmado()
    {
        var equipe = await Equipe.CriarAsync(api);
        var novo = NovoEmail();
        await PedirAsync(equipe.Dono, novo);
        var confirmacao = api.Emails.TokenDe(novo, MensagensDeConta.CategoriaTrocaEmailConfirmacao);
        var naoFuiEu = api.Emails.TokenDe(equipe.EmailDono, MensagensDeConta.CategoriaTrocaEmailPedido);
        var outra = new OutraAcaoNoMeio(
            e => e.Entity.Fim == FinsTrocaEmail.Cancelada,
            () => EsperarAsync(HttpStatusCode.NoContent, Confirmacao, null, new { token = confirmacao }));
        await using var app = await ApiComAsync(outra);

        var (status, tipo) = await PostarEmAsync(app, NaoFuiEu, null, new { token = naoFuiEu });

        outra.Feita.Should().BeTrue();
        status.Should().Be(HttpStatusCode.Unauthorized, "o pedido já foi confirmado");
        tipo.Should().Be(Erros + "nao-autenticado");
        (await FimDoPedidoAsync(equipe.TenantId, novo)).Should().Be(FinsTrocaEmail.Confirmada, "o fim gravado antes fica");
        (await StatusLoginAsync(novo)).Should().Be(HttpStatusCode.OK);
        (await TrilhaAsync(equipe.TenantId, AcoesAuditoria.ContaEmailCancelamento, novo)).Should().Be(0);
    }

    [Fact] // F20-14 (a confirmação gravou entre a leitura e a gravação do cancelamento em Minha conta)
    public async Task Cancelamento_ConfirmacaoGravadaNoMeio_404SemTrocaPendente()
    {
        var equipe = await Equipe.CriarAsync(api);
        var novo = NovoEmail();
        await PedirAsync(equipe.Dono, novo);
        var confirmacao = api.Emails.TokenDe(novo, MensagensDeConta.CategoriaTrocaEmailConfirmacao);
        var outra = new OutraAcaoNoMeio(
            e => e.Entity.Fim == FinsTrocaEmail.Cancelada,
            () => EsperarAsync(HttpStatusCode.NoContent, Confirmacao, null, new { token = confirmacao }));
        await using var app = await ApiComAsync(outra);

        var (status, tipo) = await PostarEmAsync(app, Cancelamento, equipe.Dono, null);

        outra.Feita.Should().BeTrue();
        status.Should().Be(HttpStatusCode.NotFound);
        tipo.Should().Be(Erros + "nao-encontrado");
        (await FimDoPedidoAsync(equipe.TenantId, novo)).Should().Be(FinsTrocaEmail.Confirmada);
        (await StatusLoginAsync(novo)).Should().Be(HttpStatusCode.OK);
    }

    [Fact] // F20-15 (dois pedidos ao mesmo tempo, sem pendente antes: o segundo cai no índice da pendente)
    public async Task Pedido_OutroPedidoGravadoNoMeio_409SemGravarNemEnviar()
    {
        var equipe = await Equipe.CriarAsync(api);
        var vencedor = NovoEmail();
        var perdedor = NovoEmail();
        var outra = new OutroPedidoAntesDaTrava(
            () => EsperarAsync(HttpStatusCode.Accepted, Pedido, equipe.Dono, new { email = vencedor, senha = Equipe.Senha }));
        await using var app = await ApiComAsync(outra);

        var (status, tipo) = await PostarEmAsync(app, Pedido, equipe.Dono, new { email = perdedor, senha = Equipe.Senha });

        outra.Feita.Should().BeTrue();
        status.Should().Be(HttpStatusCode.Conflict);
        tipo.Should().Be(Erros + "conflito-versao");
        await SoOVencedorFicouAsync(equipe, vencedor, perdedor, pedidosNaTrilha: 1);
    }

    [Fact] // F20-15 (dois pedidos ao mesmo tempo com um pendente antes: os dois substituem o mesmo, o segundo perde na versão)
    public async Task Pedido_OutroPedidoSubstituiOAnteriorNoMeio_409SemGravarNemEnviar()
    {
        var equipe = await Equipe.CriarAsync(api);
        var anterior = NovoEmail();
        await PedirAsync(equipe.Dono, anterior);
        var vencedor = NovoEmail();
        var perdedor = NovoEmail();
        var outra = new OutroPedidoAntesDaTrava(
            () => EsperarAsync(HttpStatusCode.Accepted, Pedido, equipe.Dono, new { email = vencedor, senha = Equipe.Senha }));
        await using var app = await ApiComAsync(outra);

        var (status, tipo) = await PostarEmAsync(app, Pedido, equipe.Dono, new { email = perdedor, senha = Equipe.Senha });

        outra.Feita.Should().BeTrue();
        status.Should().Be(HttpStatusCode.Conflict);
        tipo.Should().Be(Erros + "conflito-versao");
        (await FimDoPedidoAsync(equipe.TenantId, anterior)).Should().Be(FinsTrocaEmail.Substituida);
        await SoOVencedorFicouAsync(equipe, vencedor, perdedor, pedidosNaTrilha: 2);
    }

    private static string NovoEmail() => $"corrida-{Guid.NewGuid():N}@exemplo.com";

    private async Task<WebApplication> ApiComAsync(IInterceptor outra) =>
        await api.NovaApiAsync(
            new Dictionary<string, string?>(),
            servicos: s => s.ConfigureDbContext<AcorduDbContext>((_, opcoes) => opcoes.AddInterceptors(outra)));

    private async Task SoOVencedorFicouAsync(Equipe equipe, string vencedor, string perdedor, int pedidosNaTrilha)
    {
        api.Emails.Para(perdedor).Should().BeEmpty("o perdedor não envia nada");
        api.Emails.Para(vencedor).Should().ContainSingle(m => m.Categoria == MensagensDeConta.CategoriaTrocaEmailConfirmacao);
        api.Emails.Para(equipe.EmailDono).Where(m => m.Categoria == MensagensDeConta.CategoriaTrocaEmailPedido)
            .Should().HaveCount(pedidosNaTrilha, "um aviso por pedido gravado");
        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.Set<TrocaEmail>().AsNoTracking().AnyAsync(t => t.EmailNovo == perdedor))
            .Should().BeFalse("o perdedor não gravou o pedido");
        var vencedorNoBanco = await db.Set<TrocaEmail>().AsNoTracking().SingleAsync(t => t.EmailNovo == vencedor);
        vencedorNoBanco.TerminadaEm.Should().BeNull("o vencedor é o pendente");
        (await db.Set<RegistroAuditoria>().IgnoreQueryFilters().AsNoTracking()
            .CountAsync(r => r.Acao == AcoesAuditoria.ContaEmailPedido && r.UsuarioId == vencedorNoBanco.UsuarioId))
            .Should().Be(pedidosNaTrilha);
    }

    private async Task<string?> FimDoPedidoAsync(Guid tenantId, string emailNovo)
    {
        await using var db = api.DaEquipe(tenantId);
        return await db.Set<TrocaEmail>().AsNoTracking().Where(t => t.EmailNovo == emailNovo).Select(t => t.Fim).SingleAsync();
    }

    private async Task<int> TrilhaAsync(Guid tenantId, string acao, string emailNovo)
    {
        await using var db = api.DaEquipe(tenantId);
        var usuario = await db.Set<TrocaEmail>().AsNoTracking()
            .Where(t => t.EmailNovo == emailNovo).Select(t => t.UsuarioId).SingleAsync();
        return await db.Set<RegistroAuditoria>().IgnoreQueryFilters().AsNoTracking()
            .CountAsync(r => r.Acao == acao && r.UsuarioId == usuario);
    }

    private async Task PedirAsync(string token, string email) =>
        await EsperarAsync(HttpStatusCode.Accepted, Pedido, token, new { email, senha = Equipe.Senha });

    private async Task EsperarAsync(HttpStatusCode esperado, string rota, string? token, object? corpo)
    {
        using var http = api.NovoHttp();
        using var resposta = await http.SendAsync(Requisicao(rota, token, corpo));
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(esperado, "corpo: {0}", texto);
    }

    private async Task<HttpStatusCode> StatusLoginAsync(string email)
    {
        using var http = api.NovoHttp();
        using var resposta = await http.SendAsync(
            Requisicao("/api/v1/auth/login", null, new { email, senha = Equipe.Senha }));
        return resposta.StatusCode;
    }

    private static async Task<(HttpStatusCode Status, string? Tipo)> PostarEmAsync(
        WebApplication app, string rota, string? token, object? corpo)
    {
        using var http = app.GetTestClient();
        using var resposta = await http.SendAsync(Requisicao(rota, token, corpo));
        var texto = await resposta.Content.ReadAsStringAsync();
        var tipo = string.IsNullOrEmpty(texto) ? null : JsonDocument.Parse(texto).RootElement.GetProperty("type").GetString();
        return (resposta.StatusCode, tipo);
    }

    private static HttpRequestMessage Requisicao(string rota, string? token, object? corpo)
    {
        var requisicao = new HttpRequestMessage(HttpMethod.Post, new Uri(rota, UriKind.Relative));
        if (corpo is not null)
            requisicao.Content = JsonContent.Create(corpo);
        if (token is not null)
            requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return requisicao;
    }

    /// <summary>
    /// No primeiro <c>SELECT … FOR UPDATE</c> dentro de uma transação (a trava da conta do pedido em teste, que já leu o
    /// anterior), faz o outro pedido inteiro, até o commit, uma vez só (rodada 5: com a trava, o outro pedido disparado
    /// depois dela esperaria o pedido em teste, que o espera). Limite de 30 s para não travar a suíte.
    /// </summary>
    private sealed class OutroPedidoAntesDaTrava(Func<Task> acao) : DbCommandInterceptor
    {
        public bool Feita { get; private set; }

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            System.Data.Common.DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (!Feita && command.Transaction is not null && command.CommandText.Contains("FOR UPDATE", StringComparison.Ordinal))
            {
                Feita = true;
                await Task.Run(acao, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            }

            return result;
        }
    }

    /// <summary>
    /// Logo antes do primeiro <c>SaveChanges</c> que leva um pedido de troca no estado dado, faz a outra ação (na Api
    /// principal, até o commit), uma vez só.
    /// </summary>
    private sealed class OutraAcaoNoMeio(
        Func<Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<TrocaEmail>, bool> quando, Func<Task> acao)
        : SaveChangesInterceptor
    {
        public bool Feita { get; private set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (!Feita && eventData.Context?.ChangeTracker.Entries<TrocaEmail>()
                .Any(e => e.State is EntityState.Added or EntityState.Modified && quando(e)) == true)
            {
                Feita = true;
                await acao();
            }

            return result;
        }
    }
}
