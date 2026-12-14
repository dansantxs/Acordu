namespace Acordu.Application.Recorrencias;

/// <summary>
/// Responsável da tarefa gerada (F18, pergunta 2; design §1.2): o responsável interno do cliente, se é da equipe; senão o da
/// recorrência, se é da equipe; senão nenhum. Na recorrência por cliente quem chama passa <c>doCliente</c> nulo, e vale o
/// da recorrência (como antes do F18). Função pura, usada pela geração e, depois, pelos clientes no alvo e pela agenda.
/// </summary>
public static class ResponsavelDaOcorrencia
{
    public static Guid? Escolher(Guid? doCliente, Guid? daRecorrencia, Func<Guid, bool> ehDaEquipe)
    {
        ArgumentNullException.ThrowIfNull(ehDaEquipe);
        if (doCliente is { } cliente && ehDaEquipe(cliente))
            return cliente;
        return daRecorrencia is { } recorrencia && ehDaEquipe(recorrencia) ? recorrencia : null;
    }
}
