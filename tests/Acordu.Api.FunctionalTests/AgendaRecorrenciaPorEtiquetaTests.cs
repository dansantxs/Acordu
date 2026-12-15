using System.Globalization;
using System.Net;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Domain.Acesso;
using Acordu.Domain.Entities;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// F18g (design D6; contrato §11, §11b e §11d; read side §6 e §6a): a recorrência por etiqueta na agenda, no Panorama e no
/// calendário assinado, com um item por recorrência e por data, a etiqueta e a quantidade de clientes no alvo de hoje no
/// lugar do cliente, os filtros por cliente e por responsável (pergunta 7) e os casos obrigatórios (sem a permissão,
/// contato do portal, isolamento por tenant com a mesma etiqueta).
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class AgendaRecorrenciaPorEtiquetaTests(ApiFixture api)
{
    private const string Condominio = "condomínio";

    private DateOnly Hoje() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(api.Relogio.Agora, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")).DateTime);

    private static string Data(DateOnly data) => data.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Semanal, às sextas, desde 2020: tem ocorrências nas duas semanas da agenda e nos 90 dias do calendário.</summary>
    private static object PorEtiqueta(Guid? responsavelId, string titulo = "Vistoria semanal") => new
    {
        etiqueta = Condominio,
        modelo = new { titulo, responsavelId, estimativaMinutos = 60, visivelCliente = false },
        regra = new { periodicidade = "SEMANAL", diaReferencia = 5, antecedenciaDias = 0, inicio = "2020-01-01" },
    };

    private static async Task<Guid> ClienteAsync(Equipe equipe, string nome, Guid? responsavelId = null, params string[] etiquetas) =>
        Id(await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes",
            new { nome, responsavelId, etiquetas = etiquetas.Length == 0 ? [Condominio] : etiquetas }));

    private static async Task<Guid> RecorrenciaAsync(Equipe equipe, object corpo) =>
        Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/recorrencias", corpo));

    private static async Task<Guid> UsuarioAsync(Equipe equipe, string? token = null) =>
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu", token: token)).GetProperty("usuarioId").GetGuid();

    private static async Task<JsonElement> AgendaAsync(Equipe equipe, string consulta = "", string? token = null) =>
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/agenda" + consulta, token: token);

    private static List<JsonElement> DaRecorrencia(JsonElement agenda, Guid id) =>
        [.. agenda.GetProperty("itens").EnumerateArray().Where(i => i.GetProperty("tipo").GetString() == "RECORRENCIA" && Id(i) == id)];

    private static List<Guid> Responsaveis(JsonElement item) =>
        [.. item.GetProperty("responsaveis").EnumerateArray().Select(Id)];

    private async Task<(HttpStatusCode Status, string Corpo)> BaixarAsync(string url)
    {
        using var http = api.NovoHttp();
        using var resposta = await http.GetAsync(new Uri(new Uri(url).PathAndQuery, UriKind.Relative));
        return (resposta.StatusCode, await resposta.Content.ReadAsStringAsync());
    }

    [Fact] // F18-58
    public async Task Agenda_PorEtiqueta_UmItemPorDataComEtiquetaQuantidadeEResponsaveisNoLugarDoCliente()
    {
        var equipe = await Equipe.CriarAsync(api);
        var dono = await UsuarioAsync(equipe);
        var ana = await UsuarioAsync(equipe, await equipe.ComPapelAsync(Papel.NomeMembro));
        await ClienteAsync(equipe, "Condomínio Azul", ana);
        await ClienteAsync(equipe, "Condomínio Bela Vista");
        var inativo = await ClienteAsync(equipe, "Condomínio Desativado", ana);
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{inativo}");
        await ClienteAsync(equipe, "Padaria", null, "padaria");
        var id = await RecorrenciaAsync(equipe, PorEtiqueta(dono));

        var agenda = await AgendaAsync(equipe);

        var itens = DaRecorrencia(agenda, id);
        itens.Should().NotBeEmpty();
        itens.Select(i => i.GetProperty("inicio").GetString()).Should().OnlyHaveUniqueItems("um item por recorrência e por data");
        itens.Should().OnlyContain(i =>
            DateOnly.Parse(i.GetProperty("inicio").GetString()!, CultureInfo.InvariantCulture).DayOfWeek == DayOfWeek.Friday
            && i.GetProperty("situacao").GetString() == "PREVISTO");
        var item = itens[0];
        item.GetProperty("etiqueta").GetString().Should().Be(Condominio);
        item.GetProperty("quantidadeClientes").GetInt32().Should().Be(2, "o inativo e o cliente sem a etiqueta não contam");
        item.GetProperty("cliente").ValueKind.Should().Be(JsonValueKind.Null);
        item.GetProperty("responsavel").ValueKind.Should().Be(JsonValueKind.Null);
        item.GetProperty("estimativaMinutos").GetInt32().Should().Be(60);
        Responsaveis(item).Should().BeEquivalentTo([ana, dono], "Ana pelo Azul; o da recorrência pela Bela Vista, sem responsável");
    }

    [Fact] // F18-58
    public async Task Agenda_PorEtiquetaFiltroPorCliente_SoComOClienteNoAlvoHoje()
    {
        var equipe = await Equipe.CriarAsync(api);
        var azul = await ClienteAsync(equipe, "Condomínio Azul");
        var inativo = await ClienteAsync(equipe, "Condomínio Desativado");
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{inativo}");
        var padaria = await ClienteAsync(equipe, "Padaria", null, "padaria");
        var maiusculo = await ClienteAsync(equipe, "Condomínio Maiúsculo", null, "Condomínio");
        var id = await RecorrenciaAsync(equipe, PorEtiqueta(null));

        DaRecorrencia(await AgendaAsync(equipe, $"?clienteId={azul}"), id).Should().NotBeEmpty();
        foreach (var fora in new[] { inativo, padaria, maiusculo, Guid.NewGuid() })
            DaRecorrencia(await AgendaAsync(equipe, $"?clienteId={fora}"), id).Should().BeEmpty("{0} não está no alvo hoje", fora);

        // Quem ganha a etiqueta entra no alvo na hora (design §1.3, risco 5).
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Patch, $"/api/v1/clientes/{padaria}", new
        {
            nome = "Padaria", etiquetas = new[] { "padaria", Condominio },
        }, ifMatch: await VersaoAsync(equipe, padaria));
        var depois = DaRecorrencia(await AgendaAsync(equipe, $"?clienteId={padaria}"), id);
        depois.Should().NotBeEmpty();
        depois[0].GetProperty("quantidadeClientes").GetInt32().Should().Be(2);
    }

    [Fact] // F18-58
    public async Task Agenda_PorEtiquetaFiltroPorResponsavel_SoQuemSeriaResponsavelPorAlgumaTarefa()
    {
        var equipe = await Equipe.CriarAsync(api);
        var dono = await UsuarioAsync(equipe);
        var ana = await UsuarioAsync(equipe, await equipe.ComPapelAsync(Papel.NomeMembro));
        var bruno = await UsuarioAsync(equipe, await equipe.ComPapelAsync(Papel.NomeMembro));
        await ClienteAsync(equipe, "Condomínio Azul", ana);
        var deDono = await RecorrenciaAsync(equipe, PorEtiqueta(dono, "Com o dono"));
        var semNinguem = await RecorrenciaAsync(equipe, PorEtiqueta(null, "Sem responsável na recorrência"));

        var daAna = await AgendaAsync(equipe, $"?responsavelId={ana}");
        var doDono = await AgendaAsync(equipe, $"?responsavelId={dono}");
        var doBruno = await AgendaAsync(equipe, $"?responsavelId={bruno}");

        DaRecorrencia(daAna, deDono).Should().NotBeEmpty("Ana é a responsável do único cliente do alvo");
        DaRecorrencia(daAna, semNinguem).Should().NotBeEmpty();
        DaRecorrencia(doDono, deDono).Should().BeEmpty("o cliente tem responsável da equipe: o da recorrência não teria tarefa");
        DaRecorrencia(doBruno, deDono).Should().BeEmpty();
        DaRecorrencia(doBruno, semNinguem).Should().BeEmpty();

        // Sem responsável no cliente, vale o da recorrência.
        await ClienteAsync(equipe, "Condomínio Bela Vista");
        DaRecorrencia(await AgendaAsync(equipe, $"?responsavelId={dono}"), deDono).Should().NotBeEmpty();
        var semResponsavel = DaRecorrencia(await AgendaAsync(equipe), semNinguem);
        Responsaveis(semResponsavel[0]).Should().Equal(ana);
    }

    [Fact] // F18-58, isolamento por tenant
    public async Task Agenda_OutraEmpresaComAMesmaEtiqueta_NaoContaNemVe()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        var azul = await ClienteAsync(equipe, "Condomínio Azul");
        var daOutra = await ClienteAsync(outra, "Condomínio da Outra");
        var id = await RecorrenciaAsync(equipe, PorEtiqueta(null));
        var idDaOutra = await RecorrenciaAsync(outra, PorEtiqueta(null));

        var agenda = await AgendaAsync(equipe);
        var agendaDaOutra = await AgendaAsync(outra);

        DaRecorrencia(agenda, id)[0].GetProperty("quantidadeClientes").GetInt32().Should().Be(1);
        DaRecorrencia(agenda, idDaOutra).Should().BeEmpty();
        DaRecorrencia(agendaDaOutra, id).Should().BeEmpty();
        DaRecorrencia(agendaDaOutra, idDaOutra)[0].GetProperty("quantidadeClientes").GetInt32().Should().Be(1);
        DaRecorrencia(await AgendaAsync(equipe, $"?clienteId={daOutra}"), id).Should().BeEmpty();
        DaRecorrencia(await AgendaAsync(outra, $"?clienteId={azul}"), idDaOutra).Should().BeEmpty();
    }

    [Fact] // F18-58, permissão
    public async Task Agenda_SemRecorrenciaVer_SemOItemPorEtiqueta()
    {
        var equipe = await Equipe.CriarAsync(api);
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/papeis", new
        {
            nome = "Só tarefas", permissoes = new[] { Permissoes.TarefaVer, Permissoes.DashboardVer },
        });
        var soTarefas = await equipe.ComPapelAsync("Só tarefas");
        await ClienteAsync(equipe, "Condomínio Azul");
        var id = await RecorrenciaAsync(equipe, PorEtiqueta(null));

        var agenda = await AgendaAsync(equipe, token: soTarefas);
        var painel = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/dashboard", token: soTarefas);

        DaRecorrencia(agenda, id).Should().BeEmpty();
        painel.GetProperty("tarefas").GetProperty("proximasRecorrentes").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact] // F18-57, F18-58, F18-59: contato do portal
    public async Task AgendaPanoramaEAssinatura_ContatoDoPortal_403()
    {
        var equipe = await Equipe.CriarAsync(api);
        var azul = await ClienteAsync(equipe, "Condomínio Azul");
        await RecorrenciaAsync(equipe, PorEtiqueta(null));
        var contato = (await ContatosDoPortal.CriarAsync(api, equipe, azul)).Token;

        await equipe.EsperarAsync(HttpStatusCode.Forbidden, HttpMethod.Get, "/api/v1/agenda", token: contato);
        await equipe.EsperarAsync(HttpStatusCode.Forbidden, HttpMethod.Get, $"/api/v1/agenda?clienteId={azul}", token: contato);
        await equipe.EsperarAsync(HttpStatusCode.Forbidden, HttpMethod.Get, "/api/v1/dashboard", token: contato);
        await equipe.EsperarAsync(HttpStatusCode.Forbidden, HttpMethod.Post, "/api/v1/agenda/assinatura", new { discreta = false }, token: contato);
    }

    [Fact] // F18-57
    public async Task Panorama_PorEtiquetaEntreAsProximas_EtiquetaNoLugarDoCliente()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        await ClienteAsync(equipe, "Condomínio Azul");
        var id = await RecorrenciaAsync(equipe, PorEtiqueta(null));
        var porCliente = await RecorrenciaAsync(equipe, new
        {
            clienteId = padaria,
            modelo = new { titulo = "Fechamento mensal", visivelCliente = false },
            regra = new { periodicidade = "MENSAL", diaReferencia = 10, antecedenciaDias = 0, inicio = "2030-01-01" },
        });

        var proximas = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/dashboard"))
            .GetProperty("tarefas").GetProperty("proximasRecorrentes");

        var porEtiqueta = proximas.EnumerateArray().Single(r => r.GetProperty("recorrenciaId").GetGuid() == id);
        porEtiqueta.GetProperty("titulo").GetString().Should().Be("Vistoria semanal");
        porEtiqueta.GetProperty("etiqueta").GetString().Should().Be(Condominio);
        porEtiqueta.GetProperty("cliente").ValueKind.Should().Be(JsonValueKind.Null);
        var doCliente = proximas.EnumerateArray().Single(r => r.GetProperty("recorrenciaId").GetGuid() == porCliente);
        doCliente.GetProperty("cliente").GetString().Should().Be("Padaria Bom Grão");
        doCliente.GetProperty("etiqueta").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact] // F18-57, isolamento por tenant
    public async Task Panorama_OutraEmpresaComAMesmaEtiqueta_NaoVe()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        await ClienteAsync(outra, "Condomínio da Outra");
        await ClienteAsync(equipe, "Condomínio Azul");
        var id = await RecorrenciaAsync(equipe, PorEtiqueta(null));

        var proximas = (await outra.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/dashboard"))
            .GetProperty("tarefas").GetProperty("proximasRecorrentes");

        proximas.EnumerateArray().Should().NotContain(r => r.GetProperty("recorrenciaId").GetGuid() == id);
    }

    [Fact] // F18-59
    public async Task Calendario_QuemSeriaResponsavel_EventoPrevistoComAEtiquetaEDiscretoGenerico()
    {
        var equipe = await Equipe.CriarAsync(api);
        var dono = await UsuarioAsync(equipe);
        var tokenAna = await equipe.ComPapelAsync(Papel.NomeMembro);
        var ana = await UsuarioAsync(equipe, tokenAna);
        await ClienteAsync(equipe, "Condomínio Azul", ana);
        var id = await RecorrenciaAsync(equipe, PorEtiqueta(dono));

        var daAna = (await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, "/api/v1/agenda/assinatura", new { discreta = false }, token: tokenAna))
            .GetProperty("url").GetString()!;
        var doDono = (await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/agenda/assinatura", new { discreta = false }))
            .GetProperty("url").GetString()!;
        var (status, ics) = await BaixarAsync(daAna);
        var (_, icsDoDono) = await BaixarAsync(doDono);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Patch, "/api/v1/agenda/assinatura", new { discreta = true }, token: tokenAna);
        var (_, discreto) = await BaixarAsync(daAna);

        status.Should().Be(HttpStatusCode.OK);
        var sexta = Hoje();
        while (sexta.DayOfWeek != DayOfWeek.Friday)
            sexta = sexta.AddDays(1);
        var uid = $"UID:recorrencia-{id}-{sexta.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}@acordu";
        ics.Should().Contain(uid, "um evento por data, com o UID de sempre");
        ics.Split("\r\n").Count(l => l == uid).Should().Be(1);
        ics.Should().Contain($"SUMMARY:Vistoria semanal · {Condominio} (prevista)");
        icsDoDono.Should().NotContain($"recorrencia-{id}", "o cliente do alvo tem responsável da equipe: o dono não teria tarefa");
        discreto.Should().Contain(uid).And.Contain("SUMMARY:Tarefa recorrente\r\n");
        discreto.Should().NotContain(Condominio).And.NotContain("Vistoria");
    }

    [Fact] // F18-57, F18-58, F18-59: só ATIVA
    public async Task PorEtiquetaPausadaOuEncerrada_ForaDaAgendaDoPanoramaEDoCalendario()
    {
        var equipe = await Equipe.CriarAsync(api);
        var dono = await UsuarioAsync(equipe);
        await ClienteAsync(equipe, "Condomínio Azul");
        var ativa = await RecorrenciaAsync(equipe, PorEtiqueta(dono, "Ativa"));
        var pausada = await RecorrenciaAsync(equipe, PorEtiqueta(dono, "Pausada"));
        var encerrada = await RecorrenciaAsync(equipe, PorEtiqueta(dono, "Encerrada"));
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/recorrencias/{pausada}/pausa");
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/recorrencias/{encerrada}");
        var url = (await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/agenda/assinatura", new { discreta = false }))
            .GetProperty("url").GetString()!;

        var agenda = await AgendaAsync(equipe);
        var proximas = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/dashboard"))
            .GetProperty("tarefas").GetProperty("proximasRecorrentes").EnumerateArray().Select(r => r.GetProperty("recorrenciaId").GetGuid()).ToList();
        var (_, ics) = await BaixarAsync(url);

        DaRecorrencia(agenda, ativa).Should().NotBeEmpty();
        proximas.Should().Contain(ativa);
        ics.Should().Contain($"recorrencia-{ativa}-");
        foreach (var fora in new[] { pausada, encerrada })
        {
            DaRecorrencia(agenda, fora).Should().BeEmpty();
            proximas.Should().NotContain(fora);
            ics.Should().NotContain($"recorrencia-{fora}-");
        }
    }

    [Fact] // F18-58, F18-59: etiqueta sem nenhum cliente no alvo
    public async Task Agenda_PorEtiquetaSemClientesNoAlvo_ZeroClientesSemResponsavelENenhumEventoNoCalendario()
    {
        var equipe = await Equipe.CriarAsync(api);
        var dono = await UsuarioAsync(equipe);
        var inativo = await ClienteAsync(equipe, "Condomínio Desativado");
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{inativo}");
        await ClienteAsync(equipe, "Padaria", null, "padaria");
        var id = await RecorrenciaAsync(equipe, PorEtiqueta(dono));
        var url = (await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/agenda/assinatura", new { discreta = false }))
            .GetProperty("url").GetString()!;

        var itens = DaRecorrencia(await AgendaAsync(equipe), id);
        var doDono = DaRecorrencia(await AgendaAsync(equipe, $"?responsavelId={dono}"), id);
        var (_, ics) = await BaixarAsync(url);

        itens.Should().NotBeEmpty("a agenda ainda mostra a recorrência (D6); o aviso é do detalhe");
        itens.Should().OnlyContain(i => i.GetProperty("quantidadeClientes").GetInt32() == 0 && i.GetProperty("responsaveis").GetArrayLength() == 0);
        doDono.Should().BeEmpty("sem clientes, ninguém seria responsável");
        ics.Should().NotContain($"recorrencia-{id}-");
    }

    [Fact] // F18-17 sem mudança, ao lado da por etiqueta, na agenda, no calendário e no Panorama
    public async Task PorCliente_AoLadoDaPorEtiqueta_ContinuaComClienteEResponsavelDaRecorrencia()
    {
        var equipe = await Equipe.CriarAsync(api);
        var dono = await UsuarioAsync(equipe);
        var ana = await UsuarioAsync(equipe, await equipe.ComPapelAsync(Papel.NomeMembro));
        var azul = await ClienteAsync(equipe, "Condomínio Azul", ana);
        var porEtiqueta = await RecorrenciaAsync(equipe, PorEtiqueta(null, "Por etiqueta"));
        var porCliente = await RecorrenciaAsync(equipe, new
        {
            clienteId = azul,
            modelo = new { titulo = "Fechamento do Azul", responsavelId = dono, visivelCliente = false },
            regra = new { periodicidade = "SEMANAL", diaReferencia = 5, antecedenciaDias = 0, inicio = "2020-01-01" },
        });
        var url = (await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/agenda/assinatura", new { discreta = false }))
            .GetProperty("url").GetString()!;

        var agenda = await AgendaAsync(equipe);
        var filtrada = await AgendaAsync(equipe, $"?clienteId={azul}&responsavelId={dono}");
        var proximas = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/dashboard"))
            .GetProperty("tarefas").GetProperty("proximasRecorrentes").EnumerateArray().ToList();
        var (_, ics) = await BaixarAsync(url);

        var item = DaRecorrencia(agenda, porCliente)[0];
        item.GetProperty("cliente").GetProperty("nome").GetString().Should().Be("Condomínio Azul");
        item.GetProperty("responsavel").GetProperty("id").GetGuid().Should().Be(dono);
        item.GetProperty("etiqueta").ValueKind.Should().BeOneOf(JsonValueKind.Null, JsonValueKind.Undefined);
        item.GetProperty("quantidadeClientes").ValueKind.Should().BeOneOf(JsonValueKind.Null, JsonValueKind.Undefined);
        item.GetProperty("responsaveis").ValueKind.Should().BeOneOf(JsonValueKind.Null, JsonValueKind.Undefined);
        DaRecorrencia(filtrada, porCliente).Should().NotBeEmpty();
        DaRecorrencia(filtrada, porEtiqueta).Should().BeEmpty("o responsável do Azul é a Ana, não o dono");
        var doCliente = proximas.Single(r => r.GetProperty("recorrenciaId").GetGuid() == porCliente);
        doCliente.GetProperty("cliente").GetString().Should().Be("Condomínio Azul");
        doCliente.GetProperty("etiqueta").ValueKind.Should().Be(JsonValueKind.Null);
        ics.Should().Contain($"recorrencia-{porCliente}-").And.Contain("SUMMARY:Fechamento do Azul · Condomínio Azul (prevista)");
    }

    private static async Task<string> VersaoAsync(Equipe equipe, Guid cliente) =>
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/clientes/{cliente}")).GetProperty("versao").GetString()!;
}
