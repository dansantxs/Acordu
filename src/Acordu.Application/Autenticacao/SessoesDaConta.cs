namespace Acordu.Application.Autenticacao;

/// <summary>
/// Sessões da conta registradas no servidor (ADR 0020; design do F20, D1 e D2): a conferência de cada requisição, a lista
/// de Minha conta e os encerramentos. A conta é global: toda consulta é pelo <c>UsuarioId</c> de quem pede, e a sessão
/// de outra conta responde como inexistente (F20-30).
/// </summary>
public interface ISessoesDaConta
{
    /// <summary>
    /// A sessão do token continua valendo: é da conta, não terminou, não venceu e está no tenant do token (D2). Uma
    /// leitura pela chave, sem rastrear.
    /// </summary>
    Task<bool> ConferirAsync(Guid sessaoId, Guid usuarioId, Guid tenantId, CancellationToken cancellationToken = default);

    /// <summary>
    /// As sessões abertas da conta, a de último uso mais recente primeiro, com a marca da atual (F20-25, F20-26). Só as que
    /// estão numa empresa em que a conta tem vínculo; a que terminou ou venceu não aparece (F20-31). Leitura: nada vai à
    /// trilha (F20-71).
    /// </summary>
    Task<IReadOnlyList<SessaoDaContaDto>> ListarAsync(Guid usuarioId, Guid sessaoAtualId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Encerra uma sessão da conta (F20-27): de outra conta, inexistente ou já terminada → <c>404</c> (F20-30); a atual →
    /// <c>422 transicao-invalida</c> (sair é pelo menu, F20-29). Vai à trilha do tenant da sessão de onde a pessoa agiu.
    /// </summary>
    Task EncerrarAsync(Guid usuarioId, Guid sessaoAtualId, Guid sessaoId, CancellationToken cancellationToken = default);

    /// <summary>Encerra todas as outras sessões da conta, de qualquer empresa ou do portal (F20-28). Devolve quantas.</summary>
    Task<int> EncerrarOutrasAsync(Guid usuarioId, Guid sessaoAtualId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Uma sessão aberta da conta, para a lista de Minha conta (contrato §2): navegador e sistema (só o nome e a versão
/// principal, ADR 0020, item 3), a superfície e o nome da empresa (ou do portal) em que está, a abertura e o último uso.
/// </summary>
public sealed record SessaoDaContaDto(
    Guid Id,
    string Navegador,
    string Sistema,
    SuperficieSessao Superficie,
    string Empresa,
    DateTimeOffset AbertaEm,
    DateTimeOffset UltimoUsoEm,
    bool Atual);

/// <summary>Onde a sessão está: no app da equipe de uma empresa ou no portal de um prestador.</summary>
public enum SuperficieSessao
{
    Equipe = 1,
    Portal = 2,
}

/// <summary>Por que a sessão terminou (coluna <c>motivo</c> de <c>sessoes_conta</c>; ADR 0020, item 1). Nunca vai à resposta.</summary>
public static class MotivosFimSessao
{
    public const string Saida = "saida";
    public const string Encerramento = "encerramento";
    public const string EncerramentoOutras = "encerramento-outras";
    public const string Reuso = "reuso";
    public const string RedefinicaoSenha = "redefinicao-senha";

    /// <summary>A pessoa trocou a senha em Minha conta (F20-02): as outras sessões da conta terminam, a atual continua.</summary>
    public const string TrocaSenha = "troca-senha";
    public const string RemocaoDaEquipe = "remocao-equipe";
    public const string AcessoAoPortalRevogado = "acesso-portal-revogado";
    public const string RetiradaDaDemonstracao = "retirada-demonstracao";

    /// <summary>A renovação achou a conta sem vínculo no tenant da sessão (removida por um caminho sem o fim de sessão).</summary>
    public const string SemVinculo = "sem-vinculo";
}
