using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Acordu.Infrastructure.Seguranca;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Acordu.Api.FunctionalTests.Apoio;

/// <summary>
/// O segundo fator nos testes do login (F20f): liga com o passo anterior ao do relógio do fixture, para o atual e o próximo
/// ficarem livres (o código já usado não vale de novo).
/// </summary>
internal static class SegundoFatorNosTestes
{
    public static async Task<(string Chave, List<string> Codigos)> LigarAsync(ApiFixture api, string token, string senha = Equipe.Senha)
    {
        var ativacao = await PostarAsync(api.NovoHttp(), "/api/v1/auth/conta/segundo-fator/ativacao", new { senha }, token);
        ativacao.Status.Should().Be(HttpStatusCode.OK, "corpo: {0}", ativacao.Texto);
        var chave = ativacao.Json.GetProperty("chave").GetString()!;
        var confirmacao = await PostarAsync(
            api.NovoHttp(), "/api/v1/auth/conta/segundo-fator/confirmacao", new { codigo = CodigoDe(api, chave, -1) }, token);
        confirmacao.Status.Should().Be(HttpStatusCode.OK, "corpo: {0}", confirmacao.Texto);
        return (chave, [.. confirmacao.Json.GetProperty("codigosRecuperacao").EnumerateArray().Select(c => c.GetString()!)]);
    }

    /// <summary>O código do aplicativo no passo atual do relógio mais <paramref name="deslocamento"/>.</summary>
    public static string CodigoDe(ApiFixture api, string chave, int deslocamento) =>
        Totp.Codigo(Totp.DeBase32(chave), Totp.Passo(api.Relogio.Agora) + deslocamento);

    /// <summary>Códigos de 6 dígitos, diferentes entre si, que não conferem em nenhum passo aceito agora.</summary>
    public static List<string> Errados(ApiFixture api, string chave, int quantos)
    {
        var validos = Enumerable.Range(-2, 5).Select(d => CodigoDe(api, chave, d)).ToHashSet();
        return [.. Enumerable.Range(0, 1_000).Select(n => n.ToString("D6", System.Globalization.CultureInfo.InvariantCulture))
            .Where(c => !validos.Contains(c)).Take(quantos)];
    }

    public static async Task<RespostaDaApi> PostarAsync(
        HttpClient http, string rota, object? corpo, string? token = null, string? refresh = null)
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
            var cookie = resposta.Headers.TryGetValues("Set-Cookie", out var cookies)
                ? cookies.SingleOrDefault(c => c.StartsWith("acordu_refresh=", StringComparison.Ordinal))
                : null;
            return new RespostaDaApi(
                resposta.StatusCode, await resposta.Content.ReadAsStringAsync(), cookie?.Split(';')[0]["acordu_refresh=".Length..]);
        }
    }
}

internal sealed record RespostaDaApi(HttpStatusCode Status, string Texto, string? Refresh)
{
    public JsonElement Json => JsonDocument.Parse(Texto).RootElement;

    public string Token => Json.GetProperty("accessToken").GetString()!;

    public string? Campo(string campo) =>
        Json.TryGetProperty("errors", out var erros) && erros.TryGetProperty(campo, out var lista)
            ? lista.EnumerateArray().First().GetString()
            : null;

    public string? Detalhe => Json.GetProperty("detail").GetString();
}

/// <summary>
/// No primeiro <c>SELECT … FOR UPDATE</c> dentro de uma transação (a trava da conta, antes de ela valer), faz outra ação
/// inteira na Api principal: ela termina e faz commit entre o que a ação em teste conferiu antes e a trava.
/// </summary>
internal sealed class AcaoAntesDaTravaDaConta(Func<Task<RespostaDaApi>> acao) : DbCommandInterceptor
{
    private Task<RespostaDaApi>? _outra;

    public Task<RespostaDaApi> ResultadoAsync() =>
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
/// Cancela o token (a conexão do cliente) logo antes do primeiro comando ao banco que traz o trecho: o comando que ainda usa
/// o token da requisição falha ali.
/// </summary>
internal sealed class AbortarAntesDoComando(string trecho) : DbCommandInterceptor, IDisposable
{
    private readonly CancellationTokenSource _fonte = new();

    public CancellationToken Token => _fonte.Token;

    public bool Abortado => _fonte.IsCancellationRequested;

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await AbortarAsync(command);
        return result;
    }

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        await AbortarAsync(command);
        return result;
    }

    public void Dispose() => _fonte.Dispose();

    private async Task AbortarAsync(DbCommand command)
    {
        if (command.CommandText.Contains(trecho, StringComparison.Ordinal))
            await _fonte.CancelAsync();
    }
}
