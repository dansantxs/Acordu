using System.Diagnostics;
using System.Globalization;
using Acordu.Application.Common;
using Acordu.Application.Recorrencias;
using Acordu.Infrastructure.Agendamento;
using Acordu.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit.Abstractions;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// F18-46 (RNF-DES-03; pergunta 8; design do F18, D7; convenções §6): o passo <c>recorrencias</c> do tick inteiro (o
/// <see cref="ExecutorPorTenant"/> em todas as empresas, com o orçamento do tick e os tetos de produção) numa empresa no
/// volume do RNF-DES-01 (50 mil solicitações, 200 mil apontamentos, 600 clientes, 100 mil tarefas) com cinco recorrências
/// por etiqueta que somam 500 clientes ativos no alvo e 50 recorrências por cliente, e outras dez empresas: cinco com 20
/// recorrências por cliente e cinco com uma por etiqueta de 200 clientes. Dois casos, cada execução num banco restaurado de
/// um molde (<c>CREATE DATABASE ... TEMPLATE</c>):
/// (a) uma ocorrência devida em todas (1.650 tarefas), 10 execuções;
/// (b) o agendador parado (sete ocorrências devidas em cada recorrência, 11.550 tarefas): execuções seguidas no mesmo banco
/// até nada mais ser devido, três vezes, conferindo os tetos em cada uma e, no fim, uma tarefa por recorrência, cliente e
/// data. Critério: <b>cada</b> execução abaixo de 1 min. Não há regra diária (RF-REC-02): as semanais com sete semanas
/// devidas dão o mesmo número de ocorrências e tarefas que sete dias de uma diária. Só roda com
/// <c>ACORDU_DESEMPENHO=1</c> (<see cref="FatoDeDesempenhoAttribute"/>):
/// <c>ACORDU_DESEMPENHO=1 dotnet test --filter Categoria=Desempenho</c>.
/// </summary>
public sealed class DesempenhoGeracaoRecorrenciasTests(ITestOutputHelper saida)
{
    private const int ExecucoesEmDia = 10;
    private const int SequenciasAtrasadas = 3;
    private const int SemanasAtrasadas = 7;
    private static readonly TimeSpan Limite = TimeSpan.FromMinutes(1);

    // Hoje = terça, 06/10/2026, 10h em Brasília.
    private static readonly DateTimeOffset Agora = new(2026, 10, 6, 13, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Hoje = new(2026, 10, 6);
    private static readonly OpcoesGeracaoRecorrencias Tetos = OpcoesGeracaoRecorrencias.Padrao;

    /// <summary>Tarefas de uma ocorrência devida em todas as recorrências de todas as empresas.</summary>
    private const int PorOcorrencia = 500 + 50 + (5 * 200) + (5 * 20);

    [FatoDeDesempenho] // F18-46
    public async Task ExecutorPorTenant_RecorrenciasEmDiaEAtrasadasNoVolumeDaPergunta8_CadaExecucaoAbaixoDeUmMinutoSemDuplicar()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:17").Build();
        await postgres.StartAsync();
        var servidor = postgres.GetConnectionString();
        var grande = Guid.NewGuid();
        await CriarBancoAsync(servidor, "base", null);
        var baseDados = Banco(servidor, "base");
        await using (var db = Contexto(baseDados))
            await db.Database.MigrateAsync();
        await SemeaduraRelatorioHoras.SemearAsync(baseDados, grande, new SemeaduraRelatorioHoras.Volume(
            Apontamentos: 200_000, Pessoas: 20, Clientes: 600, Contratos: 60, Inicio: new DateOnly(2025, 10, 1), Dias: 371));
        await SemeaduraRecorrencias.SolicitacoesAsync(baseDados, grande, 50_000, 600);
        NpgsqlConnection.ClearAllPools();

        await MoldeAsync(servidor, "molde_em_dia", grande, Hoje);
        await MoldeAsync(servidor, "molde_atrasado", grande, Hoje.AddDays(-7 * (SemanasAtrasadas - 1)));

        // Aquecimento (JIT, modelo do EF), fora da medição.
        await ExecutarAsync(await CopiaAsync(servidor, "molde_em_dia", "aquecimento"));
        await ApagarBancoAsync(servidor, "aquecimento");

        var emDia = new List<TimeSpan>();
        for (var i = 0; i < ExecucoesEmDia; i++)
        {
            var execucao = await ExecutarAsync(await CopiaAsync(servidor, "molde_em_dia", $"em_dia_{i}"));
            execucao.Falhas.Should().Be(0);
            execucao.Geradas.Should().Be(PorOcorrencia, "uma ocorrência de todas cabe nos tetos (D3)");
            emDia.Add(execucao.Tempo);
            await ApagarBancoAsync(servidor, $"em_dia_{i}");
        }

        var atrasado = new List<TimeSpan>();
        var execucoesPorSequencia = new List<int>();
        for (var s = 0; s < SequenciasAtrasadas; s++)
        {
            var banco = await CopiaAsync(servidor, "molde_atrasado", $"atrasado_{s}");
            var execucoes = 0;
            for (var geradas = -1; geradas != 0 && execucoes < 20;)
            {
                var antes = await PorEmpresaAsync(banco);
                var execucao = await ExecutarAsync(banco);
                var depois = await PorEmpresaAsync(banco);
                execucao.Falhas.Should().Be(0);
                execucao.Geradas.Should().BeLessThanOrEqualTo(Tetos.TarefasPorExecucao, "o teto do tick (D3)");
                depois.Should().OnlyContain(e => e.Value - antes.GetValueOrDefault(e.Key) <= Tetos.TarefasPorEmpresa, "o teto da empresa (D3)");
                geradas = execucao.Geradas;
                if (geradas > 0)
                {
                    execucoes++;
                    atrasado.Add(execucao.Tempo);
                }
            }

            execucoesPorSequencia.Add(execucoes);
            await ConferirEmDiaAsync(banco);
            await ApagarBancoAsync(servidor, $"atrasado_{s}");
        }

        Relatar("em dia", emDia);
        Relatar("atrasado", atrasado);
        saida.WriteLine($"atrasado: execuções por sequência {string.Join(", ", execucoesPorSequencia)}");
        saida.WriteLine($"máquina: {Environment.ProcessorCount} CPUs, {Environment.OSVersion}");
        emDia.Concat(atrasado).Should().OnlyContain(t => t < Limite, "cada execução abaixo de 1 min (RNF-DES-03)");
    }

