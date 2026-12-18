using Acordu.Application.Abstractions;
using Acordu.Application.Common;
using Acordu.Application.Recorrencias;
using Acordu.Application.UnitTests.Exemplos;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.Events;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.UnitTests.Recorrencias;

/// <summary>
/// F18b (design D3): a fila de ocorrências na ordem das datas, os lotes de 100 tarefas com a data avançando no commit da
/// última, a retomada pelo que falta, o alvo do momento da geração e o responsável pela regra da pergunta 2. F18c: os tetos
/// de tarefas por empresa e o orçamento do tick repartido entre as empresas, a pausa, o encerramento e a volta do só leitura.
/// </summary>
public sealed class GeracaoRecorrenciasTests
{
    private const string Condominio = "condomínio";

    private static readonly DateOnly Outubro31 = new(2026, 10, 31);

    private readonly Tenant _tenant = Falsos.EmTeste(Guid.NewGuid());
    private readonly Repositorio<RecorrenciaTarefa> _recorrencias = new();
    private readonly Repositorio<Tarefa> _tarefas = new();
    private readonly Repositorio<Cliente> _clientes = new();
    private readonly HashSet<Guid> _equipe = [];
    private readonly List<(int Tarefas, Dictionary<Guid, DateOnly?> Proximas)> _commits = [];
    private readonly ConsultasEmMemoria _consultas;

    public GeracaoRecorrenciasTests()
    {
        _consultas = new ConsultasEmMemoria(_recorrencias, _clientes, _tarefas);
    }

    private Guid TenantId => _tenant.Id;

    /// <summary>
    /// Roda a geração com "hoje" em <paramref name="hoje"/> (10h em São Paulo), com os tetos de produção salvo
    /// <paramref name="opcoes"/>, e o orçamento do tick próprio salvo <paramref name="orcamento"/>.
    /// </summary>
    private Task<int> GerarAsync(
        DateOnly hoje, IUnitOfWork? unidade = null, OpcoesGeracaoRecorrencias? opcoes = null, OrcamentoGeracao? orcamento = null)
    {
        var agora = new DateTimeOffset(hoje.ToDateTime(new TimeOnly(13, 0)), TimeSpan.Zero);
        var calendarios = new CalendariosFixos(TenantId);
        var geracao = new GeracaoRecorrencias(
            _consultas, _recorrencias, _tarefas, _clientes,
            new EquipeFixa(_equipe), new RelogioDoTenant(calendarios, new RelogioFixo(agora)),
            unidade ?? new UnidadeAnotada(() => _commits.Add((
                _tarefas.Itens.Count, _recorrencias.Itens.ToDictionary(r => r.Id, r => r.ProximaData)))),
            new TenantFixo(_tenant), opcoes ?? OpcoesGeracaoRecorrencias.Padrao);
        return orcamento is null ? geracao.ExecutarAsync() : geracao.ExecutarAsync(orcamento);
    }

    /// <summary>Tetos pequenos para o transbordo (F18-37): lote de 100, como em produção.</summary>
    private static OpcoesGeracaoRecorrencias Tetos(int porEmpresa, int porExecucao = 5_000) => new(100, porEmpresa, porExecucao);

    private static ModeloTarefa Modelo(Guid? responsavelId = null) =>
        new("Fechamento mensal", "Rotina do mês", responsavelId, ["Conciliar extratos", "Emitir guias"], Duracao.FromMinutos(90), true);

    /// <summary>Mensal, dia 31, 3 dias de antecedência, criada em <paramref name="criadaEm"/> (padrão: 01/10/2026).</summary>
    private RecorrenciaTarefa PorEtiqueta(
        string etiqueta = Condominio, Guid? responsavelId = null, DateOnly? criadaEm = null, RegraRecorrencia? regra = null)
    {
        var inicio = criadaEm ?? new DateOnly(2026, 10, 1);
        var recorrencia = RecorrenciaTarefa.CriarPorEtiqueta(
            Guid.NewGuid(), TenantId, etiqueta, TipoContrato.MensalFixo, Modelo(responsavelId),
            regra ?? new RegraRecorrencia(Periodicidade.Mensal, 31, 3, inicio), inicio);
        _recorrencias.Adicionar(recorrencia);
        return recorrencia;
    }

    private Cliente Cliente(string nome, Guid? responsavelId = null, params string[] etiquetas)
    {
        var cliente = Domain.Entities.Cliente.Criar(Guid.NewGuid(), TenantId, nome, null, null);
        cliente.DefinirEtiquetas(etiquetas.Length == 0 ? [Condominio] : etiquetas);
        cliente.DefinirResponsavel(responsavelId);
        _clientes.Adicionar(cliente);
        return cliente;
    }

    private Guid Pessoa(bool daEquipe = true)
    {
        var id = Guid.NewGuid();
        if (daEquipe)
            _equipe.Add(id);
        return id;
    }

    private IEnumerable<Tarefa> TarefasDe(RecorrenciaTarefa recorrencia, DateOnly data) =>
        _tarefas.Itens.Where(t => t.RecorrenciaId == recorrencia.Id && t.DataReferencia == data);

