using System.Diagnostics;
using System.Globalization;
using Acordu.Application.Abstractions;
using Acordu.Application.Atividades;
using Acordu.Application.Auditoria;
using Acordu.Application.Common;
using Acordu.Domain.Entities;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Persistence.Atividades;
using Acordu.Infrastructure.Persistence.Consultas;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Xunit.Abstractions;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// Custo da regra do nome de autor (design do F22, D1; RNF-DES-01; convenções §6): 200 clientes com 5 contatos e 4 convites
/// aceitos cada (metade dos contatos anonimizada), 50 mil registros de trilha e de feed, e mais 10 empresas iguais nos convites.
/// Diz se <c>convites_portal</c> precisa de índice por conta. Só com <c>ACORDU_DESEMPENHO=1</c>, num Postgres próprio.
/// </summary>
public sealed class DesempenhoNomeDeAutorTests(ITestOutputHelper saida)
{
    private const int Medicoes = 20;
    private const int Aquecimento = 2;
    private static readonly TimeSpan Limite = TimeSpan.FromMilliseconds(800);

    private static readonly FiltroAtividades FeedInteiro = new(null, null, null, VerSolicitacoes: true, VerTarefas: true);

    [FatoDeDesempenho] // F22-12, F22-15, F22-51, F22-82
    public async Task ListasComAutor_50MilRegistrosE4MilConvites_P95AbaixoDe800ms()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:17").Build();
        await postgres.StartAsync();
        var conexao = postgres.GetConnectionString();
        var tenant = Guid.NewGuid();
        await using (var db = Contexto(conexao, Quem.Sistema()))
        {
            await db.Database.MigrateAsync();
            await SemearAsync(db, tenant);
            for (var i = 0; i < 10; i++)
                await ConvitesAsync(db, Guid.NewGuid());
            await db.Database.ExecuteSqlRawAsync("VACUUM ANALYZE clientes, contatos, usuarios, convites_portal, auditoria, atividades");
        }

        Guid conta, contato;
        await using (var db = Contexto(conexao, Quem.Equipe(tenant)))
        {
            var convite = await db.ConvitesPortal.AsNoTracking().OrderBy(c => c.Id).FirstAsync(c =>
                db.Clientes.SelectMany(x => x.Contatos).Any(x => x.Id == c.ContatoId && x.AnonimizadoEm != null));
            (conta, contato) = (convite.UsuarioId!.Value, convite.ContatoId);
        }

        var pagina = new Paginacao(1, 100);
        var p95 = new List<(string Caso, TimeSpan P95)>
        {
            ("trilha, página de 100", await MedirAsync(db => Trilha(db).ListarAsync(new FiltroAuditoria(null, null, null, null, null), pagina))),
            ("trilha pela conta", await MedirAsync(db => Trilha(db).ListarAsync(new FiltroAuditoria(null, null, null, conta, null), pagina))),
            ("trilha pelo contato", await MedirAsync(db => Trilha(db).ListarAsync(new FiltroAuditoria(null, null, null, contato, null), pagina))),
            ("feed, página de 50", await MedirAsync(db => new RegistroAtividades(db, Quem.Equipe(tenant)).ListarAsync(FeedInteiro, 50))),
            ("só os autores de 100 registros", await MedirAsync(async db =>
            {
                var linhas = await db.Set<Infrastructure.Persistence.Auditoria.RegistroAuditoria>().AsNoTracking()
                    .OrderByDescending(r => r.OcorridoEm).Take(100).ToListAsync();
                return await Nomes.DeAutoresAsync(
                    db, linhas.Select(r => new Autoria(r.UsuarioId!.Value, r.OcorridoEm, PapelDoAutor.Desconhecido)), CancellationToken.None);
            })),
        };

        foreach (var (caso, tempo) in p95)
            saida.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{caso}: p95 {tempo.TotalMilliseconds:0.0} ms"));
        p95.Should().AllSatisfy(m => m.P95.Should().BeLessThan(Limite, "p95 de {0} (RNF-DES-01)", m.Caso));

        ConsultasAuditoria Trilha(AcorduDbContext db) => new(db, new Calendarios(tenant));