    /// <summary>O molde de um caso: a base com as recorrências de todas as empresas, devidas desde <paramref name="primeira"/>.</summary>
    private static async Task MoldeAsync(string servidor, string nome, Guid grande, DateOnly primeira)
    {
        await CriarBancoAsync(servidor, nome, "base");
        var molde = Banco(servidor, nome);
        await SemeaduraRecorrencias.SemearAsync(molde, grande, new SemeaduraRecorrencias.Volume(
            Clientes: 600, NaEtiqueta: 510, Etiquetas: 5, PorCliente: 50, Primeira: primeira, SemanasDeHistorico: 20,
            TarefasAvulsas: 100_000), criarClientes: false);
        for (var i = 0; i < 5; i++)
        {
            await SemeaduraRecorrencias.SemearAsync(molde, Guid.NewGuid(), new SemeaduraRecorrencias.Volume(
                Clientes: 40, NaEtiqueta: 0, Etiquetas: 0, PorCliente: 20, Primeira: primeira, SemanasDeHistorico: 20, TarefasAvulsas: 2_000));
            await SemeaduraRecorrencias.SemearAsync(molde, Guid.NewGuid(), new SemeaduraRecorrencias.Volume(
                Clientes: 250, NaEtiqueta: 204, Etiquetas: 1, PorCliente: 0, Primeira: primeira, SemanasDeHistorico: 20, TarefasAvulsas: 5_000));
        }

        await SemeaduraRecorrencias.AnalisarAsync(molde);
        NpgsqlConnection.ClearAllPools();
    }

    /// <summary>O passo <c>recorrencias</c> do tick, como o <c>JobsEndpoints</c> o chama, num container novo.</summary>
    private static async Task<(TimeSpan Tempo, int Geradas, int Falhas)> ExecutarAsync(string banco)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(new Relogio());
        services.AddInfrastructure(banco);
        services.AddScoped<RelogioDoTenant>();
        services.AddScoped<GeracaoRecorrencias>();
        services.AddSingleton(Tetos);
        await using var provider = services.BuildServiceProvider();
        var executor = provider.GetRequiredService<ExecutorPorTenant>();