    [Fact] // F18-25
    public async Task ExecutarAsync_PorEtiquetaTresClientesNoAlvo_UmaTarefaParaCadaComOModeloEAvancaUmaVez()
    {
        var recorrencia = PorEtiqueta();
        Cliente[] clientes = [Cliente("Condomínio Azul"), Cliente("Condomínio Verde"), Cliente("Condomínio Sol")];

        var geradas = await GerarAsync(new DateOnly(2026, 10, 28));

        geradas.Should().Be(3);
        _tarefas.Itens.Select(t => t.ClienteId).Should().BeEquivalentTo(clientes.Select(c => (Guid?)c.Id));
        foreach (var tarefa in _tarefas.Itens)
        {
            tarefa.Titulo.Should().Be("Fechamento mensal");
            tarefa.Descricao.Should().Be("Rotina do mês");
            tarefa.Estimativa.Should().Be(Duracao.FromMinutos(90));
            tarefa.VisivelCliente.Should().BeTrue();
            tarefa.Checklist.Select(i => i.Texto).Should().Equal("Conciliar extratos", "Emitir guias");
            tarefa.Checklist.Should().OnlyContain(i => !i.Feito);
            tarefa.Prazo.Should().Be(Outubro31);
            tarefa.DataReferencia.Should().Be(Outubro31);
            tarefa.RecorrenciaId.Should().Be(recorrencia.Id);
        }

        recorrencia.ProximaData.Should().Be(new DateOnly(2026, 11, 30));
        _commits.Should().ContainSingle();
    }

    [Fact] // F18-26
    public async Task ExecutarAsync_DeNovoNoMesmoDia_NaoCriaNada()
    {
        PorEtiqueta();
        Cliente("Condomínio Azul");
        Cliente("Condomínio Verde");
        Cliente("Condomínio Sol");
        await GerarAsync(new DateOnly(2026, 10, 28));

        var geradas = await GerarAsync(new DateOnly(2026, 10, 28));

        geradas.Should().Be(0);
        _tarefas.Itens.Should().HaveCount(3);
    }

    [Fact] // F18-27
    public async Task ExecutarAsync_OcorrenciaInterrompidaNoMeio_CriaSoAsQueFaltavamSemDuplicar()
    {
        var recorrencia = PorEtiqueta();
        var azul = Cliente("Condomínio Azul");
        var verde = Cliente("Condomínio Verde");
        var sol = Cliente("Condomínio Sol");
        // A execução anterior gravou o lote com a tarefa do Azul e caiu antes da última: a data ficou parada em 31/10.
        _tarefas.Adicionar(Tarefa.CriarDeRecorrencia(Guid.NewGuid(), recorrencia, Outubro31, azul.Id, null));

        var geradas = await GerarAsync(new DateOnly(2026, 10, 29));

        geradas.Should().Be(2);
        TarefasDe(recorrencia, Outubro31).Select(t => t.ClienteId)
            .Should().BeEquivalentTo(new Guid?[] { azul.Id, verde.Id, sol.Id });
        recorrencia.ProximaData.Should().Be(new DateOnly(2026, 11, 30));
    }

    [Fact] // F18-28
    public async Task ExecutarAsync_ClienteGanhouAEtiquetaAntesDaOcorrencia_RecebeEstaEASeguinte()
    {
        var recorrencia = PorEtiqueta();
        var novo = Cliente("Condomínio Novo", null, "varejo");
        novo.DefinirEtiquetas(["varejo", Condominio]);

        await GerarAsync(new DateOnly(2026, 10, 28));
        await GerarAsync(new DateOnly(2026, 11, 27));

        TarefasDe(recorrencia, Outubro31).Select(t => t.ClienteId).Should().Equal(novo.Id);
        TarefasDe(recorrencia, new DateOnly(2026, 11, 30)).Select(t => t.ClienteId).Should().Equal(novo.Id);
    }

    [Fact] // F18-29
    public async Task ExecutarAsync_ClienteGanhouAEtiquetaDepoisDaOcorrenciaGerada_SemRetroativaRecebeAPartirDaProxima()
    {
        var dezembro31 = new DateOnly(2026, 12, 31);
        var janeiro31 = new DateOnly(2027, 1, 31);
        var recorrencia = PorEtiqueta(criadaEm: new DateOnly(2026, 12, 1));
        var antigo = Cliente("Condomínio Azul");
        var novo = Cliente("Condomínio Novo", null, "varejo");
        await GerarAsync(new DateOnly(2026, 12, 28));

        novo.DefinirEtiquetas([Condominio]); // 29/12
        await GerarAsync(new DateOnly(2026, 12, 30));
        await GerarAsync(new DateOnly(2027, 1, 28));

        TarefasDe(recorrencia, dezembro31).Select(t => t.ClienteId).Should().Equal(antigo.Id);
        TarefasDe(recorrencia, janeiro31).Select(t => t.ClienteId).Should().BeEquivalentTo(new Guid?[] { antigo.Id, novo.Id });
    }

