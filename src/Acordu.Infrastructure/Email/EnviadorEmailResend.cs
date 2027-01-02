using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Acordu.Application.Abstractions;

namespace Acordu.Infrastructure.Email;

/// <summary>
/// Envio pela API HTTP do Resend (<c>POST /emails</c>), sem SDK (ADR 0010). Texto e HTML do mesmo conteúdo: o HTML é o
/// texto escapado, com quebras de linha e links clicáveis. Os cabeçalhos a mais (avisos ao contato: mensagem automática,
/// F15-55) vão no campo <c>headers</c>. Resposta fora de 2xx lança exceção (a outbox tenta de novo), sem o corpo da
/// mensagem no erro: <see cref="EmailRecusadoException"/> se o Resend recusou o pedido, <see cref="HttpRequestException"/>
/// se não dá para saber se o e-mail saiu.
/// </summary>
public sealed class EnviadorEmailResend : IEnviadorEmail
{
    public static readonly Uri Endpoint = new("https://api.resend.com/emails");

    private readonly HttpClient _http;
    private readonly OpcoesEmail _opcoes;

    public EnviadorEmailResend(HttpClient http, OpcoesEmail opcoes)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(opcoes);
        if (!opcoes.UsaResend)
            throw new ArgumentException("Chave do Resend não configurada.", nameof(opcoes));
        _http = http;
        _opcoes = opcoes;
    }

    public async Task EnviarAsync(MensagemEmail mensagem, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mensagem);
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = JsonContent.Create(new CorpoResend(
                De(mensagem.NomeRemetente),
                [mensagem.Para],
                mensagem.Assunto,
                mensagem.Texto,
                FormatoEmail.Html(mensagem.Texto),
                mensagem.ResponderPara is null ? null : [mensagem.ResponderPara],
                mensagem.Cabecalhos is { Count: > 0 } cabecalhos ? cabecalhos : null)),
        };
        requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _opcoes.ChaveResend);

        using var resposta = await PedirAsync(requisicao, mensagem.Categoria, cancellationToken);
        if (!resposta.IsSuccessStatusCode)
        {
            // Sem o destinatário nem o conteúdo: só a categoria e o status (segurança §6).
            var erro = $"Resend recusou o e-mail '{mensagem.Categoria}': {(int)resposta.StatusCode} {resposta.ReasonPhrase}.";
            throw Recusa(resposta.StatusCode)
                ? new EmailRecusadoException(erro, resposta.StatusCode)
                : new HttpRequestException(erro, null, resposta.StatusCode);
        }
    }

    /// <summary>
    /// O prazo do <see cref="HttpClient"/> sai como cancelamento, e a outbox não conta cancelamento como falha: aqui ele vira
    /// <see cref="TimeoutException"/>.
    /// </summary>
    private async Task<HttpResponseMessage> PedirAsync(
        HttpRequestMessage requisicao, string categoria, CancellationToken cancellationToken)
    {
        try
        {
            return await _http.SendAsync(requisicao, cancellationToken);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"O Resend não respondeu a tempo ao e-mail '{categoria}'.", ex);
        }
    }

    /// <summary>
    /// 4xx é recusa, inclusive o limite de envios (429). Fora dela ficam o 5xx e os dois 4xx em que o pedido pode ter
    /// entrado: tempo esgotado (408) e conflito com outro igual (409).
    /// </summary>
    private static bool Recusa(HttpStatusCode status) =>
        (int)status is >= 400 and < 500 && status is not (HttpStatusCode.RequestTimeout or HttpStatusCode.Conflict);

    /// <summary>"Nome &lt;endereço&gt;".</summary>
    private string De(string? nome) => $"{FormatoEmail.NomeRemetente(nome, _opcoes)} <{_opcoes.Remetente}>";

    private sealed record CorpoResend(
        [property: JsonPropertyName("from")] string De,
        [property: JsonPropertyName("to")] IReadOnlyList<string> Para,
        [property: JsonPropertyName("subject")] string Assunto,
        [property: JsonPropertyName("text")] string Texto,
        [property: JsonPropertyName("html")] string Html,
        [property: JsonPropertyName("reply_to"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        IReadOnlyList<string>? ResponderPara,
        [property: JsonPropertyName("headers"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        IReadOnlyDictionary<string, string>? Cabecalhos);
}
