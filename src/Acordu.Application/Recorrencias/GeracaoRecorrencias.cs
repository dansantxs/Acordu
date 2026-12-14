using Acordu.Application.Abstractions;
using Acordu.Application.Common;
using Acordu.Domain.Entities;

namespace Acordu.Application.Recorrencias;

/// <summary>
/// Agendador das tarefas recorrentes (RF-REC-03, RF-REC-06), no tenant do contexto, chamado pelo job <c>tick</c> (F18,
/// design D3). As ocorrências devidas entram numa fila pela data de referência (e pelo Id da recorrência), de todas as
/// recorrências do tenant: a primeira é sempre a mais antiga. Cada ocorrência cria a tarefa só dos clientes no alvo
/// <b>agora</b> que ainda não a têm, e as tarefas pendentes, de uma ou mais ocorrências, vão ao banco em lotes de
/// <see cref="TarefasPorLote"/>. A próxima data só avança depois da última tarefa da ocorrência, então entra no commit que a
/// leva (ou no seguinte, sem tarefa): interrompida no meio (falha, deploy), a ocorrência fica com a data parada e a
/// execução seguinte cria só as que faltam. O índice único (RecorrenciaId, DataReferencia, ClienteId) barra duplicata numa
/// corrida; a falha interrompe o tenant, e o que já foi gravado fica.
/// </summary>
public sealed class GeracaoRecorrencias
{
    /// <summary>Tarefas por commit (D3): transações curtas no pooler, e uma falha não desfaz os lotes anteriores.</summary>
    public const int TarefasPorLote = 100;

    private readonly IConsultasRecorrencia _consultas;
    private readonly IRepositorio<RecorrenciaTarefa> _recorrencias;
    private readonly IRepositorio<Tarefa> _tarefas;
    private readonly IRepositorio<Cliente> _clientes;
    private readonly IMembrosDaEquipe _equipe;
    private readonly RelogioDoTenant _relogio;
    private readonly IUnitOfWork _unidade;
    private readonly ITenantAtual _tenant;

    public GeracaoRecorrencias(
        IConsultasRecorrencia consultas,
        IRepositorio<RecorrenciaTarefa> recorrencias,
        IRepositorio<Tarefa> tarefas,
        IRepositorio<Cliente> clientes,
        IMembrosDaEquipe equipe,
        RelogioDoTenant relogio,
        IUnitOfWork unidade,
        ITenantAtual tenant)
    {
        ArgumentNullException.ThrowIfNull(consultas);
        ArgumentNullException.ThrowIfNull(recorrencias);
        ArgumentNullException.ThrowIfNull(tarefas);
        ArgumentNullException.ThrowIfNull(clientes);
        ArgumentNullException.ThrowIfNull(equipe);
        ArgumentNullException.ThrowIfNull(relogio);
        ArgumentNullException.ThrowIfNull(unidade);
        ArgumentNullException.ThrowIfNull(tenant);
        _consultas = consultas;
        _recorrencias = recorrencias;
        _tarefas = tarefas;
        _clientes = clientes;
        _equipe = equipe;
        _relogio = relogio;
        _unidade = unidade;
        _tenant = tenant;
    }

