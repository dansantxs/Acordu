using Acordu.Application.Relatorios;
using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;
using Acordu.Infrastructure.Persistence.Conversores;

namespace Acordu.Infrastructure.Persistence.Consultas;

/// <summary>
/// Somas do relatório de horas (read side §6b) em SQL pelo <see cref="ConsultaSql"/>: a duração é coluna convertida,
/// sem soma traduzível pelo LINQ. A empresa inteira num intervalo de datas usa o índice
/// <c>apontamentos (tenant_id, data) INCLUDE (...)</c> (read side §3.5, design do F16, D6). Joins repetem o
/// <c>tenant_id</c>; o nome da pessoa vem de <c>usuarios</c> (tabela global do Identity) só para quem apontou na empresa,
/// e quem saiu da equipe continua com o nome (F16-13). Filtros (F16b): o do cliente direto no apontamento; etiqueta e
/// responsável por <c>EXISTS</c> em <c>clientes</c> da mesma empresa, o que já deixa fora os apontamentos sem cliente.
/// Por contrato (F16d): o <c>contrato_id</c> congelado no apontamento (ADR 0004), qualquer que seja o status do contrato;
/// a comparação lê as somas em duas consultas agrupadas (apontamentos e ajustes), no índice
/// <c>(tenant_id, contrato_id, data)</c> de cada tabela, só para os contratos das linhas (design do F16, D2).
/// </summary>
public sealed class ConsultasRelatorioHoras : IConsultasRelatorioHoras
{
    private readonly ConsultaSql _sql;

    public ConsultasRelatorioHoras(ConsultaSql sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        _sql = sql;
    }

    public async Task<IReadOnlyList<SomaHorasGrupo>> SomarAsync(
        AgrupamentoHoras agrupamento,
        DateOnly de,
        DateOnly ate,
        FiltroRelatorioHoras? filtro = null,
        CancellationToken cancellationToken = default)
    {
        var f = filtro ?? FiltroRelatorioHoras.Nenhum;
        if (agrupamento == AgrupamentoHoras.Contrato)
        {
            var porContrato = await PorContratoAsync(de, ate, f, cancellationToken);
            return [.. porContrato.Select(l => new SomaHorasGrupo(
                l.Id,
                l.Nome,
                l.FaturavelMinutos,
                l.NaoFaturavelMinutos,
                l.ContratoId is { } contrato
                    ? new ContratoDaSoma(
                        contrato, EnumTexto<TipoContrato>.Valor(l.ContratoTipo!), l.ContratoInicio!.Value, l.ContratoFim, l.ContratoFranquia)
                    : null))];
        }

        var linhas = agrupamento switch
        {
            AgrupamentoHoras.Pessoa => await PorPessoaAsync(de, ate, f, cancellationToken),
            AgrupamentoHoras.Cliente => await PorClienteAsync(de, ate, f, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(agrupamento), agrupamento, null),
        };
        return [.. linhas.Select(l => new SomaHorasGrupo(l.Id, l.Nome, l.FaturavelMinutos, l.NaoFaturavelMinutos))];
    }

    public async Task<SomasComparacao> SomarComparacaoAsync(
        IReadOnlyCollection<Guid> mensais,
        IReadOnlyCollection<Guid> bancos,
        MesReferencia primeiroMes,
        MesReferencia ultimoMes,
        DateOnly corte,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mensais);
        ArgumentNullException.ThrowIfNull(bancos);
        if (mensais.Count == 0 && bancos.Count == 0)
            return SomasComparacao.Nenhuma;

        var idsMensais = mensais.ToArray();
        var idsBancos = bancos.ToArray();
        var inicio = primeiroMes.PrimeiroDia;
        var fim = ultimoMes.UltimoDia;

        // Só faturáveis (RF-CTR-05): por contrato e mês, os meses comparados dos MENSAL_FIXO e, dos BANCO_HORAS, tudo até o corte.
        var horas = await _sql.ListarAsync<SomaPorMes>(e => $"""
            SELECT
                a.contrato_id AS contrato_id,
                date_trunc('month', a.data::timestamp)::date AS mes,
                coalesce(sum(a.duracao_minutos) FILTER (WHERE a.contrato_id = ANY({idsMensais}) AND a.data BETWEEN {inicio} AND {fim}), 0)::int AS no_mes,
                coalesce(sum(a.duracao_minutos) FILTER (WHERE a.contrato_id = ANY({idsBancos}) AND a.data <= {corte}), 0)::int AS ate_corte
            FROM apontamentos a
            WHERE a.tenant_id = {e.TenantId} AND a.faturavel
              AND (CAST({e.ClienteId} AS uuid) IS NULL OR a.cliente_id = {e.ClienteId})
              AND (a.contrato_id = ANY({idsMensais}) AND a.data BETWEEN {inicio} AND {fim}
                   OR a.contrato_id = ANY({idsBancos}) AND a.data <= {corte})
            GROUP BY a.contrato_id, date_trunc('month', a.data::timestamp)
            """, cancellationToken);

