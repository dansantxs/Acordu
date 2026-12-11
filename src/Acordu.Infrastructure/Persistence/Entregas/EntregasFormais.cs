using Acordu.Application.Entregas;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Infrastructure.Persistence.Configurations;
using Acordu.Infrastructure.Persistence.Consultas;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Acordu.Infrastructure.Persistence.Entregas;

/// <summary>
/// Entregas formais sob os filtros do contexto e a trava da linha (F17, design D2; convenções §1, "Regra entre uma raiz da
/// empresa e uma de rastro"). Ponto revisado: a trava é o único <c>SELECT … FOR UPDATE</c> sobre <c>entregas_formais</c>, e
/// a desmarcação (F17b) e o registro da leitura (F17d) começam por ela, na transação da unidade de trabalho, aberta aqui
/// como no <c>GeradorProtocolo</c> (quem faz o commit é o <see cref="UnitOfWork"/>; numa falha, o descarte do contexto
/// desfaz e solta a trava).
/// </summary>
public sealed class EntregasFormais : IEntregasFormais
{
    private readonly AcorduDbContext _db;
    private readonly ConsultaSql _sql;

    public EntregasFormais(AcorduDbContext db, ConsultaSql sql)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(sql);
        _db = db;
        _sql = sql;
    }

    public Task<Interacao?> InteracaoDoAnexoAsync(Guid anexoId, CancellationToken cancellationToken = default) =>
        _db.Interacoes.AsNoTracking()
            .Where(i => i.Anexos.Any(a => a.Id == anexoId))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<bool> MarcadoAsync(Guid anexoId, CancellationToken cancellationToken = default) =>
        _db.EntregasFormais.AnyAsync(e => e.AnexoId == anexoId, cancellationToken);

    /// <summary>
    /// Trava pelo <see cref="ConsultaSql"/> (tenant e, no contexto do contato, cliente entre os parâmetros) e só então lê a
    /// entrega pelo EF, rastreada. A leitura das leituras (<see cref="LidaAsync"/>) é outra consulta, de propósito: em READ
    /// COMMITTED cada comando vê o que foi gravado até o início dele, e só uma consulta posterior à trava vê o que a
    /// transação que segurava a trava gravou.
    /// </summary>
    public async Task<EntregaFormal?> TravarAsync(Guid anexoId, CancellationToken cancellationToken = default)
    {
        if (_db.Database.CurrentTransaction is null)
            await _db.Database.BeginTransactionAsync(cancellationToken);

        var travadas = await _sql.ListarAsync<Guid>(e => $"""
            SELECT id AS "Value"
            FROM entregas_formais
            WHERE tenant_id = {e.TenantId}
              AND (CAST({e.ClienteId} AS uuid) IS NULL OR cliente_id = {e.ClienteId})
              AND anexo_id = {anexoId}
            FOR UPDATE
            """, cancellationToken);
        if (travadas.Count == 0)
            return null;

        var id = travadas[0];
        return await _db.EntregasFormais.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public Task<bool> LidaAsync(Guid entregaId, CancellationToken cancellationToken = default) =>
        _db.LeiturasEntrega.AnyAsync(l => l.EntregaId == entregaId, cancellationToken);

    public Task<LeituraEntrega?> LeituraAsync(Guid entregaId, Guid contatoId, ViaLeitura via, CancellationToken cancellationToken = default) =>
        _db.LeiturasEntrega.SingleOrDefaultAsync(l => l.EntregaId == entregaId && l.ContatoId == contatoId && l.Via == via, cancellationToken);

    public void Adicionar(EntregaFormal entrega) => _db.EntregasFormais.Add(entrega);

    public void AdicionarLeitura(LeituraEntrega leitura) => _db.LeiturasEntrega.Add(leitura);

    public void Remover(EntregaFormal entrega) => _db.EntregasFormais.Remove(entrega);

    public bool MarcacaoSimultanea(Exception excecao) =>
        excecao is DbUpdateException
        {
            InnerException: PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: EntregaFormalConfiguration.IndiceAnexo,
            },
        };
}
