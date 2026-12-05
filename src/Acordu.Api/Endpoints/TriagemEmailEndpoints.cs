using Acordu.Api.Seguranca;
using Acordu.Application.Anexos;
using Acordu.Application.Common;
using Acordu.Application.EntradaEmail.Triagem;
using Acordu.Domain.Acesso;

namespace Acordu.Api.Endpoints;

/// <summary>
/// Triagem dos e-mails não identificados (contrato §18; RF-SOL-15; design do F15, D10 e §1.2): lista do mais novo, resumo
/// para a casca, detalhe, anexo, conversão em solicitação, junção a uma solicitação e descarte. Só a equipe (o contato do
/// portal, conta ou link, recebe <c>403</c>, F15-79) e só com <c>solicitacao.criar</c> (F15-72); cadastrar o remetente na
/// conversão pede também <c>cliente.gerenciar</c>, que a Application confere pelo corpo (F15-82), e juntar pede também
/// <c>solicitacao.comentar</c>, conferida pela Application (D10). Sem <c>If-Match</c>: o item não muda; quem perde a
/// corrida recebe <c>409 triagem-ja-tratada</c> e quem chega depois, <c>404</c> (F15-81, F15-83).
/// </summary>
internal static class TriagemEmailEndpoints
{
    public static void MapTriagemEmail(this RouteGroupBuilder interno)
    {
        var triagem = interno.MapGroup("/triagem-email").WithTags("Triagem de e-mails");

        triagem.MapGet(string.Empty, async (int? pagina, int? tamanhoPagina, LeituraTriagemEmail leitura, CancellationToken cancellationToken) =>
            Results.Ok(await leitura.ListarAsync(new Paginacao(pagina, tamanhoPagina), cancellationToken)))
            .RequirePermissao(Permissoes.SolicitacaoCriar)
            .Produces<ResultadoPaginado<ItemTriagemResumoDto>>();

        triagem.MapGet("/resumo", async (LeituraTriagemEmail leitura, CancellationToken cancellationToken) =>
            Results.Ok(await leitura.ResumoAsync(cancellationToken)))
            .RequirePermissao(Permissoes.SolicitacaoCriar)
            .Produces<ResumoTriagemDto>();

        triagem.MapGet("/{id:guid}", async (Guid id, LeituraTriagemEmail leitura, CancellationToken cancellationToken) =>
            Results.Ok(await leitura.DetalharAsync(id, cancellationToken)))
            .RequirePermissao(Permissoes.SolicitacaoCriar)
            .Produces<ItemTriagemDto>();

        // A URL assinada de 5 minutos, como os anexos das solicitações (segurança §7).
        triagem.MapGet("/{id:guid}/anexos/{anexoId:guid}", async (
            Guid id, Guid anexoId, LeituraTriagemEmail leitura, CancellationToken cancellationToken) =>
            Results.Ok(new LinkDownloadDto(await leitura.UrlDoAnexoAsync(id, anexoId, cancellationToken))))
            .RequirePermissao(Permissoes.SolicitacaoCriar)
            .Produces<LinkDownloadDto>();

        triagem.MapPost("/{id:guid}/conversao", async (
            Guid id, ConversaoTriagemRequest corpo, ConversaoTriagemEmail conversao, CancellationToken cancellationToken) =>
        {
            var solicitacaoId = await conversao.ConverterAsync(id, corpo, cancellationToken);
            return Results.Created($"/api/v1/solicitacoes/{solicitacaoId}", new ConversaoTriagemDto(solicitacaoId));
        })
            .RequirePermissao(Permissoes.SolicitacaoCriar)
            .Produces<ConversaoTriagemDto>(StatusCodes.Status201Created);

        triagem.MapPost("/{id:guid}/juncao", async (
            Guid id, JuncaoTriagemRequest corpo, JuncaoTriagemEmail juncao, CancellationToken cancellationToken) =>
        {
            var interacaoId = await juncao.JuntarAsync(id, corpo, cancellationToken);
            return Results.Created(
                $"/api/v1/solicitacoes/{corpo.SolicitacaoId}/interacoes", new JuncaoTriagemDto(interacaoId));
        })
            .RequirePermissao(Permissoes.SolicitacaoCriar)
            .Produces<JuncaoTriagemDto>(StatusCodes.Status201Created);

        triagem.MapDelete("/{id:guid}", async (Guid id, ComandosTriagemEmail comandos, CancellationToken cancellationToken) =>
        {
            await comandos.DescartarAsync(id, cancellationToken);
            return Results.NoContent();
        })
            .RequirePermissao(Permissoes.SolicitacaoCriar)
            .Produces(StatusCodes.Status204NoContent);
    }
}
