using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// Volume para as ordens das listagens trocadas (design do F19, D9; RNF-DES-01), numa empresa: pessoas, clientes,
/// contratos e apontamentos pela <see cref="SemeaduraRelatorioHoras"/>, e por cima clientes com etiquetas, responsável,
/// razão social e um em cada 20 inativo; contratos com SLA (a lista lê a entidade inteira), vigências e situações
/// variadas; projetos com e sem prazo; recorrências por cliente e por etiqueta (pelo domínio, o modelo é <c>jsonb</c>),
/// algumas pausadas e encerradas;
/// solicitações nos sete status, quatro em cada cinco com SLA (prazos persistidos) e com responsável; e registros da
/// trilha de auditoria em 12 meses. Os Ids saem do <c>md5</c> do tenant, então várias empresas no mesmo banco não colidem.
/// </summary>
internal static class SemeaduraListagens
{
    public static async Task SemearAsync(string connectionString, Guid tenant, Volume volume)
    {
        await SemeaduraRelatorioHoras.SemearAsync(connectionString, tenant, new SemeaduraRelatorioHoras.Volume(
            volume.Apontamentos, volume.Pessoas, volume.Clientes, volume.Clientes, new DateOnly(2025, 10, 1), 371));

        await using var sql = new BancoSemFiltro(connectionString);
        await sql.Database.ExecuteSqlAsync($"""
            UPDATE clientes c
            SET nome = (ARRAY['Padaria', 'Oficina', 'Escritório', 'Clínica', 'Loja', 'Estúdio'])[s.i % 6 + 1] || ' ' || md5(s.i::text),
                razao_social = CASE WHEN s.i % 3 = 0 THEN 'Razão ' || s.i || ' Ltda' END,
                etiquetas = ARRAY['cliente', 'grupo-' || (s.i % 5 + 1)],
                responsavel_id = CASE WHEN s.i % 4 <> 0 THEN md5({tenant}::text || 'u' || (s.i % {volume.Pessoas} + 1))::uuid END,
                ativo = s.i % 20 <> 0
            FROM (SELECT i, md5({tenant}::text || 'c' || i)::uuid AS id FROM generate_series(1, {volume.Clientes}) i) s
            WHERE c.id = s.id
            """);
        await sql.Database.ExecuteSqlAsync($"""
            UPDATE contratos k
            SET vigencia_inicio = date '2024-01-01' + (s.i % 24) * interval '1 month',
                vigencia_fim = CASE WHEN s.i % 5 = 0 THEN date '2026-12-31' END,
                status = (ARRAY['ATIVO', 'ATIVO', 'ATIVO', 'SUSPENSO', 'ENCERRADO'])[s.i % 5 + 1],
                sla = (SELECT jsonb_agg(jsonb_build_object('prioridade', p, 'primeiraRespostaMinutos', 240, 'resolucaoMinutos', 1920))
                       FROM unnest(ARRAY['URGENTE', 'ALTA', 'MEDIA', 'BAIXA']) p)
            FROM (SELECT i, md5({tenant}::text || 'k' || i)::uuid AS id FROM generate_series(1, {volume.Clientes}) i) s
            WHERE k.id = s.id
            """);
        await sql.Database.ExecuteSqlAsync($"""
            INSERT INTO projetos (id, nome, contrato_id, inicio, prazo, estimativa_minutos, status, tenant_id, cliente_id)
            SELECT md5({tenant}::text || 'p' || i)::uuid, 'Projeto ' || md5('p' || i),
                   NULL, date '2025-01-01' + (i % 300),
                   CASE WHEN i % 4 <> 0 THEN date '2026-01-01' + (i % 400) END,
                   CASE WHEN i % 2 = 0 THEN 600 + (i % 10) * 60 END,
                   (ARRAY['EM_ANDAMENTO', 'EM_ANDAMENTO', 'CONCLUIDO', 'CANCELADO'])[i % 4 + 1],
                   {tenant}, md5({tenant}::text || 'c' || (i % {volume.Clientes} + 1))::uuid
            FROM generate_series(1, {volume.Projetos}) i
            """);
        // Status: 1 em 10 em aberto, 1 em 20 RESOLVIDA, 1 em 20 CANCELADA e o resto FECHADA; uma a cada 10 minutos.
        await sql.Database.ExecuteSqlAsync($"""
            INSERT INTO solicitacoes (id, numero, titulo, cliente_id, prioridade, status, origem, responsavel_id, aberta_em,
                                      prazo_primeira_resposta, prazo_resolucao, limite_risco, tenant_id)
            SELECT md5({tenant}::text || 's' || i)::uuid, i, 'Solicitação ' || i,
                   md5({tenant}::text || 'c' || (i % {volume.Clientes} + 1))::uuid,
                   (ARRAY['BAIXA', 'MEDIA', 'ALTA', 'URGENTE'])[i % 4 + 1],
                   CASE
                       WHEN i % 20 < 2 THEN (ARRAY['ABERTA', 'EM_ANDAMENTO', 'AGUARDANDO_CLIENTE', 'AGUARDANDO_TERCEIRO'])[i / 20 % 4 + 1]
                       WHEN i % 20 = 2 THEN 'RESOLVIDA'
                       WHEN i % 20 = 3 THEN 'CANCELADA'
                       ELSE 'FECHADA'
                   END,
                   'INTERNA',
                   CASE WHEN i % 3 <> 0 THEN md5({tenant}::text || 'u' || (i % {volume.Pessoas} + 1))::uuid END,
                   s.aberta,
                   CASE WHEN i % 5 <> 0 THEN s.aberta + interval '4 hours' END,
                   CASE WHEN i % 5 <> 0 THEN s.aberta + (i % 4 + 1) * interval '8 hours' END,
                   CASE WHEN i % 5 <> 0 THEN s.aberta + (i % 4 + 1) * interval '6 hours' END,
                   {tenant}
            FROM (SELECT i, timestamptz '2026-10-06 13:00:00+00' - make_interval(mins => ({volume.Solicitacoes} - i) * 10) AS aberta
                  FROM generate_series(1, {volume.Solicitacoes}) i) s
            """);
        await sql.Database.ExecuteSqlAsync($"""
            INSERT INTO auditoria (id, tenant_id, usuario_id, acao, alvo_tipo, alvo_id, dados, ip, ocorrido_em)
            SELECT md5({tenant}::text || 'a' || i)::uuid, {tenant},
                   CASE WHEN i % 10 <> 0 THEN md5({tenant}::text || 'u' || (i % {volume.Pessoas} + 1))::uuid END,
                   (ARRAY['solicitacao.edicao', 'solicitacao.status', 'cliente.edicao', 'contrato.edicao', 'login.sucesso'])[i % 5 + 1],
                   'solicitacao', md5({tenant}::text || 's' || (i % {volume.Solicitacoes} + 1))::uuid,
                   CASE WHEN i % 2 = 0 THEN jsonb_build_object('campos', jsonb_build_array('titulo')) END, '203.0.113.' || (i % 250),
                   timestamptz '2026-10-06 13:00:00+00' - make_interval(secs => (i::bigint * 365 * 86400) / {volume.Auditoria})
            FROM generate_series(1, {volume.Auditoria}) i
            """);

        await RecorrenciasAsync(connectionString, tenant, volume);
    }

