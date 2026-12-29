namespace Acordu.Domain.Exceptions;

/// <summary>Já existe contato ativo do cliente com o mesmo e-mail.</summary>
public sealed class EmailDuplicadoException : DominioException
{
    public EmailDuplicadoException()
    {
    }

    public EmailDuplicadoException(string message)
        : base(message)
    {
    }

    public EmailDuplicadoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>A mesma mensagem para o domínio, que vê o contato repetido, e para a gravação barrada pelo banco (#401).</summary>
    public static EmailDuplicadoException DoContato(string email, Exception? causa = null)
    {
        var mensagem = $"Já existe contato ativo deste cliente com o e-mail {email}.";
        return causa is null ? new EmailDuplicadoException(mensagem) : new EmailDuplicadoException(mensagem, causa);
    }
}
