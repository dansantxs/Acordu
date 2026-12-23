using Acordu.Application.Abstractions;

namespace Acordu.Api.Seguranca;

/// <summary>
/// IP do cliente da requisição corrente (com <c>UseForwardedHeaders</c>, o que a borda viu) e o <c>User-Agent</c>, que só
/// serve para o navegador e o sistema da sessão (ADR 0020, item 3).
/// </summary>
internal sealed class OrigemDaRequisicao(IHttpContextAccessor http) : IOrigemRequisicao
{
    public string? Ip => http.HttpContext?.Connection.RemoteIpAddress?.ToString();

    public string? UserAgent => http.HttpContext?.Request.Headers.UserAgent.ToString() is { Length: > 0 } texto ? texto : null;
}
