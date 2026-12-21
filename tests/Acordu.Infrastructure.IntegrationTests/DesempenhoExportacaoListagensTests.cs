using System.Diagnostics;
using System.Globalization;
using System.Text;
using Acordu.Application.Abstractions;
using Acordu.Application.Auditoria;
using Acordu.Application.Clientes;
using Acordu.Application.Common;
using Acordu.Application.Common.Csv;
using Acordu.Application.Contratos;
using Acordu.Application.Projetos;
using Acordu.Application.Recorrencias;
using Acordu.Application.Solicitacoes;
using Acordu.Domain.Entities;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Persistence.Consultas;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Xunit.Abstractions;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// F19-36 (pergunta 4 da spec do F19; design do F19, D9; convenções §6): a exportação da lista inteira no limite (10.000
/// linhas) de cada listagem trocada, medida do pedido ao arquivo completo pela <see cref="ExportacaoListagem"/> com as
/// consultas reais (a mesma leitura da rota <c>.csv</c>, com <c>LIMIT máximo + 1</c>, e as leituras auxiliares da fila, das
/// recorrências e da auditoria), até 10 s. O banco tem a massa do F19-09 (a empresa com ~50 mil solicitações, ~200 mil
/// apontamentos e ~200 mil registros da trilha, mais duas menores) e a empresa medida, com exatamente 10.000 linhas em cada
/// listagem. Mede tempo real: só roda com <c>ACORDU_DESEMPENHO=1</c> (<see cref="FatoDeDesempenhoAttribute"/>):
/// <c>ACORDU_DESEMPENHO=1 dotnet test --filter Categoria=Desempenho</c>.
/// </summary>
public sealed class DesempenhoExportacaoListagensTests(ITestOutputHelper saida)
{
    private const int Linhas = OpcoesExportacao.MaximoLinhasPadrao;
    private const int Medicoes = 5;
    private const int Aquecimento = 1;
    private static readonly TimeSpan Limite = TimeSpan.FromSeconds(10);

    /// <summary>A empresa medida: 10.000 linhas em cada uma das seis listagens (contratos = clientes, pela semeadura).</summary>
    private static readonly SemeaduraListagens.Volume DaMedida = new(
        Solicitacoes: Linhas, Apontamentos: 200_000, Pessoas: 20, Clientes: Linhas, Projetos: Linhas, Recorrencias: Linhas, Auditoria: Linhas);

    /// <summary>A massa do F19-09 (<see cref="DesempenhoOrdemListagensTests"/>), no mesmo banco.</summary>
    private static readonly SemeaduraListagens.Volume[] DoF1909 =
    [
        new(Solicitacoes: 50_000, Apontamentos: 200_000, Pessoas: 20, Clientes: 600, Projetos: 1_000, Recorrencias: 150, Auditoria: 200_000),
        new(Solicitacoes: 25_000, Apontamentos: 100_000, Pessoas: 20, Clientes: 300, Projetos: 500, Recorrencias: 80, Auditoria: 100_000),
        new(Solicitacoes: 5_000, Apontamentos: 20_000, Pessoas: 5, Clientes: 60, Projetos: 100, Recorrencias: 20, Auditoria: 20_000),
    ];

    private delegate Task<ArquivoCsv> Exportar(ExportacaoListagem exportacao, AcorduDbContext db, ConsultaSql sql, Guid tenant);

    [FatoDeDesempenho] // F19-36
    public async Task ExportarAsync_CadaListagemNoLimiteDe10MilLinhas_ArquivoCompletoEmAte10s()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:17").Build();
        await postgres.StartAsync();
        var conexao = postgres.GetConnectionString();
        await using (var db = Contexto(conexao, Guid.Empty))
            await db.Database.MigrateAsync();
        var tenant = Guid.NewGuid();
        var relogio = Stopwatch.StartNew();
        await SemeaduraListagens.SemearAsync(conexao, tenant, DaMedida);
        foreach (var volume in DoF1909)
            await SemeaduraListagens.SemearAsync(conexao, Guid.NewGuid(), volume);
        await SemeaduraListagens.AnalisarAsync(conexao);
        saida.WriteLine(string.Create(CultureInfo.InvariantCulture, $"semeadura: {relogio.Elapsed.TotalSeconds:0} s"));

