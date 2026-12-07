using Acordu.Application.Relatorios;

namespace Acordu.Infrastructure.Persistence.Consultas;

/// <summary>
/// Somas do relatório de horas (read side §6b) em SQL pelo <see cref="ConsultaSql"/>: a duração é coluna convertida,
/// sem soma traduzível pelo LINQ. A empresa inteira num intervalo de datas usa o índice
/// <c>apontamentos (tenant_id, data) INCLUDE (...)</c> (read side §3.5, design do F16, D6). Joins repetem o
/// <c>tenant_id</c>; o nome da pessoa vem de <c>usuarios</c> (tabela global do Identity) só para quem apontou na empresa,
/// e quem saiu da equipe continua com o nome (F16-13).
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
        AgrupamentoHoras agrupamento, DateOnly de, DateOnly ate, CancellationToken cancellationToken = default)
    {
        var linhas = agrupamento switch
        {
            AgrupamentoHoras.Pessoa => await PorPessoaAsync(de, ate, cancellationToken),
            AgrupamentoHoras.Cliente => await PorClienteAsync(de, ate, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(agrupamento), agrupamento, null),
        };
        return [.. linhas.Select(l => new SomaHorasGrupo(l.Id, l.Nome, l.FaturavelMinutos, l.NaoFaturavelMinutos))];
    }

    private Task<List<Soma>> PorPessoaAsync(DateOnly de, DateOnly ate, CancellationToken cancellationToken) =>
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
            GROUP BY a.usuario_id, u.nome
            ORDER BY sum(a.duracao_minutos) DESC, u.nome, a.usuario_id
            """, cancellationToken);

    private Task<List<Soma>> PorClienteAsync(DateOnly de, DateOnly ate, CancellationToken cancellationToken) =>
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
            GROUP BY a.cliente_id, c.nome
            ORDER BY sum(a.duracao_minutos) DESC, coalesce(c.nome, {LeituraRelatorioHoras.RotuloSemCliente}), a.cliente_id
            """, cancellationToken);

    private sealed class Soma
    {
        public Guid? Id { get; set; }

        public string? Nome { get; set; }

        public int FaturavelMinutos { get; set; }

        public int NaoFaturavelMinutos { get; set; }
    }
}
