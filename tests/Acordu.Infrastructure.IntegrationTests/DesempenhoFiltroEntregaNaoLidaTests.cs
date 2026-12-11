using System.Diagnostics;
using System.Globalization;
using Acordu.Application.Abstractions;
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
/// F17-43 (RNF-DES-01; design do F17, D8; convenções §6): ~50 mil solicitações e ~5 mil entregas (metade lidas) numa
/// empresa, mais outra empresa no mesmo banco; a lista filtrada por "entrega não lida", sozinha e combinada com os status
/// em aberto, 20 vezes depois do aquecimento: p95 abaixo de 800 ms. Mede tempo real, então só roda com
/// <c>ACORDU_DESEMPENHO=1</c> (<see cref="FatoDeDesempenhoAttribute"/>), num Postgres próprio, para a semeadura não pesar
/// nos outros testes: <c>ACORDU_DESEMPENHO=1 dotnet test --filter Categoria=Desempenho</c>.
/// </summary>
public sealed class DesempenhoFiltroEntregaNaoLidaTests(ITestOutputHelper saida)
{
    private const int Medicoes = 20;
    private const int Aquecimento = 2;
    private static readonly TimeSpan Limite = TimeSpan.FromMilliseconds(800);

    private static readonly SemeaduraEntregas.Volume DaEmpresa = new(Solicitacoes: 50_000, Clientes: 200, Entregas: 5_000);
    private static readonly SemeaduraEntregas.Volume DaOutra = new(Solicitacoes: 20_000, Clientes: 80, Entregas: 2_000);

    private static readonly StatusSolicitacao[] EmAberto =
    [
        StatusSolicitacao.Aberta, StatusSolicitacao.EmAndamento, StatusSolicitacao.AguardandoCliente, StatusSolicitacao.AguardandoTerceiro,
    ];

    [FatoDeDesempenho] // F17-43
    public async Task ListarAsync_EntregaNaoLidaCom50MilSolicitacoes_P95AbaixoDe800ms()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:17").Build();
        await postgres.StartAsync();
        var conexao = postgres.GetConnectionString();
        await using (var db = Contexto(conexao, Quem.Sistema()))
            await db.Database.MigrateAsync();
        var tenant = Guid.NewGuid();
        await SemeaduraEntregas.SemearAsync(conexao, tenant, DaEmpresa);
        await SemeaduraEntregas.SemearAsync(conexao, Guid.NewGuid(), DaOutra);
        await SemeaduraEntregas.AnalisarAsync(conexao);

        var resultados = new List<(string Caso, TimeSpan P95, int Total)>();
        foreach (var (caso, filtro) in new[]
        {
            ("só o filtro", new FiltroSolicitacoes(EntregaNaoLida: true)),
            ("com os status em aberto", new FiltroSolicitacoes(Status: EmAberto, EntregaNaoLida: true)),
            ("com status e ordem por prazo", new FiltroSolicitacoes(Status: EmAberto, Ordem: "prazoResolucao", EntregaNaoLida: true)),
        })
        {
            var (p95, total) = await MedirAsync(conexao, tenant, filtro);
            resultados.Add((caso, p95, total));
            saida.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{caso}: p95 {p95.TotalMilliseconds:0} ms, {total} solicitações"));
        }

        resultados.Should().AllSatisfy(r => r.P95.Should().BeLessThan(Limite, "p95 de {0} (RNF-DES-01)", r.Caso));
        resultados.Should().AllSatisfy(r => r.Total.Should().BePositive());
    }

    private static async Task<(TimeSpan P95, int Total)> MedirAsync(string conexao, Guid tenant, FiltroSolicitacoes filtro)
    {
        var tempos = new List<TimeSpan>();
        var total = 0;
        for (var i = 0; i < Aquecimento + Medicoes; i++)
        {
            var relogio = Stopwatch.StartNew();
            await using (var db = Contexto(conexao, Quem.Equipe(tenant)))
            {
                var consultas = new ConsultasSolicitacao(db, new ConsultaSql(db, Quem.Equipe(tenant)), new Calendarios(tenant), TimeProvider.System);
                total = (await consultas.ListarAsync(filtro, new Paginacao(1, 25))).Total;
            }

            relogio.Stop();
            if (i >= Aquecimento)
                tempos.Add(relogio.Elapsed);
        }

        tempos.Sort();
        return (tempos[(int)Math.Ceiling(0.95 * tempos.Count) - 1], total);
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