    [Fact] // F18-30
    public async Task ExecutarAsync_ClientePerdeuAEtiqueta_NaoRecebeMaisEAsJaGeradasFicam()
    {
        var recorrencia = PorEtiqueta();
        var saiu = Cliente("Condomínio Azul");
        var ficou = Cliente("Condomínio Verde");
        await GerarAsync(new DateOnly(2026, 10, 28));
        var daQueSaiu = TarefasDe(recorrencia, Outubro31).Single(t => t.ClienteId == saiu.Id);

        saiu.DefinirEtiquetas(["varejo"]);
        await GerarAsync(new DateOnly(2026, 11, 27));

        TarefasDe(recorrencia, new DateOnly(2026, 11, 30)).Select(t => t.ClienteId).Should().Equal(ficou.Id);
        _tarefas.Itens.Should().Contain(daQueSaiu);
        daQueSaiu.Status.Should().Be(StatusTarefa.AFazer);
    }

    [Fact] // F18-31
    public async Task ExecutarAsync_ClienteInativoDepoisReativado_PulaEVoltaNaProximaSemAsQuePassaram()
    {
        var recorrencia = PorEtiqueta();
        var inativo = Cliente("Condomínio Azul");
        var ativo = Cliente("Condomínio Verde");
        inativo.Inativar();
        await GerarAsync(new DateOnly(2026, 10, 28));

        inativo.Reativar();
        await GerarAsync(new DateOnly(2026, 11, 27));

        TarefasDe(recorrencia, Outubro31).Select(t => t.ClienteId).Should().Equal(ativo.Id);
        TarefasDe(recorrencia, new DateOnly(2026, 11, 30)).Select(t => t.ClienteId)
            .Should().BeEquivalentTo(new Guid?[] { inativo.Id, ativo.Id });
    }

    [Fact] // F18-32
    public async Task ExecutarAsync_NenhumClienteNoAlvo_PassaADataSemAcumularEContinuaAtiva()
    {
        var recorrencia = PorEtiqueta();
        Cliente("Padaria Bom Grão", null, "varejo");

        var geradas = await GerarAsync(new DateOnly(2026, 10, 28));
        var depois = await GerarAsync(new DateOnly(2026, 10, 28));

        geradas.Should().Be(0);
        depois.Should().Be(0);
        _tarefas.Itens.Should().BeEmpty();
        recorrencia.ProximaData.Should().Be(new DateOnly(2026, 11, 30));
        recorrencia.Status.Should().Be(StatusRecorrencia.Ativa);
        _commits.Should().ContainSingle().Which.Proximas[recorrencia.Id].Should().Be(new DateOnly(2026, 11, 30));
    }

    [Fact] // F18-33: a mesma etiqueta com outra grafia não está no alvo
    public async Task ExecutarAsync_ClientesComOutraGrafiaDaEtiqueta_NenhumRecebe()
    {
        var recorrencia = PorEtiqueta("condominio");
        Cliente("Condomínio Azul", null, "condomínio");
        Cliente("Condomínio Verde", null, "Condominio");

        await GerarAsync(new DateOnly(2026, 10, 28));

        _tarefas.Itens.Should().BeEmpty();
        recorrencia.ProximaData.Should().Be(new DateOnly(2026, 11, 30));
    }

    [Fact] // F18-34
    public async Task ExecutarAsync_ClienteComResponsavelInternoDaEquipe_TarefaComOResponsavelDoCliente()
    {
        var doCliente = Pessoa();
        PorEtiqueta(responsavelId: Pessoa());
        var cliente = Cliente("Condomínio Azul", doCliente);

        await GerarAsync(new DateOnly(2026, 10, 28));

        _tarefas.Itens.Single(t => t.ClienteId == cliente.Id).ResponsavelId.Should().Be(doCliente);
    }

    [Fact] // F18-35: sem responsável interno, ou com um que saiu da equipe, vale o da recorrência
    public async Task ExecutarAsync_ClienteSemResponsavelOuForaDaEquipe_TarefaComOResponsavelDaRecorrencia()
    {
        var daRecorrencia = Pessoa();
        PorEtiqueta(responsavelId: daRecorrencia);
        var sem = Cliente("Condomínio Azul");
        var foraDaEquipe = Cliente("Condomínio Verde", Pessoa(daEquipe: false));

        await GerarAsync(new DateOnly(2026, 10, 28));

        _tarefas.Itens.Single(t => t.ClienteId == sem.Id).ResponsavelId.Should().Be(daRecorrencia);
        _tarefas.Itens.Single(t => t.ClienteId == foraDaEquipe.Id).ResponsavelId.Should().Be(daRecorrencia);
    }

    [Theory] // F18-35: a recorrência sem responsável, ou com um que saiu da equipe, e o cliente sem um da equipe
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExecutarAsync_NemClienteNemRecorrenciaComResponsavelDaEquipe_TarefaSemResponsavel(bool recorrenciaComResponsavelFora)
    {
        PorEtiqueta(responsavelId: recorrenciaComResponsavelFora ? Pessoa(daEquipe: false) : null);
        Cliente("Condomínio Azul");
        Cliente("Condomínio Verde", Pessoa(daEquipe: false));

        await GerarAsync(new DateOnly(2026, 10, 28));

        _tarefas.Itens.Should().HaveCount(2).And.OnlyContain(t => t.ResponsavelId == null);
    }

