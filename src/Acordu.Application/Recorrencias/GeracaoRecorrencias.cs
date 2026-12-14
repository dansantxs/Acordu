using Acordu.Application.Abstractions;
using Acordu.Application.Common;
using Acordu.Domain.Entities;

namespace Acordu.Application.Recorrencias;

/// <summary>
/// Agendador das tarefas recorrentes (RF-REC-03, RF-REC-06), no tenant do contexto, chamado pelo job <c>tick</c> (F18,
/// design D3). As ocorrências devidas entram numa fila pela data de referência (e pelo Id da recorrência), de todas as
/// recorrências do tenant: a primeira é sempre a mais antiga. Cada ocorrência cria a tarefa só dos clientes no alvo
/// <b>agora</b> que ainda não a têm, e as tarefas pendentes, de uma ou mais ocorrências, vão ao banco em lotes de
/// <see cref="OpcoesGeracaoRecorrencias.TarefasPorLote"/>. A próxima data só avança depois da última tarefa da ocorrência,
/// então entra no commit que a leva (ou no seguinte, sem tarefa): interrompida no meio (falha, deploy, teto), a ocorrência
/// fica com a data parada e a execução seguinte cria só as que faltam. Dois tetos de tarefas criadas por execução (F18c,
/// F18-37): o da empresa (<see cref="OpcoesGeracaoRecorrencias.TarefasPorEmpresa"/>) e o que resta do tick
/// (<see cref="OrcamentoGeracao"/>); o primeiro que acaba para a empresa ali, no meio da ocorrência se preciso. O índice
/// único (RecorrenciaId, DataReferencia, ClienteId) barra duplicata numa corrida; a falha interrompe o tenant, e o que já
/// foi gravado fica.
/// </summary>
public sealed class GeracaoRecorrencias
{
    private readonly IConsultasRecorrencia _consultas;
    private readonly IRepositorio<RecorrenciaTarefa> _recorrencias;
    private readonly IRepositorio<Tarefa> _tarefas;
    private readonly IRepositorio<Cliente> _clientes;
    private readonly IMembrosDaEquipe _equipe;
    private readonly RelogioDoTenant _relogio;
    private readonly IUnitOfWork _unidade;
    private readonly ITenantAtual _tenant;
    private readonly OpcoesGeracaoRecorrencias _opcoes;

    public GeracaoRecorrencias(
        IConsultasRecorrencia consultas,
        IRepositorio<RecorrenciaTarefa> recorrencias,
        IRepositorio<Tarefa> tarefas,
        IRepositorio<Cliente> clientes,
        IMembrosDaEquipe equipe,
        RelogioDoTenant relogio,
        IUnitOfWork unidade,
        ITenantAtual tenant,
        OpcoesGeracaoRecorrencias opcoes)
    {
        ArgumentNullException.ThrowIfNull(consultas);
        ArgumentNullException.ThrowIfNull(recorrencias);
        ArgumentNullException.ThrowIfNull(tarefas);
        ArgumentNullException.ThrowIfNull(clientes);
        ArgumentNullException.ThrowIfNull(equipe);
        ArgumentNullException.ThrowIfNull(relogio);
        ArgumentNullException.ThrowIfNull(unidade);
        ArgumentNullException.ThrowIfNull(tenant);
        ArgumentNullException.ThrowIfNull(opcoes);
        _consultas = consultas;
        _recorrencias = recorrencias;
        _tarefas = tarefas;
        _clientes = clientes;
        _equipe = equipe;
        _relogio = relogio;
        _unidade = unidade;
        _tenant = tenant;
        _opcoes = opcoes;
    }

    /// <summary>Gera as tarefas devidas só neste tenant, com um orçamento de tick próprio, e devolve quantas criou.</summary>
    public Task<int> ExecutarAsync(CancellationToken cancellationToken = default) =>
        ExecutarAsync(new OrcamentoGeracao(_opcoes.TarefasPorExecucao), cancellationToken);

