using Acordu.Application.Abstractions;
using Acordu.Infrastructure.Persistence;

namespace Acordu.Infrastructure.Seguranca;

/// <summary>A <see cref="TravaDaConta"/> na transação da unidade de trabalho, aberta aqui como no <c>GeradorProtocolo</c>.</summary>
internal sealed class TravaDaContaNaUnidade : ITravaDaConta
{
    private readonly AcorduDbContext _db;

    public TravaDaContaNaUnidade(AcorduDbContext db)
    {
        ArgumentNullException.ThrowIfNull(db);
        _db = db;
    }

    public async Task TravarAsync(Guid usuarioId, CancellationToken cancellationToken = default)
    {
        if (_db.Database.CurrentTransaction is null)
            await _db.Database.BeginTransactionAsync(cancellationToken);
        await TravaDaConta.TravarAsync(_db, usuarioId, cancellationToken);
    }
}
