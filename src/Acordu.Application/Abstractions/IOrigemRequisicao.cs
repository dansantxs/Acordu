namespace Acordu.Application.Abstractions;

/// <summary>De onde veio a requisição corrente (IP do cliente, já resolvido atrás do proxy). Nulo fora de requisição (jobs).</summary>
public interface IOrigemRequisicao
{
    string? Ip { get; }

    /// <summary>
    /// O <c>User-Agent</c> da requisição, só para tirar o navegador e o sistema da sessão (ADR 0020, item 3): nunca gravado
    /// nem logado.
    /// </summary>
    string? UserAgent { get; }
}