    [Fact] // F18-17: na por cliente o responsável continua o da recorrência, mesmo com o cliente tendo um interno
    public async Task ExecutarAsync_PorCliente_ResponsavelDaRecorrenciaNuncaODoCliente()
    {
        var daRecorrencia = Pessoa();
        var cliente = Cliente("Padaria Bom Grão", Pessoa());
        var recorrencia = RecorrenciaTarefa.Criar(
            Guid.NewGuid(), TenantId, cliente.Id, null, Modelo(daRecorrencia),
            new RegraRecorrencia(Periodicidade.Mensal, 31, 3, new DateOnly(2026, 10, 1)), new DateOnly(2026, 10, 1));
        _recorrencias.Adicionar(recorrencia);

        await GerarAsync(new DateOnly(2026, 10, 28));

        _tarefas.Itens.Should().ContainSingle().Which.ResponsavelId.Should().Be(daRecorrencia);
    }

    [Fact] // F18-38
    public async Task ExecutarAsync_MensalDia31EmFevereiro_TodasComPrazoNoUltimoDiaDeFevereiro()
    {
        var fevereiro28 = new DateOnly(2027, 2, 28);
        var recorrencia = PorEtiqueta(criadaEm: new DateOnly(2027, 2, 1));
        Cliente("Condomínio Azul");
        Cliente("Condomínio Verde");

        await GerarAsync(new DateOnly(2027, 2, 25));

        _tarefas.Itens.Should().HaveCount(2).And.OnlyContain(t => t.Prazo == fevereiro28 && t.DataReferencia == fevereiro28);
        recorrencia.ProximaData.Should().Be(new DateOnly(2027, 3, 31));
    }

    [Fact] // D3: lotes de 100; a data avança no commit que leva a última tarefa da ocorrência
    public async Task ExecutarAsync_MaisClientesQueUmLote_GravaDeCemEmCemEAvancaSoNoCommitDaUltima()
    {
        var recorrencia = PorEtiqueta();
        for (var i = 0; i < 250; i++)
            Cliente($"Condomínio {i:000}");

        var geradas = await GerarAsync(new DateOnly(2026, 10, 28));

        geradas.Should().Be(250);
        _commits.Select(c => c.Tarefas).Should().Equal(100, 200, 250);
        _commits.Select(c => c.Proximas[recorrencia.Id]).Should().Equal(Outubro31, Outubro31, new DateOnly(2026, 11, 30));
    }

    [Fact] // D3: as ocorrências de todas as recorrências saem na ordem das datas de referência
    public async Task ExecutarAsync_DuasRecorrenciasAtrasadas_OcorrenciasNaOrdemDasDatas()
    {
        var semanal = PorEtiqueta(regra: new RegraRecorrencia(Periodicidade.Semanal, 1, 0, new DateOnly(2026, 10, 1)));
        var mensal = PorEtiqueta(regra: new RegraRecorrencia(Periodicidade.Mensal, 7, 0, new DateOnly(2026, 10, 1)));
        Cliente("Condomínio Azul");

        await GerarAsync(new DateOnly(2026, 10, 13));

        _tarefas.Itens.Select(t => (t.RecorrenciaId, t.DataReferencia)).Should().Equal(
            (semanal.Id, new DateOnly(2026, 10, 5)),
            (mensal.Id, new DateOnly(2026, 10, 7)),
            (semanal.Id, new DateOnly(2026, 10, 12)));
        semanal.ProximaData.Should().Be(new DateOnly(2026, 10, 19));
        mensal.ProximaData.Should().Be(new DateOnly(2026, 11, 7));
    }

    [Fact] // D3: o teto de 100 ocorrências por recorrência e execução conta também as que passam sem tarefa
    public async Task ExecutarAsync_AgendadorParadoMaisDeCemOcorrencias_ParaNaCentesimaEContinuaNaSeguinte()
    {
        var inicio = new DateOnly(2020, 1, 6);
        var recorrencia = PorEtiqueta(
            "academia", criadaEm: inicio, regra: new RegraRecorrencia(Periodicidade.Semanal, 1, 0, inicio));

        await GerarAsync(new DateOnly(2026, 10, 5));
        var depoisDaPrimeira = recorrencia.ProximaData;
        await GerarAsync(new DateOnly(2026, 10, 5));

        depoisDaPrimeira.Should().Be(inicio.AddDays(7 * RecorrenciaTarefa.MaximoOcorrenciasPorChamada));
        recorrencia.ProximaData.Should().Be(inicio.AddDays(7 * 2 * RecorrenciaTarefa.MaximoOcorrenciasPorChamada));
    }

    [Fact]
    public async Task ExecutarAsync_NadaDevido_NaoGrava()
    {
        PorEtiqueta();
        Cliente("Condomínio Azul");

        var geradas = await GerarAsync(new DateOnly(2026, 10, 27));

        geradas.Should().Be(0);
        _commits.Should().BeEmpty();
    }

