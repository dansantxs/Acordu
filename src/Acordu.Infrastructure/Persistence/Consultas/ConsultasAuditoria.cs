using System.Text.Json;
using Acordu.Application.Abstractions;
using Acordu.Application.Auditoria;
using Acordu.Application.Common;
using Acordu.Infrastructure.Persistence.Auditoria;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Infrastructure.Persistence.Consultas;

/// <summary>Trilha do tenant pelos filtros globais, mais recentes primeiro. Datas do filtro no fuso do tenant.</summary>
public sealed class ConsultasAuditoria : IConsultasAuditoria
{
    private readonly AcorduDbContext _db;
    private readonly ICalendarios _calendarios;

    public ConsultasAuditoria(AcorduDbContext db, ICalendarios calendarios)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(calendarios);
        _db = db;
        _calendarios = calendarios;
    }

    public async Task<ResultadoPaginado<RegistroAuditoriaDto>> ListarAsync(
        FiltroAuditoria filtro, Paginacao paginacao, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        filtro.Validar();
        var ordem = OrdemDaLista.Ler(filtro.Ordem, OrdensDasListagens.Auditoria);
        var consulta = _db.Set<RegistroAuditoria>().AsNoTracking();
        if (filtro.De is not null || filtro.Ate is not null)
        {
            var fuso = (await _calendarios.DoTenantAsync(cancellationToken)).Fuso;
            if (filtro.De is { } de)
            {
                var desde = Inicio(de, fuso);
                consulta = consulta.Where(r => r.OcorridoEm >= desde);
            }

            if (filtro.Ate is { } ate)
            {
                var antes = Inicio(ate.AddDays(1), fuso);
                consulta = consulta.Where(r => r.OcorridoEm < antes);
            }
        }

        if (!string.IsNullOrWhiteSpace(filtro.Acao))
        {
            var acao = filtro.Acao.Trim();
            consulta = consulta.Where(r => r.Acao == acao);
        }

        if (filtro.UsuarioId is { } usuarioId)
            consulta = consulta.Where(r => r.UsuarioId == usuarioId);
        if (filtro.AlvoId is { } alvoId)
            consulta = consulta.Where(r => r.AlvoId == alvoId);

        var total = paginacao.SemTotal ? -1 : await consulta.CountAsync(cancellationToken);
        // Padrão: mais recente primeiro, Id desc. Do mais antigo: o espelho (Id asc). Os dois pelo índice (tenant_id, ocorrido_em).
        var comNome = from r in consulta
                      join u in _db.Users on r.UsuarioId equals u.Id into usuarios
                      from u in usuarios.DefaultIfEmpty()
                      select new { r, Nome = u != null ? u.Nome : null };
        var ordenada = ordem is { Decrescente: false }
            ? comNome.OrderBy(x => x.r.OcorridoEm).ThenBy(x => x.r.Id)
            : comNome.OrderByDescending(x => x.r.OcorridoEm).ThenByDescending(x => x.r.Id);
        var linhas = await ordenada
            .Skip(paginacao.Pular).Take(paginacao.TamanhoPagina)
            .ToListAsync(cancellationToken);

        var registros = linhas.Select(x => (x.r, x.Nome, Dados: x.r.Dados is null ? (JsonElement?)null : JsonDocument.Parse(x.r.Dados).RootElement.Clone())).ToList();
        var nomes = await NomesDaEquipeAsync(
            registros.SelectMany(x => FraseAuditoria.PessoasCitadas(x.r.Acao, x.r.AlvoId, x.Dados)).Distinct().ToList(),
            cancellationToken);

        return new ResultadoPaginado<RegistroAuditoriaDto>(
            [.. registros.Select(x => new RegistroAuditoriaDto(
                x.r.Id,
                x.r.OcorridoEm,
                x.r.Acao,
                FraseAuditoria.Montar(x.r.Acao, x.r.AlvoId, x.Dados, nomes),
                x.r.UsuarioId is { } id ? new Referencia(id, x.Nome ?? "Usuário removido") : null,
                x.r.AlvoTipo,
                x.r.AlvoId,
                x.Dados,
                x.r.Ip))],
            paginacao.Pagina,
            paginacao.TamanhoPagina,
            paginacao.SemTotal ? linhas.Count : total);
    }

    /// <summary>Pelos filtros globais: só as solicitações do tenant do contexto (RNF-SEG-01).</summary>
    public async Task<IReadOnlyDictionary<Guid, int>> NumerosDasSolicitacoesAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
            return new Dictionary<Guid, int>();
        var lista = ids.Distinct().ToList();
        return await _db.Solicitacoes.AsNoTracking()
            .Where(s => lista.Contains(s.Id))
            .Select(s => new { s.Id, s.Numero })
            .ToDictionaryAsync(s => s.Id, s => s.Numero, cancellationToken);
    }

    /// <summary>
    /// Nomes de quem a frase cita e ainda está na equipe deste tenant (vínculo sem cliente, pelo filtro global), numa consulta
    /// só para a página; quem saiu fica de fora e vira "uma pessoa que já saiu da equipe" (D5 do F19, como o <c>GET /equipe</c>).
    /// </summary>
    private async Task<IReadOnlyDictionary<Guid, string>> NomesDaEquipeAsync(List<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
            return new Dictionary<Guid, string>();
        var pessoas = await (from v in _db.Vinculos.AsNoTracking()
                             join u in _db.Users on v.UsuarioId equals u.Id
                             where v.ClienteId == null && ids.Contains(v.UsuarioId)
                             select new { u.Id, u.Nome })
            .ToListAsync(cancellationToken);
        return pessoas.DistinctBy(p => p.Id).ToDictionary(p => p.Id, p => p.Nome);
    }

    private static DateTimeOffset Inicio(DateOnly dia, TimeZoneInfo fuso)
    {
        var local = dia.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, fuso.GetUtcOffset(local)).ToUniversalTime();
    }
}
