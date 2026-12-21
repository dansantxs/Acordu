using System.Globalization;
using Acordu.Application.Common;
using Acordu.Application.Contratos;
using Acordu.Infrastructure.Persistence.Configurations;
using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Infrastructure.Persistence.Consultas;

/// <summary>Consumo de contrato do read side §3: soma os minutos no banco (index-only scan no índice com INCLUDE) e faz a conta pelo <see cref="CalculoConsumo"/>.</summary>
public sealed class ConsultasContrato : IConsultasContrato
{
    private readonly AcorduDbContext _db;
    private readonly ConsultaSql _sql;

    public ConsultasContrato(AcorduDbContext db, ConsultaSql sql)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(sql);
        _db = db;
        _sql = sql;
    }

    public async Task<ConsumoContratoDto?> ConsumoAsync(
        Guid contratoId, MesReferencia periodo, DateOnly hoje, CancellationToken cancellationToken = default)
    {
        // Leitura do contrato pelos filtros globais: outro tenant ou outro cliente → nulo.
        var contrato = await _db.Contratos.AsNoTracking()
            .Where(c => c.Id == contratoId)
            .Select(c => new { c.Tipo, c.Franquia, Fechados = EF.Property<List<DateOnly>>(c, ContratoConfiguration.DatasFechadas) })
            .SingleOrDefaultAsync(cancellationToken);
        if (contrato is null)
            return null;

        var inicio = periodo.PrimeiroDia;
        var fim = periodo.UltimoDia;
        var ate = hoje < fim ? hoje : fim;

        var horas = (await _sql.ListarAsync<SomasApontamentos>(e => $"""
            SELECT
                coalesce(sum(duracao_minutos) FILTER (WHERE faturavel AND data BETWEEN {inicio} AND {fim}), 0)::int AS consumido,
                coalesce(sum(duracao_minutos) FILTER (WHERE NOT faturavel AND data BETWEEN {inicio} AND {fim}), 0)::int AS nao_faturavel,
                coalesce(sum(duracao_minutos) FILTER (WHERE faturavel AND data <= {ate}), 0)::int AS consumido_acumulado
            FROM apontamentos
            WHERE tenant_id = {e.TenantId} AND contrato_id = {contratoId}
              AND (CAST({e.ClienteId} AS uuid) IS NULL OR cliente_id = {e.ClienteId})
            """, cancellationToken)).Single();

        var ajustes = (await _sql.ListarAsync<SomaAjustes>(e => $"""
            SELECT
                coalesce(sum(quantidade_minutos) FILTER (WHERE data BETWEEN {inicio} AND {fim}), 0)::int AS no_periodo,
                coalesce(sum(quantidade_minutos) FILTER (WHERE data <= {ate}), 0)::int AS acumulado
            FROM ajustes_saldo
            WHERE tenant_id = {e.TenantId} AND contrato_id = {contratoId}
              AND (CAST({e.ClienteId} AS uuid) IS NULL OR cliente_id = {e.ClienteId})
            """, cancellationToken)).Single();

        var somas = new SomasConsumo(
            horas.Consumido, horas.NaoFaturavel, horas.ConsumidoAcumulado, ajustes.NoPeriodo, ajustes.Acumulado);
        var consumo = CalculoConsumo.Calcular(contratoId, contrato.Tipo, periodo, contrato.Franquia?.Minutos, somas);
        return consumo with { PeriodoFechado = contrato.Fechados.Contains(periodo.PrimeiroDia) };
    }

    public async Task<SomasEvolucaoConsumo?> SomasEvolucaoAsync(
        Guid contratoId, MesReferencia ultimoMes, DateOnly hoje, CancellationToken cancellationToken = default)
    {
        // Leitura do contrato pelos filtros globais: outro tenant ou outro cliente → nulo, sem somar nada.
        var contrato = await _db.Contratos.AsNoTracking()
            .Where(c => c.Id == contratoId)
            .Select(c => new
            {
                c.Tipo,
                c.Franquia,
                c.Vigencia.Inicio,
                c.Vigencia.Fim,
                Fechados = EF.Property<List<DateOnly>>(c, ContratoConfiguration.DatasFechadas),
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (contrato is null)
            return null;

        var fim = ultimoMes.UltimoDia;

        // Duas consultas agrupadas por mês, desde o primeiro apontamento ou ajuste (o acumulado do banco de horas não tem
        // começo), no índice (tenant_id, contrato_id, data) de cada tabela (read side §3.5 e §9).
        var horas = await _sql.ListarAsync<SomaApontamentosDoMes>(e => $"""
            SELECT
                date_trunc('month', data::timestamp)::date AS mes,
                coalesce(sum(duracao_minutos) FILTER (WHERE faturavel), 0)::int AS consumido,
                coalesce(sum(duracao_minutos) FILTER (WHERE NOT faturavel), 0)::int AS nao_faturavel,
                coalesce(sum(duracao_minutos) FILTER (WHERE faturavel AND data <= {hoje}), 0)::int AS consumido_ate_hoje
            FROM apontamentos
            WHERE tenant_id = {e.TenantId} AND contrato_id = {contratoId} AND data <= {fim}
              AND (CAST({e.ClienteId} AS uuid) IS NULL OR cliente_id = {e.ClienteId})
            GROUP BY date_trunc('month', data::timestamp)
            """, cancellationToken);

        var ajustes = await _sql.ListarAsync<SomaAjustesDoMes>(e => $"""
            SELECT
                date_trunc('month', data::timestamp)::date AS mes,
                coalesce(sum(quantidade_minutos), 0)::int AS ajustes,
                coalesce(sum(quantidade_minutos) FILTER (WHERE data <= {hoje}), 0)::int AS ajustes_ate_hoje
            FROM ajustes_saldo
            WHERE tenant_id = {e.TenantId} AND contrato_id = {contratoId} AND data <= {fim}
              AND (CAST({e.ClienteId} AS uuid) IS NULL OR cliente_id = {e.ClienteId})
            GROUP BY date_trunc('month', data::timestamp)
            """, cancellationToken);

        var horasPorMes = horas.ToDictionary(h => h.Mes);
        var ajustesPorMes = ajustes.ToDictionary(j => j.Mes);
        var meses = horasPorMes.Keys.Union(ajustesPorMes.Keys)
            .Select(dia =>
            {
                var h = horasPorMes.GetValueOrDefault(dia);
                var j = ajustesPorMes.GetValueOrDefault(dia);
                return new SomasDoMes(
                    MesReferencia.De(dia),
                    h?.Consumido ?? 0,
                    h?.NaoFaturavel ?? 0,
                    h?.ConsumidoAteHoje ?? 0,
                    j?.Ajustes ?? 0,
                    j?.AjustesAteHoje ?? 0);
            })
            .ToList();

        return new SomasEvolucaoConsumo(
            contrato.Tipo,
            contrato.Franquia?.Minutos,
            contrato.Inicio,
            contrato.Fim,
            [.. contrato.Fechados.Select(MesReferencia.De)],
            meses);
    }

    public async Task<ResultadoPaginado<ContratoResumoDto>> ListarAsync(
        Guid? clienteId, StatusContrato? status, string? ordem, Paginacao paginacao, CancellationToken cancellationToken = default)
    {
        var ordenacao = OrdemDaLista.Ler(ordem, OrdensDasListagens.Contratos);
        var consulta = from c in _db.Contratos.AsNoTracking()
                       join cl in _db.Clientes on c.ClienteId equals cl.Id
                       where (clienteId == null || c.ClienteId == clienteId) && (status == null || c.Status == status)
                       select new { c, ClienteNome = cl.Nome };
        // A exportação (F19e) lê sem contar: as linhas vêm de uma leitura só, e o total é a quantidade lida.
        var total = paginacao.SemTotal ? -1 : await consulta.CountAsync(cancellationToken);
        // Padrão: nome do cliente, início mais recente, Id. Empate de uma ordem pedida: a padrão e, por fim, o Id (F19-06).
        var ordenada = ordenacao switch
        {
            { Campo: "clienteNome", Decrescente: true } =>
                consulta.OrderByDescending(x => x.ClienteNome).ThenByDescending(x => x.c.Vigencia.Inicio).ThenBy(x => x.c.Id),
            { Campo: "inicio", Decrescente: false } =>
                consulta.OrderBy(x => x.c.Vigencia.Inicio).ThenBy(x => x.ClienteNome).ThenBy(x => x.c.Id),
            { Campo: "inicio" } =>
                consulta.OrderByDescending(x => x.c.Vigencia.Inicio).ThenBy(x => x.ClienteNome).ThenBy(x => x.c.Id),
            _ => consulta.OrderBy(x => x.ClienteNome).ThenByDescending(x => x.c.Vigencia.Inicio).ThenBy(x => x.c.Id),
        };
        var linhas = await ordenada
            .Skip(paginacao.Pular).Take(paginacao.TamanhoPagina)
            .ToListAsync(cancellationToken);
        return new ResultadoPaginado<ContratoResumoDto>(
            [.. linhas.Select(x => new ContratoResumoDto(
                x.c.Id, x.c.ClienteId, x.ClienteNome, x.c.Tipo, x.c.Vigencia.Inicio, x.c.Vigencia.Fim, x.c.Franquia?.Minutos, x.c.Status))],
            paginacao.Pagina,
            paginacao.TamanhoPagina,
            paginacao.SemTotal ? linhas.Count : total);
    }

    public async Task<ContratoDto?> DetalharAsync(Guid id, DateOnly hoje, CancellationToken cancellationToken = default)
    {
        var linha = await (from c in _db.Contratos.AsNoTracking()
                           join cl in _db.Clientes on c.ClienteId equals cl.Id
                           where c.Id == id
                           select new { c, ClienteNome = cl.Nome, Versao = EF.Property<uint>(c, ConfiguracaoRaiz.Versao) })
            .SingleOrDefaultAsync(cancellationToken);
        if (linha is null)
            return null;

        var contrato = linha.c;
        var consumo = await ConsumoAsync(id, MesReferencia.De(hoje), hoje, cancellationToken);
        return new ContratoDto(
            contrato.Id,
            contrato.ClienteId,
            linha.ClienteNome,
            contrato.Tipo,
            contrato.Vigencia.Inicio,
            contrato.Vigencia.Fim,
            contrato.Franquia?.Minutos,
            contrato.Status,
            [.. contrato.Sla.Prazos.Select(p => new PrazoSlaDto(p.Prioridade, p.PrimeiraResposta.Minutos, p.Resolucao.Minutos))],
            [.. contrato.PeriodosFechados.Select(p => p.ToString())],
            linha.Versao.ToString(CultureInfo.InvariantCulture),
            consumo!);
    }

    public Task<bool> ExisteAtivoSobrepostoAsync(
        Guid clienteId, TipoContrato tipo, Periodo vigencia, Guid? ignorar, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(vigencia);
        var inicio = vigencia.Inicio;
        var fim = vigencia.Fim ?? DateOnly.MaxValue;
        return _db.Contratos.AnyAsync(
            c => (ignorar == null || c.Id != ignorar)
                && c.ClienteId == clienteId
                && c.Tipo == tipo
                && c.Status == StatusContrato.Ativo
                && c.Vigencia.Inicio <= fim
                && (c.Vigencia.Fim == null || c.Vigencia.Fim >= inicio),
            cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> VigentesDoClienteAsync(Guid clienteId, DateOnly hoje, CancellationToken cancellationToken = default) =>
        await _db.Contratos.AsNoTracking()
            .Where(c => c.ClienteId == clienteId && c.Status == StatusContrato.Ativo
                && c.Vigencia.Inicio <= hoje && (c.Vigencia.Fim == null || c.Vigencia.Fim >= hoje))
            .Select(c => c.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ContratoDoTipo>> DoTipoNaDataAsync(
        Guid clienteId, TipoContrato tipo, DateOnly data, CancellationToken cancellationToken = default) =>
        await _db.Contratos.AsNoTracking()
            .Where(c => c.ClienteId == clienteId && c.Tipo == tipo && c.Status != StatusContrato.Suspenso
                && c.Vigencia.Inicio <= data && (c.Vigencia.Fim == null || c.Vigencia.Fim >= data))
            .Select(c => new ContratoDoTipo(c.Id, c.Status, c.Vigencia.Inicio))
            .ToListAsync(cancellationToken);

    private sealed class SomasApontamentos
    {
        public int Consumido { get; set; }

        public int NaoFaturavel { get; set; }

        public int ConsumidoAcumulado { get; set; }
    }

    private sealed class SomaApontamentosDoMes
    {
        public DateOnly Mes { get; set; }

        public int Consumido { get; set; }

        public int NaoFaturavel { get; set; }

        public int ConsumidoAteHoje { get; set; }
    }

    private sealed class SomaAjustesDoMes
    {
        public DateOnly Mes { get; set; }

        public int Ajustes { get; set; }

        public int AjustesAteHoje { get; set; }
    }

    private sealed class SomaAjustes
    {
        public int NoPeriodo { get; set; }

        public int Acumulado { get; set; }
    }
}