        async Task<TimeSpan> MedirAsync<T>(Func<AcorduDbContext, Task<T>> leitura)
        {
            var tempos = new List<TimeSpan>();
            for (var i = 0; i < Aquecimento + Medicoes; i++)
            {
                await using var db = Contexto(conexao, Quem.Equipe(tenant));
                var relogio = Stopwatch.StartNew();
                await leitura(db);
                relogio.Stop();
                if (i >= Aquecimento)
                    tempos.Add(relogio.Elapsed);
            }

            tempos.Sort();
            return tempos[(int)Math.Ceiling(0.95 * tempos.Count) - 1];
        }
    }

    private static async Task SemearAsync(AcorduDbContext db, Guid tenant)
    {
        await ConvitesAsync(db, tenant);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO auditoria (id, tenant_id, usuario_id, acao, alvo_tipo, alvo_id, ocorrido_em)
            SELECT gen_random_uuid(), {tenant}, md5({tenant}::text || 'u' || (i % 1000))::uuid, 'conta.senha.troca', 'usuario',
                   md5({tenant}::text || 'u' || (i % 1000))::uuid, timestamptz '2026-10-06 13:00:00+00' - make_interval(mins => i)
            FROM generate_series(1, 50000) i
            """);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO atividades (id, tenant_id, chave, tipo, ocorrida_em, autor_id, autor_eh_cliente, alvo, alvo_id)
            SELECT gen_random_uuid(), {tenant}, gen_random_uuid(), 'RESPOSTA_DO_CLIENTE', timestamptz '2026-10-06 13:00:00+00' - make_interval(mins => i),
                   md5({tenant}::text || 'u' || (i % 1000))::uuid, true, 1, gen_random_uuid()
            FROM generate_series(1, 50000) i
            """);
    }

    /// <summary>1.000 contatos em 200 clientes, uma conta para cada, e 4 convites aceitos por contato (o acesso foi e voltou).</summary>
    private static async Task ConvitesAsync(AcorduDbContext db, Guid tenant)
    {
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO clientes (id, nome, ativo, tenant_id)
            SELECT md5({tenant}::text || 'c' || i)::uuid, 'Cliente ' || i, true, {tenant} FROM generate_series(0, 199) i
            """);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO contatos (id, nome, email, ativo, cliente_id, anonimizado_em, numero_anonimizacao)
            SELECT md5({tenant}::text || 'k' || i)::uuid, CASE WHEN i % 2 = 0 THEN 'Contato removido ' || (i / 200 + 1) ELSE 'Pessoa ' || i END,
                   CASE WHEN i % 2 = 0 THEN '' ELSE i || '@exemplo.test' END, i % 2 = 1, md5({tenant}::text || 'c' || (i % 200))::uuid,
                   CASE WHEN i % 2 = 0 THEN now() END, CASE WHEN i % 2 = 0 THEN i / 200 + 1 END
            FROM generate_series(0, 999) i
            """);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO usuarios (id, nome, email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled, access_failed_count)
            SELECT md5({tenant}::text || 'u' || i)::uuid, 'Conta ' || i, true, false, false, false, 0 FROM generate_series(0, 999) i
            """);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO convites_portal (id, contato_id, escopo, criado_em, aceito_em, usuario_id, tenant_id, cliente_id)
            SELECT gen_random_uuid(), md5({tenant}::text || 'k' || (i % 1000))::uuid, 'PROPRIAS', now(),
                   timestamptz '2026-01-06 13:00:00+00' - make_interval(days => i / 1000), md5({tenant}::text || 'u' || (i % 1000))::uuid,
                   {tenant}, md5({tenant}::text || 'c' || (i % 200))::uuid
            FROM generate_series(0, 3999) i
            """);
    }

    private static AcorduDbContext Contexto(string conexao, ITenantContext quem)
    {
        var builder = new DbContextOptionsBuilder<AcorduDbContext>();
        AcorduDbContextOptions.Configurar(builder, conexao);
        return new AcorduDbContext(builder.Options, quem);
    }

    private sealed class Calendarios(Guid tenant) : ICalendarios
    {
        public Task<CalendarioUtil> DoTenantAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CalendarioUtil.Padrao(tenant));

        public Task<CalendarioUtil> ParaEdicaoAsync(CancellationToken cancellationToken = default) => DoTenantAsync(cancellationToken);
    }
}
