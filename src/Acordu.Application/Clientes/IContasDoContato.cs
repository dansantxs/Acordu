using Acordu.Domain.Entities;

namespace Acordu.Application.Clientes;

/// <summary>
/// As contas do portal que um contato usou (design do F22, D4). Ao anonimizá-lo, a que não tem outro uso é apagada; a que tem
/// fica como está. Quem chama não fica sabendo qual das duas aconteceu: resposta, trilha e log não podem dizer (F22-28).
/// </summary>
public interface IContasDoContato
{
    /// <summary>
    /// A conta ligada ao contato e as que aceitaram convite dele, em ordem de Id: a ordem única em que se travam
    /// (<see cref="Abstractions.ITravaDaConta"/>). O e-mail igual ao de uma conta não basta (F22-27).
    /// </summary>
    Task<IReadOnlyList<Guid>> CandidatasAsync(Cliente cliente, Contato contato, CancellationToken cancellationToken = default);

    /// <summary>
    /// Decide e apaga, na unidade de trabalho, as candidatas sem outro uso em nenhuma empresa. Só com elas já travadas: é a
    /// leitura depois da trava que vale. Não grava: quem chama salva.
    /// </summary>
    /// <param name="ligada">A conta que estava ligada ao contato antes da revogação do acesso.</param>
    Task ApagarSemOutroUsoAsync(
        IReadOnlyList<Guid> candidatas, Cliente cliente, Guid contatoId, Guid? ligada, CancellationToken cancellationToken = default);
}
