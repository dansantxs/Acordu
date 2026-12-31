using Acordu.Application.Solicitacoes;
using Acordu.Domain.Entities;
using Acordu.Infrastructure.Persistence.Consultas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Acordu.Infrastructure.Persistence.Solicitacoes;

/// <summary>
/// Ponto revisado (convenções §1, "Trava da solicitação"): o único <c>SELECT … FOR NO KEY UPDATE</c> sobre
/// <c>solicitacoes</c>. Espera outra trava igual e a gravação da solicitação, e não segura quem só inclui uma mensagem.
/// </summary>
public sealed class TravaDaSolicitacao : ITravaDaSolicitacao
{
    private readonly AcorduDbContext _db;
    private readonly ConsultaSql _sql;

    public TravaDaSolicitacao(AcorduDbContext db, ConsultaSql sql)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(sql);
        _db = db;
        _sql = sql;
    }

    /// <summary>
    /// A leitura é outro comando, de propósito: em READ COMMITTED, só uma consulta posterior à trava vê o que a transação
    /// que a segurava gravou.
    /// </summary>
    public async Task<Solicitacao?> TravarAsync(Guid solicitacaoId, CancellationToken cancellationToken = default)
    {
        if (_db.Database.CurrentTransaction is null)
            await _db.Database.BeginTransactionAsync(cancellationToken);

        var travadas = await _sql.ListarAsync<Guid>(e => $"""
            SELECT id AS "Value"
            FROM solicitacoes
            WHERE tenant_id = {e.TenantId}
              AND (CAST({e.ClienteId} AS uuid) IS NULL OR cliente_id = {e.ClienteId})
              AND id = {solicitacaoId}
            FOR NO KEY UPDATE
            """, cancellationToken);
        if (travadas.Count == 0)
            return null;

        EsquecerLeituraAnterior(solicitacaoId);
        return await _db.Solicitacoes.SingleOrDefaultAsync(s => s.Id == solicitacaoId, cancellationToken);
    }

    /// <summary>
    /// O EF devolve a instância já rastreada sem atualizar os valores dela: a de antes da trava sai do contexto, com o SLA e
    /// a solução (owned), para a consulta trazer a linha de agora.
    /// </summary>
    private void EsquecerLeituraAnterior(Guid solicitacaoId)
    {
        var anterior = _db.ChangeTracker.Entries<Solicitacao>().SingleOrDefault(e => e.Entity.Id == solicitacaoId);
        if (anterior is null)
            return;
        if (anterior.State != EntityState.Unchanged)
            throw new InvalidOperationException("A solicitação foi alterada antes da trava.");

        foreach (var parte in anterior.References.Select(r => r.TargetEntry).OfType<EntityEntry>().ToList())
            parte.State = EntityState.Detached;
        anterior.State = EntityState.Detached;
    }
}
