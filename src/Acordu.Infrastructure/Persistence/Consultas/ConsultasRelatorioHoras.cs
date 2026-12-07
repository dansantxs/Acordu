using Acordu.Application.Relatorios;

namespace Acordu.Infrastructure.Persistence.Consultas;

/// <summary>
/// Somas do relatório de horas (read side §6b) em SQL pelo <see cref="ConsultaSql"/>: a duração é coluna convertida,
/// sem soma traduzível pelo LINQ. A empresa inteira num intervalo de datas usa o índice
/// <c>apontamentos (tenant_id, data) INCLUDE (...)</c> (read side §3.5, design do F16, D6). Joins repetem o
/// <c>tenant_id</c>; o nome da pessoa vem de <c>usuarios</c> (tabela global do Identity) só para quem apontou na empresa,
/// e quem saiu da equipe continua com o nome (F16-13). Filtros (F16b): o do cliente direto no apontamento; etiqueta e
/// responsável por <c>EXISTS</c> em <c>clientes</c> da mesma empresa, o que já deixa fora os apontamentos sem cliente.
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
        var linhas = agrupamento switch
        {
            AgrupamentoHoras.Pessoa => await PorPessoaAsync(de, ate, f, cancellationToken),
            AgrupamentoHoras.Cliente => await PorClienteAsync(de, ate, f, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(agrupamento), agrupamento, null),
        };
        return [.. linhas.Select(l => new SomaHorasGrupo(l.Id, l.Nome, l.FaturavelMinutos, l.NaoFaturavelMinutos))];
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
}
