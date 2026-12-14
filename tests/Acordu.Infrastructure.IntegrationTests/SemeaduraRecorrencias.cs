using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// Volume para a geração das recorrências por etiqueta (F18, design D7), numa empresa: a empresa (em TESTE, gravável),
/// clientes semeados por SQL (<c>generate_series</c>; os primeiros <see cref="Volume.NaEtiqueta"/> com uma das
/// <see cref="Volume.Etiquetas"/> etiquetas, um em cada 10 com um responsável interno que não é da equipe e um em cada 50
/// inativo), as recorrências por etiqueta e por cliente pelo domínio (semanais, no dia da semana de
/// <see cref="Volume.Primeira"/>, criadas nela: devidas desde ela), o histórico delas (as tarefas de
/// <see cref="Volume.SemanasDeHistorico"/> semanas antes da primeira) e tarefas avulsas. Os Ids dos clientes saem do
/// <c>md5</c> do tenant com <c>'c' || i</c>, os mesmos da <see cref="SemeaduraRelatorioHoras"/>: quem quer os apontamentos
/// semeia aquela antes, com o mesmo número de clientes, e esta só acrescenta as etiquetas.
/// </summary>
internal static class SemeaduraRecorrencias
{
    public const string Prefixo = "grupo-";

    /// <summary>Tenant, clientes (se <paramref name="criarClientes"/>), recorrências e histórico.</summary>
    public static async Task<IReadOnlyList<RecorrenciaTarefa>> SemearAsync(
        string connectionString, Guid tenant, Volume volume, bool criarClientes = true)
    {
        await using (var db = Contexto(connectionString, tenant))
        {
            if (!await db.Tenants.AnyAsync())
            {
                db.Add(Tenant.Criar(tenant, "Escritório Contábil", new DateTimeOffset(volume.Primeira.AddDays(-1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
                    Guid.NewGuid(), TimeSpan.FromDays(3650)));
                await db.SaveChangesAsync();
            }
        }

        await using var sql = new BancoSemFiltro(connectionString);
        if (criarClientes)
        {
            await sql.Database.ExecuteSqlAsync($"""
                INSERT INTO clientes (id, nome, ativo, tenant_id)
                SELECT md5({tenant}::text || 'c' || i)::uuid, 'Cliente ' || i, true, {tenant}
                FROM generate_series(1, {volume.Clientes}) i
                """);
        }

        await sql.Database.ExecuteSqlAsync($"""
            UPDATE clientes c
            SET etiquetas = CASE WHEN s.i <= {volume.NaEtiqueta}
                                 THEN ARRAY['cliente', {Prefixo} || ((s.i - 1) % {volume.Etiquetas} + 1)]
                                 ELSE ARRAY['cliente'] END,
                responsavel_id = CASE WHEN s.i % 10 = 0 THEN md5({tenant}::text || 'r')::uuid END,
                ativo = s.i % 50 <> 0 OR s.i > {volume.NaEtiqueta}
            FROM (SELECT i, md5({tenant}::text || 'c' || i)::uuid AS id FROM generate_series(1, {volume.Clientes}) i) s
            WHERE c.id = s.id
            """);

        var recorrencias = new List<RecorrenciaTarefa>();
        var dia = volume.Primeira.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)volume.Primeira.DayOfWeek;
        // Uma regra por recorrência: o EF não aceita a mesma instância de tipo owned em duas entidades.
        RegraRecorrencia Regra() => new(Periodicidade.Semanal, dia, 0, volume.Primeira.AddDays(-7 * volume.SemanasDeHistorico));
        for (var e = 1; e <= volume.Etiquetas && volume.NaEtiqueta > 0; e++)
        {
            recorrencias.Add(RecorrenciaTarefa.CriarPorEtiqueta(
                Guid.NewGuid(), tenant, Prefixo + e, TipoContrato.MensalFixo, Modelo(), Regra(), volume.Primeira));
        }

        for (var i = 0; i < volume.PorCliente; i++)
        {
            // Os clientes depois dos da etiqueta, ativos.
            var cliente = Guid.Parse(await sql.Database.SqlQuery<string>(
                $"SELECT md5({tenant}::text || 'c' || {volume.NaEtiqueta + 1 + i}) AS \"Value\"").SingleAsync());
            recorrencias.Add(RecorrenciaTarefa.Criar(Guid.NewGuid(), tenant, cliente, null, Modelo(), Regra(), volume.Primeira));
        }

        await using (var db = Contexto(connectionString, tenant))
        {
            db.AddRange(recorrencias);
            await db.SaveChangesAsync();
        }

        // Histórico: uma tarefa por semana antes da primeira, para cada cliente ativo no alvo de cada recorrência.
        foreach (var recorrencia in recorrencias)
        {
            await sql.Database.ExecuteSqlAsync($"""
                INSERT INTO tarefas (id, tenant_id, cliente_id, titulo, status, visivel_cliente, recorrencia_id, data_referencia, prazo)
                SELECT gen_random_uuid(), {tenant}, c.id, 'Conferir caixa', 'CONCLUIDA', true, {recorrencia.Id}, d::date, d::date
                FROM clientes c,
                     generate_series({volume.Primeira.AddDays(-7 * volume.SemanasDeHistorico)}::date,
                                     {volume.Primeira.AddDays(-7)}::date, interval '7 days') d
                WHERE c.tenant_id = {tenant} AND c.ativo
                  AND (c.id = {recorrencia.ClienteId} OR {recorrencia.Etiqueta} = ANY(c.etiquetas))
                """);
        }

        await sql.Database.ExecuteSqlAsync($"""
            INSERT INTO tarefas (id, tenant_id, cliente_id, titulo, status, visivel_cliente)
            SELECT gen_random_uuid(), {tenant}, md5({tenant}::text || 'c' || (g % {volume.Clientes} + 1))::uuid,
                   'Tarefa ' || g, (ARRAY['A_FAZER', 'FAZENDO', 'CONCLUIDA'])[g % 3 + 1], false
            FROM generate_series(1, {volume.TarefasAvulsas}) g
            """);
        return recorrencias;
    }

    /// <summary>Solicitações (o volume do RNF-DES-01), dos clientes da empresa; a geração não as lê, só pesam no banco.</summary>
    public static async Task SolicitacoesAsync(string connectionString, Guid tenant, int solicitacoes, int clientes)
    {
        await using var sql = new BancoSemFiltro(connectionString);
        await sql.Database.ExecuteSqlAsync($"""
            INSERT INTO solicitacoes (id, numero, titulo, cliente_id, prioridade, status, origem, aberta_em, tenant_id)
            SELECT md5({tenant}::text || 's' || i)::uuid, i, 'Solicitação ' || i,
                   md5({tenant}::text || 'c' || (i % {clientes} + 1))::uuid,
                   (ARRAY['BAIXA', 'MEDIA', 'ALTA', 'URGENTE'])[i % 4 + 1],
                   CASE WHEN i % 10 = 0 THEN 'ABERTA' ELSE 'FECHADA' END,
                   'INTERNA', timestamptz '2026-10-06 13:00:00+00' - make_interval(mins => ({solicitacoes} - i) * 10), {tenant}
            FROM generate_series(1, {solicitacoes}) i
            """);
    }

    /// <summary>Estatísticas e mapa de visibilidade em dia, como num banco em uso.</summary>
    public static async Task AnalisarAsync(string connectionString)
    {
        await using var sql = new BancoSemFiltro(connectionString);
        await sql.Database.ExecuteSqlRawAsync("VACUUM ANALYZE clientes");
        await sql.Database.ExecuteSqlRawAsync("VACUUM ANALYZE tarefas");
        await sql.Database.ExecuteSqlRawAsync("VACUUM ANALYZE recorrencias");
    }

    private static ModeloTarefa Modelo() =>
        new("Conferir caixa", "Fechamento da semana", null, ["Somar entradas", "Somar saídas"], Duracao.FromMinutos(30), true);

    private static Persistence.AcorduDbContext Contexto(string connectionString, Guid tenant)
    {
        var builder = new DbContextOptionsBuilder<Persistence.AcorduDbContext>();
        Persistence.AcorduDbContextOptions.Configurar(builder, connectionString);
        return new Persistence.AcorduDbContext(builder.Options, Quem.Equipe(tenant));
    }

    /// <param name="Clientes">Clientes da empresa (criados aqui, ou já semeados pela <see cref="SemeaduraRelatorioHoras"/>).</param>
    /// <param name="NaEtiqueta">Os primeiros clientes, repartidos entre as etiquetas (um em cada 50 deles inativo).</param>
    /// <param name="Etiquetas">Quantas etiquetas, uma recorrência por etiqueta.</param>
    /// <param name="PorCliente">Recorrências por cliente, nos clientes depois dos da etiqueta.</param>
    /// <param name="Primeira">Primeira ocorrência devida (as recorrências são criadas nela).</param>
    internal sealed record Volume(
        int Clientes, int NaEtiqueta, int Etiquetas, int PorCliente, DateOnly Primeira, int SemanasDeHistorico, int TarefasAvulsas);

    /// <summary>Contexto só para executar o SQL da semeadura, fora do <c>AcorduDbContext</c> e dos filtros dele.</summary>
    private sealed class BancoSemFiltro(string connectionString) : DbContext
    {
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) => optionsBuilder.UseNpgsql(connectionString);
    }
}
