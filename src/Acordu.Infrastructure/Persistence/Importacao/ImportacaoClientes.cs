using Acordu.Application.Clientes.Importacao;
using Acordu.Domain.Entities;
using Acordu.Infrastructure.Persistence.Configurations;
using Acordu.Infrastructure.Persistence.Consultas;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Acordu.Infrastructure.Persistence.Importacao;

/// <summary>
/// Leituras da importação de clientes e contatos pelos filtros globais, só a empresa do contexto (F21-49, F21-51), e a trava por
/// empresa (design do F21, D8; convenções §1, "Trava por empresa").
/// </summary>
public sealed class ImportacaoClientes : IImportacaoClientes
{
    private readonly AcorduDbContext _db;
    private readonly ConsultaSql _sql;

    public ImportacaoClientes(AcorduDbContext db, ConsultaSql sql)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(sql);
        _db = db;
        _sql = sql;
    }

    /// <summary>
    /// <c>pg_advisory_xact_lock</c> na transação da unidade de trabalho, aberta aqui como no <c>GeradorProtocolo</c>: o commit
    /// ou o rollback a solta. É da transação, e não da sessão, porque o pooler do Neon troca a conexão entre transações (ADR
    /// 0010, item 6). A chave vem do tenant com um prefixo próprio, para não coincidir com a de outra trava.
    /// </summary>
    public async Task TravarAsync(CancellationToken cancellationToken = default)
    {
        if (_db.Database.CurrentTransaction is null)
            await _db.Database.BeginTransactionAsync(cancellationToken);
        await _sql.ListarAsync<int>(e => $"""
            SELECT 1 AS "Value"
            FROM pg_advisory_xact_lock(hashtextextended('importacao:' || CAST({e.TenantId} AS text), 0))
            """, cancellationToken);
    }

    // A ordem decide qual cliente a prévia mostra quando mais de um tem o mesmo dado: o ativo, e sempre o mesmo.
    public async Task<IReadOnlyList<ClienteCadastrado>> ClientesAsync(CancellationToken cancellationToken = default) =>
        await _db.Clientes.AsNoTracking()
            .Where(c => !c.Exemplo)
            .OrderByDescending(c => c.Ativo).ThenBy(c => c.Nome).ThenBy(c => c.Id)
            .Select(c => new ClienteCadastrado(c.Id, c.Nome, c.Documento, c.Ativo))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ContatoCadastrado>> ContatosAtivosAsync(
        IReadOnlyCollection<Guid> clientes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(clientes);
        return await _db.Clientes.AsNoTracking()
            .Where(c => clientes.Contains(c.Id))
            .SelectMany(c => c.Contatos.Where(x => x.Ativo), (c, x) => new ContatoCadastrado(c.Id, x.Email))
            .ToListAsync(cancellationToken);
    }

    // Rastreados: os contatos novos entram pelo domínio. Só inserir um contato não altera a linha do cliente, então a
    // edição da ficha no mesmo instante não conflita nem se perde.
    public async Task<IReadOnlyList<Cliente>> ClientesComContatosAsync(
        IReadOnlyCollection<Guid> clientes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(clientes);
        return await _db.Clientes.Where(c => clientes.Contains(c.Id)).ToListAsync(cancellationToken);
    }

    // Equipe é o vínculo sem cliente, como no MembrosDaEquipe.
    public async Task<IReadOnlyList<PessoaDaEquipe>> EquipeAsync(CancellationToken cancellationToken = default) =>
        await (from v in _db.Vinculos.AsNoTracking()
               join u in _db.Users on v.UsuarioId equals u.Id
               where v.ClienteId == null
               select new PessoaDaEquipe(u.Id, u.Nome))
            .ToListAsync(cancellationToken);

    public bool ContatoSimultaneo(Exception excecao) =>
        excecao is DbUpdateException
        {
            InnerException: PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: ClienteConfiguration.IndiceContatoAtivo,
            },
        };
}
