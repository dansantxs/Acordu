using Microsoft.EntityFrameworkCore;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// Volume para o filtro "entrega não lida" (design do F17, D8), semeado por SQL (<c>generate_series</c>) numa empresa:
/// clientes, solicitações nos sete status (a maioria já fechada, como numa empresa com anos de uso), entregas espalhadas
/// pelas solicitações e leituras de metade delas (um terço dessas lidas também pelo link). Os Ids saem do <c>md5</c> do
/// tenant, então duas empresas no mesmo banco não colidem. Sem interação nem anexo de verdade: o filtro não os lê.
/// </summary>
internal static class SemeaduraEntregas
{
    public static async Task SemearAsync(string connectionString, Guid tenant, Volume volume)
    {
        await using var db = new BancoSemFiltro(connectionString);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO clientes (id, nome, ativo, tenant_id)
            SELECT md5({tenant}::text || 'c' || i)::uuid, 'Cliente ' || i, true, {tenant}
            FROM generate_series(1, {volume.Clientes}) i
            """);
        // Status: 1 em 10 em aberto (ABERTA, EM_ANDAMENTO, AGUARDANDO_CLIENTE, AGUARDANDO_TERCEIRO), 1 em 20 RESOLVIDA,
        // 1 em 20 CANCELADA e o resto FECHADA. Uma a cada 10 minutos, até 06/10/2026.
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO solicitacoes (id, numero, titulo, cliente_id, prioridade, status, origem, aberta_em, tenant_id)
            SELECT md5({tenant}::text || 's' || i)::uuid, i, 'Solicitação ' || i,
                   md5({tenant}::text || 'c' || (i % {volume.Clientes} + 1))::uuid,
                   (ARRAY['BAIXA', 'MEDIA', 'ALTA', 'URGENTE'])[i % 4 + 1],
                   CASE
                       WHEN i % 20 < 2 THEN (ARRAY['ABERTA', 'EM_ANDAMENTO', 'AGUARDANDO_CLIENTE', 'AGUARDANDO_TERCEIRO'])[i / 20 % 4 + 1]
                       WHEN i % 20 = 2 THEN 'RESOLVIDA'
                       WHEN i % 20 = 3 THEN 'CANCELADA'
                       ELSE 'FECHADA'
                   END,
                   'INTERNA', timestamptz '2026-10-06 13:00:00+00' - make_interval(mins => ({volume.Solicitacoes} - i) * 10), {tenant}
            FROM generate_series(1, {volume.Solicitacoes}) i
            """);
        // Entrega j na solicitação (j * 7) % N + 1: as entregas se espalham, e algumas solicitações têm mais de uma.
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO entregas_formais
                (id, solicitacao_id, interacao_id, anexo_id, enviada_em, marcada_por_id, marcada_em, tenant_id, cliente_id)
            SELECT md5({tenant}::text || 'e' || j)::uuid, md5({tenant}::text || 's' || s)::uuid, gen_random_uuid(), gen_random_uuid(),
                   timestamptz '2026-10-06 13:00:00+00' - make_interval(mins => ({volume.Solicitacoes} - s) * 10),
                   md5({tenant}::text || 'u')::uuid,
                   timestamptz '2026-10-06 13:00:00+00' - make_interval(mins => ({volume.Solicitacoes} - s) * 10),
                   {tenant}, md5({tenant}::text || 'c' || (s % {volume.Clientes} + 1))::uuid
            FROM (SELECT j, (j * 7) % {volume.Solicitacoes} + 1 AS s FROM generate_series(1, {volume.Entregas}) j) e
            """);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO leituras_entrega (id, solicitacao_id, entrega_id, contato_id, via, primeira_em, ultima_em, tenant_id, cliente_id)
            SELECT gen_random_uuid(), e.solicitacao_id, e.id, md5({tenant}::text || 'k' || l.j)::uuid, l.via,
                   e.enviada_em + interval '1 hour', e.enviada_em + interval '2 hours', {tenant}, e.cliente_id
            FROM (SELECT j, 'PORTAL' AS via FROM generate_series(2, {volume.Entregas}, 2) j
                  UNION ALL SELECT j, 'LINK' FROM generate_series(6, {volume.Entregas}, 6) j) l
            JOIN entregas_formais e ON e.id = md5({tenant}::text || 'e' || l.j)::uuid
            """);
    }

    /// <summary>Estatísticas e mapa de visibilidade em dia, como num banco em uso (o planejador e o <i>index-only scan</i> dependem deles).</summary>
    public static async Task AnalisarAsync(string connectionString)
    {
        await using var db = new BancoSemFiltro(connectionString);
        await db.Database.ExecuteSqlRawAsync("VACUUM ANALYZE solicitacoes");
        await db.Database.ExecuteSqlRawAsync("VACUUM ANALYZE entregas_formais");
        await db.Database.ExecuteSqlRawAsync("VACUUM ANALYZE leituras_entrega");
        await db.Database.ExecuteSqlRawAsync("ANALYZE clientes");
    }

    /// <param name="Entregas">Quantas entregas; metade fica lida.</param>
    internal sealed record Volume(int Solicitacoes, int Clientes, int Entregas);

    /// <summary>Contexto só para executar o SQL da semeadura, fora do <c>AcorduDbContext</c> e dos filtros dele.</summary>
    private sealed class BancoSemFiltro(string connectionString) : DbContext
    {
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) => optionsBuilder.UseNpgsql(connectionString);
    }
}
