namespace Acordu.Application.EntradaEmail;

/// <summary>
/// As contagens dos limites de entrada (<see cref="LimitesDeEntrada"/>) sobre o registro de entrada, no tenant do contexto
/// e sob os filtros globais: uma empresa nunca conta o que é de outra (F15-91).
/// </summary>
public interface IContagensDeEntrada
{
    /// <summary>Os registros da empresa desde <paramref name="desde"/> com resultado em <see cref="LimitesDeEntrada.ContamNaEmpresa"/>.</summary>
    Task<int> DaEmpresaAsync(DateTimeOffset desde, CancellationToken cancellationToken = default);

    /// <summary>
    /// Os registros do remetente (<paramref name="remetenteHash"/>) desde <paramref name="desde"/> com resultado em
    /// <see cref="LimitesDeEntrada.ContamNoRemetente"/>.
    /// </summary>
    Task<int> DoRemetenteAsync(string remetenteHash, DateTimeOffset desde, CancellationToken cancellationToken = default);

    /// <summary>As respostas que entraram na conversa da solicitação desde <paramref name="desde"/> (resultado MENSAGEM).</summary>
    Task<int> DaSolicitacaoAsync(Guid solicitacaoId, DateTimeOffset desde, CancellationToken cancellationToken = default);

    /// <summary>Há registro RETIDO na empresa desde <paramref name="desde"/>.</summary>
    Task<bool> HouveRetidoAsync(DateTimeOffset desde, CancellationToken cancellationToken = default);
}
