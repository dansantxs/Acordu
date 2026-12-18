using System.Diagnostics;
using System.Globalization;
using Acordu.Application.Abstractions;
using Acordu.Application.Auditoria;
using Acordu.Application.Common;
using Acordu.Application.Solicitacoes;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Persistence.Consultas;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Xunit.Abstractions;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// F19-09 (RNF-DES-01; design do F19, D9; convenções §6): uma empresa com ~50 mil solicitações, ~200 mil apontamentos,
/// 600 clientes e contratos, 1.000 projetos, 150 recorrências e 200 mil registros de auditoria, mais duas empresas
/// menores no mesmo banco; cada listagem trocada em cada ordem que aceita (a padrão e as pedidas, nos dois sentidos), sem
/// e com o filtro de coluna, a primeira página de 50, 20 vezes depois do aquecimento: p95 abaixo de 800 ms. Mede tempo
/// real, então só roda com <c>ACORDU_DESEMPENHO=1</c> (<see cref="FatoDeDesempenhoAttribute"/>), num Postgres próprio:
/// <c>ACORDU_DESEMPENHO=1 dotnet test --filter Categoria=Desempenho</c>.
/// </summary>
public sealed class DesempenhoOrdemListagensTests(ITestOutputHelper saida)
{
    private const int Medicoes = 20;
    private const int Aquecimento = 2;
    private static readonly TimeSpan Limite = TimeSpan.FromMilliseconds(800);

    private static readonly SemeaduraListagens.Volume DaEmpresa = new(
        Solicitacoes: 50_000, Apontamentos: 200_000, Pessoas: 20, Clientes: 600, Projetos: 1_000, Recorrencias: 150, Auditoria: 200_000);

    private static readonly SemeaduraListagens.Volume[] DasOutras =
    [
        DaEmpresa with { Solicitacoes = 25_000, Apontamentos = 100_000, Clientes = 300, Projetos = 500, Recorrencias = 80, Auditoria = 100_000 },
        DaEmpresa with { Solicitacoes = 5_000, Apontamentos = 20_000, Pessoas = 5, Clientes = 60, Projetos = 100, Recorrencias = 20, Auditoria = 20_000 },
    ];

    private static readonly StatusSolicitacao[] EmAberto =
    [
        StatusSolicitacao.Aberta, StatusSolicitacao.EmAndamento, StatusSolicitacao.AguardandoCliente, StatusSolicitacao.AguardandoTerceiro,
    ];

    private delegate Task<int> Consulta(AcorduDbContext db, ConsultaSql sql, Guid tenant, string? ordem);

    [FatoDeDesempenho] // F19-09
    public async Task ListarAsync_CadaListagemEmCadaOrdemComESemFiltro_P95AbaixoDe800ms()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:17").Build();
        await postgres.StartAsync();
        var conexao = postgres.GetConnectionString();
        await using (var db = Contexto(conexao, Guid.Empty))
            await db.Database.MigrateAsync();
        var tenant = Guid.NewGuid();
        var relogio = Stopwatch.StartNew();
        await SemeaduraListagens.SemearAsync(conexao, tenant, DaEmpresa);
        foreach (var outra in DasOutras)
            await SemeaduraListagens.SemearAsync(conexao, Guid.NewGuid(), outra);
        await SemeaduraListagens.AnalisarAsync(conexao);
        saida.WriteLine(string.Create(CultureInfo.InvariantCulture, $"semeadura: {relogio.Elapsed.TotalSeconds:0} s"));

        // O cliente 2 tem contrato, projetos e recorrências (por cliente e pela etiqueta grupo-3); a pessoa 2 é responsável
        // por clientes com a etiqueta grupo-2 e autora de registros "solicitacao.status".
        var cliente = await SemeaduraListagens.IdAsync(conexao, tenant, "c2");
        var pessoa = await SemeaduraListagens.IdAsync(conexao, tenant, "u2");
        var resultados = new List<(string Caso, TimeSpan P95, int Total)>();
        foreach (var (listagem, aceitas, semFiltro, comFiltro) in Listagens(cliente, pessoa))
        {
            foreach (var ordem in aceitas.SelectMany(a => new[] { a, "-" + a }).Select(o => (string?)o).Prepend(null))
            {
                foreach (var (filtro, consulta) in new[] { ("sem filtro", semFiltro), ("com filtro", comFiltro) })
                {
                    var caso = $"{listagem} {ordem ?? "(padrão)"} {filtro}";
                    var (p95, total) = await MedirAsync(conexao, tenant, ordem, consulta);
                    resultados.Add((caso, p95, total));
                    saida.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{caso}: p95 {p95.TotalMilliseconds:0} ms, {total} linhas"));
                }
            }
        }

