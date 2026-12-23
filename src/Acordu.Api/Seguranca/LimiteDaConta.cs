using System.Threading.RateLimiting;
using Acordu.Api.Erros;

namespace Acordu.Api.Seguranca;

/// <summary>
/// Limite das ações da conta (design do F20, D15; segurança §9; F20-08): nas escritas de <c>/auth/conta</c>, 10 por minuto
/// por conta <b>e</b> por IP (IPv6 por /64), padrão de <c>RateLimit__Conta__PorMinuto</c>. São dois limitadores de janela
/// fixa encadeados, porque a política do rate limiter do ASP.NET é uma por rota e a de <c>/auth</c> é só por IP. Roda como
/// filtro do grupo, depois da autorização (a conta vem do <c>sub</c> do token) e antes do caso de uso: estourou →
/// <c>429 limite-requisicoes</c>, sem conferir a senha nem gravar nada. As leituras (<c>GET</c>) não contam.
/// Em memória, por instância, como os outros limites (segurança §9).
/// </summary>
internal sealed class LimiteDaConta : IDisposable
{
    public const string Mensagem = "Muitas tentativas em pouco tempo. Espere um minuto e tente de novo.";

    private readonly PartitionedRateLimiter<HttpContext> _porConta;
    private readonly PartitionedRateLimiter<HttpContext> _porIp;
    private readonly PartitionedRateLimiter<HttpContext> _limitador;

    public LimiteDaConta(int porMinuto)
    {
        if (porMinuto <= 0)
            throw new InvalidOperationException("RateLimit__Conta__PorMinuto precisa ser um inteiro positivo.");
        PorMinuto = porMinuto;
        var opcoes = new FixedWindowRateLimiterOptions { PermitLimit = porMinuto, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 };
        _porConta = PartitionedRateLimiter.Create<HttpContext, string>(http => RateLimitPartition.GetFixedWindowLimiter(
            "conta:" + (http.User.FindFirst(ClaimsAcordu.Usuario)?.Value ?? "sem-conta"), _ => opcoes));
        _porIp = PartitionedRateLimiter.Create<HttpContext, string>(http => RateLimitPartition.GetFixedWindowLimiter(
            "ip:" + ComposicaoSeguranca.ChaveDoIp(http.Connection.RemoteIpAddress), _ => opcoes));
        _limitador = PartitionedRateLimiter.CreateChained(_porConta, _porIp);
    }

    public int PorMinuto { get; }

    /// <summary>Lê o limite da configuração; valor presente e inválido impede a subida (design §1.2, "Configuração").</summary>
    public static LimiteDaConta DaConfiguracao(IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        var texto = configuracao["RateLimit:Conta:PorMinuto"];
        if (string.IsNullOrWhiteSpace(texto))
            return new LimiteDaConta(10);
        return int.TryParse(texto, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var valor)
            ? new LimiteDaConta(valor)
            : throw new InvalidOperationException("RateLimit__Conta__PorMinuto precisa ser um inteiro positivo.");
    }

    /// <summary>Filtro do grupo <c>/auth/conta</c>: só as escritas passam pelo limite.</summary>
    public static async ValueTask<object?> FiltrarAsync(EndpointFilterInvocationContext contexto, EndpointFilterDelegate proximo)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(proximo);
        var http = contexto.HttpContext;
        if (HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method))
            return await proximo(contexto);

        var limite = http.RequestServices.GetRequiredService<LimiteDaConta>();
        using var permissao = await limite._limitador.AcquireAsync(http, 1, http.RequestAborted);
        if (!permissao.IsAcquired)
        {
            return Results.Problem(
                Mensagem,
                statusCode: StatusCodes.Status429TooManyRequests,
                title: "Muitas requisições",
                type: ManipuladorExcecoes.BaseTipos + "limite-requisicoes");
        }

        return await proximo(contexto);
    }

    public void Dispose()
    {
        _limitador.Dispose();
        _porConta.Dispose();
        _porIp.Dispose();
    }
}
