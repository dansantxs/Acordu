using System.Diagnostics;
using System.Globalization;
using Acordu.Application.Abstractions;
using Acordu.Application.Common;
using Acordu.Application.Relatorios;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Persistence.Consultas;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Xunit.Abstractions;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// F16-59 (RNF-DES-01; design do F16, D7; convenções §6): ~200 mil apontamentos numa empresa, em 13 meses, 20 pessoas,
/// 200 clientes e 60 contratos, mais outra empresa no mesmo banco; o relatório de 366 dias em cada agrupamento (por
/// contrato com a comparação) e a exportação CSV, 20 vezes depois do aquecimento: p95 abaixo de 800 ms. Mede tempo real,
/// então só roda com <c>ACORDU_DESEMPENHO=1</c> (<see cref="FatoDeDesempenhoAttribute"/>), num Postgres próprio, para a
/// semeadura não pesar nos outros testes: <c>ACORDU_DESEMPENHO=1 dotnet test --filter Categoria=Desempenho</c>.
/// </summary>
public sealed class DesempenhoRelatorioHorasTests(ITestOutputHelper saida)
{
    private const int Medicoes = 20;
    private const int Aquecimento = 2;
    private static readonly TimeSpan Limite = TimeSpan.FromMilliseconds(800);

    // Hoje = 06/10/2026 em Brasília; o período de 366 dias termina hoje e os apontamentos vão de 01/10/2025 a 31/10/2026.
    private static readonly DateTimeOffset Agora = new(2026, 10, 6, 13, 0, 0, TimeSpan.Zero);
    private static readonly SemeaduraRelatorioHoras.Volume DaEmpresa = new(
        Apontamentos: 200_000, Pessoas: 20, Clientes: 200, Contratos: 60, Inicio: new DateOnly(2025, 10, 1), Dias: 396);
    private static readonly SemeaduraRelatorioHoras.Volume DaOutra = DaEmpresa with { Apontamentos = 50_000 };

    [FatoDeDesempenho] // F16-59
    public async Task ObterAsyncEGerarCsv_200MilApontamentosEm366Dias_P95AbaixoDe800ms()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:17").Build();
        await postgres.StartAsync();
        var conexao = postgres.GetConnectionString();
        await using (var db = Contexto(conexao, Guid.Empty))
            await db.Database.MigrateAsync();
        var tenant = Guid.NewGuid();
        await SemeaduraRelatorioHoras.SemearAsync(conexao, tenant, DaEmpresa);
        await SemeaduraRelatorioHoras.SemearAsync(conexao, Guid.NewGuid(), DaOutra);
        await SemeaduraRelatorioHoras.AnalisarAsync(conexao);

        var resultados = new List<(string Caso, TimeSpan P95, int Linhas)>();
        foreach (var agrupamento in new[] { "PESSOA", "CLIENTE", "CONTRATO" })
        {
            foreach (var csv in new[] { false, true })
            {
                var caso = $"{agrupamento}{(csv ? " CSV" : string.Empty)}";
                var (p95, linhas) = await MedirAsync(conexao, tenant, agrupamento, csv);
                resultados.Add((caso, p95, linhas));
                saida.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{caso}: p95 {p95.TotalMilliseconds:0} ms, {linhas} linhas"));
            }
        }

        resultados.Should().AllSatisfy(r => r.P95.Should().BeLessThan(Limite, "p95 de {0} (RNF-DES-01)", r.Caso));
        resultados.Should().AllSatisfy(r => r.Linhas.Should().BePositive());
    }

    private static async Task<(TimeSpan P95, int Linhas)> MedirAsync(string conexao, Guid tenant, string agrupamento, bool csv)
    {
        var tempos = new List<TimeSpan>();
        var linhas = 0;
        for (var i = 0; i < Aquecimento + Medicoes; i++)
        {
            var relogio = Stopwatch.StartNew();
            await using (var db = Contexto(conexao, tenant))
            {
                var leitura = new LeituraRelatorioHoras(
                    new Equipe(tenant), new ConsultasRelatorioHoras(new ConsultaSql(db, new Equipe(tenant))),
                    new RelogioDoTenant(new Calendarios(tenant), new Relogio()));
                var relatorio = await leitura.ObterAsync("2025-10-06", "2026-10-06", agrupamento);
                linhas = relatorio.Linhas.Count;
                if (csv)
                    _ = CsvRelatorioHoras.Gerar(relatorio);
            }

            relogio.Stop();
            if (i >= Aquecimento)
                tempos.Add(relogio.Elapsed);
        }

        tempos.Sort();
        return (tempos[(int)Math.Ceiling(0.95 * tempos.Count) - 1], linhas);
    }

    private static AcorduDbContext Contexto(string conexao, Guid tenant)
    {
        var builder = new DbContextOptionsBuilder<AcorduDbContext>();
        AcorduDbContextOptions.Configurar(builder, conexao);
        return new AcorduDbContext(builder.Options, tenant == Guid.Empty ? Quem.Sistema() : new Equipe(tenant));
    }

    /// <summary>Quem pede: da equipe, com <c>apontamento.ver</c> e <c>contrato.ver</c> (a comparação entra na medição).</summary>
    private sealed class Equipe(Guid tenant) : ITenantContext
    {
        public Guid? TenantId => tenant;

        public bool EhCliente => false;

        public Guid? ClienteId => null;

        public Guid? UsuarioId => null;

        public string? Papel => "Dono";

        public IReadOnlySet<string> Permissoes { get; } = new HashSet<string> { Domain.Acesso.Permissoes.ApontamentoVer, Domain.Acesso.Permissoes.ContratoVer };

        public EscopoPortal? EscopoPortal => null;

        public Guid? AcessoPortalId => null;

        public Guid? SolicitacaoPermitida => null;
    }

    private sealed class Calendarios(Guid tenant) : ICalendarios
    {
        public Task<CalendarioUtil> DoTenantAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CalendarioUtil.Padrao(tenant));

        public Task<CalendarioUtil> ParaEdicaoAsync(CancellationToken cancellationToken = default) => DoTenantAsync(cancellationToken);
    }

    private sealed class Relogio : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Agora;
    }
}
