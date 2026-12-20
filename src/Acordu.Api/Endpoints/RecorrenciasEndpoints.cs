using Acordu.Api.Seguranca;
using Acordu.Application.Common;
using Acordu.Application.Common.Csv;
using Acordu.Application.Recorrencias;
using Acordu.Domain.Acesso;
using Acordu.Domain.Enums;

namespace Acordu.Api.Endpoints;

/// <summary>Tarefas recorrentes (contrato §10). <c>DELETE</c> encerra (a recorrência fica como histórico).</summary>
internal static class RecorrenciasEndpoints
{
    public static void MapRecorrencias(this RouteGroupBuilder interno)
    {
        var recorrencias = interno.MapGroup("/recorrencias").WithTags("Recorrências");

        recorrencias.MapGet(string.Empty, async (
            Guid? clienteId, string? status, string? ordem, int? pagina, int? tamanhoPagina, IConsultasRecorrencia consultas,
            CancellationToken cancellationToken) =>
            Results.Ok(await consultas.ListarAsync(
                clienteId, EnumsDaApi.Ler<StatusRecorrencia>(status, nameof(status)), ordem, new Paginacao(pagina, tamanhoPagina),
                cancellationToken)))
            .RequirePermissao(Permissoes.RecorrenciaVer)
            .Produces<ResultadoPaginado<RecorrenciaResumoDto>>();

        // A lista como CSV (F19f; design do F19, D4): os filtros e a ordem da lista, sem paginação, e as colunas pedidas.
        interno.MapGet("/recorrencias.csv", async (
            Guid? clienteId, string? status, string? ordem, string[]? coluna, IConsultasRecorrencia consultas,
            ExportacaoListagem exportacao, HttpResponse resposta, CancellationToken cancellationToken) =>
        {
            var situacao = EnumsDaApi.Ler<StatusRecorrencia>(status, nameof(status));
            var arquivo = await exportacao.ExportarAsync(
                CsvRecorrencias.Catalogo,
                coluna,
                (paginacao, ct) => CsvRecorrencias.LerAsync(consultas, clienteId, situacao, ordem, paginacao, ct),
                cancellationToken);
            return RotasCsv.Arquivo(arquivo, resposta);
        })
            .WithTags("Recorrências")
            .RequirePermissao(Permissoes.RecorrenciaVer)
            .ExportaCsv(CsvRecorrencias.Catalogo);

        recorrencias.MapGet("/{id:guid}", async (Guid id, IConsultasRecorrencia consultas, CancellationToken cancellationToken) =>
            Results.Ok(await DetalheAsync(consultas, id, cancellationToken)))
            .RequirePermissao(Permissoes.RecorrenciaVer)
            .Produces<RecorrenciaDto>();

        // Leituras da recorrência por etiqueta (F18f, design D5): clientes no alvo, prévia do alvo e histórico.
        recorrencias.MapGet("/{id:guid}/clientes", async (Guid id, LeituraRecorrencias leitura, CancellationToken cancellationToken) =>
            Results.Ok(await leitura.ClientesNoAlvoAsync(id, cancellationToken)))
            .RequirePermissao(Permissoes.RecorrenciaVer)
            .Produces<ClientesNoAlvoDto>();

        // Prévia do alvo de uma etiqueta ainda não salva (formulário): parâmetros como texto, para o erro sair no campo.
        recorrencias.MapGet("/alvo", async (
            string? etiqueta, string? tipoContrato, string? responsavelId, LeituraRecorrencias leitura,
            CancellationToken cancellationToken) =>
            Results.Ok(await leitura.PreviaDoAlvoAsync(etiqueta, tipoContrato, responsavelId, cancellationToken)))
            .RequirePermissao(Permissoes.RecorrenciaVer)
            .Produces<ClientesNoAlvoDto>();

        recorrencias.MapGet("/{id:guid}/tarefas", async (
            Guid id, string? clienteId, int? pagina, int? tamanhoPagina, LeituraRecorrencias leitura,
            CancellationToken cancellationToken) =>
            Results.Ok(await leitura.TarefasAsync(id, clienteId, pagina, tamanhoPagina, cancellationToken)))
            .RequirePermissao(Permissoes.RecorrenciaVer)
            .RequirePermissao(Permissoes.TarefaVer)
            .Produces<ResultadoPaginado<TarefaDaRecorrenciaDto>>();

        // Prévia de regra ainda não salva (F4c): POST porque a regra vai no corpo; não grava nada.
        recorrencias.MapPost("/previa", async (PreviaRegraRequest corpo, ComandosRecorrencia comandos, CancellationToken cancellationToken) =>
            Results.Ok(await comandos.PreviaDaRegraAsync(corpo, cancellationToken)))
            .RequirePermissao(Permissoes.RecorrenciaVer)
            .Produces<IReadOnlyList<DateOnly>>();

        recorrencias.MapGet("/{id:guid}/previa", async (
            Guid id, int? quantidade, ComandosRecorrencia comandos, CancellationToken cancellationToken) =>
            Results.Ok(await comandos.PreviaAsync(id, quantidade, cancellationToken)))
            .RequirePermissao(Permissoes.RecorrenciaVer)
            .Produces<IReadOnlyList<DateOnly>>();

        recorrencias.MapPost(string.Empty, async (
            NovaRecorrenciaRequest corpo, ComandosRecorrencia comandos, IConsultasRecorrencia consultas,
            CancellationToken cancellationToken) =>
        {
            var id = await comandos.CriarAsync(corpo, cancellationToken);
            return Results.Created($"/api/v1/recorrencias/{id}", await DetalheAsync(consultas, id, cancellationToken));
        })
            .RequirePermissao(Permissoes.RecorrenciaGerenciar)
            .Produces<RecorrenciaDto>(StatusCodes.Status201Created);

        recorrencias.MapPatch("/{id:guid}", async (
            Guid id, EdicaoRecorrenciaRequest corpo, HttpRequest requisicao, ComandosRecorrencia comandos,
            IConsultasRecorrencia consultas, CancellationToken cancellationToken) =>
        {
            await comandos.EditarAsync(id, corpo, Versoes.IfMatch(requisicao), cancellationToken);
            return Results.Ok(await DetalheAsync(consultas, id, cancellationToken));
        })
            .RequirePermissao(Permissoes.RecorrenciaGerenciar)
            .Produces<RecorrenciaDto>();

        recorrencias.MapDelete("/{id:guid}", async (
            Guid id, HttpRequest requisicao, ComandosRecorrencia comandos, CancellationToken cancellationToken) =>
        {
            await comandos.EncerrarAsync(id, Versoes.IfMatch(requisicao), cancellationToken);
            return Results.NoContent();
        })
            .RequirePermissao(Permissoes.RecorrenciaGerenciar);

        MapTransicao(recorrencias, "/pausa", (c, id, versao, ct) => c.PausarAsync(id, versao, ct));
        MapTransicao(recorrencias, "/retomada", (c, id, versao, ct) => c.RetomarAsync(id, versao, ct));
    }

    /// <summary>Ação de status (convenções §4): <c>If-Match</c> opcional, devolve a recorrência atualizada.</summary>
    private static void MapTransicao(
        RouteGroupBuilder recorrencias,
        string acao,
        Func<ComandosRecorrencia, Guid, string?, CancellationToken, Task> executar) =>
        recorrencias.MapPost("/{id:guid}" + acao, async (
            Guid id, HttpRequest requisicao, ComandosRecorrencia comandos, IConsultasRecorrencia consultas,
            CancellationToken cancellationToken) =>
        {
            await executar(comandos, id, Versoes.IfMatch(requisicao), cancellationToken);
            return Results.Ok(await DetalheAsync(consultas, id, cancellationToken));
        })
            .RequirePermissao(Permissoes.RecorrenciaGerenciar)
            .Produces<RecorrenciaDto>();

    private static async Task<RecorrenciaDto> DetalheAsync(IConsultasRecorrencia consultas, Guid id, CancellationToken cancellationToken) =>
        await consultas.DetalharAsync(id, cancellationToken) ?? throw new NaoEncontradoException("Recorrência não encontrada.");
}
