using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Application.Auditoria;
using Acordu.Application.Autenticacao;
using Acordu.Infrastructure.Persistence.Auditoria;
using Acordu.Infrastructure.Seguranca;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F20, F20-75 (F20d, decisão de 24/12): trocar a senha em Minha conta (na equipe ou no portal) ou redefini-la pelo
/// link do "esqueci minha senha" cancela a troca de e-mail pendente da conta, sem e-mail novo e sem ação nova na trilha.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class SenhaNovaCancelaTrocaDeEmailTests(ApiFixture api)
{
    private const string Conta = "/api/v1/auth/conta";
    private const string Senha = "/api/v1/auth/conta/senha";
    private const string Pedido = "/api/v1/auth/conta/email";
    private const string Cancelamento = "/api/v1/auth/conta/email/cancelamento";
    private const string Confirmacao = "/api/v1/auth/conta/email/confirmacao";
    private const string NaoFuiEu = "/api/v1/auth/conta/email/nao-fui-eu";
    private const string Erros = "https://acordu.app.br/erros/";
    private const string NovaSenha = "uma-senha-nova-comprida";

    [Fact] // F20-75 (troca de senha em Minha conta, na equipe)
    public async Task TrocaDeSenha_ComTrocaDeEmailPendente_CancelaATrocaSemEmailNemTrilhaNovos()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        var novo = NovoEmail();
        var daOutra = NovoEmail();
        await PedirAsync(equipe.Dono, novo, Equipe.Senha);
        await PedirAsync(outra.Dono, daOutra, Equipe.Senha);
        var antes = Caixas(equipe.EmailDono, novo);
        var usuario = await UsuarioAsync(equipe.Dono);
        var trilhaAntes = await AcoesNaTrilhaAsync(usuario);

        await EsperarAsync(HttpStatusCode.NoContent, Senha, equipe.Dono, new { senhaAtual = Equipe.Senha, senhaNova = NovaSenha });

        // A trilha logo depois da ação (as conferências abaixo entram e registram o login).
        var trilhaDepois = await AcoesNaTrilhaAsync(usuario);
        await TrocaCanceladaAsync(equipe.Dono, equipe.EmailDono, novo, NovaSenha);
        Caixas(equipe.EmailDono, novo).Should().BeEquivalentTo(
            [.. antes, (equipe.EmailDono, MensagensDeConta.CategoriaSenhaTrocada)], "só o aviso da senha trocada");
        trilhaDepois.Should().BeEquivalentTo(
            [.. trilhaAntes, AcoesAuditoria.ContaSenhaTroca], "só a da troca de senha, sem o cancelamento");
        await OutraContaContinuaPendenteAsync(outra.Dono, daOutra);
    }

    [Fact] // F20-75 (troca de senha em Minha conta, no portal: a pessoa da equipe que também é contato de outra empresa)
    public async Task TrocaDeSenha_PeloPortalComTrocaDeEmailPendente_CancelaATroca()
    {
        var equipe = await Equipe.CriarAsync(api);
        var prestador = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(prestador);
        var contato = Cenarios.Id(await prestador.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos", new { nome = "Ana", email = equipe.EmailDono }));
        await prestador.EsperarAsync(
            HttpStatusCode.Accepted, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos/{contato}/acesso-portal",
            new { escopoPortal = "PROPRIAS" });
        await EsperarAsync(
            HttpStatusCode.Created, "/api/v1/auth/portal/convite", null,
            new { token = api.Emails.TokenDoConvite(equipe.EmailDono), senha = Equipe.Senha });
        var novo = NovoEmail();
        await PedirAsync(equipe.Dono, novo, Equipe.Senha);
        var noPortal = await EntrarNaEmpresaAsync(equipe.EmailDono, Equipe.Senha, prestador.TenantId);
        (await StatusAsync(HttpMethod.Get, "/api/v1/portal/eu", noPortal)).Should().Be(HttpStatusCode.OK);
        var antes = Caixas(equipe.EmailDono, novo);

        await EsperarAsync(HttpStatusCode.NoContent, Senha, noPortal, new { senhaAtual = Equipe.Senha, senhaNova = NovaSenha });

        // As outras sessões caíram com a troca de senha (F20-02): Minha conta da equipe numa sessão nova.
        var naEquipe = await EntrarNaEmpresaAsync(equipe.EmailDono, NovaSenha, equipe.TenantId);
        await TrocaCanceladaAsync(naEquipe, equipe.EmailDono, novo, NovaSenha);
        Caixas(equipe.EmailDono, novo).Should().BeEquivalentTo([.. antes, (equipe.EmailDono, MensagensDeConta.CategoriaSenhaTrocada)]);
    }

    [Fact] // F20-75 (redefinição pelo link do "esqueci minha senha")
    public async Task RedefinicaoDeSenha_ComTrocaDeEmailPendente_CancelaATrocaSemEmailNemTrilhaNovos()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        var novo = NovoEmail();
        var daOutra = NovoEmail();
        await PedirAsync(equipe.Dono, novo, Equipe.Senha);
        await PedirAsync(outra.Dono, daOutra, Equipe.Senha);
        var usuario = await UsuarioAsync(equipe.Dono);
        await EsperarAsync(HttpStatusCode.Accepted, "/api/v1/auth/senha/esqueci", null, new { email = equipe.EmailDono });
        var redefinicao = api.Emails.TokenDe(equipe.EmailDono, "redefinicao-senha");
        var antes = Caixas(equipe.EmailDono, novo);
        var trilhaAntes = await AcoesNaTrilhaAsync(usuario);

        await EsperarAsync(HttpStatusCode.NoContent, "/api/v1/auth/senha/redefinir", null, new { token = redefinicao, novaSenha = NovaSenha });
        var trilhaDepois = await AcoesNaTrilhaAsync(usuario);

        // A redefinição encerra todas as sessões: o resumo da conta é lido numa sessão nova.
        var sessao = await EntrarNaEmpresaAsync(equipe.EmailDono, NovaSenha, equipe.TenantId);
        await TrocaCanceladaAsync(sessao, equipe.EmailDono, novo, NovaSenha);
        Caixas(equipe.EmailDono, novo).Should().BeEquivalentTo(antes, "a redefinição não manda e-mail e o cancelamento também não");
        trilhaDepois.Should().BeEquivalentTo(trilhaAntes, "sem ação nova na trilha");
        await OutraContaContinuaPendenteAsync(outra.Dono, daOutra);
    }

    /// <summary>
    /// O pedido acabou: o link do endereço novo dá a recusa do link inválido (F20-16), o "não fui eu" e o cancelamento não
    /// acham nada pendente, o resumo não mostra a troca e o e-mail da conta não muda.
    /// </summary>
    private async Task TrocaCanceladaAsync(string token, string atual, string novo, string senha)
    {
        var confirmacao = api.Emails.TokenDe(novo, MensagensDeConta.CategoriaTrocaEmailConfirmacao);
        var recusa = await RecusaDaConfirmacaoAsync(confirmacao);
        recusa.Should().Be(await RecusaDaConfirmacaoAsync("k3JqdGVzdGUtZGUtdG9rZW4tcXVlLW5hby1leGlzdGUtMTIz"), "a mesma recusa do link inválido");
        recusa.Should().Be((HttpStatusCode.Unauthorized, Erros + "nao-autenticado", MensagensDaTrocaDeEmail.LinkDeConfirmacaoInvalido));
        var naoFuiEu = api.Emails.TokenDe(atual, MensagensDeConta.CategoriaTrocaEmailPedido);
        (await StatusPostAsync(NaoFuiEu, null, new { token = naoFuiEu })).Should().Be(HttpStatusCode.Unauthorized, "nada pendente");
        (await StatusPostAsync(Cancelamento, token, null)).Should().Be(HttpStatusCode.NotFound, "nada pendente");
        using (var resumo = await EnviarAsync(HttpMethod.Get, Conta, token))
        {
            resumo.StatusCode.Should().Be(HttpStatusCode.OK);
            var corpo = await resumo.Content.ReadFromJsonAsync<JsonElement>();
            corpo.GetProperty("email").GetString().Should().Be(atual);
            corpo.GetProperty("trocaEmail").ValueKind.Should().Be(JsonValueKind.Null);
        }

        (await StatusLoginAsync(atual, senha)).Should().Be(HttpStatusCode.OK, "o e-mail da conta não muda");
        (await StatusLoginAsync(novo, senha)).Should().Be(HttpStatusCode.Unauthorized);
        await using var db = api.DaEquipe(Guid.NewGuid());
        (await db.Set<TrocaEmail>().AsNoTracking().Where(t => t.EmailNovo == novo).Select(t => t.Fim).SingleAsync())
            .Should().Be(FinsTrocaEmail.Cancelada);
    }

    private async Task OutraContaContinuaPendenteAsync(string token, string novo)
    {
        using (var resumo = await EnviarAsync(HttpMethod.Get, Conta, token))
        {
            (await resumo.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("trocaEmail").GetProperty("email").GetString()
                .Should().Be(novo, "a troca da outra conta não é tocada");
        }

        await EsperarAsync(
            HttpStatusCode.NoContent, Confirmacao, null,
            new { token = api.Emails.TokenDe(novo, MensagensDeConta.CategoriaTrocaEmailConfirmacao) });
    }

    private List<(string Para, string Categoria)> Caixas(params string[] enderecos) =>
        [.. enderecos.SelectMany(e => api.Emails.Para(e)).Select(m => (m.Para, m.Categoria))];

    private async Task<List<string>> AcoesNaTrilhaAsync(Guid usuario)
    {
        await using var db = api.DaEquipe(Guid.NewGuid());
        return await db.Set<RegistroAuditoria>().IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.UsuarioId == usuario)
            .OrderBy(r => r.Id)
            .Select(r => r.Acao)
            .ToListAsync();
    }

    private static string NovoEmail() => $"senha-nova-{Guid.NewGuid():N}@exemplo.com";

    private async Task PedirAsync(string token, string email, string senha) =>
        await EsperarAsync(HttpStatusCode.Accepted, Pedido, token, new { email, senha });

    private async Task<(HttpStatusCode Status, string? Tipo, string? Mensagem)> RecusaDaConfirmacaoAsync(string token)
    {
        using var resposta = await EnviarAsync(HttpMethod.Post, Confirmacao, null, new { token });
        var texto = await resposta.Content.ReadAsStringAsync();
        if (string.IsNullOrEmpty(texto))
            return (resposta.StatusCode, null, null);
        var problema = JsonDocument.Parse(texto).RootElement;
        return (resposta.StatusCode, problema.GetProperty("type").GetString(), problema.GetProperty("detail").GetString());
    }

    /// <summary>Entra e passa para a empresa dada (a da equipe ou a do portal), se o login abriu em outra.</summary>
    private async Task<string> EntrarNaEmpresaAsync(string email, string senha, Guid tenantId)
    {
        using var login = await EnviarAsync(HttpMethod.Post, "/api/v1/auth/login", null, new { email, senha });
        var texto = await login.Content.ReadAsStringAsync();
        login.StatusCode.Should().Be(HttpStatusCode.OK, "corpo: {0}", texto);
        var token = JsonDocument.Parse(texto).RootElement.GetProperty("accessToken").GetString()!;
        var refresh = login.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("acordu_refresh=", StringComparison.Ordinal))
            .Split(';')[0];
        using var http = api.NovoHttp();
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/v1/auth/tenant-ativo", UriKind.Relative))
        {
            Content = JsonContent.Create(new { tenantId }),
        };
        requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        requisicao.Headers.Add("Cookie", refresh);
        using var resposta = await http.SendAsync(requisicao);
        var corpo = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, "corpo: {0}", corpo);
        return JsonDocument.Parse(corpo).RootElement.GetProperty("accessToken").GetString()!;
    }

    private async Task<Guid> UsuarioAsync(string token)
    {
        using var resposta = await EnviarAsync(HttpMethod.Get, "/api/v1/auth/eu", token);
        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await resposta.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("usuarioId").GetGuid();
    }

    private async Task<HttpStatusCode> StatusLoginAsync(string email, string senha) =>
        await StatusPostAsync("/api/v1/auth/login", null, new { email, senha });

    private async Task<HttpStatusCode> StatusAsync(HttpMethod metodo, string rota, string token)
    {
        using var resposta = await EnviarAsync(metodo, rota, token);
        return resposta.StatusCode;
    }

    private async Task<HttpStatusCode> StatusPostAsync(string rota, string? token, object? corpo)
    {
        using var resposta = await EnviarAsync(HttpMethod.Post, rota, token, corpo);
        return resposta.StatusCode;
    }

    private async Task EsperarAsync(HttpStatusCode esperado, string rota, string? token, object? corpo)
    {
        using var resposta = await EnviarAsync(HttpMethod.Post, rota, token, corpo);
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(esperado, "corpo: {0}", texto);
    }

    private async Task<HttpResponseMessage> EnviarAsync(HttpMethod metodo, string rota, string? token, object? corpo = null)
    {
        using var http = api.NovoHttp();
        using var requisicao = new HttpRequestMessage(metodo, new Uri(rota, UriKind.Relative));
        if (corpo is not null)
            requisicao.Content = JsonContent.Create(corpo);
        if (token is not null)
            requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await http.SendAsync(requisicao);
    }
}
