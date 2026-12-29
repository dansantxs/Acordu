using Acordu.Api.Seguranca;
using Acordu.Application.Clientes.Importacao;
using Acordu.Domain.Acesso;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Acordu.Api.Endpoints;

/// <summary>Importação de clientes e contatos por CSV (contrato §4.4; design do F21, D10). A permissão vem antes do corpo.</summary>
internal static class ImportacoesEndpoints
{
    public static void MapImportacoes(this RouteGroupBuilder interno)
    {
        var importacoes = interno.MapGroup("/importacoes").WithTags("Importações").RequirePermissao(Permissoes.ClienteGerenciar);
        MapModelo(importacoes, "/clientes", ColunasImportacao.Clientes);
        MapModelo(importacoes, "/contatos", ColunasImportacao.Contatos);

        importacoes.MapPost("/clientes/previa", async (
            HttpRequest requisicao, PreviaImportacaoClientes previa, CancellationToken cancellationToken) =>
            Results.Ok(await previa.PreverAsync(await EnvioDeImportacao.LerAsync(requisicao, cancellationToken), cancellationToken)))
            .RecebeArquivo()
            .Produces<PreviaImportacaoDto>();

        importacoes.MapPost("/clientes", async (
            HttpRequest requisicao, ConfirmacaoImportacaoClientes confirmacao, CancellationToken cancellationToken) =>
            Results.Ok(await confirmacao.ConfirmarAsync(
                await EnvioDeImportacao.LerAsync(requisicao, cancellationToken), cancellationToken)))
            .RecebeArquivo()
            .Produces<ResultadoImportacaoDto>()
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        importacoes.MapPost("/contatos/previa", async (
            HttpRequest requisicao, PreviaImportacaoContatos previa, CancellationToken cancellationToken) =>
            Results.Ok(await previa.PreverAsync(await EnvioDeImportacao.LerAsync(requisicao, cancellationToken), cancellationToken)))
            .RecebeArquivo()
            .Produces<PreviaImportacaoContatosDto>();

        importacoes.MapPost("/contatos", async (
            HttpRequest requisicao, ConfirmacaoImportacaoContatos confirmacao, CancellationToken cancellationToken) =>
            Results.Ok(await confirmacao.ConfirmarAsync(
                await EnvioDeImportacao.LerAsync(requisicao, cancellationToken), cancellationToken)))
            .RecebeArquivo()
            .Produces<ResultadoImportacaoContatosDto>()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
    }

    private static void MapModelo(RouteGroupBuilder importacoes, string recurso, EsquemaImportacao esquema) =>
        importacoes.MapGet(recurso + "/modelo.csv", (HttpResponse resposta) => RotasCsv.Arquivo(esquema.Modelo(), resposta))
            .Produces<string>(StatusCodes.Status200OK, "text/csv");

    /// <summary>
    /// O multipart com o campo <c>arquivo</c> e as recusas do arquivo inteiro no OpenAPI. Sem <c>Accepts</c>: ele faria o
    /// roteamento responder <c>415</c> a outro tipo de corpo, antes da permissão e no lugar do <c>400</c> em
    /// <c>errors.arquivo</c> (F21-76).
    /// </summary>
    private static RouteHandlerBuilder RecebeArquivo(this RouteHandlerBuilder rota) => rota
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
        .AddOpenApiOperationTransformer((operacao, _, _) =>
        {
            operacao.RequestBody = new OpenApiRequestBody
            {
                Required = true,
                Content = new Dictionary<string, OpenApiMediaType>
                {
                    ["multipart/form-data"] = new()
                    {
                        Schema = new OpenApiSchema
                        {
                            Type = JsonSchemaType.Object,
                            Required = new HashSet<string> { LeituraDoArquivo.Campo },
                            Properties = new Dictionary<string, IOpenApiSchema>
                            {
                                [LeituraDoArquivo.Campo] = new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" },
                            },
                        },
                    },
                },
            };
            return Task.CompletedTask;
        });
}
