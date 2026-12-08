using Microsoft.EntityFrameworkCore;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// Volume para o relatório de horas (design do F16, D7), semeado por SQL (<c>generate_series</c>) numa empresa: pessoas,
/// clientes (10% dos apontamentos sem cliente), contratos dos primeiros clientes (um terço de cada tipo, com um ajuste
/// por mês nos bancos de horas) e apontamentos espalhados pelos dias a partir de <see cref="Volume.Inicio"/> (80%
/// faturáveis). Os Ids saem do <c>md5</c> do tenant, então duas empresas no mesmo banco não colidem. Sem tarefa nem
/// solicitação de verdade: o relatório não as lê.
/// </summary>
internal static class SemeaduraRelatorioHoras
{
    public static async Task SemearAsync(string connectionString, Guid tenant, Volume volume)
    {
        await using var db = new BancoSemFiltro(connectionString);
        var inicio = volume.Inicio;
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO usuarios (id, nome, email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled, access_failed_count)
            SELECT md5({tenant}::text || 'u' || i)::uuid, 'Pessoa ' || i, false, false, false, false, 0
            FROM generate_series(1, {volume.Pessoas}) i
            """);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO clientes (id, nome, ativo, tenant_id)
            SELECT md5({tenant}::text || 'c' || i)::uuid, 'Cliente ' || i, true, {tenant}
            FROM generate_series(1, {volume.Clientes}) i
            """);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO contratos (id, tipo, vigencia_inicio, franquia_minutos, sla, status, tenant_id, cliente_id)
            SELECT md5({tenant}::text || 'k' || i)::uuid,
                   (ARRAY['MENSAL_FIXO', 'BANCO_HORAS', 'AVULSO'])[i % 3 + 1],
                   {inicio},
                   (ARRAY[1200, 6000, NULL])[i % 3 + 1],
                   '[]'::jsonb, 'ATIVO', {tenant}, md5({tenant}::text || 'c' || i)::uuid
            FROM generate_series(1, {volume.Contratos}) i
            """);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO ajustes_saldo (id, contrato_id, quantidade_minutos, motivo, data, autor_id, tenant_id, cliente_id)
            SELECT gen_random_uuid(), md5({tenant}::text || 'k' || i)::uuid, 600, 'Recarga', ({inicio} + make_interval(months => m))::date,
                   md5({tenant}::text || 'u1')::uuid, {tenant}, md5({tenant}::text || 'c' || i)::uuid
            FROM generate_series(1, {volume.Contratos}) i, generate_series(0, 12) m
            WHERE i % 3 = 1
            """);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO apontamentos
                (id, tarefa_id, cliente_id, usuario_id, contrato_id, data, duracao_minutos, descricao, faturavel, visivel_cliente, tenant_id)
            SELECT gen_random_uuid(), gen_random_uuid(),
                   CASE WHEN s.sem_cliente THEN NULL ELSE md5({tenant}::text || 'c' || s.c)::uuid END,
                   md5({tenant}::text || 'u' || (s.g % {volume.Pessoas} + 1))::uuid,
                   CASE WHEN NOT s.sem_cliente AND s.c <= {volume.Contratos} THEN md5({tenant}::text || 'k' || s.c)::uuid END,
                   {inicio} + (s.g % {volume.Dias}),
                   15 + (s.g % 8) * 15,
                   'Trabalho', s.g % 5 <> 0, false, {tenant}
            FROM (SELECT g, floor(random() * {volume.Clientes})::int + 1 AS c, random() < 0.1 AS sem_cliente
                  FROM generate_series(1, {volume.Apontamentos}) g) s
            """);
    }

    /// <summary>Estatísticas e mapa de visibilidade em dia, como num banco em uso (o planejador e o <i>index-only scan</i> dependem deles).</summary>
    public static async Task AnalisarAsync(string connectionString)
    {
        await using var db = new BancoSemFiltro(connectionString);
        await db.Database.ExecuteSqlRawAsync("VACUUM ANALYZE apontamentos");
        await db.Database.ExecuteSqlRawAsync("VACUUM ANALYZE ajustes_saldo");
        await db.Database.ExecuteSqlRawAsync("ANALYZE clientes");
        await db.Database.ExecuteSqlRawAsync("ANALYZE contratos");
        await db.Database.ExecuteSqlRawAsync("ANALYZE usuarios");
    }

    /// <param name="Inicio">Primeiro dia com apontamento (e início da vigência dos contratos).</param>
    /// <param name="Dias">Quantos dias, a partir do início, recebem apontamentos.</param>
    internal sealed record Volume(int Apontamentos, int Pessoas, int Clientes, int Contratos, DateOnly Inicio, int Dias);

    /// <summary>Contexto só para executar o SQL da semeadura, fora do <c>AcorduDbContext</c> e dos filtros dele.</summary>
    private sealed class BancoSemFiltro(string connectionString) : DbContext
    {
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) => optionsBuilder.UseNpgsql(connectionString);
    }
}
