using Acordu.Domain.Entities;

namespace Acordu.Application.Solicitacoes;

/// <summary>
/// A trava da solicitação (convenções §1, "Trava da solicitação"): quem dá acesso ao contato dela, ou decide por ele, trava
/// a linha antes de ler. Assim a troca de contato e a emissão de um link, ou a aprovação, têm sempre uma ordem.
/// </summary>
public interface ITravaDaSolicitacao
{
    /// <summary>
    /// Trava a linha até o fim da unidade de trabalho, cuja transação abre se for preciso, e devolve a solicitação lida
    /// depois da trava, rastreada; nula se ela não existe no contexto. A instância lida antes no mesmo escopo deixa de
    /// valer: use a devolvida. Quem chama termina no <c>SalvarAsync</c>, também sem nada a gravar, para soltar a trava, e
    /// não chama outro caso de uso que salve no meio. Numa recusa (exceção), quem a solta é o descarte do escopo da
    /// requisição ou da mensagem: quem chama em laço no mesmo escopo não continua nele depois de uma recusa.
    /// </summary>
    Task<Solicitacao?> TravarAsync(Guid solicitacaoId, CancellationToken cancellationToken = default);
}