        saida.WriteLine($"máquina: {Environment.ProcessorCount} CPUs, {Environment.OSVersion}");
        resultados.Should().AllSatisfy(r => r.P95.Should().BeLessThan(Limite, "p95 de {0} (RNF-DES-01)", r.Caso));
        resultados.Should().AllSatisfy(r => r.Total.Should().BePositive("{0} tem linhas", r.Caso));
    }

    /// <summary>As seis listagens, as ordens de cada uma e o filtro de coluna dela (design do F19, §1.2).</summary>
    private static IEnumerable<(string Listagem, IReadOnlyList<string> Aceitas, Consulta SemFiltro, Consulta ComFiltro)> Listagens(
        Guid cliente, Guid pessoa)
    {
        yield return ("solicitações", OrdensDasListagens.Solicitacoes,
            (db, sql, t, o) => Fila(db, sql, t, new FiltroSolicitacoes(Ordem: o)),
            (db, sql, t, o) => Fila(db, sql, t, new FiltroSolicitacoes(Status: EmAberto, Prioridade: Prioridade.Media, Ordem: o)));
        yield return ("clientes", OrdensDasListagens.Clientes,
            async (db, _, _, o) => (await new ConsultasCliente(db).ListarAsync(null, null, null, null, o, Pagina)).Total,
            async (db, _, _, o) => (await new ConsultasCliente(db).ListarAsync(null, null, "grupo-2", pessoa, o, Pagina)).Total);
        yield return ("contratos", OrdensDasListagens.Contratos,
            async (db, sql, _, o) => (await new ConsultasContrato(db, sql).ListarAsync(null, null, o, Pagina)).Total,
            async (db, sql, _, o) => (await new ConsultasContrato(db, sql).ListarAsync(cliente, null, o, Pagina)).Total);
        yield return ("projetos", OrdensDasListagens.Projetos,
            async (db, sql, _, o) => (await new ConsultasProjeto(db, sql).ListarAsync(null, null, o, Pagina)).Total,
            async (db, sql, _, o) => (await new ConsultasProjeto(db, sql).ListarAsync(cliente, null, o, Pagina)).Total);
        yield return ("recorrências", OrdensDasListagens.Recorrencias,
            async (db, sql, _, o) => (await new ConsultasRecorrencia(db, sql).ListarAsync(null, null, o, Pagina)).Total,
            async (db, sql, _, o) => (await new ConsultasRecorrencia(db, sql).ListarAsync(cliente, null, o, Pagina)).Total);
        yield return ("auditoria", OrdensDasListagens.Auditoria,
            async (db, _, t, o) => (await new ConsultasAuditoria(db, new Calendarios(t))
                .ListarAsync(new FiltroAuditoria(null, null, null, null, null, o), Pagina)).Total,
            async (db, _, t, o) => (await new ConsultasAuditoria(db, new Calendarios(t))
                .ListarAsync(new FiltroAuditoria(new DateOnly(2026, 4, 1), new DateOnly(2026, 6, 30), "solicitacao.status", pessoa, null, o), Pagina)).Total);
    }

    private static Paginacao Pagina => new(1, null);

    private static async Task<int> Fila(AcorduDbContext db, ConsultaSql sql, Guid tenant, FiltroSolicitacoes filtro) =>
        (await new ConsultasSolicitacao(db, sql, new Calendarios(tenant), TimeProvider.System).ListarAsync(filtro, Pagina)).Total;

    private static async Task<(TimeSpan P95, int Total)> MedirAsync(string conexao, Guid tenant, string? ordem, Consulta consulta)
    {
        var tempos = new List<TimeSpan>();
        var total = 0;
        for (var i = 0; i < Aquecimento + Medicoes; i++)
        {
            var relogio = Stopwatch.StartNew();
            await using (var db = Contexto(conexao, tenant))
                total = await consulta(db, new ConsultaSql(db, Quem.Equipe(tenant)), tenant, ordem);

            relogio.Stop();
            if (i >= Aquecimento)
                tempos.Add(relogio.Elapsed);
        }

        tempos.Sort();
        return (tempos[(int)Math.Ceiling(0.95 * tempos.Count) - 1], total);
    }

    private static AcorduDbContext Contexto(string conexao, Guid tenant)
    {
        var builder = new DbContextOptionsBuilder<AcorduDbContext>();
        AcorduDbContextOptions.Configurar(builder, conexao);
        return new AcorduDbContext(builder.Options, tenant == Guid.Empty ? Quem.Sistema() : Quem.Equipe(tenant));
    }

    private sealed class Calendarios(Guid tenant) : ICalendarios
    {
        public Task<CalendarioUtil> DoTenantAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CalendarioUtil.Padrao(tenant));

        public Task<CalendarioUtil> ParaEdicaoAsync(CancellationToken cancellationToken = default) => DoTenantAsync(cancellationToken);
    }
}