        var relogio = Stopwatch.StartNew();
        var orcamento = new OrcamentoGeracao(Tetos.TarefasPorExecucao);
        var resultado = await executor.ExecutarAsync(
            "recorrencias", (servicos, ct) => servicos.GetRequiredService<GeracaoRecorrencias>().ExecutarAsync(orcamento, ct));
        relogio.Stop();
        return (relogio.Elapsed, resultado.Tratados, resultado.Falhas);
    }

    private static async Task<Dictionary<Guid, int>> PorEmpresaAsync(string banco)
    {
        await using var conexao = new NpgsqlConnection(banco);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand(
            "SELECT tenant_id, count(*)::int FROM tarefas WHERE recorrencia_id IS NOT NULL AND data_referencia >= @desde GROUP BY tenant_id",
            conexao);
        comando.Parameters.AddWithValue("desde", Hoje.AddDays(-7 * (SemanasAtrasadas - 1)));
        var contagens = new Dictionary<Guid, int>();
        await using var leitor = await comando.ExecuteReaderAsync();
        while (await leitor.ReadAsync())
            contagens[leitor.GetGuid(0)] = leitor.GetInt32(1);
        return contagens;
    }

    /// <summary>F18-37: nada devido, e exatamente uma tarefa por recorrência, cliente ativo no alvo e data devida.</summary>
    private static async Task ConferirEmDiaAsync(string banco)
    {
        await using var conexao = new NpgsqlConnection(banco);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand(
            """
            SELECT
              (SELECT count(*)::int FROM recorrencias WHERE status = 'ATIVA' AND proxima_data <= @hoje),
              (SELECT count(*)::int FROM tarefas WHERE recorrencia_id IS NOT NULL AND data_referencia >= @desde),
              (SELECT count(*)::int FROM (SELECT 1 FROM tarefas WHERE recorrencia_id IS NOT NULL
                                          GROUP BY recorrencia_id, data_referencia, cliente_id HAVING count(*) > 1) d),
              (SELECT count(*)::int FROM recorrencias r
                 CROSS JOIN generate_series(@desde::date, @hoje::date, interval '7 days') d
                 JOIN clientes c ON c.tenant_id = r.tenant_id AND c.ativo
                                AND (c.id = r.cliente_id OR r.etiqueta = ANY(c.etiquetas))
                 WHERE NOT EXISTS (SELECT 1 FROM tarefas t WHERE t.recorrencia_id = r.id
                                     AND t.data_referencia = d::date AND t.cliente_id = c.id))
            """,
            conexao);
        comando.Parameters.AddWithValue("hoje", Hoje);
        comando.Parameters.AddWithValue("desde", Hoje.AddDays(-7 * (SemanasAtrasadas - 1)));
        await using var leitor = await comando.ExecuteReaderAsync();
        await leitor.ReadAsync();
        leitor.GetInt32(0).Should().Be(0, "nada mais devido");
        leitor.GetInt32(1).Should().Be(SemanasAtrasadas * PorOcorrencia);
        leitor.GetInt32(2).Should().Be(0, "nenhuma tarefa duplicada");
        leitor.GetInt32(3).Should().Be(0, "nenhum cliente nem data pulado");
    }

    private void Relatar(string caso, List<TimeSpan> tempos)
    {
        var ordenados = tempos.Order().ToList();
        var p95 = ordenados[(int)Math.Ceiling(0.95 * ordenados.Count) - 1];
        saida.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{caso}: {tempos.Count} execuções, máximo {ordenados[^1].TotalSeconds:0.0} s, p95 {p95.TotalSeconds:0.0} s, mínimo {ordenados[0].TotalSeconds:0.0} s"));
    }

    private static async Task<string> CopiaAsync(string servidor, string molde, string nome)
    {
        await CriarBancoAsync(servidor, nome, molde);
        return Banco(servidor, nome);
    }

    private static async Task CriarBancoAsync(string servidor, string nome, string? molde)
    {
        await using var conexao = new NpgsqlConnection(servidor);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand(
            molde is null ? $"CREATE DATABASE {nome}" : $"CREATE DATABASE {nome} TEMPLATE {molde}", conexao);
        await comando.ExecuteNonQueryAsync();
    }

    /// <summary>Apaga a cópia já medida (o disco do container não guarda todas).</summary>
    private static async Task ApagarBancoAsync(string servidor, string nome)
    {
        NpgsqlConnection.ClearAllPools();
        await using var conexao = new NpgsqlConnection(servidor);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand($"DROP DATABASE {nome} WITH (FORCE)", conexao);
        await comando.ExecuteNonQueryAsync();
    }

    private static string Banco(string servidor, string nome) =>
        new NpgsqlConnectionStringBuilder(servidor) { Database = nome }.ConnectionString;

    private static AcorduDbContext Contexto(string conexao)
    {
        var builder = new DbContextOptionsBuilder<AcorduDbContext>();
        AcorduDbContextOptions.Configurar(builder, conexao);
        return new AcorduDbContext(builder.Options, Quem.Sistema());
    }

    private sealed class Relogio : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Agora;
    }
}
