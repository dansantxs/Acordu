using Acordu.Application.EntradaEmail;
using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;
using Acordu.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Acordu.Infrastructure.Persistence.EntradaEmail;

/// <summary>
/// Registro de entrada no tenant do contexto, sob os filtros (design do F15, D6), e as contagens dos limites sobre ele
/// (F15n, D12; <see cref="LimitesDeEntrada"/>): o filtro de tenant faz cada empresa contar só o que é dela (F15-91).
/// </summary>
public sealed class EmailsRecebidos : IEmailsRecebidos, IContagensDeEntrada
{
    private readonly AcorduDbContext _db;

    public EmailsRecebidos(AcorduDbContext db)
    {
        ArgumentNullException.ThrowIfNull(db);
        _db = db;
    }

    public Task<bool> ExisteAsync(string chaveEntrada, CancellationToken cancellationToken = default) =>
        _db.EmailsRecebidos.AnyAsync(e => e.ChaveEntrada == chaveEntrada, cancellationToken);

    public Task<AnexosRecusados?> RecusadosDaAberturaAsync(Guid solicitacaoId, CancellationToken cancellationToken = default) =>
        _db.EmailsRecebidos.AsNoTracking()
            // A resposta na conversa (MENSAGEM, F15i) também aponta a solicitação; os recusados são só os da abertura.
            .Where(e => e.SolicitacaoId == solicitacaoId && e.Resultado == ResultadoEntradaEmail.Solicitacao)
            .OrderBy(e => e.RecebidoEm)
            .Select(e => e.Recusados)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<AnexosRecusados?> RecusadosAsync(Guid emailRecebidoId, CancellationToken cancellationToken = default) =>
        _db.EmailsRecebidos.AsNoTracking()
            .Where(e => e.Id == emailRecebidoId)
            .Select(e => e.Recusados)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<int> DaEmpresaAsync(DateTimeOffset desde, CancellationToken cancellationToken = default)
    {
        var inicio = desde.ToUniversalTime();
        return _db.EmailsRecebidos.AsNoTracking()
            .Where(e => e.RecebidoEm >= inicio)
            .Where(e => e.Resultado == ResultadoEntradaEmail.Solicitacao
                || e.Resultado == ResultadoEntradaEmail.Mensagem
                || e.Resultado == ResultadoEntradaEmail.Triagem)
            .CountAsync(cancellationToken);
    }

    public Task<int> DoRemetenteAsync(string remetenteHash, DateTimeOffset desde, CancellationToken cancellationToken = default)
    {
        var inicio = desde.ToUniversalTime();
        return _db.EmailsRecebidos.AsNoTracking()
            .Where(e => e.RemetenteHash == remetenteHash && e.RecebidoEm >= inicio)
            .Where(e => e.Resultado == ResultadoEntradaEmail.Solicitacao || e.Resultado == ResultadoEntradaEmail.Triagem)
            .CountAsync(cancellationToken);
    }

    public Task<int> DaSolicitacaoAsync(Guid solicitacaoId, DateTimeOffset desde, CancellationToken cancellationToken = default)
    {
        var inicio = desde.ToUniversalTime();
        return _db.EmailsRecebidos.AsNoTracking()
            .Where(e => e.SolicitacaoId == solicitacaoId && e.Resultado == ResultadoEntradaEmail.Mensagem && e.RecebidoEm >= inicio)
            .CountAsync(cancellationToken);
    }

    public Task<bool> HouveRetidoAsync(DateTimeOffset desde, CancellationToken cancellationToken = default)
    {
        var inicio = desde.ToUniversalTime();
        return _db.EmailsRecebidos.AsNoTracking()
            .AnyAsync(e => e.Resultado == ResultadoEntradaEmail.Retido && e.RecebidoEm >= inicio, cancellationToken);
    }

    /// <summary>
    /// A gravação esbarrou no índice único da chave: outra entrega igual gravou entre a conferência e o commit (a corrida
    /// de duas repetições do servidor de origem). É repetição, não erro.
    /// </summary>
    public static bool ChaveRepetida(DbUpdateException excecao)
    {
        ArgumentNullException.ThrowIfNull(excecao);
        return excecao.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: EmailRecebidoConfiguration.IndiceChave,
        };
    }
}
