using Acordu.Api.Seguranca;
using Acordu.Application.Auditoria;
using Acordu.Application.Common;
using Acordu.Application.Common.Csv;
using Acordu.Domain.Acesso;

namespace Acordu.Api.Endpoints;

/// <summary>Trilha de auditoria do tenant (contrato §11a). Só leitura; registros com mais de 12 meses são expurgados.</summary>
internal static class AuditoriaEndpoints
{
    public static void MapAuditoria(this RouteGroupBuilder interno)
    {
        interno.MapGet("/auditoria", async (
            DateOnly? de, DateOnly? ate, string? acao, Guid? usuarioId, Guid? alvoId, string? ordem, int? pagina, int? tamanhoPagina,
            IConsultasAuditoria consultas, CancellationToken cancellationToken) =>
            Results.Ok(await consultas.ListarAsync(
                new FiltroAuditoria(de, ate, acao, usuarioId, alvoId, ordem), new Paginacao(pagina, tamanhoPagina), cancellationToken)))
            .WithTags("Auditoria")
            .RequirePermissao(Permissoes.AuditoriaVer)
            .Produces<ResultadoPaginado<RegistroAuditoriaDto>>();

        // A trilha como CSV (F19f; design do F19, D4 e D5): os filtros e a ordem da lista, sem paginação, e as colunas
        // pedidas; sem o IP e sem os campos alterados (F19-63).
        interno.MapGet("/auditoria.csv", async (
            DateOnly? de, DateOnly? ate, string? acao, Guid? usuarioId, Guid? alvoId, string? ordem, string[]? coluna,
            IConsultasAuditoria consultas, ExportacaoListagem exportacao, HttpResponse resposta, CancellationToken cancellationToken) =>
        {
            var filtro = new FiltroAuditoria(de, ate, acao, usuarioId, alvoId, ordem);
            var arquivo = await exportacao.ExportarAsync(
                CsvAuditoria.Catalogo, coluna, (paginacao, ct) => CsvAuditoria.LerAsync(consultas, filtro, paginacao, ct), cancellationToken);
            return RotasCsv.Arquivo(arquivo, resposta);
        })
            .WithTags("Auditoria")
            .RequirePermissao(Permissoes.AuditoriaVer)
            .ExportaCsv(CsvAuditoria.Catalogo);
    }
}
