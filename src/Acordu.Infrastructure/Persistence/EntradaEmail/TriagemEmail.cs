using Acordu.Application.EntradaEmail.Triagem;
using Acordu.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Infrastructure.Persistence.EntradaEmail;

/// <summary>
/// Os itens da triagem para as ações da equipe (design do F15, D10), sob os filtros do tenant do contexto (o contato nunca
/// acha um). A remoção vai no <c>DELETE ... WHERE xmin = ...</c> do EF: se outra pessoa apagou o item depois da leitura, o
/// Postgres espera o bloqueio dela, não acha a linha e o EF lança <see cref="DbUpdateConcurrencyException"/> (F15-81).
/// </summary>
public sealed class TriagemEmail : ITriagemEmail
{
    private readonly AcorduDbContext _db;

    public TriagemEmail(AcorduDbContext db)
    {
        ArgumentNullException.ThrowIfNull(db);
        _db = db;
    }

    public async Task<ItemTriagemEmail?> ObterAsync(Guid id, CancellationToken cancellationToken = default) =>
        await _db.ItensTriagemEmail.SingleOrDefaultAsync(i => i.Id == id, cancellationToken);

    public async Task<bool> ExisteAsync(Guid id, CancellationToken cancellationToken = default) =>
        await _db.ItensTriagemEmail.AsNoTracking().AnyAsync(i => i.Id == id, cancellationToken);

    public void Remover(ItemTriagemEmail item) => _db.ItensTriagemEmail.Remove(item);

    /// <summary>
    /// A versão não bateu no item ou num anexo dele (owned, removido no mesmo <c>SaveChanges</c>, que pode vir antes do
    /// item): o item já saiu da triagem.
    /// </summary>
    public bool SaiuNoMeio(Exception excecao) =>
        excecao is DbUpdateConcurrencyException concorrencia
        && concorrencia.Entries.Any(e =>
            e.Entity is ItemTriagemEmail
            || e.Metadata.FindOwnership()?.PrincipalEntityType.ClrType == typeof(ItemTriagemEmail));
}