    /// <summary>Estatísticas e mapa de visibilidade em dia, como num banco em uso.</summary>
    public static async Task AnalisarAsync(string connectionString)
    {
        await SemeaduraRelatorioHoras.AnalisarAsync(connectionString);
        await using var sql = new BancoSemFiltro(connectionString);
        await sql.Database.ExecuteSqlRawAsync("VACUUM ANALYZE clientes");
        await sql.Database.ExecuteSqlRawAsync("VACUUM ANALYZE contratos");
        await sql.Database.ExecuteSqlRawAsync("VACUUM ANALYZE projetos");
        await sql.Database.ExecuteSqlRawAsync("VACUUM ANALYZE solicitacoes");
        await sql.Database.ExecuteSqlRawAsync("VACUUM ANALYZE auditoria");
        await sql.Database.ExecuteSqlRawAsync("VACUUM ANALYZE recorrencias");
    }

    /// <summary>Por cliente nos primeiros clientes e uma por etiqueta; uma em cada cinco pausada e uma em cada dez encerrada.</summary>
    private static async Task RecorrenciasAsync(string connectionString, Guid tenant, Volume volume)
    {
        await using var sql = new BancoSemFiltro(connectionString);
        var clientes = await sql.Database.SqlQuery<Guid>(
            $"SELECT md5({tenant}::text || 'c' || i)::uuid AS \"Value\" FROM generate_series(1, {volume.Clientes}) i ORDER BY i").ToListAsync();
        var hoje = new DateOnly(2026, 10, 6);
        var recorrencias = new List<RecorrenciaTarefa>();
        for (var i = 1; i <= volume.Recorrencias; i++)
        {
            var regra = new RegraRecorrencia(
                (Periodicidade)((i % 3) + 1), i % 3 == 0 ? (i % 7) + 1 : (i % 28) + 1, i % 5, hoje.AddDays(-(i % 90)));
            recorrencias.Add(i % 10 == 0
                ? RecorrenciaTarefa.CriarPorEtiqueta(Guid.NewGuid(), tenant, "grupo-" + ((i / 10 % 5) + 1), TipoContrato.MensalFixo, Modelo(i), regra, hoje)
                : RecorrenciaTarefa.Criar(Guid.NewGuid(), tenant, clientes[i % volume.Clientes], null, Modelo(i), regra, hoje));
        }

        var builder = new DbContextOptionsBuilder<Persistence.AcorduDbContext>();
        Persistence.AcorduDbContextOptions.Configurar(builder, connectionString);
        await using (var db = new Persistence.AcorduDbContext(builder.Options, Quem.Equipe(tenant)))
        {
            db.AddRange(recorrencias);
            await db.SaveChangesAsync();
        }

        await sql.Database.ExecuteSqlAsync($"""
            UPDATE recorrencias
            SET status = CASE WHEN ('x' || substr(md5(id::text), 1, 2))::bit(8)::int % 10 = 0 THEN 'ENCERRADA' ELSE 'PAUSADA' END,
                proxima_data = CASE WHEN ('x' || substr(md5(id::text), 1, 2))::bit(8)::int % 10 = 0 THEN NULL ELSE proxima_data END
            WHERE tenant_id = {tenant} AND ('x' || substr(md5(id::text), 1, 2))::bit(8)::int % 10 IN (0, 1, 2)
            """);
    }