    [Fact] // F18-27 (D3): falha no segundo commit; o que foi gravado fica, a data não avançou e a seguinte cria só o que faltou
    public async Task ExecutarAsync_FalhaNoMeioDaOcorrencia_DataParadaERetomadaSemDuplicar()
    {
        var recorrencia = PorEtiqueta();
        for (var i = 0; i < 250; i++)
            Cliente($"Condomínio {i:000}");
        var falha = new UnidadeQueCai(_tarefas, _recorrencias, falharNoCommit: 2);

        var act = () => GerarAsync(new DateOnly(2026, 10, 28), falha);

        await act.Should().ThrowAsync<InvalidOperationException>();
        // O banco ficou com o primeiro lote (o segundo foi desfeito) e a data parada na ocorrência.
        _tarefas.Itens.Should().HaveCount(100);
        falha.ProximaGravada.Should().Be(Outubro31);

        var geradas = await GerarAsync(new DateOnly(2026, 10, 29));

        geradas.Should().Be(150);
        TarefasDe(recorrencia, Outubro31).Select(t => t.ClienteId).Should().OnlyHaveUniqueItems().And.HaveCount(250);
        recorrencia.ProximaData.Should().Be(new DateOnly(2026, 11, 30));
    }

    [Fact] // F18-17 (mudança declarada): na por cliente com o responsável da recorrência fora da equipe, só TarefaCriada(null)
    public async Task ExecutarAsync_PorClienteComResponsavelQueSaiuDaEquipe_SoTarefaCriadaSemResponsavel()
    {
        var saiu = Pessoa(daEquipe: false);
        var cliente = Cliente("Padaria Bom Grão");
        _recorrencias.Adicionar(RecorrenciaTarefa.Criar(
            Guid.NewGuid(), TenantId, cliente.Id, null, Modelo(saiu),
            new RegraRecorrencia(Periodicidade.Mensal, 31, 3, new DateOnly(2026, 10, 1)), new DateOnly(2026, 10, 1)));

        await GerarAsync(new DateOnly(2026, 10, 28));

        var tarefa = _tarefas.Itens.Should().ContainSingle().Subject;
        tarefa.ResponsavelId.Should().BeNull();
        tarefa.Eventos.Should().ContainSingle().Which.Should().BeOfType<TarefaCriada>().Which.ResponsavelId.Should().BeNull();
    }

    // ---------- F18c: tetos de tarefas por execução (D3) ----------

    /// <summary>Semanal no <paramref name="dia"/> ISO, sem antecedência, desde 05/10/2026 (segunda).</summary>
    private RecorrenciaTarefa Semanal(int dia, string etiqueta = Condominio)
    {
        var inicio = new DateOnly(2026, 10, 5);
        return PorEtiqueta(etiqueta, criadaEm: inicio, regra: new RegraRecorrencia(Periodicidade.Semanal, dia, 0, inicio));
    }

    [Fact] // F18-37
    public async Task ExecutarAsync_OcorrenciasAlemDoTetoDaEmpresa_GeraAteOTetoNaOrdemDasDatasEOrestoNasSeguintesSemDuplicar()
    {
        // Agendador parado: segundas (05, 12, 19/10) e terças (06, 13, 20/10) devidas em 20/10, três clientes cada.
        var segunda = Semanal(1);
        var terca = Semanal(2);
        Cliente[] clientes = [Cliente("Condomínio Azul"), Cliente("Condomínio Verde"), Cliente("Condomínio Sol")];
        var hoje = new DateOnly(2026, 10, 20);

        var primeira = await GerarAsync(hoje, opcoes: Tetos(5));

        primeira.Should().Be(5);
        _tarefas.Itens.Select(t => (t.RecorrenciaId, t.DataReferencia)).Should().Equal(
            (segunda.Id, new DateOnly(2026, 10, 5)), (segunda.Id, new DateOnly(2026, 10, 5)), (segunda.Id, new DateOnly(2026, 10, 5)),
            (terca.Id, new DateOnly(2026, 10, 6)), (terca.Id, new DateOnly(2026, 10, 6)));
        segunda.ProximaData.Should().Be(new DateOnly(2026, 10, 12));
        terca.ProximaData.Should().Be(new DateOnly(2026, 10, 6), "a ocorrência cortada pelo teto fica com a data parada");
        _commits.Should().ContainSingle().Which.Proximas[terca.Id].Should().Be(new DateOnly(2026, 10, 6));

        var seguintes = new List<int>();
        while (segunda.ProximaDevida(hoje) is not null || terca.ProximaDevida(hoje) is not null)
            seguintes.Add(await GerarAsync(hoje, opcoes: Tetos(5)));

        seguintes.Should().Equal(5, 5, 3);
        _tarefas.Itens.Select(t => (t.RecorrenciaId, t.DataReferencia, t.ClienteId)).Should().OnlyHaveUniqueItems().And.HaveCount(18);
        foreach (var recorrencia in new[] { segunda, terca })
        {
            _tarefas.Itens.Where(t => t.RecorrenciaId == recorrencia.Id).GroupBy(t => t.DataReferencia)
                .Should().HaveCount(3).And.OnlyContain(g => g.Select(t => t.ClienteId).Order()
                    .SequenceEqual(clientes.Select(c => (Guid?)c.Id).Order()));
        }

        _tarefas.Itens.Select(t => t.DataReferencia).Should().BeInAscendingOrder("as datas saem na ordem, de uma execução para a outra");
        segunda.ProximaData.Should().Be(new DateOnly(2026, 10, 26));
        terca.ProximaData.Should().Be(new DateOnly(2026, 10, 27));
    }