    /// <summary>
    /// Gera as tarefas devidas até o teto da empresa e o que resta de <paramref name="orcamento"/> (o do tick, repartido
    /// entre as empresas), e devolve quantas criou. Com o orçamento zerado, sai sem ler nada.
    /// </summary>
    public async Task<int> ExecutarAsync(OrcamentoGeracao orcamento, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(orcamento);
        if (orcamento.Restantes == 0)
            return 0;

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

        var execucao = new Execucao(_opcoes.TarefasPorEmpresa, orcamento);
        // Repete até a fila esvaziar ou um teto acabar (D3, passo 6).
        while (execucao.Cabem > 0 && fila.TryDequeue(out var recorrencia, out var ocorrencia))
        {
            var data = ocorrencia.Data;
            if (gravavelDesde is not { } desde || data >= desde)
            {
                var faltam = await FaltamAsync(recorrencia, data, execucao, cancellationToken);
                var cabem = Math.Min(faltam.Count, execucao.Cabem);
                foreach (var cliente in faltam.Take(cabem))
                {
                    if (execucao.Pendentes == _opcoes.TarefasPorLote)
                    {
                        await _unidade.SalvarAsync(cancellationToken);
                        execucao.Pendentes = 0;
                    }

                    var doCliente = recorrencia.PorEtiqueta ? cliente.ResponsavelId : null;
                    var responsavelId = await ResponsavelAsync(doCliente, recorrencia.Modelo.ResponsavelId, execucao, cancellationToken);
                    _tarefas.Adicionar(Tarefa.CriarDeRecorrencia(
                        Guid.CreateVersion7(), recorrencia, data, cliente.Id, responsavelId));
                    execucao.Criou();
                }

                // Teto no meio da ocorrência (F18-37): a data fica parada nela e a execução seguinte cria só as que faltam.
                if (cabem < faltam.Count)
                    break;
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
    /// Clientes no alvo agora que ainda não têm a tarefa da ocorrência, pelo Id. Por cliente: o cliente, se ativo (inativo
    /// passa a data sem gerar e sem acumular). Por etiqueta: os ativos do tenant com a etiqueta, com o responsável interno
    /// de cada um (pergunta 2).
    /// </summary>
    private async Task<IReadOnlyList<ClienteNoAlvo>> FaltamAsync(
        RecorrenciaTarefa recorrencia, DateOnly data, Execucao execucao, CancellationToken cancellationToken)
    {
        IReadOnlyList<ClienteNoAlvo> alvo = recorrencia.ClienteId is { } clienteId
            ? await ClienteAtivoAsync(clienteId, execucao, cancellationToken) ? [new ClienteNoAlvo(clienteId, null)] : []
            : await _consultas.ClientesNoAlvoAsync(recorrencia.Etiqueta!, cancellationToken);
        if (alvo.Count == 0)
            return [];

        var jaTem = await _consultas.ClientesComTarefaAsync(recorrencia.Id, data, cancellationToken);
        return [.. alvo.Where(c => !jaTem.Contains(c.Id))];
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

    /// <summary>Estado de uma execução: contagens, os tetos e os caches da equipe e dos clientes por cliente.</summary>
    private sealed class Execucao(int tetoDaEmpresa, OrcamentoGeracao orcamento)
    {
        public int Pendentes { get; set; }

        public int Geradas { get; private set; }

        /// <summary>Tarefas que ainda cabem nesta execução: o menor entre o que resta do teto da empresa e do tick.</summary>
        public int Cabem => Math.Min(tetoDaEmpresa - Geradas, orcamento.Restantes);

        public Dictionary<Guid, int> Ocorrencias { get; } = [];

        public Dictionary<Guid, bool> DaEquipe { get; } = [];

        public Dictionary<Guid, bool> ClientesAtivos { get; } = [];

        public void Criou()
        {
            orcamento.ConsumirUma();
            Pendentes++;
            Geradas++;
        }
    }
}
