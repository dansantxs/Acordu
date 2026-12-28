using Acordu.Domain.Enums;

namespace Acordu.Application.Autenticacao;

/// <summary>
/// Sessão aberta no tenant ativo: o que vai no access token e o refresh token (só aqui em claro). <c>SessaoId</c> é a
/// sessão da conta (ADR 0020), que vai no token como <c>sid</c> e continua a mesma na renovação e na troca de empresa.
/// </summary>
public sealed record Sessao(
    Guid UsuarioId,
    Guid TenantId,
    string Papel,
    IReadOnlyList<string> Permissoes,
    Guid? ClienteId,
    EscopoPortal? EscopoPortal,
    string RefreshToken,
    DateTimeOffset RefreshExpiraEm,
    Guid SessaoId);

/// <summary>Sessão de link por solicitação: o que vai no access token (segurança §5.3). Não há usuário nem refresh.</summary>
public sealed record SessaoLink(Guid TenantId, Guid ClienteId, Guid AcessoPortalId, Guid SolicitacaoId);

/// <summary>
/// O que o login com a senha certa devolve: a sessão aberta ou, com o segundo fator ligado, o desafio da etapa do código
/// (ADR 0021, item 5). Um dos dois, nunca os dois.
/// </summary>
public sealed record ResultadoDoLogin
{
    private ResultadoDoLogin(Sessao? sessao, DesafioDeLogin? desafio)
    {
        Sessao = sessao;
        Desafio = desafio;
    }

    public Sessao? Sessao { get; }

    public DesafioDeLogin? Desafio { get; }

    public static ResultadoDoLogin Aberta(Sessao sessao) => new(sessao, null);

    public static ResultadoDoLogin PedeCodigo(DesafioDeLogin desafio) => new(null, desafio);
}

/// <summary>
/// O conteúdo do desafio, que a Api assina e lê: a conta, o SHA-256 do carimbo de segurança (trocar a senha, ligar ou
/// desligar o segundo fator o muda e invalida o desafio) e até quando vale (5 min), em segundos inteiros. O da área de
/// operação leva o mesmo conteúdo, com outra audiência: um não vale no lugar do outro (ADR 0021, item 7).
/// </summary>
public sealed record DesafioDeLogin(Guid UsuarioId, string HashDoCarimbo, DateTimeOffset ExpiraEm);