    [Fact] // F18-37 (D3): o teto no meio de uma ocorrência maior que um lote grava os lotes e deixa a data parada
    public async Task ExecutarAsync_TetoNoMeioDeOcorrenciaMaiorQueUmLote_GravaOsLotesSemAvancarAData()
    {
        var recorrencia = PorEtiqueta();
        for (var i = 0; i < 300; i++)
            Cliente($"Condomínio {i:000}");

        var geradas = await GerarAsync(new DateOnly(2026, 10, 28), opcoes: Tetos(250));

        geradas.Should().Be(250);
        _commits.Select(c => c.Tarefas).Should().Equal(100, 200, 250);
        _commits.Should().OnlyContain(c => c.Proximas[recorrencia.Id] == Outubro31);

        var resto = await GerarAsync(new DateOnly(2026, 10, 28), opcoes: Tetos(250));

        resto.Should().Be(50);
        TarefasDe(recorrencia, Outubro31).Select(t => t.ClienteId).Should().OnlyHaveUniqueItems().And.HaveCount(300);
        recorrencia.ProximaData.Should().Be(new DateOnly(2026, 11, 30));
    }

    [Fact] // F18-37 (D3): o teto que acaba junto com a ocorrência a conclui e para antes da seguinte
    public async Task ExecutarAsync_TetoAcabaNoFimDaOcorrencia_ConcluiElaEParaAntesDaSeguinte()
    {
        var segunda = Semanal(1);
        var terca = Semanal(2);
        Cliente("Condomínio Azul");
        Cliente("Condomínio Verde");

        var geradas = await GerarAsync(new DateOnly(2026, 10, 6), opcoes: Tetos(2));

        geradas.Should().Be(2);
        segunda.ProximaData.Should().Be(new DateOnly(2026, 10, 12));
        terca.ProximaData.Should().Be(new DateOnly(2026, 10, 6));
        _tarefas.Itens.Should().OnlyContain(t => t.RecorrenciaId == segunda.Id);
    }

    [Fact] // F18-37 (D3): a ocorrência sem cliente que falta não consome o teto
    public async Task ExecutarAsync_OcorrenciasSemClienteNoAlvo_NaoConsomemOTeto()
    {
        var vazia = Semanal(1, "varejo");
        var cheia = Semanal(2);
        Cliente("Condomínio Azul");

        var geradas = await GerarAsync(new DateOnly(2026, 10, 13), opcoes: Tetos(2));

        geradas.Should().Be(2);
        vazia.ProximaData.Should().Be(new DateOnly(2026, 10, 19));
        cheia.ProximaData.Should().Be(new DateOnly(2026, 10, 20));
    }

    [Fact] // F18-37 (D3): o orçamento do tick passa de uma empresa à outra, cada uma até o teto dela
    public async Task ExecutarAsync_OrcamentoDoTickRepartido_CadaEmpresaAteOTetoDelaEASeguinteComOResto()
    {
        var empresaB = new GeracaoRecorrenciasTests();
        var empresaC = new GeracaoRecorrenciasTests();
        foreach (var empresa in new[] { this, empresaB, empresaC })
        {
            empresa.PorEtiqueta();
            for (var i = 0; i < 5; i++)
                empresa.Cliente($"Condomínio {i}");
        }

        var orcamento = new OrcamentoGeracao(6);
        var hoje = new DateOnly(2026, 10, 28);
        var opcoes = Tetos(porEmpresa: 4, porExecucao: 6);

        var daA = await GerarAsync(hoje, opcoes: opcoes, orcamento: orcamento);
        var daB = await empresaB.GerarAsync(hoje, opcoes: opcoes, orcamento: orcamento);
        var daC = await empresaC.GerarAsync(hoje, opcoes: opcoes, orcamento: orcamento);

        (daA, daB, daC).Should().Be((4, 2, 0));
        orcamento.Restantes.Should().Be(0);
        empresaC._consultas.LeiturasDevidas.Should().Be(0, "a empresa que encontra o orçamento zerado sai sem ler nada");
        empresaC._commits.Should().BeEmpty();
        empresaB._recorrencias.Itens.Single().ProximaData.Should().Be(Outubro31, "a ocorrência cortada fica para o tick seguinte");
    }

    [Fact] // F18-37 (D3): o orçamento zerado vale para todas as seguintes, e a ocorrência cortada continua no tick seguinte sem duplicar
    public async Task ExecutarAsync_OrcamentoZeradoPelaPrimeira_SeguintesNaoGeramENoTickSeguinteACortadaContinuaSemDuplicar()
    {
        var empresaB = new GeracaoRecorrenciasTests();
        var empresaC = new GeracaoRecorrenciasTests();
        foreach (var empresa in new[] { this, empresaB, empresaC })
        {
            empresa.PorEtiqueta();
            for (var i = 0; i < 5; i++)
                empresa.Cliente($"Condomínio {i}");
        }

        var hoje = new DateOnly(2026, 10, 28);
        var opcoes = Tetos(porEmpresa: 10, porExecucao: 3);
        var primeiroTick = new OrcamentoGeracao(3);

        var daA = await GerarAsync(hoje, opcoes: opcoes, orcamento: primeiroTick);
        var daB = await empresaB.GerarAsync(hoje, opcoes: opcoes, orcamento: primeiroTick);
        var daC = await empresaC.GerarAsync(hoje, opcoes: opcoes, orcamento: primeiroTick);

        (daA, daB, daC).Should().Be((3, 0, 0));
        empresaB._consultas.LeiturasDevidas.Should().Be(0);
        empresaC._consultas.LeiturasDevidas.Should().Be(0);
        empresaB._tarefas.Itens.Should().BeEmpty();
        _recorrencias.Itens.Single().ProximaData.Should().Be(Outubro31, "a cortada pelo orçamento fica com a data parada");

        var segundoTick = new OrcamentoGeracao(3);
        var restoA = await GerarAsync(hoje, opcoes: opcoes, orcamento: segundoTick);
        var restoB = await empresaB.GerarAsync(hoje, opcoes: opcoes, orcamento: segundoTick);

        (restoA, restoB).Should().Be((2, 1));
        _tarefas.Itens.Select(t => t.ClienteId).Should().HaveCount(5).And.OnlyHaveUniqueItems();
        _recorrencias.Itens.Single().ProximaData.Should().Be(new DateOnly(2026, 11, 30));
        empresaB._tarefas.Itens.Should().HaveCount(1);
    }

