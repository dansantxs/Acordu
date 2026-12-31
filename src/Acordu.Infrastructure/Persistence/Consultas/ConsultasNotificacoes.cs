using Acordu.Application.Common;
using Acordu.Application.Notificacoes;
using Acordu.Infrastructure.Persistence.Notificacoes;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Infrastructure.Persistence.Consultas;

/// <summary>
/// Sino do usuário pelos filtros globais (tenant), sempre restrito ao próprio usuário e às categorias que esta versão
/// conhece: a desconhecida não aparece, não conta e não é marcada como lida, e volta com a versão que a conhece (F23-124).
/// </summary>
public sealed class ConsultasNotificacoes : IConsultasNotificacoes
{
    private readonly AcorduDbContext _db;

    public ConsultasNotificacoes(AcorduDbContext db)
    {
        ArgumentNullException.ThrowIfNull(db);
        _db = db;
    }

    public async Task<NotificacoesDto> ListarAsync(
        Guid usuarioId, bool apenasNaoLidas, Paginacao paginacao, CancellationToken cancellationToken = default)
    {
        var doUsuario = DoUsuario(usuarioId).AsNoTracking();
        var naoLidas = await doUsuario.CountAsync(n => n.LidaEm == null, cancellationToken);
        var consulta = apenasNaoLidas ? doUsuario.Where(n => n.LidaEm == null) : doUsuario;
        var total = apenasNaoLidas ? naoLidas : await consulta.CountAsync(cancellationToken);
        var linhas = await consulta
            .OrderByDescending(n => n.CriadaEm).ThenByDescending(n => n.Id)
            .Skip(paginacao.Pular).Take(paginacao.TamanhoPagina)
            .ToListAsync(cancellationToken);
        var titulos = await TitulosDasEntregasAsync(linhas, cancellationToken);
        return new NotificacoesDto(
            [.. linhas.Select(n => new NotificacaoDto(
                n.Id, Notificacao.DeTexto(n.Categoria), titulos.GetValueOrDefault(n.Id, n.Titulo), n.Link is null ? null : new Uri(n.Link), n.CriadaEm, n.LidaEm))],
            paginacao.Pagina,
            paginacao.TamanhoPagina,
            total,
            naoLidas);
    }

    /// <summary>
    /// O título de cada "Entrega lida" da página, pelo Id da notificação, montado do que a entrega aponta agora (F22-17,
    /// F22-79, F22-80; design do F22, D6). O gravado é ignorado: o anterior ao F22 traz o nome do contato, e não há como
    /// cortá-lo com segurança, porque o nome do arquivo é livre. Entrega que não existe mais: sem número nem nome.
    /// </summary>
    private async Task<Dictionary<Guid, string>> TitulosDasEntregasAsync(
        IReadOnlyList<Notificacao> linhas, CancellationToken cancellationToken)
    {
        var avisos = linhas
            .Where(n => n.Chave.StartsWith(AvisosDeEntrega.PrefixoDaChave, StringComparison.Ordinal))
            .ToDictionary(n => n.Id, n => Guid.TryParse(n.Chave.AsSpan(AvisosDeEntrega.PrefixoDaChave.Length), out var id) ? id : Guid.Empty);
        if (avisos.Count == 0)
            return [];

        var ids = avisos.Values.Distinct().ToList();
        var entregas = await (from e in _db.EntregasFormais.AsNoTracking()
                              where ids.Contains(e.Id)
                              join s in _db.Solicitacoes on e.SolicitacaoId equals s.Id
                              select new
                              {
                                  e.Id,
                                  s.Numero,
                                  Arquivo = _db.Interacoes.Where(i => i.Id == e.InteracaoId).SelectMany(i => i.Anexos)
                                      .Where(a => a.Id == e.AnexoId).Select(a => a.NomeArquivo).FirstOrDefault(),
                                  Leitor = _db.LeiturasEntrega.Where(l => l.EntregaId == e.Id)
                                      .OrderBy(l => l.PrimeiraEm).ThenBy(l => l.Id).Select(l => (Guid?)l.ContatoId).FirstOrDefault(),
                              })
            .ToDictionaryAsync(e => e.Id, cancellationToken);
        var leitores = await Nomes.DeContatosAsync(_db, entregas.Values.Select(e => e.Leitor).OfType<Guid>(), cancellationToken);
        return avisos.ToDictionary(
            a => a.Key,
            a => entregas.TryGetValue(a.Value, out var e)
                ? AvisosDeEntrega.Titulo(
                    e.Numero,
                    e.Arquivo ?? AvisosDeEntrega.ArquivoSemNome,
                    e.Leitor is { } leitor ? leitores.GetValueOrDefault(leitor, AvisosDeEntrega.ContatoSemNome) : AvisosDeEntrega.ContatoSemNome)
                : AvisosDeEntrega.TituloSemEntrega);
    }

    public async Task<bool> MarcarLidaAsync(Guid usuarioId, Guid notificacaoId, DateTimeOffset agora, CancellationToken cancellationToken = default)
    {
        var doUsuario = DoUsuario(usuarioId).Where(n => n.Id == notificacaoId);
        if (!await doUsuario.AnyAsync(cancellationToken))
            return false;
        // Idempotente: marcar de novo mantém o primeiro instante.
        await doUsuario.Where(n => n.LidaEm == null).ExecuteUpdateAsync(n => n.SetProperty(x => x.LidaEm, (DateTimeOffset?)agora), cancellationToken);
        return true;
    }

    public Task<int> MarcarTodasAsync(Guid usuarioId, DateTimeOffset agora, CancellationToken cancellationToken = default) =>
        DoUsuario(usuarioId)
            .Where(n => n.LidaEm == null)
            .ExecuteUpdateAsync(n => n.SetProperty(x => x.LidaEm, (DateTimeOffset?)agora), cancellationToken);

    private IQueryable<Notificacao> DoUsuario(Guid usuarioId) =>
        _db.Set<Notificacao>().Where(n => n.UsuarioId == usuarioId && Notificacao.Conhecidas.Contains(n.Categoria));
}
