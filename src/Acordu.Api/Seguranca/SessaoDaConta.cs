using Acordu.Api.Erros;
using Acordu.Application.Autenticacao;
using Microsoft.AspNetCore.Authorization;

namespace Acordu.Api.Seguranca;

/// <summary>
/// A sessão da conta cai na requisição seguinte (ADR 0020, item 2; design do F20, D2). Depois da barreira da área de
/// operação e antes do contexto de tenant: em toda requisição autenticada da equipe ou do contato com conta, fora das rotas
/// públicas, o <c>sid</c> do token precisa ser uma sessão da conta do <c>sub</c>, aberta, dentro da validade e no tenant do
/// token, numa leitura pela chave, sem cache. Falhou (inclusive o token sem <c>sid</c>, emitido antes do F20a) → o mesmo
/// <c>401 nao-autenticado</c> do token vencido; o SPA tenta o refresh, que também falha, e volta à tela de entrar. A sessão de
/// link e a de operação não são sessões da conta e passam direto.
/// </summary>
internal static class SessaoDaConta
{
    public const string Encerrada = "Sua sessão foi encerrada. Entre novamente.";

    public static async Task ConferirAsync(HttpContext http, Func<Task> proximo)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(proximo);
        var usuario = http.User;
        var tipo = usuario.FindFirst(ClaimsAcordu.Tipo)?.Value;
        if (usuario.Identity?.IsAuthenticated != true
            || tipo is ClaimsAcordu.TipoLink or ClaimsAcordu.TipoOperacao
            || http.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is not null
            || ClaimsAcordu.IdDe(usuario, ClaimsAcordu.Usuario) is not { } usuarioId
            || ClaimsAcordu.IdDe(usuario, ClaimsAcordu.Tenant) is not { } tenantId)
        {
            await proximo();
            return;
        }

        if (ClaimsAcordu.IdDe(usuario, ClaimsAcordu.Sessao) is not { } sessaoId
            || !await http.RequestServices.GetRequiredService<ISessoesDaConta>()
                .ConferirAsync(sessaoId, usuarioId, tenantId, http.RequestAborted))
        {
            await Results.Problem(
                Encerrada,
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Não autenticado",
                type: ManipuladorExcecoes.BaseTipos + "nao-autenticado").ExecuteAsync(http);
            return;
        }

        await proximo();
    }
}
