namespace Acordu.Domain.Exceptions;

/// <summary>
/// O anexo não pode ser entrega formal (F17, design D1): só o anexo de uma resposta EXTERNA da equipe ao cliente vira
/// entrega; nota INTERNA, nota do sistema, mensagem do contato e anexo que não é da mensagem são recusados (F17-06, F17-07).
/// </summary>
public sealed class EntregaNaoPermitidaException : DominioException
{
    public EntregaNaoPermitidaException()
        : base("Só um arquivo enviado pela equipe ao cliente numa resposta pode ser marcado como entrega.")
    {
    }

    public EntregaNaoPermitidaException(string message)
        : base(message)
    {
    }

    public EntregaNaoPermitidaException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