    [Fact] // F18-37 (D3): sem orçamento passado, a empresa sozinha tem o teto do tick inteiro
    public async Task ExecutarAsync_SemOrcamentoDoTick_UsaOTetoDaEmpresa()
    {
        PorEtiqueta();
        for (var i = 0; i < 5; i++)
            Cliente($"Condomínio {i}");

        var geradas = await GerarAsync(new DateOnly(2026, 10, 28), opcoes: Tetos(porEmpresa: 3, porExecucao: 10));

        geradas.Should().Be(3);
    }

    // ---------- F18c: pausa, encerramento e só leitura ----------

    [Fact] // F18-39
    public async Task ExecutarAsync_PorEtiquetaPausada_NenhumClienteRecebe()
    {
        var recorrencia = PorEtiqueta();
        Cliente("Condomínio Azul");
        Cliente("Condomínio Verde");
        recorrencia.Pausar();

        var geradas = await GerarAsync(new DateOnly(2026, 12, 28));

        geradas.Should().Be(0);
        _tarefas.Itens.Should().BeEmpty();
        recorrencia.ProximaData.Should().Be(Outubro31);
    }

    [Fact] // F18-39 (RF-REC-05)
    public async Task ExecutarAsync_PorEtiquetaRetomada_PrimeiraOcorrenciaDesdeHojeParaTodosSemRetroativas()
    {
        var recorrencia = PorEtiqueta();
        Cliente[] clientes = [Cliente("Condomínio Azul"), Cliente("Condomínio Verde")];
        recorrencia.Pausar();
        await GerarAsync(new DateOnly(2026, 11, 27));

        recorrencia.Retomar(new DateOnly(2026, 12, 1));
        await GerarAsync(new DateOnly(2026, 12, 28));

        _tarefas.Itens.Should().HaveCount(2).And.OnlyContain(t => t.DataReferencia == new DateOnly(2026, 12, 31),
            "31/10 e 30/11 passaram na pausa e não são geradas");
        _tarefas.Itens.Select(t => t.ClienteId).Should().BeEquivalentTo(clientes.Select(c => (Guid?)c.Id));
    }

    [Fact] // F18-40
    public async Task ExecutarAsync_PorEtiquetaEncerrada_NenhumClienteRecebeEAsGeradasFicam()
    {
        var recorrencia = PorEtiqueta();
        Cliente("Condomínio Azul");
        Cliente("Condomínio Verde");
        await GerarAsync(new DateOnly(2026, 10, 28));
        var geradas = _tarefas.Itens.ToList();

        recorrencia.Encerrar();
        var depois = await GerarAsync(new DateOnly(2026, 11, 27));

        depois.Should().Be(0);
        _tarefas.Itens.Should().Equal(geradas);
        geradas.Should().OnlyContain(t => t.Status == StatusTarefa.AFazer);
    }

    [Fact] // F18-40
    public async Task ExecutarAsync_RegraChegaAoFim_GeraAUltimaParaTodosEEncerraSozinha()
    {
        var recorrencia = PorEtiqueta(regra: new RegraRecorrencia(
            Periodicidade.Mensal, 31, 3, new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 30)));
        Cliente("Condomínio Azul");
        Cliente("Condomínio Verde");
        await GerarAsync(new DateOnly(2026, 10, 28));

        await GerarAsync(new DateOnly(2026, 11, 27));
        var depoisDoFim = await GerarAsync(new DateOnly(2026, 12, 28));