        var ajustes = await _sql.ListarAsync<SomaPorMes>(e => $"""
            SELECT
                j.contrato_id AS contrato_id,
                date_trunc('month', j.data::timestamp)::date AS mes,
                coalesce(sum(j.quantidade_minutos) FILTER (WHERE j.contrato_id = ANY({idsMensais}) AND j.data BETWEEN {inicio} AND {fim}), 0)::int AS no_mes,
                coalesce(sum(j.quantidade_minutos) FILTER (WHERE j.contrato_id = ANY({idsBancos}) AND j.data <= {corte}), 0)::int AS ate_corte
            FROM ajustes_saldo j
            WHERE j.tenant_id = {e.TenantId}
              AND (CAST({e.ClienteId} AS uuid) IS NULL OR j.cliente_id = {e.ClienteId})
              AND (j.contrato_id = ANY({idsMensais}) AND j.data BETWEEN {inicio} AND {fim}
                   OR j.contrato_id = ANY({idsBancos}) AND j.data <= {corte})
            GROUP BY j.contrato_id, date_trunc('month', j.data::timestamp)
            """, cancellationToken);

        var mensaisLidos = idsMensais.ToHashSet();
        var meses = horas.Concat(ajustes)
            .Where(s => mensaisLidos.Contains(s.ContratoId))
            .Select(s => (s.ContratoId, s.Mes))
            .Distinct()
            .Select(chave => new SomaConsumoMes(
                chave.ContratoId,
                MesReferencia.De(chave.Mes),
                horas.Where(h => h.ContratoId == chave.ContratoId && h.Mes == chave.Mes).Sum(h => h.NoMes),
                ajustes.Where(j => j.ContratoId == chave.ContratoId && j.Mes == chave.Mes).Sum(j => j.NoMes)))
            .ToList();
        var acumulados = idsBancos
            .Select(id => new SomaConsumoAcumulado(
                id,
                horas.Where(h => h.ContratoId == id).Sum(h => h.AteCorte),
                ajustes.Where(j => j.ContratoId == id).Sum(j => j.AteCorte)))
            .ToList();
        return new SomasComparacao(meses, acumulados);
    }

    public async Task<bool> ClienteExisteAsync(Guid clienteId, CancellationToken cancellationToken = default)
    {
        var achados = await _sql.ListarAsync<Achado>(e => $"""
            SELECT c.id AS id
            FROM clientes c
            WHERE c.tenant_id = {e.TenantId} AND c.id = {clienteId}
              AND (CAST({e.ClienteId} AS uuid) IS NULL OR c.id = {e.ClienteId})
            """, cancellationToken);
        return achados.Count > 0;
    }

    private Task<List<Soma>> PorPessoaAsync(DateOnly de, DateOnly ate, FiltroRelatorioHoras f, CancellationToken cancellationToken) =>
        _sql.ListarAsync<Soma>(e => $"""
            SELECT
                a.usuario_id AS id,
                u.nome AS nome,
                coalesce(sum(a.duracao_minutos) FILTER (WHERE a.faturavel), 0)::int AS faturavel_minutos,
                coalesce(sum(a.duracao_minutos) FILTER (WHERE NOT a.faturavel), 0)::int AS nao_faturavel_minutos
            FROM apontamentos a
            LEFT JOIN usuarios u ON u.id = a.usuario_id
            WHERE a.tenant_id = {e.TenantId} AND a.data BETWEEN {de} AND {ate}
              AND (CAST({e.ClienteId} AS uuid) IS NULL OR a.cliente_id = {e.ClienteId})
              AND (CAST({f.ClienteId} AS uuid) IS NULL OR a.cliente_id = {f.ClienteId})
              AND (CAST({f.Etiqueta} AS text) IS NULL AND CAST({f.ResponsavelId} AS uuid) IS NULL OR EXISTS (
                  SELECT 1 FROM clientes fc
                  WHERE fc.tenant_id = a.tenant_id AND fc.id = a.cliente_id
                    AND (CAST({f.Etiqueta} AS text) IS NULL OR CAST({f.Etiqueta} AS text) = ANY(fc.etiquetas))
                    AND (CAST({f.ResponsavelId} AS uuid) IS NULL OR fc.responsavel_id = {f.ResponsavelId})))
            GROUP BY a.usuario_id, u.nome
            ORDER BY sum(a.duracao_minutos) DESC, u.nome, a.usuario_id
            """, cancellationToken);

    private Task<List<Soma>> PorClienteAsync(DateOnly de, DateOnly ate, FiltroRelatorioHoras f, CancellationToken cancellationToken) =>
        _sql.ListarAsync<Soma>(e => $"""
            SELECT
                a.cliente_id AS id,
                c.nome AS nome,
                coalesce(sum(a.duracao_minutos) FILTER (WHERE a.faturavel), 0)::int AS faturavel_minutos,
                coalesce(sum(a.duracao_minutos) FILTER (WHERE NOT a.faturavel), 0)::int AS nao_faturavel_minutos
            FROM apontamentos a
            LEFT JOIN clientes c ON c.id = a.cliente_id AND c.tenant_id = a.tenant_id
            WHERE a.tenant_id = {e.TenantId} AND a.data BETWEEN {de} AND {ate}
              AND (CAST({e.ClienteId} AS uuid) IS NULL OR a.cliente_id = {e.ClienteId})
              AND (CAST({f.ClienteId} AS uuid) IS NULL OR a.cliente_id = {f.ClienteId})
              AND (CAST({f.Etiqueta} AS text) IS NULL AND CAST({f.ResponsavelId} AS uuid) IS NULL OR EXISTS (
                  SELECT 1 FROM clientes fc
                  WHERE fc.tenant_id = a.tenant_id AND fc.id = a.cliente_id
                    AND (CAST({f.Etiqueta} AS text) IS NULL OR CAST({f.Etiqueta} AS text) = ANY(fc.etiquetas))
                    AND (CAST({f.ResponsavelId} AS uuid) IS NULL OR fc.responsavel_id = {f.ResponsavelId})))
            GROUP BY a.cliente_id, c.nome
            ORDER BY sum(a.duracao_minutos) DESC, coalesce(c.nome, {LeituraRelatorioHoras.RotuloSemCliente}), a.cliente_id
            """, cancellationToken);

    /// <summary>
    /// Uma linha por contrato e, sem contrato, por cliente; o cliente é o do contrato (o mesmo do apontamento). Empate no
    /// total: nome do cliente ("Sem cliente" pelo rótulo), início da vigência do mais recente ao mais antigo, "Sem
    /// contrato" depois dos contratos do cliente, e os Ids.
    /// </summary>
    private Task<List<SomaContrato>> PorContratoAsync(
        DateOnly de, DateOnly ate, FiltroRelatorioHoras f, CancellationToken cancellationToken) =>
        _sql.ListarAsync<SomaContrato>(e => $"""
            SELECT
                coalesce(k.cliente_id, a.cliente_id) AS id,
                c.nome AS nome,
                a.contrato_id AS contrato_id,
                k.tipo AS contrato_tipo,
                k.vigencia_inicio AS contrato_inicio,
                k.vigencia_fim AS contrato_fim,
                k.franquia_minutos AS contrato_franquia,
                coalesce(sum(a.duracao_minutos) FILTER (WHERE a.faturavel), 0)::int AS faturavel_minutos,
                coalesce(sum(a.duracao_minutos) FILTER (WHERE NOT a.faturavel), 0)::int AS nao_faturavel_minutos
            FROM apontamentos a
            LEFT JOIN contratos k ON k.id = a.contrato_id AND k.tenant_id = a.tenant_id
            LEFT JOIN clientes c ON c.id = coalesce(k.cliente_id, a.cliente_id) AND c.tenant_id = a.tenant_id
            WHERE a.tenant_id = {e.TenantId} AND a.data BETWEEN {de} AND {ate}
              AND (CAST({e.ClienteId} AS uuid) IS NULL OR a.cliente_id = {e.ClienteId})
              AND (CAST({f.ClienteId} AS uuid) IS NULL OR a.cliente_id = {f.ClienteId})
              AND (CAST({f.Etiqueta} AS text) IS NULL AND CAST({f.ResponsavelId} AS uuid) IS NULL OR EXISTS (
                  SELECT 1 FROM clientes fc
                  WHERE fc.tenant_id = a.tenant_id AND fc.id = a.cliente_id
                    AND (CAST({f.Etiqueta} AS text) IS NULL OR CAST({f.Etiqueta} AS text) = ANY(fc.etiquetas))
                    AND (CAST({f.ResponsavelId} AS uuid) IS NULL OR fc.responsavel_id = {f.ResponsavelId})))
            GROUP BY a.contrato_id, coalesce(k.cliente_id, a.cliente_id), c.nome,
                k.tipo, k.vigencia_inicio, k.vigencia_fim, k.franquia_minutos
            ORDER BY sum(a.duracao_minutos) DESC, coalesce(c.nome, {LeituraRelatorioHoras.RotuloSemCliente}),
                k.vigencia_inicio DESC NULLS LAST, a.contrato_id, coalesce(k.cliente_id, a.cliente_id)
            """, cancellationToken);

    private sealed class Achado
    {
        public Guid Id { get; set; }
    }

    private sealed class Soma
    {
        public Guid? Id { get; set; }

        public string? Nome { get; set; }

        public int FaturavelMinutos { get; set; }

        public int NaoFaturavelMinutos { get; set; }
    }

    private sealed class SomaContrato
    {
        public Guid? Id { get; set; }

        public string? Nome { get; set; }

        public Guid? ContratoId { get; set; }

        public string? ContratoTipo { get; set; }

        public DateOnly? ContratoInicio { get; set; }

        public DateOnly? ContratoFim { get; set; }

        public int? ContratoFranquia { get; set; }

        public int FaturavelMinutos { get; set; }

        public int NaoFaturavelMinutos { get; set; }
    }

    private sealed class SomaPorMes
    {
        public Guid ContratoId { get; set; }

        public DateOnly Mes { get; set; }

        public int NoMes { get; set; }

        public int AteCorte { get; set; }
    }
}