    /// <summary>O Id que a semeadura dá ao item <paramref name="sufixo"/> do tenant (ex.: <c>c2</c>, o cliente 2; <c>u2</c>, a pessoa 2).</summary>
    public static async Task<Guid> IdAsync(string connectionString, Guid tenant, string sufixo)
    {
        await using var sql = new BancoSemFiltro(connectionString);
        return await sql.Database.SqlQuery<Guid>($"SELECT md5({tenant}::text || {sufixo})::uuid AS \"Value\"").SingleAsync();
    }

    private static ModeloTarefa Modelo(int i) =>
        new($"Tarefa recorrente {i}", "Rotina", null, ["Conferir"], Duracao.FromMinutos(30 + (i % 4) * 30), i % 2 == 0);

    /// <param name="Auditoria">Registros da trilha, espalhados pelos últimos 12 meses.</param>
    internal sealed record Volume(
        int Solicitacoes, int Apontamentos, int Pessoas, int Clientes, int Projetos, int Recorrencias, int Auditoria);

    /// <summary>Contexto só para executar o SQL da semeadura, fora do <c>AcorduDbContext</c> e dos filtros dele.</summary>
    private sealed class BancoSemFiltro(string connectionString) : DbContext
    {
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) => optionsBuilder.UseNpgsql(connectionString);
    }
}
