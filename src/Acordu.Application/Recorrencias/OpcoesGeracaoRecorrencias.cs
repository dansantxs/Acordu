namespace Acordu.Application.Recorrencias;

/// <summary>
/// Tetos e lote da geração das recorrências (F18, design D3; RNF-DES-03). Constantes da Application, registradas no DI sem
/// variável de ambiente (ADR 0010): os testes funcionais trocam por números pequenos para exercitar o transbordo (F18-37).
/// Contam só as tarefas criadas; as ocorrências que passam sem tarefa ficam no teto de 100 por recorrência
/// (<see cref="Domain.Entities.RecorrenciaTarefa.MaximoOcorrenciasPorChamada"/>).
/// </summary>
public sealed class OpcoesGeracaoRecorrencias
{
    /// <summary>Os números de produção: 100 por commit, 1.000 por empresa e 5.000 no passo do tick (medidos no F18c, D7).</summary>
    public static readonly OpcoesGeracaoRecorrencias Padrao = new(100, 1_000, 5_000);

    public OpcoesGeracaoRecorrencias(int tarefasPorLote, int tarefasPorEmpresa, int tarefasPorExecucao)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tarefasPorLote);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tarefasPorEmpresa);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tarefasPorExecucao);
        TarefasPorLote = tarefasPorLote;
        TarefasPorEmpresa = tarefasPorEmpresa;
        TarefasPorExecucao = tarefasPorExecucao;
    }

    /// <summary>Tarefas por commit: transações curtas no pooler, e uma falha não desfaz os lotes anteriores.</summary>
    public int TarefasPorLote { get; }

    /// <summary>Teto de tarefas criadas numa empresa por execução; o resto sai nas seguintes, na ordem das datas.</summary>
    public int TarefasPorEmpresa { get; }

    /// <summary>Teto de tarefas criadas no passo <c>recorrencias</c> do tick inteiro, repartido entre as empresas (<see cref="OrcamentoGeracao"/>).</summary>
    public int TarefasPorExecucao { get; }
}
