using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Seguranca;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Acordu.Api.FunctionalTests.Apoio;

/// <summary>
/// Operador da área de operação nos testes (F14k, ADR 0014): contas da lista <c>Operacao__Operadores</c> do fixture, criadas
/// direto pelo Identity (sem empresa), e as chamadas da área com o token da sessão de operação.
/// </summary>
internal static class OperadorDaOperacao
{
    public const string Email = "operacao@fornecedor.test";

    /// <summary>Na lista, mas com o e-mail não confirmado: não abre a sessão.</summary>
    public const string EmailSemConfirmar = "operacao-sem-confirmar@fornecedor.test";

    public const string Senha = "senha-da-operacao-123";

    /// <summary>A chave do aplicativo (base32, 20 bytes) das contas de <see cref="ComSegundoFatorAsync"/>.</summary>
    public const string Chave = "JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP";

    /// <summary>Garante a conta (idempotente) e devolve o Id.</summary>
    public static async Task<Guid> ContaAsync(WebApplication app, string email, bool confirmado = true, string nome = "Operação")
    {
        await using var escopo = app.Services.CreateAsyncScope();
        var usuarios = escopo.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
        if (await usuarios.FindByEmailAsync(email) is { } existente)
            return existente.Id;
        var usuario = new Usuario(email, nome) { EmailConfirmed = confirmado };
        var criado = await usuarios.CreateAsync(usuario, Senha);
        criado.Succeeded.Should().BeTrue(string.Join(", ", criado.Errors.Select(e => e.Description)));
        return usuario.Id;
    }

    /// <summary>
    /// Garante a conta com o segundo fator ligado, que a área exige (F20-64), e devolve o Id. Direto no banco, com uma chave
    /// fixa por conta; chamado de novo, só libera os códigos já usados: o relógio do fixture fica parado, e o mesmo código não
    /// vale duas vezes.
    /// </summary>
    public static async Task<Guid> ComSegundoFatorAsync(WebApplication app, string email)
    {
        var conta = await ContaAsync(app, email);
        await using var escopo = app.Services.CreateAsyncScope();
        var db = escopo.ServiceProvider.GetRequiredService<AcorduDbContext>();
        if (await db.Set<SegundoFator>().Where(f => f.UsuarioId == conta && f.LigadoEm != null)
                .ExecuteUpdateAsync(s => s.SetProperty(f => f.UltimoPasso, (long?)null)) == 1)
            return conta;
        var agora = escopo.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var fator = SegundoFator.Novo(conta);
        fator.PedirAtivacao(escopo.ServiceProvider.GetRequiredService<CifraSegundoFator>().Cifrar(Totp.DeBase32(Chave), conta), agora);
        fator.Ligar(agora, passo: 0);
        db.Add(fator);
        await db.SaveChangesAsync();
        return conta;
    }

    /// <summary>Abre a sessão de operação do operador padrão, nas duas etapas, e devolve o access token.</summary>
    public static async Task<string> TokenAsync(ApiFixture api)
    {
        await ComSegundoFatorAsync(api.App, Email);
        using var resposta = await CodigoAsync(
            api.NovoHttp(), await DesafioAsync(api.NovoHttp(), Email, Senha), SegundoFatorNosTestes.CodigoDe(api, Chave, 0));
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, "corpo: {0}", texto);
        return JsonDocument.Parse(texto).RootElement.GetProperty("accessToken").GetString()!;
    }

    /// <summary>A primeira etapa aceita: o desafio.</summary>
    public static async Task<string> DesafioAsync(HttpClient http, string email, string senha)
    {
        using var resposta = await SessaoAsync(http, email, senha);
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, "corpo: {0}", texto);
        return JsonDocument.Parse(texto).RootElement.GetProperty("desafio").GetString()!;
    }

    public static async Task<HttpResponseMessage> CodigoAsync(HttpClient http, string? desafio, string? codigo)
    {
        using (http)
        {
            return await http.PostAsJsonAsync(new Uri("/api/v1/operacao/sessao/codigo", UriKind.Relative), new { desafio, codigo });
        }
    }

    public static async Task<HttpResponseMessage> SessaoAsync(HttpClient http, string email, string senha)
    {
        using (http)
        {
            return await http.PostAsJsonAsync(new Uri("/api/v1/operacao/sessao", UriKind.Relative), new { email, senha });
        }
    }

    public static async Task<HttpResponseMessage> EnviarAsync(
        HttpClient http, HttpMethod metodo, string rota, string? token, HttpContent? corpo = null)
    {
        using (http)
        {
            using var requisicao = new HttpRequestMessage(metodo, new Uri(rota, UriKind.Relative)) { Content = corpo };
            if (token is not null)
                requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return await http.SendAsync(requisicao);
        }
    }
}