        depoisDoFim.Should().Be(0);
        recorrencia.Status.Should().Be(StatusRecorrencia.Encerrada);
        recorrencia.ProximaData.Should().BeNull();
        _tarefas.Itens.GroupBy(t => t.DataReferencia).Select(g => (g.Key, g.Count()))
            .Should().BeEquivalentTo([(Outubro31, 2), (new DateOnly(2026, 11, 30), 2)]);
    }

    [Fact] // F18-42 (F14-24): na volta do só leitura, as ocorrências antes do dia da volta passam sem gerar para nenhum cliente
    public async Task ExecutarAsync_VoltaDoSoLeitura_OcorrenciasAntesDaVoltaPassamSemGerarParaNenhumCliente()
    {
        var recorrencia = Semanal(2);
        Cliente("Condomínio Azul");
        Cliente("Condomínio Verde");
        _tenant.Vencer(new DateTimeOffset(2026, 11, 5, 13, 0, 0, TimeSpan.Zero));
        _tenant.Ativar(new DateTimeOffset(2026, 11, 10, 13, 0, 0, TimeSpan.Zero));

        var geradas = await GerarAsync(new DateOnly(2026, 11, 10));

        geradas.Should().Be(2);
        _tarefas.Itens.Should().OnlyContain(t => t.DataReferencia == new DateOnly(2026, 11, 10),
            "06/10 a 03/11 passaram no só leitura");
        recorrencia.ProximaData.Should().Be(new DateOnly(2026, 11, 17));
    }

    /// <summary>As leituras da geração sobre os repositórios em memória, com a etiqueta pela grafia exata.</summary>
    private sealed class ConsultasEmMemoria(
        Repositorio<RecorrenciaTarefa> recorrencias, Repositorio<Cliente> clientes, Repositorio<Tarefa> tarefas) : IConsultasRecorrencia
    {
        public Task<ResultadoPaginado<RecorrenciaResumoDto>> ListarAsync(
            Guid? clienteId, StatusRecorrencia? status, string? ordem, Paginacao paginacao, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RecorrenciaDto?> DetalharAsync(Guid id, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        // Leituras do F18f: a geração não as usa.
        public Task<IReadOnlyList<ClienteDoAlvo>> ClientesDoAlvoAsync(
            string? etiqueta, Guid? clienteId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<ContratoDoAlvo>> ContratosDoTipoAsync(
            IReadOnlyCollection<Guid> clienteIds, TipoContrato tipo, DateOnly data, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ContratoDoAlvo?> ContratoAsync(Guid contratoId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<Referencia>> EquipeAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> ExisteAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool> ClienteExisteAsync(Guid clienteId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ResultadoPaginado<TarefaDaRecorrenciaDto>> TarefasAsync(
            Guid recorrenciaId, Guid? clienteId, Paginacao paginacao, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        /// <summary>Quantas vezes a geração leu as recorrências devidas.</summary>
        public int LeiturasDevidas { get; private set; }

        public Task<IReadOnlyList<Guid>> DevidasAsync(DateOnly hoje, CancellationToken cancellationToken = default)
        {
            LeiturasDevidas++;
            return Task.FromResult<IReadOnlyList<Guid>>([.. recorrencias.Itens
                .Where(r => r.ProximaDevida(hoje) is not null)
                .OrderBy(r => r.ProximaData).ThenBy(r => r.Id)
                .Select(r => r.Id)]);
        }

        public Task<IReadOnlyList<ClienteNoAlvo>> ClientesNoAlvoAsync(string etiqueta, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ClienteNoAlvo>>([.. clientes.Itens
                .Where(c => c.Ativo && c.Etiquetas.Contains(etiqueta, StringComparer.Ordinal))
                .OrderBy(c => c.Id)
                .Select(c => new ClienteNoAlvo(c.Id, c.ResponsavelId))]);

        public Task<IReadOnlySet<Guid>> ClientesComTarefaAsync(
            Guid recorrenciaId, DateOnly dataReferencia, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlySet<Guid>>(tarefas.Itens
                .Where(t => t.RecorrenciaId == recorrenciaId && t.DataReferencia == dataReferencia)
                .Select(t => t.ClienteId!.Value)
                .ToHashSet());
    }

    private sealed class EquipeFixa(HashSet<Guid> membros) : IMembrosDaEquipe
    {
        public Task<bool> EhDaEquipeAsync(Guid usuarioId, CancellationToken cancellationToken = default) =>
            Task.FromResult(membros.Contains(usuarioId));
    }

    /// <summary>
    /// Cai no commit de número <paramref name="falharNoCommit"/> e, como o banco, desfaz o que não foi gravado: as tarefas
    /// adicionadas depois do último commit (a data só avança no commit que leva a última tarefa; aqui a falha vem antes dela).
    /// </summary>
    private sealed class UnidadeQueCai(Repositorio<Tarefa> tarefas, Repositorio<RecorrenciaTarefa> recorrencias, int falharNoCommit)
        : IUnitOfWork
    {
        private int _commits;
        private int _gravadas;

        public DateOnly? ProximaGravada { get; private set; } = recorrencias.Itens.Single().ProximaData;

        public Task SalvarAsync(CancellationToken cancellationToken = default)
        {
            if (++_commits == falharNoCommit)
            {
                tarefas.Itens.RemoveRange(_gravadas, tarefas.Itens.Count - _gravadas);
                throw new InvalidOperationException("Conexão perdida.");
            }

            _gravadas = tarefas.Itens.Count;
            ProximaGravada = recorrencias.Itens.Single().ProximaData;
            return Task.CompletedTask;
        }
    }

    /// <summary>Anota o estado a cada commit (quantas tarefas e a próxima data de cada recorrência).</summary>
    private sealed class UnidadeAnotada(Action anotar) : IUnitOfWork
    {
        public Task SalvarAsync(CancellationToken cancellationToken = default)
        {
            anotar();
            return Task.CompletedTask;
        }
    }
}
