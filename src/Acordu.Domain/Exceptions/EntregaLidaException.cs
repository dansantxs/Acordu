namespace Acordu.Domain.Exceptions;

/// <summary>
/// A entrega já tem ao menos uma leitura e não pode ser desmarcada (F17-04; design D1 e D2): depois da primeira leitura a
/// marca é prova e não some.
/// </summary>
public sealed class EntregaLidaException : DominioException
{
    public EntregaLidaException()
        : base("Esta entrega já foi aberta pelo cliente e não pode ser desmarcada.")
    {
    }

    public EntregaLidaException(string message)
        : base(message)
    {
    }

    public EntregaLidaException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
