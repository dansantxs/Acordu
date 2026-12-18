using System.Text.Json.Nodes;
using Acordu.Application.Common.Csv;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Acordu.Api.Endpoints;

/// <summary>
/// Rotas <c>GET /&lt;listagem&gt;.csv</c> (convenções §3, "Exportação CSV"; design do F19, D4 e §1.2): a resposta do arquivo e o
/// <c>coluna</c> repetido no OpenAPI com o <c>enum</c> das colunas do catálogo da listagem.
/// </summary>
internal static class RotasCsv
{
    /// <summary><c>200 text/csv; charset=utf-8</c>, <c>attachment</c> com o nome do arquivo e <c>Cache-Control: no-store</c>.</summary>
    public static IResult Arquivo(ArquivoCsv arquivo, HttpResponse resposta)
    {
        ArgumentNullException.ThrowIfNull(arquivo);
        ArgumentNullException.ThrowIfNull(resposta);
        resposta.Headers.CacheControl = "no-store";
        return Results.File(arquivo.Conteudo, ArquivoCsv.TipoDeConteudo, arquivo.Nome);
    }

    /// <summary>Resposta <c>text/csv</c> e os ids aceitos de <c>coluna</c> no documento (o cliente gerado do SPA os conhece).</summary>
    public static RouteHandlerBuilder ExportaCsv<T>(this RouteHandlerBuilder rota, CatalogoCsv<T> catalogo)
    {
        ArgumentNullException.ThrowIfNull(catalogo);
        return rota
            .Produces<string>(StatusCodes.Status200OK, "text/csv")
            .AddOpenApiOperationTransformer((operacao, _, _) =>
            {
                var parametro = operacao.Parameters?.FirstOrDefault(p => p.Name == CatalogoCsv<T>.Parametro);
                if (parametro?.Schema is OpenApiSchema { Items: OpenApiSchema itens })
                    itens.Enum = [.. catalogo.Ids.Select(id => (JsonNode)JsonValue.Create(id))];
                return Task.CompletedTask;
            });
    }
}
