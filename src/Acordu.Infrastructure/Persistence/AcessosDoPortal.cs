using Acordu.Application.AcessosPortal;
using Acordu.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Infrastructure.Persistence;

/// <summary>Consultas do acesso ao portal, rastreadas e sob os filtros do contexto (tenant da equipe).</summary>
public sealed class AcessosDoPortal : IAcessosDoPortal
{
    private readonly AcorduDbContext _db;

    public AcessosDoPortal(AcorduDbContext db)
    {
        ArgumentNullException.ThrowIfNull(db);
        _db = db;
    }

    public async Task<IReadOnlyList<ConvitePortal>> ConvitesPendentesAsync(Guid contatoId, CancellationToken cancellationToken = default) =>
        await _db.ConvitesPortal
            .Where(c => c.ContatoId == contatoId && c.AceitoEm == null && c.RevogadoEm == null)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<AcessoPortal>> LinksNaoRevogadosAsync(Guid contatoId, CancellationToken cancellationToken = default) =>
        await _db.AcessosPortal
            .Where(a => a.ContatoId == contatoId && a.RevogadoEm == null)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<AcessoPortal>> LinksNaoRevogadosAsync(
        Guid solicitacaoId, Guid contatoId, CancellationToken cancellationToken = default)
    {
        // O EF devolveria a instância já rastreada com os valores de antes da trava.
        Esquecer(solicitacaoId, contatoId);
        return await _db.AcessosPortal
            .Where(a => a.SolicitacaoId == solicitacaoId && a.ContatoId == contatoId && a.RevogadoEm == null)
            .ToListAsync(cancellationToken);
    }

    public Task<DateTimeOffset?> UltimaEmissaoAsync(
        Guid solicitacaoId, Guid contatoId, CancellationToken cancellationToken = default) =>
        _db.AcessosPortal
            .Where(a => a.SolicitacaoId == solicitacaoId && a.ContatoId == contatoId)
            .MaxAsync(a => (DateTimeOffset?)a.EmitidoEm, cancellationToken);

    /// <summary>
    /// Depois de um erro do banco, a transação fica abortada e recusa todo comando até o rollback, que o descarte dela faz.
    /// Se quem falhou foi o <c>SalvarAsync</c>, ele já a encerrou.
    /// </summary>
    public async Task DesfazerAsync(Guid solicitacaoId, Guid contatoId)
    {
        Esquecer(solicitacaoId, contatoId);
        if (_db.Database.CurrentTransaction is { } transacao)
            await transacao.DisposeAsync();
    }

    private void Esquecer(Guid solicitacaoId, Guid contatoId)
    {
        foreach (var lido in _db.ChangeTracker.Entries<AcessoPortal>()
            .Where(e => e.State != EntityState.Added && e.Entity.SolicitacaoId == solicitacaoId && e.Entity.ContatoId == contatoId)
            .ToList())
        {
            lido.State = EntityState.Detached;
        }
    }
}
