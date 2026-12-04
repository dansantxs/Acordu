using Acordu.Application.Anexos;
using Acordu.Application.Common;
using Acordu.Application.EntradaEmail.Triagem;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Infrastructure.Persistence.Consultas;

/// <summary>
/// Leitura da triagem (read side, "Triagem e entrada por e-mail"; contrato §18) pelos filtros globais: só os itens da
/// empresa do contexto (F15-78), e nenhum no contexto do contato. Do mais novo, pelo índice (tenant, recebimento).
/// </summary>
public sealed class ConsultasTriagemEmail : IConsultasTriagemEmail
{
    private readonly AcorduDbContext _db;

    public ConsultasTriagemEmail(AcorduDbContext db)
    {
        ArgumentNullException.ThrowIfNull(db);
        _db = db;
    }

    public async Task<ResultadoPaginado<ItemTriagemResumoDto>> ListarAsync(
        Paginacao paginacao, CancellationToken cancellationToken = default)
    {
        var itens = _db.ItensTriagemEmail.AsNoTracking();
        var total = await itens.CountAsync(cancellationToken);
        var pagina = await itens
            .OrderByDescending(i => i.RecebidoEm).ThenByDescending(i => i.Id)
            .Skip(paginacao.Pular).Take(paginacao.TamanhoPagina)
            .Select(i => new ItemTriagemResumoDto(
                i.Id, i.RemetenteEmail, i.RemetenteNome, i.Assunto, i.RecebidoEm, i.Motivo, i.Anexos.Count))
            .ToListAsync(cancellationToken);
        return new ResultadoPaginado<ItemTriagemResumoDto>(pagina, paginacao.Pagina, paginacao.TamanhoPagina, total);
    }

    public Task<int> PendentesAsync(CancellationToken cancellationToken = default) =>
        _db.ItensTriagemEmail.CountAsync(cancellationToken);

    public async Task<ItemTriagemDto?> DetalharAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var item = await _db.ItensTriagemEmail.AsNoTracking().SingleOrDefaultAsync(i => i.Id == id, cancellationToken);
        if (item is null)
            return null;

        var ids = item.ClientesPossiveis.ToList();
        // Os clientes e a solicitação, pelos filtros do tenant: o que sumiu (expurgado) só não aparece.
        var nomes = ids.Count == 0
            ? []
            : await _db.Clientes.AsNoTracking()
                .Where(c => ids.Contains(c.Id))
                .Select(c => new ClientePossivelDto(c.Id, c.Nome))
                .ToListAsync(cancellationToken);
        var clientes = ids.Select(clienteId => nomes.Find(c => c.Id == clienteId)).OfType<ClientePossivelDto>().ToList();
        var respondida = item.SolicitacaoRespondidaId is { } solicitacaoId
            ? await _db.Solicitacoes.AsNoTracking()
                .Where(s => s.Id == solicitacaoId)
                .Select(s => new SolicitacaoRespondidaDto(s.Id, s.Numero, s.Titulo))
                .SingleOrDefaultAsync(cancellationToken)
            : null;

        return new ItemTriagemDto(
            item.Id,
            item.RemetenteEmail,
            item.RemetenteNome,
            item.Assunto,
            item.Texto,
            item.RecebidoEm,
            item.Motivo,
            clientes,
            respondida,
            [.. item.Anexos.Select(a => new AnexoDto(a.Id, a.NomeArquivo, a.TipoConteudo, a.TamanhoBytes))],
            item.Recusados is null ? [] : [.. item.Recusados.Itens.Select(r => new AnexoRecusadoDto(r.NomeArquivo, r.Motivo))]);
    }

    public async Task<AnexoArmazenado?> AnexoAsync(Guid itemId, Guid anexoId, CancellationToken cancellationToken = default) =>
        await _db.ItensTriagemEmail.AsNoTracking()
            .Where(i => i.Id == itemId)
            .SelectMany(i => i.Anexos)
            .Where(a => a.Id == anexoId)
            .Select(a => new AnexoArmazenado(a.ChaveArmazenamento, a.NomeArquivo, a.TipoConteudo))
            .SingleOrDefaultAsync(cancellationToken);
}
