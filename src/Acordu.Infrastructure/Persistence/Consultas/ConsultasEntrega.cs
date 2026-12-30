using Acordu.Application.Common;
using Acordu.Application.Entregas;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Infrastructure.Persistence.Consultas;

/// <summary>
/// O detalhe da entrega formal pelos filtros globais (F17, design §1.2 "DTOs da equipe"). Os nomes de quem marcou e de
/// quem leu vêm do cadastro na hora (<see cref="Nomes"/>; D10): a leitura guarda só o contato.
/// </summary>
public sealed class ConsultasEntrega : IConsultasEntrega
{
    private readonly AcorduDbContext _db;

    public ConsultasEntrega(AcorduDbContext db)
    {
        ArgumentNullException.ThrowIfNull(db);
        _db = db;
    }

    public async Task<EntregaDto?> DetalharAsync(Guid anexoId, CancellationToken cancellationToken = default)
    {
        var entrega = await _db.EntregasFormais.AsNoTracking().SingleOrDefaultAsync(e => e.AnexoId == anexoId, cancellationToken);
        if (entrega is null)
            return null;

        var nomeArquivo = await _db.Interacoes.AsNoTracking()
            .Where(i => i.Id == entrega.InteracaoId)
            .SelectMany(i => i.Anexos)
            .Where(a => a.Id == anexoId)
            .Select(a => a.NomeArquivo)
            .SingleOrDefaultAsync(cancellationToken) ?? string.Empty;
        var leituras = await _db.LeiturasEntrega.AsNoTracking()
            .Where(l => l.EntregaId == entrega.Id)
            .OrderBy(l => l.PrimeiraEm).ThenBy(l => l.Id)
            .ToListAsync(cancellationToken);
        var pessoas = await Nomes.DeUsuariosAsync(_db, [entrega.MarcadaPorId], cancellationToken);
        var contatos = await Nomes.DeContatosAsync(_db, leituras.Select(l => l.ContatoId), cancellationToken);

        var lista = leituras
            .Select(l => new LeituraEntregaDto(Nomes.Pessoa(l.ContatoId, contatos)!, l.Via, l.PrimeiraEm, l.UltimaEm))
            .ToList();
        var primeira = lista.Count == 0 ? null : new PrimeiraLeituraDto(lista[0].PrimeiraEm, lista[0].Contato, lista[0].Via);
        return new EntregaDto(
            entrega.AnexoId, nomeArquivo, entrega.SolicitacaoId, entrega.EnviadaEm, entrega.MarcadaEm,
            Nomes.Pessoa(entrega.MarcadaPorId, pessoas)!, primeira, lista);
    }
}
