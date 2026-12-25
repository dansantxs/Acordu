using System.Security.Claims;
using Acordu.Application.Autenticacao;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Acordu.Api.Seguranca;

/// <summary>
/// O desafio da etapa do código (ADR 0021, item 5; design do F20, D5): token assinado com a chave do JWT e audiência
/// própria, que a validação do <c>Bearer</c> não aceita (e o access token não serve de desafio). Leva só a conta, o hash do
/// carimbo de segurança e a validade; nada fica no servidor. O do login e o da área de operação têm audiências diferentes: um
/// não vale no lugar do outro (ADR 0021, item 7).
/// </summary>
internal static class EmissorDesafio
{
    public const string AudienciaDoLogin = "acordu-segundo-fator";
    public const string AudienciaDaOperacao = "acordu-operacao-codigo";
    private const string Carimbo = "carimbo";

    public static string Emitir(DesafioDeLogin desafio, string audiencia, ConfiguracaoJwt configuracao, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(desafio);
        ArgumentNullException.ThrowIfNull(configuracao);
        var descritor = new SecurityTokenDescriptor
        {
            Issuer = ConfiguracaoJwt.Emissor,
            Audience = audiencia,
            IssuedAt = agora.UtcDateTime,
            NotBefore = agora.UtcDateTime,
            Expires = desafio.ExpiraEm.UtcDateTime,
            Subject = new ClaimsIdentity(
            [
                new Claim(ClaimsAcordu.Usuario, desafio.UsuarioId.ToString()),
                new Claim(Carimbo, desafio.HashDoCarimbo),
            ]),
            SigningCredentials = new SigningCredentials(configuracao.Chave, SecurityAlgorithms.HmacSha256),
        };
        return new JsonWebTokenHandler().CreateToken(descritor);
    }

    /// <summary>
    /// Lê o desafio conferindo a assinatura, o emissor e a audiência; nulo se não confere. <b>Não confere a validade</b>:
    /// quem recusa o vencido é o caso de uso, que o registra na trilha (F20-50, F20-63, F20-70).
    /// </summary>
    public static async Task<DesafioDeLogin?> LerAsync(string? texto, string audiencia, ConfiguracaoJwt configuracao)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        if (string.IsNullOrWhiteSpace(texto))
            return null;
        var resultado = await new JsonWebTokenHandler().ValidateTokenAsync(texto, new TokenValidationParameters
        {
            ValidIssuer = ConfiguracaoJwt.Emissor,
            ValidAudience = audiencia,
            IssuerSigningKey = configuracao.Chave,
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ValidateLifetime = false,
        });
        if (!resultado.IsValid || resultado.SecurityToken is not JsonWebToken token)
            return null;
        return Guid.TryParse(token.Subject, out var conta)
            && token.TryGetPayloadValue<string>(Carimbo, out var carimbo)
            && token.TryGetPayloadValue<long>(JwtRegisteredClaimNames.Exp, out var expira)
                ? new DesafioDeLogin(conta, carimbo, DateTimeOffset.FromUnixTimeSeconds(expira))
                : null;
    }
}
