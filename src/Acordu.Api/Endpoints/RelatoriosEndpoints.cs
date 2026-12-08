using Acordu.Api.Seguranca;
using Acordu.Application.Relatorios;
using Acordu.Domain.Acesso;

namespace Acordu.Api.Endpoints;

/// <summary>Relatório de horas da equipe (contrato §11g). Parâmetros como texto: a Application devolve o erro no campo.</summary>
internal static class RelatoriosEndpoints
{
    public static void MapRelatorios(this RouteGroupBuilder interno) =>
        interno.MapGet("/relatorios/horas", async (
            string? de, string? ate, string? agrupamento, string? clienteId, string? etiqueta, string? responsavelId,
            LeituraRelatorioHoras leitura, CancellationToken cancellationToken) =>
            Results.Ok(await leitura.ObterAsync(de, ate, agrupamento, clienteId, etiqueta, responsavelId, cancellationToken)))
            .WithTags("Relatórios")
            .RequirePermissao(Permissoes.ApontamentoVer)
            .Produces<RelatorioHorasDto>();
}
