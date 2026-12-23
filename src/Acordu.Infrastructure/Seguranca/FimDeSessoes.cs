using System.Linq.Expressions;
using Acordu.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Infrastructure.Seguranca;

/// <summary>
/// Fim de sessões da conta (ADR 0020, item 1): encerra as que estão abertas entre as escolhidas e revoga os refresh tokens
/// ativos delas, rastreados para o <c>SaveChanges</c> de quem chama. O access token delas cai na requisição seguinte
/// (<c>SessaoDaConta</c>, na Api).
/// </summary>
internal static class FimDeSessoes
{
    /// <summary>Devolve quantas sessões abertas foram encerradas.</summary>
    public static async Task<int> EncerrarAsync(
        AcorduDbContext db,
        Expression<Func<SessaoConta, bool>> quais,
        DateTimeOffset agora,
        string motivo,
        CancellationToken cancellationToken)
    {
        var sessoes = await db.Set<SessaoConta>()
            .Where(quais)
            .Where(s => s.EncerradaEm == null && s.ExpiraEm > agora)
            .ToListAsync(cancellationToken);
        if (sessoes.Count == 0)
            return 0;

        foreach (var sessao in sessoes)
            sessao.Encerrar(agora, motivo);
        var ids = sessoes.Select(s => (Guid?)s.Id).ToList();
        var tokens = await db.Set<RefreshToken>()
            .Where(r => ids.Contains(r.SessaoId) && r.ConsumidoEm == null && r.RevogadoEm == null)
            .ToListAsync(cancellationToken);
        foreach (var token in tokens)
            token.Revogar(agora);
        return sessoes.Count;
    }
}
