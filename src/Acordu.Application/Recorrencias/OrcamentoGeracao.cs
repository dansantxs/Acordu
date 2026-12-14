namespace Acordu.Application.Recorrencias;

/// <summary>
/// O teto de tarefas do passo <c>recorrencias</c> de um tick (F18, design D3): criado pelo job com
/// <see cref="OpcoesGeracaoRecorrencias.TarefasPorExecucao"/> e passado a cada empresa, na ordem em que o executor as
/// percorre (pelo Id). Cada tarefa criada consome uma unidade; a empresa que o encontra zerado sai sem ler nada e fica para
/// o tick seguinte. As empresas rodam uma depois da outra, então não há concorrência.
/// </summary>
public sealed class OrcamentoGeracao
{
    public OrcamentoGeracao(int tarefas)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(tarefas);
        Restantes = tarefas;
    }

    /// <summary>Tarefas que ainda cabem no tick.</summary>
    public int Restantes { get; private set; }

    /// <summary>Uma tarefa criada.</summary>
    internal void ConsumirUma()
    {
        if (Restantes == 0)
            throw new InvalidOperationException("O orçamento de tarefas do tick acabou.");
        Restantes--;
    }
}
