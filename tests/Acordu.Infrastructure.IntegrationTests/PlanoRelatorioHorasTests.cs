using System.Data.Common;
using System.Text.Json;
using Acordu.Application.Relatorios;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Persistence.Consultas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// Plano da consulta do relatório de horas (F16-59; design do F16, D6 e D7; convenções §6): no <c>dotnet test</c> de todo
/// PR, sem medir tempo, confere pelo <c>EXPLAIN (FORMAT JSON)</c> da consulta de verdade de cada agrupamento que o
/// Postgres usa o índice <c>(tenant_id, data)</c> e não lê <c>apontamentos</c> inteira (<i>seq scan</i>). Pega a
/// regressão de um PR que muda a forma da consulta ou some com o índice; o tempo real fica na categoria
/// <c>Desempenho</c> (<see cref="DesempenhoRelatorioHorasTests"/>). Se falhar, corrija a consulta, não o teste.
/// </summary>
[Collection(ColecaoBanco.Nome)]
public sealed class PlanoRelatorioHorasTests(BancoFixture banco)
{
    private const string IndiceDoRelatorio = "ix_apontamentos_tenant_id_data";

    private static readonly SemeaduraRelatorioHoras.Volume Volume = new(
        Apontamentos: 4000, Pessoas: 8, Clientes: 40, Contratos: 12, Inicio: new DateOnly(2025, 10, 1), Dias: 396);

    [Theory] // F16-59
    [InlineData(AgrupamentoHoras.Pessoa)]
    [InlineData(AgrupamentoHoras.Cliente)]
    [InlineData(AgrupamentoHoras.Contrato)]
    public async Task SomarAsync_UmMesDaEmpresa_UsaOIndiceDoPeriodoSemLerAApontamentosInteira(AgrupamentoHoras agrupamento)
    {
        var tenant = Guid.NewGuid();
        await SemeaduraRelatorioHoras.SemearAsync(banco.ConnectionString, tenant, Volume);
        await SemeaduraRelatorioHoras.SemearAsync(banco.ConnectionString, Guid.NewGuid(), Volume);
        await SemeaduraRelatorioHoras.AnalisarAsync(banco.ConnectionString);
        var captura = new CapturaDeConsulta();

        await using (var db = Contexto(tenant, captura))
            await new ConsultasRelatorioHoras(new ConsultaSql(db, Quem.Equipe(tenant)))
                .SomarAsync(agrupamento, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31));

        var nos = Nos(await ExplicarAsync(captura.Ultima!)).ToList();
        nos.Where(n => Texto(n, "Relation Name") == "apontamentos").Select(n => Texto(n, "Node Type"))
            .Should().NotContain("Seq Scan", "o relatório não lê a tabela inteira de apontamentos");
        nos.Select(n => Texto(n, "Index Name")).Should().Contain(IndiceDoRelatorio, "o período da empresa vem do índice do D6");
    }

    private AcorduDbContext Contexto(Guid tenant, CapturaDeConsulta captura)
    {
        var builder = new DbContextOptionsBuilder<AcorduDbContext>();
        AcorduDbContextOptions.Configurar(builder, banco.ConnectionString);
        builder.AddInterceptors(captura);
        return new AcorduDbContext(builder.Options, Quem.Equipe(tenant));
    }

    /// <summary>O plano da consulta capturada, com os mesmos parâmetros (o planejador vê os valores, como na execução).</summary>
    private async Task<JsonElement> ExplicarAsync(Consulta consulta)
    {
        await using var conexao = new NpgsqlConnection(banco.ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand("EXPLAIN (FORMAT JSON) " + consulta.Texto, conexao);
        foreach (var parametro in consulta.Parametros)
            comando.Parameters.Add(parametro.Clone());
        var json = (string)(await comando.ExecuteScalarAsync())!;
        return JsonDocument.Parse(json).RootElement[0].GetProperty("Plan").Clone();
    }

    private static IEnumerable<JsonElement> Nos(JsonElement plano)
    {
        yield return plano;
        if (!plano.TryGetProperty("Plans", out var filhos))
            yield break;
        foreach (var no in filhos.EnumerateArray().SelectMany(Nos))
            yield return no;
    }

    private static string? Texto(JsonElement no, string propriedade) =>
        no.TryGetProperty(propriedade, out var valor) ? valor.GetString() : null;

    private sealed record Consulta(string Texto, IReadOnlyList<NpgsqlParameter> Parametros);

    /// <summary>Guarda o texto e uma cópia dos parâmetros da última consulta que o EF Core executou.</summary>
    private sealed class CapturaDeConsulta : DbCommandInterceptor
    {
        public Consulta? Ultima { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Ultima = new Consulta(command.CommandText, [.. command.Parameters.Cast<NpgsqlParameter>().Select(p => p.Clone())]);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
