namespace Acordu.Application.Abstractions;

/// <summary>
/// A trava da conta (convenções §1, "Trava da conta") para o caso de uso que muda, na mesma transação, outras linhas dela
/// (sessões, vínculo).
/// </summary>
public interface ITravaDaConta
{
    /// <summary>
    /// Trava a linha da conta até o fim da unidade de trabalho, cuja transação abre se for preciso. O que decide a gravação
    /// é lido depois.
    /// </summary>
    Task TravarAsync(Guid usuarioId, CancellationToken cancellationToken = default);
}
