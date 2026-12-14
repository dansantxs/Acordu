using System.Net;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Api.Jobs;
using Acordu.Application.Exemplos;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// F18b pelo job <c>tick</c>: a recorrência por etiqueta gera uma tarefa por cliente ativo com a etiqueta, sem duplicar,
/// retomando a ocorrência pela metade, com o responsável da pergunta 2 e só na empresa dela. F18c: pausa, encerramento,
/// empresa só leitura e demonstração. Até o F18e a recorrência por etiqueta é semeada pelo domínio (design §3, notas da
/// divisão).
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class GeracaoRecorrenciasPorEtiquetaTests(ApiFixture api)
{
    private const string Condominio = "condomínio";

    /// <summary>Hoje no fuso padrão do tenant (calendário semeado em America/Sao_Paulo), pelo relógio da fixture.</summary>
    private DateOnly Hoje() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(api.Relogio.Agora, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")).DateTime);

    /// <summary>
    /// Semanal no dia da semana de hoje, sem antecedência, a partir de hoje: uma ocorrência devida, hoje. Com
    /// <paramref name="fim"/>, a regra termina nele.
    /// </summary>
    private async Task<RecorrenciaTarefa> RecorrenciaAsync(
        Guid tenantId, string etiqueta = Condominio, Guid? responsavelId = null, DateOnly? fim = null)
    {
        var hoje = Hoje();
        var dia = hoje.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)hoje.DayOfWeek;
        var recorrencia = RecorrenciaTarefa.CriarPorEtiqueta(
            Guid.NewGuid(), tenantId, etiqueta, TipoContrato.MensalFixo,
            new ModeloTarefa("Conferir caixa", "Fechamento do dia", responsavelId, ["Somar entradas", "Somar saídas"], Duracao.FromMinutos(30), true),
            new RegraRecorrencia(Periodicidade.Semanal, dia, 0, hoje, fim), hoje);
        await using var db = api.DaEquipe(tenantId);
        db.Add(recorrencia);
        await db.SaveChangesAsync();
        return recorrencia;
    }

    private static async Task<Guid> ClienteAsync(Equipe equipe, string nome, Guid? responsavelId = null, params string[] etiquetas) =>
        Cenarios.Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", new
        {
            nome, responsavelId, etiquetas = etiquetas.Length == 0 ? [Condominio] : etiquetas,
        }));

    private static async Task<Guid> PessoaAsync(Equipe equipe, string? token = null) =>
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu", token: token)).GetProperty("usuarioId").GetGuid();

    private async Task<List<Tarefa>> TarefasAsync(Guid tenantId, Guid recorrenciaId)
    {
        await using var db = api.DaEquipe(tenantId);
        return await db.Tarefas.AsNoTracking().Where(t => t.RecorrenciaId == recorrenciaId).ToListAsync();
    }

    private async Task<DateOnly?> ProximaDataAsync(Guid tenantId, Guid recorrenciaId)
    {
        await using var db = api.DaEquipe(tenantId);
        return (await db.Recorrencias.AsNoTracking().SingleAsync(r => r.Id == recorrenciaId)).ProximaData;
    }

    /// <summary>Muda a recorrência pelo domínio (pausa, retomada, encerramento): as rotas da por etiqueta são do F18e.</summary>
    private async Task<RecorrenciaTarefa> AlterarAsync(Guid tenantId, Guid recorrenciaId, Action<RecorrenciaTarefa> alterar)
    {
        await using var db = api.DaEquipe(tenantId);
        var recorrencia = await db.Recorrencias.SingleAsync(r => r.Id == recorrenciaId);
        alterar(recorrencia);
        await db.SaveChangesAsync();
        return recorrencia;
    }

    /// <summary>Roda o tick com o relógio <paramref name="adiante"/> e o devolve ao lugar.</summary>
    private async Task<JsonElement> TickAdianteAsync(TimeSpan adiante)
    {
        var inicio = api.Relogio.Agora;
        api.Relogio.Agora = inicio + adiante;
        try
        {
            return await TickAsync();
        }
        finally
        {
            api.Relogio.Agora = inicio;
        }
    }

    [Fact] // F18-25
    public async Task Tick_PorEtiquetaTresClientesNoAlvo_UmaTarefaParaCadaComOModeloEAvancaUmaVez()
    {
        var equipe = await Equipe.CriarAsync(api);
        Guid[] clientes =
        [
            await ClienteAsync(equipe, "Condomínio Azul"), await ClienteAsync(equipe, "Condomínio Verde"),
            await ClienteAsync(equipe, "Condomínio Sol"),
        ];
        var recorrencia = await RecorrenciaAsync(equipe.TenantId);

        await TickAsync();

        var hoje = Hoje();
        var tarefas = await TarefasAsync(equipe.TenantId, recorrencia.Id);
        tarefas.Select(t => t.ClienteId).Should().BeEquivalentTo(clientes.Select(c => (Guid?)c));
        tarefas.Should().OnlyContain(t => t.Prazo == hoje && t.DataReferencia == hoje);
        foreach (var cliente in clientes)
        {
            var doCliente = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/tarefas?clienteId={cliente}");
            var detalhe = await equipe.EsperarAsync(
                HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/tarefas/{Cenarios.Id(doCliente.GetProperty("itens").EnumerateArray().Single())}");
            detalhe.GetProperty("titulo").GetString().Should().Be("Conferir caixa");
            detalhe.GetProperty("recorrenciaId").GetGuid().Should().Be(recorrencia.Id);
            detalhe.GetProperty("estimativaMinutos").GetInt32().Should().Be(30);
            detalhe.GetProperty("visivelCliente").GetBoolean().Should().BeTrue();
            detalhe.GetProperty("checklist").GetArrayLength().Should().Be(2);
        }

        (await ProximaDataAsync(equipe.TenantId, recorrencia.Id)).Should().Be(hoje.AddDays(7));
    }

    [Fact] // F18-26
    public async Task Tick_DeNovoEDuasExecucoesJuntas_UmaTarefaPorClienteEData()
    {
        var equipe = await Equipe.CriarAsync(api);
        await ClienteAsync(equipe, "Condomínio Azul");
        await ClienteAsync(equipe, "Condomínio Verde");
        await ClienteAsync(equipe, "Condomínio Sol");
        var juntas = await RecorrenciaAsync(equipe.TenantId);

        await Task.WhenAll(TickBrutoAsync(), TickBrutoAsync());
        var deNovo = await RecorrenciaAsync(equipe.TenantId, Condominio);
        await TickAsync();
        await TickAsync();

        (await TarefasAsync(equipe.TenantId, juntas.Id)).Should().HaveCount(3)
            .And.Subject.Select(t => t.ClienteId).Should().OnlyHaveUniqueItems();
        (await TarefasAsync(equipe.TenantId, deNovo.Id)).Should().HaveCount(3)
            .And.Subject.Select(t => t.ClienteId).Should().OnlyHaveUniqueItems();
    }

    [Fact] // F18-27
    public async Task Tick_OcorrenciaInterrompidaNoMeio_CriaSoAsQueFaltavamSemDuplicar()
    {
        var equipe = await Equipe.CriarAsync(api);
        var azul = await ClienteAsync(equipe, "Condomínio Azul");
        var verde = await ClienteAsync(equipe, "Condomínio Verde");
        var sol = await ClienteAsync(equipe, "Condomínio Sol");
        var recorrencia = await RecorrenciaAsync(equipe.TenantId);
        Guid jaGerada;
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            // O lote com a tarefa do Azul foi gravado e a execução caiu antes da última: a data ficou parada em hoje.
            var tarefa = Tarefa.CriarDeRecorrencia(Guid.NewGuid(), recorrencia, Hoje(), azul, null);
            jaGerada = tarefa.Id;
            db.Add(tarefa);
            await db.SaveChangesAsync();
        }

        await TickAsync();

        var tarefas = await TarefasAsync(equipe.TenantId, recorrencia.Id);
        tarefas.Select(t => t.ClienteId).Should().BeEquivalentTo(new Guid?[] { azul, verde, sol });
        tarefas.Single(t => t.ClienteId == azul).Id.Should().Be(jaGerada);
        (await ProximaDataAsync(equipe.TenantId, recorrencia.Id)).Should().Be(Hoje().AddDays(7));
    }

    [Fact] // F18-25, F18-27 (D3): mais de um lote de 100 no Postgres, e a retomada de uma ocorrência com o primeiro lote gravado
    public async Task Tick_MaisClientesQueUmLote_TodosRecebemUmaVezETambemNaOcorrenciaRetomada()
    {
        var equipe = await Equipe.CriarAsync(api);
        var clientes = Enumerable.Range(0, 130).Select(i =>
        {
            var cliente = Cliente.Criar(Guid.NewGuid(), equipe.TenantId, $"Condomínio {i:000}", null, null);
            cliente.DefinirEtiquetas([Condominio]);
            return cliente;
        }).ToList();
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            db.AddRange(clientes);
            await db.SaveChangesAsync();
        }

        var nova = await RecorrenciaAsync(equipe.TenantId);
        var retomada = await RecorrenciaAsync(equipe.TenantId);
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            // O primeiro lote foi gravado e a execução caiu depois dele: 100 tarefas, a data parada em hoje.
            db.AddRange(clientes.Take(100).Select(c => Tarefa.CriarDeRecorrencia(Guid.NewGuid(), retomada, Hoje(), c.Id, null)));
            await db.SaveChangesAsync();
        }

        await TickAsync();

        foreach (var recorrencia in new[] { nova, retomada })
        {
            (await TarefasAsync(equipe.TenantId, recorrencia.Id)).Select(t => t.ClienteId)
                .Should().BeEquivalentTo(clientes.Select(c => (Guid?)c.Id)).And.OnlyHaveUniqueItems();
            (await ProximaDataAsync(equipe.TenantId, recorrencia.Id)).Should().Be(Hoje().AddDays(7));
        }
    }

    [Fact] // F18-33 (e F18-32: a data passa sem acumular e a recorrência continua ATIVA)
    public async Task Tick_ClientesComOutraGrafiaDaEtiqueta_NenhumRecebeEADataPassa()
    {
        var equipe = await Equipe.CriarAsync(api);
        await ClienteAsync(equipe, "Condomínio Azul", null, "condomínio");
        await ClienteAsync(equipe, "Condomínio Verde", null, "Condominio");
        var recorrencia = await RecorrenciaAsync(equipe.TenantId, "condominio");

        await TickAsync();

        (await TarefasAsync(equipe.TenantId, recorrencia.Id)).Should().BeEmpty();
        (await ProximaDataAsync(equipe.TenantId, recorrencia.Id)).Should().Be(Hoje().AddDays(7));
        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.Recorrencias.AsNoTracking().SingleAsync(r => r.Id == recorrencia.Id)).Status.Should().Be(StatusRecorrencia.Ativa);
    }

    [Fact] // F18-34, F18-35
    public async Task Tick_Responsaveis_DoClienteDaEquipeSenaoODaRecorrencia()
    {
        var equipe = await Equipe.CriarAsync(api);
        var dono = await PessoaAsync(equipe);
        var membro = await PessoaAsync(equipe, await equipe.ComPapelAsync(Papel.NomeMembro));
        var saiu = await PessoaAsync(equipe, await equipe.ComPapelAsync(Papel.NomeMembro));
        var comResponsavel = await ClienteAsync(equipe, "Condomínio Azul", membro);
        var semResponsavel = await ClienteAsync(equipe, "Condomínio Verde");
        var comQuemSaiu = await ClienteAsync(equipe, "Condomínio Sol", saiu);
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/usuarios/{saiu}");
        var recorrencia = await RecorrenciaAsync(equipe.TenantId, responsavelId: dono);

        await TickAsync();

        var tarefas = await TarefasAsync(equipe.TenantId, recorrencia.Id);
        tarefas.Single(t => t.ClienteId == comResponsavel).ResponsavelId.Should().Be(membro);
        tarefas.Single(t => t.ClienteId == semResponsavel).ResponsavelId.Should().Be(dono);
        tarefas.Single(t => t.ClienteId == comQuemSaiu).ResponsavelId.Should().Be(dono);
    }

    [Fact] // F18-35: a recorrência com um responsável que saiu da equipe e o cliente sem um: a tarefa nasce sem responsável
    public async Task Tick_RecorrenciaComResponsavelQueSaiuEClienteSem_TarefaSemResponsavel()
    {
        var equipe = await Equipe.CriarAsync(api);
        var saiu = await PessoaAsync(equipe, await equipe.ComPapelAsync(Papel.NomeMembro));
        var cliente = await ClienteAsync(equipe, "Condomínio Azul");
        var recorrencia = await RecorrenciaAsync(equipe.TenantId, responsavelId: saiu);
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/usuarios/{saiu}");

        await TickAsync();

        (await TarefasAsync(equipe.TenantId, recorrencia.Id)).Should().ContainSingle()
            .Which.Should().Match<Tarefa>(t => t.ClienteId == cliente && t.ResponsavelId == null);
    }

    [Fact] // F18-36
    public async Task Tick_ClienteSemContratoDoTipo_RecebeATarefaAssimMesmo()
    {
        var equipe = await Equipe.CriarAsync(api);
        var semContrato = await ClienteAsync(equipe, "Condomínio Azul");
        var comOutroTipo = await ClienteAsync(equipe, "Condomínio Verde");
        await Cenarios.ContratoAsync(equipe, comOutroTipo);
        var recorrencia = await RecorrenciaAsync(equipe.TenantId);

        await TickAsync();

        (await TarefasAsync(equipe.TenantId, recorrencia.Id)).Select(t => t.ClienteId)
            .Should().BeEquivalentTo(new Guid?[] { semContrato, comOutroTipo });
    }

    [Fact] // F18-41
    public async Task Tick_OutraEmpresaComAMesmaEtiqueta_NenhumaTarefaNelaNemParaClienteDela()
    {
        var empresaA = await Equipe.CriarAsync(api);
        var empresaB = await Equipe.CriarAsync(api);
        var daA = await ClienteAsync(empresaA, "Condomínio Azul");
        var daB = await ClienteAsync(empresaB, "Condomínio Verde");
        var recorrencia = await RecorrenciaAsync(empresaA.TenantId);

        await TickAsync();

        (await TarefasAsync(empresaA.TenantId, recorrencia.Id)).Select(t => t.ClienteId).Should().Equal(daA);
        await using var db = api.DaEquipe(empresaB.TenantId);
        (await db.Tarefas.AsNoTracking().AnyAsync()).Should().BeFalse();
        (await empresaB.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/tarefas?clienteId={daB}"))
            .GetProperty("itens").GetArrayLength().Should().Be(0);
    }

    // ---------- F18c: pausa, encerramento, só leitura e demonstração ----------

    [Fact] // F18-39 (RF-REC-05)
    public async Task Tick_PorEtiquetaPausadaDepoisRetomada_NenhumRecebeNaPausaEDepoisSoAPrimeiraDesdeAVoltaParaTodos()
    {
        var equipe = await Equipe.CriarAsync(api);
        Guid[] clientes = [await ClienteAsync(equipe, "Condomínio Azul"), await ClienteAsync(equipe, "Condomínio Verde")];
        var recorrencia = await RecorrenciaAsync(equipe.TenantId);
        await AlterarAsync(equipe.TenantId, recorrencia.Id, r => r.Pausar());

        await TickAsync();
        await TickAdianteAsync(TimeSpan.FromDays(7));
        var naPausa = await TarefasAsync(equipe.TenantId, recorrencia.Id);
        var volta = Hoje().AddDays(14);
        await AlterarAsync(equipe.TenantId, recorrencia.Id, r => r.Retomar(volta));
        await TickAdianteAsync(TimeSpan.FromDays(14));

        naPausa.Should().BeEmpty();
        var tarefas = await TarefasAsync(equipe.TenantId, recorrencia.Id);
        tarefas.Should().OnlyContain(t => t.DataReferencia == volta, "hoje e hoje + 7 passaram na pausa e não são geradas");
        tarefas.Select(t => t.ClienteId).Should().BeEquivalentTo(clientes.Select(c => (Guid?)c));
        (await ProximaDataAsync(equipe.TenantId, recorrencia.Id)).Should().Be(volta.AddDays(7));
    }

    [Fact] // F18-40
    public async Task Tick_PorEtiquetaEncerrada_NenhumRecebeEAsJaGeradasContinuam()
    {
        var equipe = await Equipe.CriarAsync(api);
        await ClienteAsync(equipe, "Condomínio Azul");
        await ClienteAsync(equipe, "Condomínio Verde");
        var recorrencia = await RecorrenciaAsync(equipe.TenantId);
        await TickAsync();
        var geradas = await TarefasAsync(equipe.TenantId, recorrencia.Id);

        await AlterarAsync(equipe.TenantId, recorrencia.Id, r => r.Encerrar());
        await TickAdianteAsync(TimeSpan.FromDays(7));

        geradas.Should().HaveCount(2);
        (await TarefasAsync(equipe.TenantId, recorrencia.Id)).Select(t => (t.Id, t.Status))
            .Should().BeEquivalentTo(geradas.Select(t => (t.Id, StatusTarefa.AFazer)));
    }

    [Fact] // F18-40
    public async Task Tick_RegraChegaAoFim_GeraAUltimaParaTodosEEncerraSozinha()
    {
        var equipe = await Equipe.CriarAsync(api);
        await ClienteAsync(equipe, "Condomínio Azul");
        await ClienteAsync(equipe, "Condomínio Verde");
        var recorrencia = await RecorrenciaAsync(equipe.TenantId, fim: Hoje());

        await TickAsync();
        await TickAdianteAsync(TimeSpan.FromDays(7));

        (await TarefasAsync(equipe.TenantId, recorrencia.Id)).Should().HaveCount(2).And.OnlyContain(t => t.DataReferencia == Hoje());
        await using var db = api.DaEquipe(equipe.TenantId);
        var depois = await db.Recorrencias.AsNoTracking().SingleAsync(r => r.Id == recorrencia.Id);
        depois.Status.Should().Be(StatusRecorrencia.Encerrada);
        depois.ProximaData.Should().BeNull();
    }

    [Fact] // F18-42 (RF-EMP-02, F14-24)
    public async Task Tick_EmpresaSoLeituraEDepoisAVolta_NadaNoSoLeituraEAsDatasAntesDaVoltaPassamParaTodos()
    {
        var equipe = await Equipe.CriarAsync(api);
        Guid[] clientes = [await ClienteAsync(equipe, "Condomínio Azul"), await ClienteAsync(equipe, "Condomínio Verde")];
        var recorrencia = await RecorrenciaAsync(equipe.TenantId);
        var hoje = Hoje();
        var agora = api.Relogio.Agora.ToUniversalTime();
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            await db.Database.ExecuteSqlAsync(
                $"UPDATE tenants SET situacao = 'VENCIDA', somente_leitura_desde = {agora} WHERE id = {equipe.TenantId}");
        }

        await TickAsync();
        await TickAdianteAsync(TimeSpan.FromDays(7));
        var noSoLeitura = await TarefasAsync(equipe.TenantId, recorrencia.Id);
        var volta = agora + TimeSpan.FromDays(14);
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            await db.Database.ExecuteSqlAsync(
                $"UPDATE tenants SET situacao = 'ATIVA', somente_leitura_desde = NULL, fim_do_teste = NULL, gravavel_desde = {volta} WHERE id = {equipe.TenantId}");
        }

        await TickAdianteAsync(TimeSpan.FromDays(14));

        noSoLeitura.Should().BeEmpty();
        var tarefas = await TarefasAsync(equipe.TenantId, recorrencia.Id);
        tarefas.Should().OnlyContain(t => t.DataReferencia == hoje.AddDays(14), "hoje e hoje + 7 passaram no só leitura");
        tarefas.Select(t => t.ClienteId).Should().BeEquivalentTo(clientes.Select(c => (Guid?)c));
        (await ProximaDataAsync(equipe.TenantId, recorrencia.Id)).Should().Be(hoje.AddDays(21));
    }

    [Fact] // F18-43 (RF-NEB-02)
    public async Task Tick_DemonstracaoComRecorrenciaPorEtiqueta_GeraComoNumaEmpresaAtivaENadaSaiDela()
    {
        var token = await OperadorDaOperacao.TokenAsync(api);
        var demonstracao = (await Demonstracoes.CriarAsync(api, token)).GetProperty("empresaId").GetGuid();
        try
        {
            List<Guid> clientes;
            await using (var db = api.DaEquipe(demonstracao))
            {
                // Dois clientes fictícios (com contato e e-mail fictícios) ganham a etiqueta; a pessoa fictícia é a responsável.
                var ficticios = await db.Clientes.Where(c => c.Ativo).OrderBy(c => c.Nome).Take(2).ToListAsync();
                foreach (var cliente in ficticios)
                    cliente.DefinirEtiquetas([.. cliente.Etiquetas, Condominio]);
                await db.SaveChangesAsync();
                clientes = [.. ficticios.Select(c => c.Id)];
            }

            Guid responsavel;
            await using (var db = api.DaEquipe(demonstracao))
                responsavel = await db.Vinculos.Where(v => v.ClienteId == null).Select(v => v.UsuarioId).FirstAsync();
            var recorrencia = await RecorrenciaAsync(demonstracao, responsavelId: responsavel);
            var antes = ContagemDeEmails();

            await TickAsync();

            var tarefas = await TarefasAsync(demonstracao, recorrencia.Id);
            tarefas.Select(t => t.ClienteId).Should().BeEquivalentTo(clientes.Select(c => (Guid?)c));
            tarefas.Should().OnlyContain(t => t.DataReferencia == Hoje());
            (await ProximaDataAsync(demonstracao, recorrencia.Id)).Should().Be(Hoje().AddDays(7));
            ContagemDeEmails().Should().Be(antes, "nada sai da demonstração (RF-NEB-02)");
        }
        finally
        {
            await Demonstracoes.ApagarAsync(api);
        }
    }

    /// <summary>E-mails já entregues aos endereços fictícios da demonstração (equipe e contatos).</summary>
    private int ContagemDeEmails() =>
        DadosFicticios.Arquivo.Pessoas.Select(p => p.Email)
            .Concat(DadosFicticios.Arquivo.Clientes.Select(c => c.Contato.Email))
            .Sum(e => api.Emails.Para(e).Count);

    private async Task<JsonElement> TickAsync()
    {
        var (status, json, corpo) = await TickBrutoAsync();
        status.Should().Be(HttpStatusCode.OK);
        json.GetProperty("falhas").GetInt32().Should().Be(0, "tick: {0}", corpo);
        return json;
    }

    /// <summary>O tick sem conferir as falhas: na corrida, a execução que esbarra no índice conta uma (design §1.3, risco 3).</summary>
    private async Task<(HttpStatusCode Status, JsonElement Json, string Corpo)> TickBrutoAsync()
    {
        using var http = api.NovoHttp();
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, new Uri("/internal/jobs/tick", UriKind.Relative));
        requisicao.Headers.Add(JobsEndpoints.CabecalhoToken, ApiFixture.TokenJobs);
        using var resposta = await http.SendAsync(requisicao);
        var corpo = await resposta.Content.ReadAsStringAsync();
        return (resposta.StatusCode, JsonDocument.Parse(corpo).RootElement.Clone(), corpo);
    }
}
