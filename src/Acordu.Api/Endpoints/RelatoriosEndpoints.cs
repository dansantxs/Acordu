using Acordu.Api.Seguranca;
using Acordu.Application.Relatorios;
using Acordu.Domain.Acesso;

namespace Acordu.Api.Endpoints;

/// <summary>
/// Relatório de horas da equipe (contrato §11g). Parâmetros como texto: a Application devolve o erro no campo. A
/// exportação CSV (F16e, design D5) usa a mesma leitura, então permissão, <c>404</c> e <c>400</c> saem em Problem
/// Details antes de qualquer byte do arquivo.
/// </summary>
internal static class RelatoriosEndpoints
{
    public static void MapRelatorios(this RouteGroupBuilder interno)
    {
        interno.MapGet("/relatorios/horas", async (
            string? de, string? ate, string? agrupamento, string? clienteId, string? etiqueta, string? responsavelId,
            LeituraRelatorioHoras leitura, CancellationToken cancellationToken) =>
            Results.Ok(await leitura.ObterAsync(de, ate, agrupamento, clienteId, etiqueta, responsavelId, cancellationToken)))
            .WithTags("Relatórios")
            .RequirePermissao(Permissoes.ApontamentoVer)
            .Produces<RelatorioHorasDto>();

        interno.MapGet("/relatorios/horas.csv", async (
            string? de, string? ate, string? agrupamento, string? clienteId, string? etiqueta, string? responsavelId,
            LeituraRelatorioHoras leitura, HttpResponse resposta, CancellationToken cancellationToken) =>
        {
            var relatorio = await leitura.ObterAsync(de, ate, agrupamento, clienteId, etiqueta, responsavelId, cancellationToken);
            resposta.Headers.CacheControl = "no-store";
            return Results.File(
                CsvRelatorioHoras.Gerar(relatorio), "text/csv; charset=utf-8", CsvRelatorioHoras.NomeDoArquivo(relatorio));
        })
            .WithTags("Relatórios")
            .RequirePermissao(Permissoes.ApontamentoVer)
            .Produces<string>(StatusCodes.Status200OK, "text/csv");
    }
}
