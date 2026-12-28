using Acordu.Application.Clientes.Importacao;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Infrastructure.Persistence.Importacao;

/// <summary>Leituras da importação de clientes pelos filtros globais: só a empresa do contexto (F21-49, F21-51).</summary>
public sealed class ImportacaoClientes : IImportacaoClientes
{
    private readonly AcorduDbContext _db;

    public ImportacaoClientes(AcorduDbContext db)
    {
        ArgumentNullException.ThrowIfNull(db);
        _db = db;
    }

    // A ordem decide qual cliente a prévia mostra quando mais de um tem o mesmo dado: o ativo, e sempre o mesmo.
    public async Task<IReadOnlyList<ClienteCadastrado>> ClientesAsync(CancellationToken cancellationToken = default) =>
        await _db.Clientes.AsNoTracking()
            .Where(c => !c.Exemplo)
            .OrderByDescending(c => c.Ativo).ThenBy(c => c.Nome).ThenBy(c => c.Id)
            .Select(c => new ClienteCadastrado(c.Id, c.Nome, c.Documento, c.Ativo))
            .ToListAsync(cancellationToken);

    // Equipe é o vínculo sem cliente, como no MembrosDaEquipe.
    public async Task<IReadOnlyList<PessoaDaEquipe>> EquipeAsync(CancellationToken cancellationToken = default) =>
        await (from v in _db.Vinculos.AsNoTracking()
               join u in _db.Users on v.UsuarioId equals u.Id
               where v.ClienteId == null
               select new PessoaDaEquipe(u.Id, u.Nome))
            .ToListAsync(cancellationToken);
}
