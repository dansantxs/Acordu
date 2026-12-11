using System.Data.Common;
using System.Text.Json;
using Acordu.Application.Abstractions;
using Acordu.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// Apoio dos testes de plano (convenções §6, "Teste de desempenho"): captura as consultas que o EF Core executa e devolve o
/// <c>EXPLAIN (FORMAT JSON)</c> de cada uma com os mesmos parâmetros (o planejador vê os valores, como na execução).
/// </summary>
internal static class PlanoDeConsulta
{
    /// <summary>Contexto de <paramref name="quem"/> que guarda as consultas em <paramref name="captura"/>.</summary>
    public static AcorduDbContext Contexto(string connectionString, ITenantContext quem, Captura captura)
    {
        var builder = new DbContextOptionsBuilder<AcorduDbContext>();
        AcorduDbContextOptions.Configurar(builder, connectionString);
        builder.AddInterceptors(captura);
        return new AcorduDbContext(builder.Options, quem);
    }

    /// <summary>O plano da consulta capturada, com os mesmos parâmetros.</summary>
    public static async Task<JsonElement> ExplicarAsync(string connectionString, Consulta consulta)
    {
        await using var conexao = new NpgsqlConnection(connectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand("EXPLAIN (FORMAT JSON) " + consulta.Texto, conexao);
        foreach (var parametro in consulta.Parametros)
            comando.Parameters.Add(parametro.Clone());
        var json = (string)(await comando.ExecuteScalarAsync())!;
        return JsonDocument.Parse(json).RootElement[0].GetProperty("Plan").Clone();
    }

    /// <summary>Todos os nós do plano, a raiz primeiro.</summary>
    public static IEnumerable<JsonElement> Nos(JsonElement plano)
    {
        yield return plano;
        if (!plano.TryGetProperty("Plans", out var filhos))
            yield break;
        foreach (var no in filhos.EnumerateArray().SelectMany(Nos))
            yield return no;
    }

    public static string? Texto(JsonElement no, string propriedade) =>
        no.TryGetProperty(propriedade, out var valor) ? valor.GetString() : null;

    internal sealed record Consulta(string Texto, IReadOnlyList<NpgsqlParameter> Parametros);

    /// <summary>Guarda o texto e uma cópia dos parâmetros de cada consulta que o EF Core executou, na ordem.</summary>
    internal sealed class Captura : DbCommandInterceptor
    {
        private readonly List<Consulta> _consultas = [];

        public IReadOnlyList<Consulta> Consultas => _consultas;

        public Consulta? Ultima => _consultas.LastOrDefault();

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            _consultas.Add(new Consulta(command.CommandText, [.. command.Parameters.Cast<NpgsqlParameter>().Select(p => p.Clone())]));
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
