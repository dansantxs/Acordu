using Acordu.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Infrastructure.Seguranca;

/// <summary>
/// Revogação dos tokens da conta ainda pendentes (não usados nem revogados) de uma finalidade, rastreados para o
/// <c>SaveChanges</c> de quem chama. Usada no novo pedido (só um link vale por vez) e quando a senha muda, pela troca em
/// Minha conta ou pela redefinição (#374): link de redefinição emitido antes da mudança deixa de valer e responde como o
/// vencido.
/// </summary>
internal static class TokensDaConta
{
    public static async Task RevogarPendentesAsync(
        AcorduDbContext db, Guid usuarioId, FinalidadeTokenConta finalidade, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var pendentes = await db.Set<TokenConta>()
            .Where(t => t.UsuarioId == usuarioId && t.Finalidade == finalidade && t.UsadoEm == null && t.RevogadoEm == null)
            .ToListAsync(cancellationToken);
        foreach (var pendente in pendentes)
            pendente.Revogar(agora);
    }
}
