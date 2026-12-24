using Acordu.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Infrastructure.Seguranca;

/// <summary>
/// Cancelamento da troca de e-mail pendente quando a senha da conta muda (F20-75; design do F20, §4, decisão de 24/12):
/// quem tinha a senha pode ter pedido a troca para o próprio endereço, e a senha nova não pode deixar o link dele valendo.
/// Todo caminho que muda a senha chama este método na mesma transação da senha, como o
/// <see cref="TokensDaConta.RevogarPendentesAsync"/> (#374); hoje são a troca em Minha conta
/// (<see cref="ServicoConta.TrocarSenhaAsync"/>) e a redefinição pelo link (<see cref="ServicoAutenticacao.RedefinirSenhaAsync"/>).
/// Sem e-mail e sem ação na trilha: basta o que a troca ou a redefinição da senha já fazem.
/// </summary>
internal static class TrocasEmailDaConta
{
    /// <summary>
    /// Grava já (dentro da transação de quem chama, fora do change tracker) o fim <see cref="FinsTrocaEmail.Cancelada"/> no
    /// pedido pendente da conta. O <c>UPDATE</c> condicionado a <c>terminada_em IS NULL</c> não falha por versão: se a
    /// confirmação, o "não fui eu", o cancelamento ou um pedido novo gravou antes, não há o que cancelar e a troca de senha
    /// segue. Chamar com a conta já travada (<see cref="TravaDaConta"/>, a ordem única de travas): a confirmação e o pedido
    /// novo que chegam agora esperam o commit e relêem a conta (a confirmação recebe a recusa do link inválido; o pedido, a
    /// de senha incorreta); o "não fui eu" e o cancelamento, que não travam a conta, perdem pela versão (<c>xmin</c>) do
    /// pedido.
    /// </summary>
    public static Task<int> CancelarPendenteAsync(
        AcorduDbContext db, Guid usuarioId, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var quando = agora.ToUniversalTime();
        return db.Set<TrocaEmail>()
            .Where(t => t.UsuarioId == usuarioId && t.TerminadaEm == null && t.ExpiraEm > quando)
            .ExecuteUpdateAsync(
                s => s.SetProperty(t => t.TerminadaEm, (DateTimeOffset?)quando).SetProperty(t => t.Fim, FinsTrocaEmail.Cancelada),
                cancellationToken);
    }
}
