using System.Net;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Api.Jobs;
using Acordu.Application.Recorrencias;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// F18c pelo job <c>tick</c> (F18-37; design D3): com os tetos trocados por números pequenos numa Api sobre o mesmo banco
/// (<see cref="OpcoesGeracaoRecorrencias"/> no DI), cada execução gera até o teto da empresa, na ordem das datas, corta no
/// meio da ocorrência sem avançar a data, e o orçamento do tick passa de uma empresa à outra; as execuções seguintes põem
/// em dia com exatamente uma tarefa por recorrência, cliente e data.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class GeracaoRecorrenciasTetosTests(ApiFixture api)
{
    private const string Condominio = "condomínio";

    private DateOnly Hoje() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(api.Relogio.Agora, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")).DateTime);

    private static int DiaIso(DateOnly data) => data.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)data.DayOfWeek;

    private Task<WebApplication> ApiComTetosAsync(int porEmpresa, int porExecucao) =>
        api.NovaApiAsync(
            new Dictionary<string, string?>(),
            servicos: s => s.AddSingleton(new OpcoesGeracaoRecorrencias(100, porEmpresa, porExecucao)));

    /// <summary>Clientes ativos com a etiqueta, gravados pelo domínio.</summary>
    private async Task<List<Guid>> ClientesAsync(Guid tenantId, int quantos)
    {
        var clientes = Enumerable.Range(0, quantos).Select(i =>
        {
            var cliente = Cliente.Criar(Guid.NewGuid(), tenantId, $"Condomínio {i:00}", null, null);
            cliente.DefinirEtiquetas([Condominio]);
            return cliente;
        }).ToList();
        await using var db = api.DaEquipe(tenantId);
        db.AddRange(clientes);
        await db.SaveChangesAsync();
        return [.. clientes.Select(c => c.Id)];
    }

    /// <summary>
    /// Semanal no dia da semana de <paramref name="primeira"/>, sem antecedência, criada nesse dia: com o agendador parado
    /// desde então, devida em cada semana até hoje.
    /// </summary>
    private async Task<RecorrenciaTarefa> RecorrenciaAsync(Guid tenantId, DateOnly primeira)
    {
        var recorrencia = RecorrenciaTarefa.CriarPorEtiqueta(
            Guid.NewGuid(), tenantId, Condominio, null,
            new ModeloTarefa("Conferir caixa", null, null, [], Duracao.FromMinutos(30), false),
            new RegraRecorrencia(Periodicidade.Semanal, DiaIso(primeira), 0, primeira), primeira);
        await using var db = api.DaEquipe(tenantId);
        db.Add(recorrencia);
        await db.SaveChangesAsync();
        return recorrencia;
    }

    private async Task<List<Tarefa>> TarefasAsync(Guid tenantId)
    {
        await using var db = api.DaEquipe(tenantId);
        return await db.Tarefas.AsNoTracking().Where(t => t.RecorrenciaId != null).ToListAsync();
    }

    private async Task<DateOnly?> ProximaDataAsync(Guid tenantId, Guid recorrenciaId)
    {
        await using var db = api.DaEquipe(tenantId);
        return (await db.Recorrencias.AsNoTracking().SingleAsync(r => r.Id == recorrenciaId)).ProximaData;
    }

    [Fact] // F18-37
    public async Task Tick_OcorrenciasAlemDoTetoDaEmpresa_GeraAteOTetoNaOrdemDasDatasEPoeEmDiaNasSeguintesSemDuplicar()
    {
        var equipe = await Equipe.CriarAsync(api);
        var clientes = await ClientesAsync(equipe.TenantId, 3);
        var hoje = Hoje();
        // Parado há duas semanas: a de ontem devida em -15, -8 e -1; a de hoje em -14, -7 e 0. 18 tarefas.
        var deOntem = await RecorrenciaAsync(equipe.TenantId, hoje.AddDays(-15));
        var deHoje = await RecorrenciaAsync(equipe.TenantId, hoje.AddDays(-14));
        await using var comTetos = await ApiComTetosAsync(porEmpresa: 5, porExecucao: 5_000);

        await TickAsync(comTetos);

        var primeira = await TarefasAsync(equipe.TenantId);
        primeira.GroupBy(t => (t.RecorrenciaId, t.DataReferencia)).Select(g => (g.Key.RecorrenciaId, g.Key.DataReferencia, g.Count()))
            .Should().BeEquivalentTo([(deOntem.Id, hoje.AddDays(-15), 3), (deHoje.Id, hoje.AddDays(-14), 2)]);
        (await ProximaDataAsync(equipe.TenantId, deOntem.Id)).Should().Be(hoje.AddDays(-8));
        (await ProximaDataAsync(equipe.TenantId, deHoje.Id)).Should().Be(hoje.AddDays(-14), "a ocorrência cortada fica com a data parada");

        var porExecucao = new List<int> { primeira.Count };
        for (var i = 0; i < 10 && (await ProximaDataAsync(equipe.TenantId, deHoje.Id)) <= hoje; i++)
        {
            var antes = (await TarefasAsync(equipe.TenantId)).Count;
            await TickAsync(comTetos);
            porExecucao.Add((await TarefasAsync(equipe.TenantId)).Count - antes);
        }

        porExecucao.Should().Equal(5, 5, 5, 3);
        var tarefas = await TarefasAsync(equipe.TenantId);
        tarefas.Select(t => (t.RecorrenciaId, t.DataReferencia, t.ClienteId)).Should().OnlyHaveUniqueItems().And.HaveCount(18);
        foreach (var (recorrencia, primeiraData) in new[] { (deOntem, hoje.AddDays(-15)), (deHoje, hoje.AddDays(-14)) })
        {
            var datas = new[] { primeiraData, primeiraData.AddDays(7), primeiraData.AddDays(14) };
            foreach (var data in datas)
            {
                tarefas.Where(t => t.RecorrenciaId == recorrencia.Id && t.DataReferencia == data).Select(t => t.ClienteId)
                    .Should().BeEquivalentTo(clientes.Select(c => (Guid?)c), "cada cliente uma vez em {0}", data);
            }

            (await ProximaDataAsync(equipe.TenantId, recorrencia.Id)).Should().Be(primeiraData.AddDays(21));
        }
    }

    [Fact] // F18-37 (D3): o orçamento do tick repartido entre as empresas, na ordem do executor (pelo Id)
    public async Task Tick_OrcamentoDoTick_PrimeiraEmpresaAteOTetoDelaESegundaComOResto()
    {
        // O que estiver devido em outras empresas do banco sai antes, com os tetos de produção, para o orçamento ser só destas.
        await TickAsync(api.App);
        var primeiraEquipe = await Equipe.CriarAsync(api);
        var segundaEquipe = await Equipe.CriarAsync(api);
        var (primeira, segunda) = string.CompareOrdinal(primeiraEquipe.TenantId.ToString(), segundaEquipe.TenantId.ToString()) < 0
            ? (primeiraEquipe.TenantId, segundaEquipe.TenantId)
            : (segundaEquipe.TenantId, primeiraEquipe.TenantId);
        foreach (var empresa in new[] { primeira, segunda })
        {
            await ClientesAsync(empresa, 5);
            await RecorrenciaAsync(empresa, Hoje());
        }

        await using var comTetos = await ApiComTetosAsync(porEmpresa: 4, porExecucao: 6);

        var tick = await TickAsync(comTetos);
        var naPrimeira = (await TarefasAsync(primeira)).Count;
        var naSegunda = (await TarefasAsync(segunda)).Count;
        await TickAsync(comTetos);

        tick.GetProperty("tarefasRecorrentes").GetInt32().Should().Be(6, "o tick inteiro gera até o orçamento");
        (naPrimeira, naSegunda).Should().Be((4, 2));
        (await TarefasAsync(primeira)).Select(t => t.ClienteId).Should().HaveCount(5).And.OnlyHaveUniqueItems();
        (await TarefasAsync(segunda)).Select(t => t.ClienteId).Should().HaveCount(5).And.OnlyHaveUniqueItems();
    }

    [Fact] // F18-37 (D3): a primeira empresa gasta o orçamento do tick inteiro, a segunda encontra zero e fica para o tick seguinte
    public async Task Tick_PrimeiraEmpresaGastaOOrcamento_SegundaNaoGeraNadaEFicaParaOTickSeguinte()
    {
        await TickAsync(api.App);
        var primeiraEquipe = await Equipe.CriarAsync(api);
        var segundaEquipe = await Equipe.CriarAsync(api);
        var (primeira, segunda) = string.CompareOrdinal(primeiraEquipe.TenantId.ToString(), segundaEquipe.TenantId.ToString()) < 0
            ? (primeiraEquipe.TenantId, segundaEquipe.TenantId)
            : (segundaEquipe.TenantId, primeiraEquipe.TenantId);
        await ClientesAsync(primeira, 4);
        await ClientesAsync(segunda, 3);
        await RecorrenciaAsync(primeira, Hoje());
        var daSegunda = await RecorrenciaAsync(segunda, Hoje());
        await using var comTetos = await ApiComTetosAsync(porEmpresa: 10, porExecucao: 4);

        var tick = await TickAsync(comTetos);

        tick.GetProperty("tarefasRecorrentes").GetInt32().Should().Be(4);
        (await TarefasAsync(primeira)).Should().HaveCount(4);
        (await TarefasAsync(segunda)).Should().BeEmpty("o orçamento acabou na empresa anterior");
        (await ProximaDataAsync(segunda, daSegunda.Id)).Should().Be(Hoje(), "a data não avança sem gerar");

        await TickAsync(comTetos);

        (await TarefasAsync(primeira)).Should().HaveCount(4, "a primeira já estava em dia");
        (await TarefasAsync(segunda)).Select(t => t.ClienteId).Should().HaveCount(3).And.OnlyHaveUniqueItems();
    }

    private static async Task<JsonElement> TickAsync(WebApplication app)
    {
        using var http = app.GetTestClient();
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, new Uri("/internal/jobs/tick", UriKind.Relative));
        requisicao.Headers.Add(JobsEndpoints.CabecalhoToken, ApiFixture.TokenJobs);
        using var resposta = await http.SendAsync(requisicao);
        var corpo = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, corpo);
        return JsonDocument.Parse(corpo).RootElement.Clone();
    }
}
