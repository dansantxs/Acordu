using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// F18e (design D5; contrato §10): criar, editar, pausar, retomar, encerrar e detalhar a recorrência por etiqueta pela API,
/// os erros de campo do alvo, a ordem das conferências (permissão → 404 → corpo → só leitura) e os casos obrigatórios
/// (403 do Leitor e do contato, 404 de outra empresa, 409 do If-Match, 422 do só leitura). Início em 2030: as datas não
/// dependem do relógio da fixture.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class RecorrenciasPorEtiquetaTests(ApiFixture api)
{
    private const string Erros = "https://acordu.app.br/erros/";
    private const string Rota = "/api/v1/recorrencias";
    private const string Condominio = "condomínio";

    private static object Modelo(Guid? responsavelId = null, string titulo = "Fechamento mensal") => new
    {
        titulo,
        responsavelId,
        estimativaMinutos = 240,
        visivelCliente = true,
        checklist = new[] { "Conciliar extratos", "Emitir guias" },
    };

    private static object Regra(int dia = 31) => new { periodicidade = "MENSAL", diaReferencia = dia, antecedenciaDias = 3, inicio = "2030-01-01" };

    private static object Nova(string? etiqueta = Condominio, string? tipoContrato = "MENSAL_FIXO", Guid? responsavelId = null) =>
        new { etiqueta, tipoContrato, modelo = Modelo(responsavelId), regra = Regra() };

    private static object Edicao(
        string? etiqueta = "condomínio comercial", string? tipoContrato = "BANCO_HORAS", int dia = 31, Guid? responsavelId = null,
        string titulo = "Fechamento do mês") =>
        new { etiqueta, tipoContrato, modelo = Modelo(responsavelId, titulo), regra = Regra(dia) };

    private static async Task<JsonElement> CriarAsync(Equipe equipe, object? corpo = null) =>
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, Rota, corpo ?? Nova());

    private static async Task<JsonElement> DetalheAsync(Equipe equipe, Guid id) =>
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}/{id}");

    private static async Task<JsonElement> ErroAsync(
        Equipe equipe, HttpStatusCode status, string tipo, HttpMethod metodo, string rota, object? corpo = null, string? ifMatch = null)
    {
        var problema = await equipe.EsperarAsync(status, metodo, rota, corpo, ifMatch: ifMatch);
        problema.GetProperty("type").GetString().Should().Be(Erros + tipo);
        return problema;
    }

    private static async Task CampoAsync(Equipe equipe, HttpMethod metodo, string rota, object corpo, string campo)
    {
        var problema = await ErroAsync(equipe, HttpStatusCode.BadRequest, "validacao", metodo, rota, corpo);
        problema.GetProperty("errors").TryGetProperty(campo, out _).Should().BeTrue("o erro vem em errors.{0}: {1}", campo, problema);
    }

    private async Task<int> RecorrenciasNaBaseAsync(Guid tenantId)
    {
        await using var db = api.DaEquipe(tenantId);
        return await db.Recorrencias.CountAsync();
    }

    private async Task<int> TarefasDaRecorrenciaAsync(Guid tenantId, Guid recorrenciaId)
    {
        await using var db = api.DaEquipe(tenantId);
        return await db.Tarefas.CountAsync(t => t.RecorrenciaId == recorrenciaId);
    }

    private async Task SituacaoAsync(Guid tenantId, string situacao)
    {
        var desde = api.Relogio.Agora.ToUniversalTime();
        await using var db = api.DaEquipe(tenantId);
        await db.Database.ExecuteSqlAsync(
            $"UPDATE tenants SET situacao = {situacao}, somente_leitura_desde = {desde} WHERE id = {tenantId}");
    }

    /// <summary>Etiqueta, título, status, próxima data e versão: o que nenhuma recusa pode mudar.</summary>
    private static string Estado(JsonElement r) => string.Join(
        '|', r.GetProperty("etiqueta").GetString(), r.GetProperty("tipoContrato").ToString(), r.GetProperty("modelo").GetProperty("titulo").GetString(),
        r.GetProperty("status").GetString(), r.GetProperty("proximaData").GetString(), r.GetProperty("versao").GetString());

    /// <summary>Rotas de gravação da recorrência <paramref name="id"/>, com um corpo válido.</summary>
    private static (HttpMethod Metodo, string Rota, object? Corpo)[] Gravacoes(Guid id) =>
    [
        (HttpMethod.Patch, $"{Rota}/{id}", Edicao()),
        (HttpMethod.Post, $"{Rota}/{id}/pausa", null),
        (HttpMethod.Post, $"{Rota}/{id}/retomada", null),
        (HttpMethod.Delete, $"{Rota}/{id}", null),
    ];

    [Fact] // F18-01
    public async Task Criar_PorEtiquetaComTipo_201AtivaSemClienteComEtiquetaTipoEProximaDataSemTarefas()
    {
        var equipe = await Equipe.CriarAsync(api);
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", new { nome = "Condomínio Azul", etiquetas = new[] { Condominio } });

        var criada = await CriarAsync(equipe);

        criada.GetProperty("tipoAlvo").GetString().Should().Be("ETIQUETA");
        criada.GetProperty("etiqueta").GetString().Should().Be(Condominio);
        criada.GetProperty("tipoContrato").GetString().Should().Be("MENSAL_FIXO");
        criada.GetProperty("clienteId").ValueKind.Should().Be(JsonValueKind.Null);
        criada.GetProperty("clienteNome").ValueKind.Should().Be(JsonValueKind.Null);
        criada.GetProperty("contratoId").ValueKind.Should().Be(JsonValueKind.Null);
        criada.GetProperty("status").GetString().Should().Be("ATIVA");
        criada.GetProperty("proximaData").GetString().Should().Be("2030-01-31");
        criada.GetProperty("modelo").GetProperty("titulo").GetString().Should().Be("Fechamento mensal");
        criada.GetProperty("versao").GetString().Should().NotBeNullOrEmpty();
        (await TarefasDaRecorrenciaAsync(equipe.TenantId, Cenarios.Id(criada))).Should().Be(0);
        var detalhe = await DetalheAsync(equipe, Cenarios.Id(criada));
        detalhe.GetProperty("etiqueta").GetString().Should().Be(Condominio);
        detalhe.GetProperty("tipoAlvo").GetString().Should().Be("ETIQUETA");
    }

    [Fact] // F18-01 ("sem contrato", pergunta 1) e pergunta 3 (etiqueta que nenhum cliente tem)
    public async Task Criar_PorEtiquetaSemTipoNemClienteComAEtiqueta_201SemContrato()
    {
        var equipe = await Equipe.CriarAsync(api);

        var criada = await CriarAsync(equipe, Nova("academia", tipoContrato: null));

        criada.GetProperty("etiqueta").GetString().Should().Be("academia");
        criada.GetProperty("tipoContrato").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact] // F18-17: o detalhe da por cliente ganha o tipo do alvo e continua com o cliente
    public async Task Criar_PorCliente_DetalheComTipoAlvoClienteSemEtiqueta()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);

        var criada = await CriarAsync(equipe, new { clienteId = cliente, modelo = Modelo(), regra = Regra() });

        criada.GetProperty("tipoAlvo").GetString().Should().Be("CLIENTE");
        criada.GetProperty("clienteId").GetGuid().Should().Be(cliente);
        criada.GetProperty("clienteNome").GetString().Should().Be("Padaria Bom Grão");
        criada.GetProperty("etiqueta").ValueKind.Should().Be(JsonValueKind.Null);
        criada.GetProperty("tipoContrato").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact] // F18-02
    public async Task Criar_ClienteEEtiquetaJuntosOuNenhum_400NoAlvoENadaGravado()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);

        await CampoAsync(equipe, HttpMethod.Post, Rota, new { clienteId = cliente, etiqueta = Condominio, modelo = Modelo(), regra = Regra() }, "alvo");
        await CampoAsync(equipe, HttpMethod.Post, Rota, new { modelo = Modelo(), regra = Regra() }, "alvo");

        (await RecorrenciasNaBaseAsync(equipe.TenantId)).Should().Be(0);
    }

    [Fact] // F18-03
    public async Task CriarEEditar_EtiquetaVaziaSoEspacosOuAcimaDe30_400NaEtiquetaENadaMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var criada = await CriarAsync(equipe);
        var antes = Estado(criada);
        string[] invalidas = ["", "    ", new string('c', 31)];

        foreach (var etiqueta in invalidas)
        {
            await CampoAsync(equipe, HttpMethod.Post, Rota, Nova(etiqueta), "etiqueta");
            await CampoAsync(equipe, HttpMethod.Patch, $"{Rota}/{Cenarios.Id(criada)}", Edicao(etiqueta), "etiqueta");
        }

        (await RecorrenciasNaBaseAsync(equipe.TenantId)).Should().Be(1);
        Estado(await DetalheAsync(equipe, Cenarios.Id(criada))).Should().Be(antes);
    }

    [Fact] // F18-04
    public async Task CriarEEditar_EtiquetaComEspacosNasPontasERepetidos_GravadaAparadaComEspacosSimples()
    {
        var equipe = await Equipe.CriarAsync(api);

        var criada = await CriarAsync(equipe, Nova("  condomínio    residencial "));
        var editada = await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Patch, $"{Rota}/{Cenarios.Id(criada)}", Edicao("   sala  comercial  "));

        criada.GetProperty("etiqueta").GetString().Should().Be("condomínio residencial");
        editada.GetProperty("etiqueta").GetString().Should().Be("sala comercial");
    }

    [Fact] // F18-06
    public async Task Criar_PorEtiquetaComContratoId_400NoContratoENadaGravado()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var contrato = await Cenarios.ContratoAsync(equipe, cliente);

        await CampoAsync(
            equipe, HttpMethod.Post, Rota,
            new { etiqueta = Condominio, contratoId = contrato, modelo = Modelo(), regra = Regra() }, "contratoId");

        (await RecorrenciasNaBaseAsync(equipe.TenantId)).Should().Be(0);
    }

    [Fact] // F18-07
    public async Task Criar_TipoDeContratoQueNaoExiste_400NoTipoENadaGravado()
    {
        var equipe = await Equipe.CriarAsync(api);

        await CampoAsync(equipe, HttpMethod.Post, Rota, Nova(tipoContrato: "MENSAL"), "tipoContrato");
        await CampoAsync(equipe, HttpMethod.Post, Rota, Nova(tipoContrato: "PACOTE_ANUAL"), "tipoContrato");

        (await RecorrenciasNaBaseAsync(equipe.TenantId)).Should().Be(0);
    }

    [Fact] // F18-08
    public async Task CriarEEditar_ResponsavelForaDaEquipe_400NoResponsavel()
    {
        var equipe = await Equipe.CriarAsync(api);
        var criada = await CriarAsync(equipe);
        var antes = Estado(criada);

        await CampoAsync(equipe, HttpMethod.Post, Rota, Nova(responsavelId: Guid.NewGuid()), "modelo.responsavelId");
        await CampoAsync(
            equipe, HttpMethod.Patch, $"{Rota}/{Cenarios.Id(criada)}", Edicao(responsavelId: Guid.NewGuid()), "modelo.responsavelId");

        (await RecorrenciasNaBaseAsync(equipe.TenantId)).Should().Be(1);
        Estado(await DetalheAsync(equipe, Cenarios.Id(criada))).Should().Be(antes);
    }

    [Fact] // F18-09
    public async Task Editar_AtivaEPausada_TrocaEtiquetaModeloRegraETipoSemMudarAsTarefasGeradas()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", new { nome = "Condomínio Azul", etiquetas = new[] { Condominio } });
        var criada = await CriarAsync(equipe);
        var id = Cenarios.Id(criada);
        Guid gerada;
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            var recorrencia = await db.Recorrencias.SingleAsync(r => r.Id == id);
            var tarefa = Tarefa.CriarDeRecorrencia(Guid.NewGuid(), recorrencia, new DateOnly(2030, 1, 31), Cenarios.Id(cliente), null);
            db.Add(tarefa);
            await db.SaveChangesAsync();
            gerada = tarefa.Id;
        }

        var regraIgual = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Patch, $"{Rota}/{id}", Edicao());
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"{Rota}/{id}/pausa");
        var pausada = await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Patch, $"{Rota}/{id}", Edicao("prédio", tipoContrato: null, dia: 10, titulo: "Vistoria"));

        regraIgual.GetProperty("etiqueta").GetString().Should().Be("condomínio comercial");
        regraIgual.GetProperty("tipoContrato").GetString().Should().Be("BANCO_HORAS");
        regraIgual.GetProperty("modelo").GetProperty("titulo").GetString().Should().Be("Fechamento do mês");
        regraIgual.GetProperty("proximaData").GetString().Should().Be("2030-01-31", "regra igual não recalcula");
        pausada.GetProperty("status").GetString().Should().Be("PAUSADA");
        pausada.GetProperty("etiqueta").GetString().Should().Be("prédio");
        pausada.GetProperty("tipoContrato").ValueKind.Should().Be(JsonValueKind.Null);
        pausada.GetProperty("modelo").GetProperty("titulo").GetString().Should().Be("Vistoria");
        pausada.GetProperty("regra").GetProperty("diaReferencia").GetInt32().Should().Be(10);
        pausada.GetProperty("proximaData").GetString().Should().Be("2030-01-10", "regra diferente recalcula");
        var tarefaDepois = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/tarefas/{gerada}");
        tarefaDepois.GetProperty("titulo").GetString().Should().Be("Fechamento mensal");
        tarefaDepois.GetProperty("prazo").GetString().Should().Be("2030-01-31");
    }

    [Fact] // F18-10
    public async Task Editar_TrocarOTipoDoAlvo_400NoAlvoENadaMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var porEtiqueta = await CriarAsync(equipe);
        var porCliente = await CriarAsync(equipe, new { clienteId = cliente, modelo = Modelo(), regra = Regra() });

        await CampoAsync(
            equipe, HttpMethod.Patch, $"{Rota}/{Cenarios.Id(porEtiqueta)}",
            new { clienteId = cliente, modelo = Modelo(), regra = Regra() }, "alvo");
        await CampoAsync(
            equipe, HttpMethod.Patch, $"{Rota}/{Cenarios.Id(porCliente)}",
            new { etiqueta = Condominio, modelo = Modelo(), regra = Regra() }, "alvo");

        var etiquetaDepois = await DetalheAsync(equipe, Cenarios.Id(porEtiqueta));
        var clienteDepois = await DetalheAsync(equipe, Cenarios.Id(porCliente));
        Estado(etiquetaDepois).Should().Be(Estado(porEtiqueta));
        etiquetaDepois.GetProperty("clienteId").ValueKind.Should().Be(JsonValueKind.Null);
        clienteDepois.GetProperty("versao").GetString().Should().Be(porCliente.GetProperty("versao").GetString());
        clienteDepois.GetProperty("clienteId").GetGuid().Should().Be(cliente);
        clienteDepois.GetProperty("etiqueta").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact] // F18-11
    public async Task Editar_PorEtiquetaEncerrada_422TransicaoInvalidaENadaMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var id = Cenarios.Id(await CriarAsync(equipe));
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"{Rota}/{id}");
        var encerrada = await DetalheAsync(equipe, id);

        await ErroAsync(equipe, HttpStatusCode.UnprocessableEntity, "transicao-invalida", HttpMethod.Patch, $"{Rota}/{id}", Edicao());

        encerrada.GetProperty("status").GetString().Should().Be("ENCERRADA");
        Estado(await DetalheAsync(equipe, id)).Should().Be(Estado(encerrada));
    }

    [Fact] // F18-12
    public async Task EditarPausarRetomarEncerrar_IfMatchVelho_409ENadaMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var criada = await CriarAsync(equipe);
        var id = Cenarios.Id(criada);
        var velha = criada.GetProperty("versao").GetString();
        var ativa = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Patch, $"{Rota}/{id}", Edicao(), ifMatch: velha);

        // ATIVA: editar, pausar e encerrar com a versão velha (cada ação válida no estado, só a versão diverge).
        await ErroAsync(equipe, HttpStatusCode.Conflict, "conflito-versao", HttpMethod.Patch, $"{Rota}/{id}", Edicao("prédio"), velha);
        await ErroAsync(equipe, HttpStatusCode.Conflict, "conflito-versao", HttpMethod.Post, $"{Rota}/{id}/pausa", ifMatch: velha);
        await ErroAsync(equipe, HttpStatusCode.Conflict, "conflito-versao", HttpMethod.Delete, $"{Rota}/{id}", ifMatch: velha);
        Estado(await DetalheAsync(equipe, id)).Should().Be(Estado(ativa));

        // PAUSADA: retomar com a versão de antes da pausa.
        var pausada = await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Post, $"{Rota}/{id}/pausa", ifMatch: ativa.GetProperty("versao").GetString());
        await ErroAsync(
            equipe, HttpStatusCode.Conflict, "conflito-versao", HttpMethod.Post, $"{Rota}/{id}/retomada",
            ifMatch: ativa.GetProperty("versao").GetString());

        Estado(await DetalheAsync(equipe, id)).Should().Be(Estado(pausada));
        pausada.GetProperty("status").GetString().Should().Be("PAUSADA");
    }

    [Fact] // F18-07 (formato do tipo) e F18-01: o tipo vem como texto da API, sem diferenciar maiúsculas
    public async Task Criar_TipoDeContratoVazioOuNumero_400EMinusculaAceita()
    {
        var equipe = await Equipe.CriarAsync(api);

        await CampoAsync(equipe, HttpMethod.Post, Rota, Nova(tipoContrato: ""), "tipoContrato");
        // Número no lugar do texto: o binding do corpo recusa (400) antes do comando, sem erro por campo.
        await equipe.EsperarAsync(
            HttpStatusCode.BadRequest, HttpMethod.Post, Rota, new { etiqueta = Condominio, tipoContrato = 1, modelo = Modelo(), regra = Regra() });
        (await RecorrenciasNaBaseAsync(equipe.TenantId)).Should().Be(0);

        var criada = await CriarAsync(equipe, Nova(tipoContrato: "banco_horas"));
        criada.GetProperty("tipoContrato").GetString().Should().Be("BANCO_HORAS");
    }

    [Fact] // D5: campo do outro alvo nunca chega ao domínio; F18-17: por cliente segue como antes
    public async Task CriarEEditar_CampoDoOutroAlvo_400NoCampoENadaMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var contrato = await Cenarios.ContratoAsync(equipe, cliente);
        var porEtiqueta = await CriarAsync(equipe);
        var porCliente = await CriarAsync(equipe, new { clienteId = cliente, contratoId = contrato, modelo = Modelo(), regra = Regra() });
        var idEtiqueta = Cenarios.Id(porEtiqueta);
        var idCliente = Cenarios.Id(porCliente);

        await CampoAsync(
            equipe, HttpMethod.Post, Rota, new { clienteId = cliente, tipoContrato = "MENSAL_FIXO", modelo = Modelo(), regra = Regra() },
            "tipoContrato");
        await CampoAsync(
            equipe, HttpMethod.Patch, $"{Rota}/{idEtiqueta}",
            new { etiqueta = Condominio, contratoId = contrato, modelo = Modelo(), regra = Regra() }, "contratoId");
        await CampoAsync(
            equipe, HttpMethod.Patch, $"{Rota}/{idCliente}",
            new { contratoId = contrato, tipoContrato = "MENSAL_FIXO", modelo = Modelo(), regra = Regra() }, "tipoContrato");

        (await RecorrenciasNaBaseAsync(equipe.TenantId)).Should().Be(2);
        Estado(await DetalheAsync(equipe, idEtiqueta)).Should().Be(Estado(porEtiqueta));
        (await DetalheAsync(equipe, idCliente)).GetProperty("versao").GetString().Should().Be(porCliente.GetProperty("versao").GetString());
    }

    [Fact] // F18-17: edição da por cliente com o corpo antigo; clienteId no PATCH continua ignorado; detalhe com tipoAlvo CLIENTE
    public async Task Editar_PorClienteComClienteIdNoCorpo_IgnoraOClienteEDetalheContinuaPorCliente()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var outro = await Cenarios.ClienteAsync(equipe, "Outro cliente");
        var contrato = await Cenarios.ContratoAsync(equipe, cliente);
        var criada = await CriarAsync(equipe, new { clienteId = cliente, modelo = Modelo(), regra = Regra() });
        var id = Cenarios.Id(criada);

        var editada = await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Patch, $"{Rota}/{id}",
            new { clienteId = outro, contratoId = contrato, modelo = Modelo(titulo: "Novo título"), regra = Regra() });
        var detalhe = await DetalheAsync(equipe, id);

        foreach (var r in new[] { editada, detalhe })
        {
            r.GetProperty("tipoAlvo").GetString().Should().Be("CLIENTE");
            r.GetProperty("clienteId").GetGuid().Should().Be(cliente);
            r.GetProperty("contratoId").GetGuid().Should().Be(contrato);
            r.GetProperty("etiqueta").ValueKind.Should().Be(JsonValueKind.Null);
            r.GetProperty("tipoContrato").ValueKind.Should().Be(JsonValueKind.Null);
            r.GetProperty("modelo").GetProperty("titulo").GetString().Should().Be("Novo título");
        }
    }

    [Fact] // F18-13
    public async Task Gravacoes_Leitor_403ENadaMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var criada = await CriarAsync(equipe);
        var id = Cenarios.Id(criada);
        var leitor = await equipe.ComPapelAsync(Papel.NomeLeitor);

        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}/{id}", token: leitor);
        // Corpo inválido: o 403 vem antes da validação.
        await equipe.EsperarAsync(HttpStatusCode.Forbidden, HttpMethod.Post, Rota, Nova(""), token: leitor);
        await equipe.EsperarAsync(HttpStatusCode.Forbidden, HttpMethod.Post, Rota, Nova(), token: leitor);
        await equipe.EsperarAsync(HttpStatusCode.Forbidden, HttpMethod.Patch, $"{Rota}/{id}", Edicao(""), token: leitor);
        foreach (var (metodo, rota, corpo) in Gravacoes(id))
            await equipe.EsperarAsync(HttpStatusCode.Forbidden, metodo, rota, corpo, token: leitor);

        (await RecorrenciasNaBaseAsync(equipe.TenantId)).Should().Be(1);
        Estado(await DetalheAsync(equipe, id)).Should().Be(Estado(criada));
    }

    [Fact] // F18-14
    public async Task TodasAsRotas_ContatoDoPortalContaOuLink_403()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", new { nome = "Condomínio Azul", etiquetas = new[] { Condominio } });
        var clienteId = Cenarios.Id(cliente);
        var criada = await CriarAsync(equipe);
        var id = Cenarios.Id(criada);
        var conta = (await ContatosDoPortal.CriarAsync(api, equipe, clienteId)).Token;
        var link = await SessaoDeLinkAsync(equipe, clienteId);
        (HttpMethod Metodo, string Rota, object? Corpo)[] rotas =
        [
            (HttpMethod.Get, Rota, null),
            (HttpMethod.Get, $"{Rota}/{id}", null),
            (HttpMethod.Get, $"{Rota}/{id}/previa", null),
            (HttpMethod.Post, $"{Rota}/previa", new { regra = Regra() }),
            // Leituras do F18f (design §3, nota do F18-14).
            (HttpMethod.Get, $"{Rota}/{id}/clientes", null),
            (HttpMethod.Get, $"{Rota}/alvo?etiqueta={Uri.EscapeDataString(Condominio)}", null),
            (HttpMethod.Get, $"{Rota}/{id}/tarefas", null),
            (HttpMethod.Post, Rota, Nova()),
            .. Gravacoes(id),
        ];

        foreach (var token in new[] { conta, link })
        {
            foreach (var (metodo, rota, corpo) in rotas)
                await equipe.EsperarAsync(HttpStatusCode.Forbidden, metodo, rota, corpo, token: token);
        }

        (await RecorrenciasNaBaseAsync(equipe.TenantId)).Should().Be(1);
        Estado(await DetalheAsync(equipe, id)).Should().Be(Estado(criada));
    }

    [Fact] // F18-15
    public async Task DetalharGravarEPrevia_OutraEmpresaOuIdQueNaoExiste_404IgualENadaMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        var criada = await CriarAsync(equipe);
        var id = Cenarios.Id(criada);
        var versao = criada.GetProperty("versao").GetString();

        foreach (var alvo in new[] { id, Guid.NewGuid() })
        {
            var quem = alvo == id ? outra : equipe;
            await ErroAsync(quem, HttpStatusCode.NotFound, "nao-encontrado", HttpMethod.Get, $"{Rota}/{alvo}");
            await ErroAsync(quem, HttpStatusCode.NotFound, "nao-encontrado", HttpMethod.Get, $"{Rota}/{alvo}/previa");
            // Corpo inválido e If-Match: o 404 vem antes dos dois.
            await ErroAsync(quem, HttpStatusCode.NotFound, "nao-encontrado", HttpMethod.Patch, $"{Rota}/{alvo}", Edicao(""), versao);
            foreach (var (metodo, rota, corpo) in Gravacoes(alvo))
                await ErroAsync(quem, HttpStatusCode.NotFound, "nao-encontrado", metodo, rota, corpo, versao);
        }

        (await RecorrenciasNaBaseAsync(outra.TenantId)).Should().Be(0);
        Estado(await DetalheAsync(equipe, id)).Should().Be(Estado(criada));
    }

    [Fact] // F18-16
    public async Task Gravacoes_EmpresaSoLeitura_422DepoisDaPermissaoDo404EDoCorpoENadaMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var ativa = await CriarAsync(equipe);
        var id = Cenarios.Id(ativa);
        var pausadaId = Cenarios.Id(await CriarAsync(equipe, Nova("prédio")));
        var pausada = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"{Rota}/{pausadaId}/pausa");
        var leitor = await equipe.ComPapelAsync(Papel.NomeLeitor);
        await SituacaoAsync(equipe.TenantId, "VENCIDA");
        try
        {
            // Permissão, 404 e corpo vêm antes do só leitura.
            await equipe.EsperarAsync(HttpStatusCode.Forbidden, HttpMethod.Post, Rota, Nova(), token: leitor);
            await equipe.EsperarAsync(HttpStatusCode.Forbidden, HttpMethod.Post, $"{Rota}/{id}/pausa", token: leitor);
            await ErroAsync(equipe, HttpStatusCode.NotFound, "nao-encontrado", HttpMethod.Post, $"{Rota}/{Guid.NewGuid()}/pausa");
            await ErroAsync(equipe, HttpStatusCode.NotFound, "nao-encontrado", HttpMethod.Patch, $"{Rota}/{Guid.NewGuid()}", Edicao());
            await CampoAsync(equipe, HttpMethod.Post, Rota, Nova(""), "etiqueta");
            await CampoAsync(equipe, HttpMethod.Patch, $"{Rota}/{id}", Edicao(""), "etiqueta");

            // Cada ação válida no estado da recorrência: só o só leitura recusa.
            await ErroAsync(equipe, HttpStatusCode.UnprocessableEntity, "empresa-somente-leitura", HttpMethod.Post, Rota, Nova());
            await ErroAsync(equipe, HttpStatusCode.UnprocessableEntity, "empresa-somente-leitura", HttpMethod.Patch, $"{Rota}/{id}", Edicao());
            await ErroAsync(equipe, HttpStatusCode.UnprocessableEntity, "empresa-somente-leitura", HttpMethod.Post, $"{Rota}/{id}/pausa");
            await ErroAsync(equipe, HttpStatusCode.UnprocessableEntity, "empresa-somente-leitura", HttpMethod.Delete, $"{Rota}/{id}");
            await ErroAsync(
                equipe, HttpStatusCode.UnprocessableEntity, "empresa-somente-leitura", HttpMethod.Post, $"{Rota}/{pausadaId}/retomada");

            (await RecorrenciasNaBaseAsync(equipe.TenantId)).Should().Be(2);
            Estado(await DetalheAsync(equipe, id)).Should().Be(Estado(ativa));
            Estado(await DetalheAsync(equipe, pausadaId)).Should().Be(Estado(pausada));
        }
        finally
        {
            await SituacaoAsync(equipe.TenantId, "ATIVA");
        }
    }

    /// <summary>Sessão de link do portal (por uma solicitação do cliente), como no F18d.</summary>
    private async Task<string> SessaoDeLinkAsync(Equipe equipe, Guid cliente)
    {
        var solicitacao = await Cenarios.SolicitacaoAsync(equipe, cliente);
        var contato = Cenarios.Id(await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos",
            new { nome = "Contato do link", email = $"link-{Guid.NewGuid():N}@bomgrao.com.br" }));
        var emitido = await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/acessos-portal", new { contatoId = contato });
        using var http = api.NovoHttp();
        using var troca = await http.PostAsJsonAsync(
            new Uri("/api/v1/auth/portal/link", UriKind.Relative),
            new { token = Regex.Match(emitido.GetProperty("link").GetString()!, "/portal/l/([A-Za-z0-9_-]{43})$").Groups[1].Value });
        troca.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await troca.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
    }
}