    /// <summary>Gera as tarefas devidas e devolve quantas criou.</summary>
    public async Task<int> ExecutarAsync(CancellationToken cancellationToken = default)
    {
        var hoje = await _relogio.HojeAsync(cancellationToken);
        // Volta do só leitura (F14-24): as datas anteriores ao dia da volta passam sem gerar, como as de cliente inativo.
        DateOnly? gravavelDesde = (await _tenant.ObterAsync(cancellationToken)).GravavelDesde is { } volta
            ? await _relogio.DiaAsync(volta, cancellationToken)
            : null;

        var fila = new PriorityQueue<RecorrenciaTarefa, (DateOnly Data, Guid Id)>();
        foreach (var id in await _consultas.DevidasAsync(hoje, cancellationToken))
        {
            if (await _recorrencias.ObterPorIdAsync(id, cancellationToken) is { } recorrencia
                && recorrencia.ProximaDevida(hoje) is { } devida)
            {
                fila.Enqueue(recorrencia, (devida, recorrencia.Id));
            }
        }

        if (fila.Count == 0)
            return 0;

        var execucao = new Execucao();
        while (fila.TryDequeue(out var recorrencia, out var ocorrencia))
        {
            var data = ocorrencia.Data;
            if (gravavelDesde is not { } desde || data >= desde)
            {
                // Ponto de extensão do F18c: os tetos de tarefas por execução cortam aqui, antes de concluir a ocorrência.
                foreach (var (clienteId, responsavelId) in await FaltamAsync(recorrencia, data, execucao, cancellationToken))
                {
                    if (execucao.Pendentes == TarefasPorLote)
                    {
                        await _unidade.SalvarAsync(cancellationToken);
                        execucao.Pendentes = 0;
                    }

                    _tarefas.Adicionar(Tarefa.CriarDeRecorrencia(
                        Guid.CreateVersion7(), recorrencia, data, clienteId, responsavelId));
                    execucao.Pendentes++;
                    execucao.Geradas++;
                }
            }

            // Depois da última tarefa da ocorrência: vai no commit que a leva, ou no próximo (sem cliente faltando, F18-32).
            recorrencia.ConcluirOcorrencia(data);
            var feitas = execucao.Ocorrencias[recorrencia.Id] = execucao.Ocorrencias.GetValueOrDefault(recorrencia.Id) + 1;
            if (feitas < RecorrenciaTarefa.MaximoOcorrenciasPorChamada && recorrencia.ProximaDevida(hoje) is { } seguinte)
                fila.Enqueue(recorrencia, (seguinte, recorrencia.Id));
        }

        await _unidade.SalvarAsync(cancellationToken);
        return execucao.Geradas;
    }

    /// <summary>
    /// Clientes no alvo agora que ainda não têm a tarefa da ocorrência, com o responsável de cada tarefa (pergunta 2). Por
    /// cliente: o cliente, se ativo (inativo passa a data sem gerar e sem acumular), com o responsável da recorrência. Por
    /// etiqueta: os ativos do tenant com a etiqueta, com o responsável interno de cada um.
    /// </summary>
    private async Task<IReadOnlyList<(Guid ClienteId, Guid? ResponsavelId)>> FaltamAsync(
        RecorrenciaTarefa recorrencia, DateOnly data, Execucao execucao, CancellationToken cancellationToken)
    {
        IReadOnlyList<ClienteNoAlvo> alvo = recorrencia.ClienteId is { } clienteId
            ? await ClienteAtivoAsync(clienteId, execucao, cancellationToken) ? [new ClienteNoAlvo(clienteId, null)] : []
            : await _consultas.ClientesNoAlvoAsync(recorrencia.Etiqueta!, cancellationToken);
        if (alvo.Count == 0)
            return [];

        var jaTem = await _consultas.ClientesComTarefaAsync(recorrencia.Id, data, cancellationToken);
        var faltam = new List<(Guid, Guid?)>();
        foreach (var cliente in alvo.Where(c => !jaTem.Contains(c.Id)))
        {
            var doCliente = recorrencia.PorEtiqueta ? cliente.ResponsavelId : null;
            faltam.Add((cliente.Id, await ResponsavelAsync(doCliente, recorrencia.Modelo.ResponsavelId, execucao, cancellationToken)));
        }

        return faltam;
    }

    private async Task<Guid?> ResponsavelAsync(
        Guid? doCliente, Guid? daRecorrencia, Execucao execucao, CancellationToken cancellationToken)
    {
        foreach (var pessoa in new[] { doCliente, daRecorrencia }.OfType<Guid>())
        {
            if (!execucao.DaEquipe.ContainsKey(pessoa))
                execucao.DaEquipe[pessoa] = await _equipe.EhDaEquipeAsync(pessoa, cancellationToken);
        }

        return ResponsavelDaOcorrencia.Escolher(doCliente, daRecorrencia, pessoa => execucao.DaEquipe[pessoa]);
    }

    private async Task<bool> ClienteAtivoAsync(Guid clienteId, Execucao execucao, CancellationToken cancellationToken)
    {
        if (!execucao.ClientesAtivos.TryGetValue(clienteId, out var ativo))
        {
            ativo = (await _clientes.ObterPorIdAsync(clienteId, cancellationToken))?.Ativo ?? false;
            execucao.ClientesAtivos[clienteId] = ativo;
        }

        return ativo;
    }

    /// <summary>Estado de uma execução: contagens e os caches da equipe e dos clientes por cliente.</summary>
    private sealed class Execucao
    {
        public int Pendentes { get; set; }

        public int Geradas { get; set; }

        public Dictionary<Guid, int> Ocorrencias { get; } = [];

        public Dictionary<Guid, bool> DaEquipe { get; } = [];

        public Dictionary<Guid, bool> ClientesAtivos { get; } = [];
    }
}
