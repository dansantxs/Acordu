using System.Linq.Expressions;
using Acordu.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Infrastructure.Seguranca;

/// <summary>
/// As tabelas que são da conta e saem com ela: a lista única de quem apaga uma conta (convenções §1, "Trava da conta"; design
/// do F22, D4), que são o <see cref="Persistence.Cadastros.ApagadorDeEmpresa"/> e a anonimização de contato
/// (<see cref="ContasDoContato"/>). Fora daqui, saem sozinhas as que têm chave estrangeira em cascata para <c>usuarios</c>
/// (claims, logins e tokens do Identity, aceites dos textos legais). O <c>TabelasDaContaTests</c> falha se surgir no modelo uma
/// coluna que aponte para a conta sem destino definido.
/// </summary>
internal static class TabelasDaConta
{
    private static readonly Tabela[] Todas =
    [
        De<RefreshToken>(conta => r => r.UsuarioId == conta),
        De<SessaoConta>(conta => s => s.UsuarioId == conta),
        De<TokenConta>(conta => t => t.UsuarioId == conta),
        De<TrocaEmail>(conta => t => t.UsuarioId == conta),
        De<CodigoRecuperacao>(conta => c => c.UsuarioId == conta),
        De<SegundoFator>(conta => f => f.UsuarioId == conta),
        De<Usuario>(conta => u => u.Id == conta),
    ];

    public static IReadOnlyCollection<Type> Tipos { get; } = [.. Todas.Select(t => t.Tipo)];

    /// <summary>Já, por <c>ExecuteDelete</c>, na transação de quem chama.</summary>
    public static async Task ApagarAsync(AcorduDbContext db, Guid conta, CancellationToken cancellationToken)
    {
        foreach (var tabela in Todas)
            await tabela.Apagar(db, conta, cancellationToken);
    }

    /// <summary>
    /// No próximo <c>SaveChanges</c>, por remoção rastreada: para quem já carregou linhas da conta, que um
    /// <c>ExecuteDelete</c> apagaria por baixo do rastreamento.
    /// </summary>
    public static async Task RemoverAsync(AcorduDbContext db, Guid conta, CancellationToken cancellationToken)
    {
        foreach (var tabela in Todas)
            await tabela.Remover(db, conta, cancellationToken);
    }

    private static Tabela De<T>(Func<Guid, Expression<Func<T, bool>>> daConta)
        where T : class =>
        new(
            typeof(T),
            (db, conta, cancellationToken) => db.Set<T>().Where(daConta(conta)).ExecuteDeleteAsync(cancellationToken),
            async (db, conta, cancellationToken) =>
                db.RemoveRange(await db.Set<T>().Where(daConta(conta)).ToListAsync(cancellationToken)));

    private sealed record Tabela(
        Type Tipo,
        Func<AcorduDbContext, Guid, CancellationToken, Task> Apagar,
        Func<AcorduDbContext, Guid, CancellationToken, Task> Remover);
}
