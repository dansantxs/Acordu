using System.Globalization;
using Acordu.Application.Common;
using Acordu.Application.Recorrencias;
using Acordu.Domain.Enums;
using Acordu.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Infrastructure.Persistence.Consultas;

/// <summary>
/// Recorrências pelos filtros globais. O modelo é jsonb com conversor: projetado em memória, depois da página. Lista e
/// detalhe juntam o cliente à esquerda (a recorrência por etiqueta não tem cliente, F18e, F18f), e as leituras do F18f
/// (clientes no alvo, contratos, histórico) são LINQ pelos filtros globais, sem SQL cru (read side §8f).
/// </summary>
public sealed class ConsultasRecorrencia : IConsultasRecorrencia
{
    private readonly AcorduDbContext _db;
    private readonly ConsultaSql _sql;

    public ConsultasRecorrencia(AcorduDbContext db, ConsultaSql sql)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(sql);
        _db = db;
        _sql = sql;
    }

    /// <summary>SQL cru pela aritmética de datas (<c>date - integer</c>); o índice (status, proxima_data) cobre a varredura.</summary>
    public async Task<IReadOnlyList<Guid>> DevidasAsync(DateOnly hoje, CancellationToken cancellationToken = default) =>
        [.. (await _sql.ListarAsync<RecorrenciaDevida>(e => $"""
            SELECT id
            FROM recorrencias
            WHERE tenant_id = {e.TenantId} AND status = 'ATIVA' AND proxima_data IS NOT NULL
              AND proxima_data - regra_antecedencia_dias <= {hoje}
              AND (CAST({e.ClienteId} AS uuid) IS NULL OR cliente_id = {e.ClienteId})
            ORDER BY proxima_data, id
            """, cancellationToken)).Select(r => r.Id)];

    /// <summary>
    /// Pelos filtros globais (só o tenant do contexto, RNF-SEG-01), com a mesma comparação do filtro <c>?etiqueta=</c> da
    /// lista de clientes (<c>= ANY(etiquetas)</c>, grafia exata).
    /// </summary>
    public async Task<IReadOnlyList<ClienteNoAlvo>> ClientesNoAlvoAsync(
        string etiqueta, CancellationToken cancellationToken = default) =>
        await _db.Clientes.AsNoTracking()
            .Where(c => c.Ativo && c.Etiquetas.Contains(etiqueta))
            .OrderBy(c => c.Id)
            .Select(c => new ClienteNoAlvo(c.Id, c.ResponsavelId))
            .ToListAsync(cancellationToken);

    /// <summary>Pelo prefixo (recorrencia_id, data_referencia) do índice único das tarefas geradas (D2).</summary>
    public async Task<IReadOnlySet<Guid>> ClientesComTarefaAsync(
        Guid recorrenciaId, DateOnly dataReferencia, CancellationToken cancellationToken = default) =>
        (await _db.Tarefas.AsNoTracking()
            .Where(t => t.RecorrenciaId == recorrenciaId && t.DataReferencia == dataReferencia && t.ClienteId != null)
            .Select(t => t.ClienteId!.Value)
            .ToListAsync(cancellationToken))
        .ToHashSet();

    public async Task<ResultadoPaginado<RecorrenciaResumoDto>> ListarAsync(
        Guid? clienteId, StatusRecorrencia? status, string? ordem, Paginacao paginacao, CancellationToken cancellationToken = default)
    {
        var ordenacao = OrdemDaLista.Ler(ordem, OrdensDasListagens.Recorrencias);
        // Junção à esquerda (a por etiqueta não tem cliente). O filtro por cliente traz também as por etiqueta que o
        // alcançam hoje: cliente ativo com a etiqueta, a mesma comparação dos clientes no alvo (F18-55).
        var consulta = from r in _db.Recorrencias.AsNoTracking()
                       join cl in _db.Clientes on r.ClienteId equals (Guid?)cl.Id into doCliente
                       from cl in doCliente.DefaultIfEmpty()
                       where (clienteId == null
                              || r.ClienteId == clienteId
                              || (r.Etiqueta != null
                                  && _db.Clientes.Any(c => c.Id == clienteId && c.Ativo && c.Etiquetas.Contains(r.Etiqueta))))
                           && (status == null || r.Status == status)
                       select new { r, ClienteNome = cl == null ? null : cl.Nome };
        var total = paginacao.SemTotal ? -1 : await consulta.CountAsync(cancellationToken);
        // Padrão: ativas primeiro, pela próxima data (sem próxima por último). Pela próxima data pedida: sem próxima no fim
        // nos dois sentidos; empate pela situação e, por fim, o Id (F19-06).
        var ordenada = ordenacao switch
        {
            { Decrescente: false } =>
                consulta.OrderBy(x => x.r.ProximaData == null).ThenBy(x => x.r.ProximaData).ThenBy(x => x.r.Status).ThenBy(x => x.r.Id),
            { Decrescente: true } =>
                consulta.OrderBy(x => x.r.ProximaData == null).ThenByDescending(x => x.r.ProximaData).ThenBy(x => x.r.Status).ThenBy(x => x.r.Id),
            null => consulta.OrderBy(x => x.r.Status).ThenBy(x => x.r.ProximaData == null).ThenBy(x => x.r.ProximaData).ThenBy(x => x.r.Id),
        };
        var linhas = await ordenada
            .Skip(paginacao.Pular).Take(paginacao.TamanhoPagina)
            .ToListAsync(cancellationToken);
        var quantidades = await QuantidadesAsync(
            [.. linhas.Select(x => x.r.Etiqueta).OfType<string>().Distinct(StringComparer.Ordinal)], cancellationToken);
        return new ResultadoPaginado<RecorrenciaResumoDto>(
            [.. linhas.Select(x => new RecorrenciaResumoDto(
                x.r.Id,
                x.r.PorEtiqueta ? TipoAlvoRecorrencia.Etiqueta : TipoAlvoRecorrencia.Cliente,
                x.r.ClienteId,
                x.ClienteNome,
                x.r.Etiqueta,
                x.r.Etiqueta is { } etiqueta ? quantidades.GetValueOrDefault(etiqueta) : null,
                x.r.ContratoId,
                x.r.TipoContrato,
                x.r.Modelo.Titulo,
                x.r.Modelo.ResponsavelId,
                x.r.Regra.Periodicidade,
                x.r.ProximaData,
                x.r.Status))],
            paginacao.Pagina,
            paginacao.TamanhoPagina,
            paginacao.SemTotal ? linhas.Count : total);
    }

    public async Task<RecorrenciaDto?> DetalharAsync(Guid id, CancellationToken cancellationToken = default)
    {
        // Junção à esquerda: a recorrência por etiqueta não tem cliente (F18e).
        var linha = await (from r in _db.Recorrencias.AsNoTracking()
                           join cl in _db.Clientes on r.ClienteId equals (Guid?)cl.Id into doCliente
                           from cl in doCliente.DefaultIfEmpty()
                           where r.Id == id
                           select new
                           {
                               r,
                               ClienteNome = cl == null ? null : cl.Nome,
                               Versao = EF.Property<uint>(r, ConfiguracaoRaiz.Versao),
                           })
            .SingleOrDefaultAsync(cancellationToken);
        if (linha is null)
            return null;

        var recorrencia = linha.r;
        var modelo = recorrencia.Modelo;
        var regra = recorrencia.Regra;
        int? quantidade = recorrencia.Etiqueta is { } etiqueta
            ? await _db.Clientes.CountAsync(c => c.Ativo && c.Etiquetas.Contains(etiqueta), cancellationToken)
            : null;
        return new RecorrenciaDto(
            recorrencia.Id,
            recorrencia.PorEtiqueta ? TipoAlvoRecorrencia.Etiqueta : TipoAlvoRecorrencia.Cliente,
            recorrencia.ClienteId,
            linha.ClienteNome,
            recorrencia.Etiqueta,
            quantidade,
            recorrencia.ContratoId,
            recorrencia.TipoContrato,
            new ModeloTarefaDto(
                modelo.Titulo, modelo.Descricao, modelo.ResponsavelId, modelo.Estimativa?.Minutos, modelo.VisivelCliente,
                [.. modelo.Checklist]),
            new RegraRecorrenciaDto(regra.Periodicidade, regra.DiaReferencia, regra.AntecedenciaDias, regra.Inicio, regra.Fim),
            recorrencia.ProximaData,
            recorrencia.Status,
            linha.Versao.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Pelos filtros globais; pelo nome e, no empate, pelo Id.</summary>
    public async Task<IReadOnlyList<ClienteDoAlvo>> ClientesDoAlvoAsync(
        string? etiqueta, Guid? clienteId, CancellationToken cancellationToken = default) =>
        await _db.Clientes.AsNoTracking()
            .Where(c => c.Ativo && (etiqueta != null ? c.Etiquetas.Contains(etiqueta) : c.Id == clienteId))
            .OrderBy(c => c.Nome).ThenBy(c => c.Id)
            .Select(c => new ClienteDoAlvo(c.Id, c.Nome, c.ResponsavelId))
            .ToListAsync(cancellationToken);

    /// <summary>Uma consulta para todos os clientes (<c>cliente_id = ANY(...)</c>), as mesmas condições do <c>DoTipoNaDataAsync</c>.</summary>
    public async Task<IReadOnlyList<ContratoDoAlvo>> ContratosDoTipoAsync(
        IReadOnlyCollection<Guid> clienteIds, TipoContrato tipo, DateOnly data, CancellationToken cancellationToken = default) =>
        await _db.Contratos.AsNoTracking()
            .Where(c => clienteIds.Contains(c.ClienteId) && c.Tipo == tipo
                && c.Status != StatusContrato.Suspenso
                && c.Vigencia.Inicio <= data && (c.Vigencia.Fim == null || c.Vigencia.Fim >= data))
            .Select(c => new ContratoDoAlvo(c.Id, c.ClienteId, c.Tipo, c.Status, c.Vigencia.Inicio, c.Vigencia.Fim))
            .ToListAsync(cancellationToken);

    public async Task<ContratoDoAlvo?> ContratoAsync(Guid contratoId, CancellationToken cancellationToken = default) =>
        await _db.Contratos.AsNoTracking()
            .Where(c => c.Id == contratoId)
            .Select(c => new ContratoDoAlvo(c.Id, c.ClienteId, c.Tipo, c.Status, c.Vigencia.Inicio, c.Vigencia.Fim))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<Referencia>> EquipeAsync(CancellationToken cancellationToken = default) =>
        await (from v in _db.Vinculos.AsNoTracking()
               join u in _db.Users on v.UsuarioId equals u.Id
               where v.ClienteId == null
               orderby u.Nome, u.Id
               select new Referencia(u.Id, u.Nome))
            .ToListAsync(cancellationToken);

    public Task<bool> ExisteAsync(Guid id, CancellationToken cancellationToken = default) =>
        _db.Recorrencias.AsNoTracking().AnyAsync(r => r.Id == id, cancellationToken);

    public Task<bool> ClienteExisteAsync(Guid clienteId, CancellationToken cancellationToken = default) =>
        _db.Clientes.AsNoTracking().AnyAsync(c => c.Id == clienteId, cancellationToken);

    /// <summary>
    /// Pelo prefixo <c>recorrencia_id</c> do índice único das tarefas geradas (D2), com o nome do cliente (a tarefa gerada
    /// sempre tem cliente). O total conta só as tarefas, sem a junção.
    /// </summary>
    public async Task<ResultadoPaginado<TarefaDaRecorrenciaDto>> TarefasAsync(
        Guid recorrenciaId, Guid? clienteId, Paginacao paginacao, CancellationToken cancellationToken = default)
    {
        var tarefas = _db.Tarefas.AsNoTracking()
            .Where(t => t.RecorrenciaId == recorrenciaId && t.DataReferencia != null && t.ClienteId != null
                && (clienteId == null || t.ClienteId == clienteId));
        var total = await tarefas.CountAsync(cancellationToken);
        var itens = await (from t in tarefas
                           join c in _db.Clientes on t.ClienteId equals (Guid?)c.Id
                           orderby t.DataReferencia descending, c.Nome, c.Id, t.Id
                           select new TarefaDaRecorrenciaDto(
                               t.Id, t.DataReferencia!.Value, t.Titulo, t.Status, new Referencia(c.Id, c.Nome)))
            .Skip(paginacao.Pular).Take(paginacao.TamanhoPagina)
            .ToListAsync(cancellationToken);
        return new ResultadoPaginado<TarefaDaRecorrenciaDto>(itens, paginacao.Pagina, paginacao.TamanhoPagina, total);
    }

    /// <summary>
    /// Clientes ativos com cada etiqueta da página, numa consulta agrupada (<c>unnest(etiquetas)</c>), não uma por linha.
    /// Etiqueta sem cliente fica fora do resultado (zero).
    /// </summary>
    private async Task<Dictionary<string, int>> QuantidadesAsync(IReadOnlyList<string> etiquetas, CancellationToken cancellationToken)
    {
        if (etiquetas.Count == 0)
            return [];
        var contagens = await _db.Clientes.AsNoTracking()
            .Where(c => c.Ativo)
            .SelectMany(c => c.Etiquetas)
            .Where(e => etiquetas.Contains(e))
            .GroupBy(e => e)
            .Select(g => new { Etiqueta = g.Key, Quantidade = g.Count() })
            .ToListAsync(cancellationToken);
        var quantidades = etiquetas.ToDictionary(e => e, _ => 0, StringComparer.Ordinal);
        foreach (var c in contagens)
            quantidades[c.Etiqueta] = c.Quantidade;
        return quantidades;
    }

    /// <summary>Linha da varredura do agendador.</summary>
    private sealed class RecorrenciaDevida
    {
        public Guid Id { get; set; }
    }
}
