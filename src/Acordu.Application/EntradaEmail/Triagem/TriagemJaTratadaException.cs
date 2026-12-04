namespace Acordu.Application.EntradaEmail.Triagem;

/// <summary>
/// Duas pessoas trataram o mesmo item ao mesmo tempo e esta perdeu a corrida (design do F15, D10; F15-81): vira
/// <c>409 triagem-ja-tratada</c>, e nada desta ação é gravado. Quem chega depois do item apagado recebe <c>404</c>.
/// </summary>
public sealed class TriagemJaTratadaException : Exception
{
    public TriagemJaTratadaException()
        : base("Este e-mail já foi tratado por outra pessoa da equipe.")
    {
    }

    public TriagemJaTratadaException(string message)
        : base(message)
    {
    }

    public TriagemJaTratadaException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
