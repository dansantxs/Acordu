using Acordu.Domain.Entities;

namespace Acordu.Application.AcessosPortal;

/// <summary>
/// Convites e links do portal que não cabem no repositório genérico (segurança §3.3). Tudo no tenant do contexto; o
/// que voltar é rastreado e gravado pela unidade de trabalho do caso de uso. Vínculos e sessões: <c>IVinculos</c>.
/// </summary>
public interface IAcessosDoPortal
{
    /// <summary>Convites do contato ainda pendentes (nem aceitos nem revogados).</summary>
    Task<IReadOnlyList<ConvitePortal>> ConvitesPendentesAsync(Guid contatoId, CancellationToken cancellationToken = default);

    /// <summary>Links de acesso do contato ainda não revogados, em todas as solicitações.</summary>
    Task<IReadOnlyList<AcessoPortal>> LinksNaoRevogadosAsync(Guid contatoId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Links de acesso do contato a uma solicitação ainda não revogados, com os já substituídos (a sessão deles pode estar
    /// aberta). Quem decide por eles trava a solicitação antes; a leitura é sempre a do banco: a instância lida antes no
    /// mesmo escopo deixa de valer, com a mudança que ainda não foi gravada.
    /// </summary>
    Task<IReadOnlyList<AcessoPortal>> LinksNaoRevogadosAsync(
        Guid solicitacaoId, Guid contatoId, CancellationToken cancellationToken = default);

    /// <summary>
    /// O instante do último link do contato para a solicitação, também revogado, vencido ou substituído; nulo sem nenhum.
    /// </summary>
    Task<DateTimeOffset?> UltimaEmissaoAsync(Guid solicitacaoId, Guid contatoId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Desfaz uma mudança nos links do par que falhou no meio, para o mesmo escopo poder continuar: encerra a transação
    /// aberta pela trava, sem gravar, e esquece as mudanças nesses links. O que mais estiver pendente no contexto fica.
    /// </summary>
    Task DesfazerAsync(Guid solicitacaoId, Guid contatoId);
}
