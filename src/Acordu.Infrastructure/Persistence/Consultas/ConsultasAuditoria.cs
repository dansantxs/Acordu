using System.Linq.Expressions;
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
    private const string AlvoUsuario = "usuario";
    private const string AlvoContato = "contato";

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
            consulta = consulta.Where(await PorQuemAgiuAsync(usuarioId, cancellationToken));
        if (filtro.AlvoId is { } alvoId)
            consulta = consulta.Where(await PorAlvoAsync(alvoId, cancellationToken));

        var total = paginacao.SemTotal ? -1 : await consulta.CountAsync(cancellationToken);
        // Padrão: mais recente primeiro, Id desc. Do mais antigo: o espelho (Id asc). Os dois pelo índice (tenant_id, ocorrido_em).
        var ordenada = ordem is { Decrescente: false }
            ? consulta.OrderBy(r => r.OcorridoEm).ThenBy(r => r.Id)
            : consulta.OrderByDescending(r => r.OcorridoEm).ThenByDescending(r => r.Id);
        var linhas = await ordenada
            .Skip(paginacao.Pular).Take(paginacao.TamanhoPagina)
            .ToListAsync(cancellationToken);

        // Quem agiu e, no alvo que é uma conta, ela também: no período de um contato anonimizado, os dois saem como o contato
        // (F22-51, F22-81; convenções §1, "Nome de autor"). A trilha gravada não muda (ADR 0008).
        var autores = await Nomes.DeAutoresAsync(
            _db, linhas.SelectMany(r => new[] { QuemAgiu(r), ContaAlvo(r) }).OfType<Autoria>(), cancellationToken);
        var registros = linhas.Select(r =>
        {
            var anonimizado = ContaAlvo(r) is { } conta ? autores.Anonimizado(conta) : null;
            return new
            {
                Registro = r,
                AlvoTipo = anonimizado is null ? r.AlvoTipo : AlvoContato,
                AlvoId = anonimizado?.Id ?? r.AlvoId,
                Dados = r.Dados is null ? (JsonElement?)null : JsonDocument.Parse(r.Dados).RootElement.Clone(),
            };
        }).ToList();
        var nomes = await NomesDaEquipeAsync(
            registros.SelectMany(x => FraseAuditoria.PessoasCitadas(x.Registro.Acao, x.AlvoId, x.Dados)).Distinct().ToList(),
            cancellationToken);

        return new ResultadoPaginado<RegistroAuditoriaDto>(
            [.. registros.Select(x => new RegistroAuditoriaDto(
                x.Registro.Id,
                x.Registro.OcorridoEm,
                x.Registro.Acao,
                FraseAuditoria.Montar(x.Registro.Acao, x.AlvoId, x.Dados, nomes),
                QuemAgiu(x.Registro) is { } quem ? autores.Achar(quem) ?? new Referencia(quem.Id, "Usuário removido") : null,
                x.AlvoTipo,
                x.AlvoId,
                x.Dados,
                x.Registro.Ip))],
            paginacao.Pagina,
            paginacao.TamanhoPagina,
            paginacao.SemTotal ? linhas.Count : total);
    }

    private static Autoria? QuemAgiu(RegistroAuditoria registro) =>
        registro.UsuarioId is { } id ? new Autoria(id, registro.OcorridoEm, PapelDoAutor.Desconhecido) : null;

    private static Autoria? ContaAlvo(RegistroAuditoria registro) =>
        registro.AlvoTipo == AlvoUsuario && registro.AlvoId is { } id
            ? new Autoria(id, registro.OcorridoEm, PapelDoAutor.Desconhecido)
            : null;

    /// <summary>
    /// O filtro compara com o Id mostrado (F22-82): o da conta não traz o período do contato anonimizado, o que ligaria os
    /// dois; o do contato traz.
    /// </summary>
    private async Task<Expression<Func<RegistroAuditoria, bool>>> PorQuemAgiuAsync(Guid id, CancellationToken cancellationToken)
    {
        Expression<Func<RegistroAuditoria, bool>> filtro = r => r.UsuarioId == id;
        foreach (var (conta, _, de, ate) in await Nomes.PeriodosDoFiltroAsync(_db, id, cancellationToken))
        {
            filtro = conta == id
                ? filtro.E(r => r.OcorridoEm < de || r.OcorridoEm >= ate)
                : filtro.Ou(r => r.UsuarioId == conta && r.OcorridoEm >= de && r.OcorridoEm < ate);
        }

        return filtro;
    }

    /// <summary>Como o <see cref="PorQuemAgiuAsync"/>, só nos registros em que o alvo é uma conta.</summary>
    private async Task<Expression<Func<RegistroAuditoria, bool>>> PorAlvoAsync(Guid id, CancellationToken cancellationToken)
    {
        Expression<Func<RegistroAuditoria, bool>> filtro = r => r.AlvoId == id;
        foreach (var (conta, _, de, ate) in await Nomes.PeriodosDoFiltroAsync(_db, id, cancellationToken))
        {
            filtro = conta == id
                ? filtro.E(r => r.AlvoTipo != AlvoUsuario || r.OcorridoEm < de || r.OcorridoEm >= ate)
                : filtro.Ou(r => r.AlvoTipo == AlvoUsuario && r.AlvoId == conta && r.OcorridoEm >= de && r.OcorridoEm < ate);
        }

        return filtro;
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