        var resultados = new List<(string Listagem, TimeSpan Pior, TimeSpan Mediana, int Linhas, int Bytes)>();
        foreach (var (listagem, exportar) in Listagens())
        {
            var (pior, mediana, arquivo) = await MedirAsync(conexao, tenant, exportar);
            var linhas = Encoding.UTF8.GetString(arquivo.Conteudo).Split("\r\n").Length - 2;
            resultados.Add((listagem, pior, mediana, linhas, arquivo.Conteudo.Length));
            saida.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{listagem}: pior {pior.TotalMilliseconds:0} ms, mediana {mediana.TotalMilliseconds:0} ms, {linhas} linhas, {arquivo.Conteudo.Length / 1024} KiB"));
        }

        saida.WriteLine($"máquina: {Environment.ProcessorCount} CPUs, {Environment.OSVersion}");
        resultados.Should().AllSatisfy(r => r.Linhas.Should().Be(Linhas, "{0}: o cabeçalho e as 10.000 linhas", r.Listagem));
        resultados.Should().AllSatisfy(r => r.Pior.Should().BeLessThan(Limite, "{0} até o arquivo completo (pergunta 4)", r.Listagem));
    }

    /// <summary>As seis listagens, cada uma pela leitura da rota <c>.csv</c> dela, sem filtro, na ordem padrão e com todas as colunas.</summary>
    private static IEnumerable<(string Listagem, Exportar Exportar)> Listagens()
    {
        yield return ("solicitações", (e, db, sql, t) => e.ExportarAsync(CsvSolicitacoes.Catalogo, null, (p, ct) =>
            new ConsultasSolicitacao(db, sql, new Calendarios(t), TimeProvider.System).ListarAsync(new FiltroSolicitacoes(), p, ct)));
        yield return ("clientes", (e, db, _, _) => e.ExportarAsync(CsvClientes.Catalogo, null, (p, ct) =>
            new ConsultasCliente(db).ListarAsync(null, null, null, null, null, p, ct)));
        yield return ("contratos", (e, db, sql, _) => e.ExportarAsync(CsvContratos.Catalogo, null, (p, ct) =>
            new ConsultasContrato(db, sql).ListarAsync(null, null, null, p, ct)));
        yield return ("projetos", (e, db, sql, _) => e.ExportarAsync(CsvProjetos.Catalogo, null, (p, ct) =>
            new ConsultasProjeto(db, sql).ListarAsync(null, null, null, p, ct)));
        yield return ("recorrências", (e, db, sql, _) => e.ExportarAsync(CsvRecorrencias.Catalogo, null, (p, ct) =>
            CsvRecorrencias.LerAsync(new ConsultasRecorrencia(db, sql), null, null, null, p, ct)));
        yield return ("auditoria", (e, db, _, t) => e.ExportarAsync(CsvAuditoria.Catalogo, null, (p, ct) =>
            CsvAuditoria.LerAsync(new ConsultasAuditoria(db, new Calendarios(t)), new FiltroAuditoria(null, null, null, null, null), p, ct)));
    }

    private static async Task<(TimeSpan Pior, TimeSpan Mediana, ArquivoCsv Arquivo)> MedirAsync(string conexao, Guid tenant, Exportar exportar)
    {
        var tempos = new List<TimeSpan>();
        ArquivoCsv? arquivo = null;
        for (var i = 0; i < Aquecimento + Medicoes; i++)
        {
            var relogio = Stopwatch.StartNew();
            await using (var db = Contexto(conexao, tenant))
            {
                var exportacao = new ExportacaoListagem(new Calendarios(tenant), TimeProvider.System, new OpcoesExportacao());
                arquivo = await exportar(exportacao, db, new ConsultaSql(db, Quem.Equipe(tenant)), tenant);
            }

            relogio.Stop();
            if (i >= Aquecimento)
                tempos.Add(relogio.Elapsed);
        }

        tempos.Sort();
        return (tempos[^1], tempos[tempos.Count / 2], arquivo!);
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
