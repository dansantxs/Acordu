using System.Net;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Domain.Acesso;
using Acordu.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// F18f (design D5; contrato §10; read side §8f): as leituras da recorrência por etiqueta pela API: clientes no alvo
/// (<c>GET /recorrencias/{id}/clientes</c>), prévia do alvo (<c>GET /recorrencias/alvo</c>), histórico das ocorrências
/// (<c>GET /recorrencias/{id}/tarefas</c>), a quantidade no detalhe e na lista e o filtro da lista por cliente, com os casos
/// obrigatórios (403 sem a permissão, 404 de outra empresa e de id inexistente, 400 no campo, isolamento por tenant e o
/// só leitura, que não barra leitura). "Hoje" é 06/10/2026 (relógio da fixture); a regra começa em 2030.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class LeiturasRecorrenciaPorEtiquetaTests(ApiFixture api)
{
    private const string Erros = "https://acordu.app.br/erros/";
    private const string Rota = "/api/v1/recorrencias";
    private const string Condominio = "condomínio";

    private static object Nova(string etiqueta = Condominio, string? tipoContrato = "MENSAL_FIXO", Guid? responsavelId = null) => new
    {
        etiqueta,
        tipoContrato,
        modelo = new { titulo = "Fechamento mensal", responsavelId, visivelCliente = true },
        regra = new { periodicidade = "MENSAL", diaReferencia = 31, antecedenciaDias = 3, inicio = "2030-01-01" },
    };

    private static async Task<Guid> RecorrenciaAsync(Equipe equipe, object? corpo = null) =>
        Cenarios.Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, Rota, corpo ?? Nova()));

    private static async Task<Guid> ClienteAsync(Equipe equipe, string nome, Guid? responsavelId = null, params string[] etiquetas) =>
        Cenarios.Id(await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes",
            new { nome, responsavelId, etiquetas = etiquetas.Length == 0 ? [Condominio] : etiquetas }));

    private static async Task<Guid> ContratoAsync(Equipe equipe, Guid cliente, string tipo = "MENSAL_FIXO") =>
        Cenarios.Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/contratos", new
        {
            clienteId = cliente, tipo, inicio = "2026-09-01", fim = "2027-08-31", franquiaMinutos = 1200, sla = Cenarios.Sla(),
        }));

    private static async Task<Guid> UsuarioAsync(Equipe equipe, string? token = null) =>
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu", token: token)).GetProperty("usuarioId").GetGuid();

    private static async Task<string> PapelAsync(Equipe equipe, string nome, params string[] permissoes)
    {
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/papeis", new { nome, permissoes });
        return await equipe.ComPapelAsync(nome);
    }

    private static async Task<JsonElement> ClientesNoAlvoAsync(Equipe equipe, Guid id, string? token = null) =>
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}/{id}/clientes", token: token);

    private static async Task<JsonElement> PreviaAsync(Equipe equipe, string consulta, string? token = null) =>
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}/alvo?{consulta}", token: token);

    private static async Task ErroAsync(Equipe equipe, HttpStatusCode status, string tipo, string rota, string? token = null)
    {
        var problema = await equipe.EsperarAsync(status, HttpMethod.Get, rota, token: token);
        problema.GetProperty("type").GetString().Should().Be(Erros + tipo);
    }

    private static async Task CampoAsync(Equipe equipe, string rota, string campo)
    {
        var problema = await equipe.EsperarAsync(HttpStatusCode.BadRequest, HttpMethod.Get, rota);
        problema.GetProperty("type").GetString().Should().Be(Erros + "validacao");
        problema.GetProperty("errors").TryGetProperty(campo, out _).Should().BeTrue("o erro vem em errors.{0}: {1}", campo, problema);
    }

    private static List<string> Nomes(JsonElement alvo) =>
        [.. alvo.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("cliente").GetProperty("nome").GetString()!)];

    private static JsonElement Item(JsonElement alvo, string nome) =>
        alvo.GetProperty("itens").EnumerateArray().Single(i => i.GetProperty("cliente").GetProperty("nome").GetString() == nome);

    private async Task<int> RecorrenciasNaBaseAsync(Guid tenantId)
    {
        await using var db = api.DaEquipe(tenantId);
        return await db.Recorrencias.CountAsync();
    }

    /// <summary>Tarefa da ocorrência semeada pelo domínio, como o agendador a criaria.</summary>
    private async Task<Guid> TarefaGeradaAsync(Guid tenantId, Guid recorrenciaId, DateOnly data, Guid clienteId)
    {
        await using var db = api.DaEquipe(tenantId);
        var recorrencia = await db.Recorrencias.SingleAsync(r => r.Id == recorrenciaId);
        var tarefa = Tarefa.CriarDeRecorrencia(Guid.NewGuid(), recorrencia, data, clienteId, null);
        db.Add(tarefa);
        await db.SaveChangesAsync();
        return tarefa.Id;
    }

    [Fact] // F18-05
    public async Task Criar_EtiquetaQueNenhumClienteAtivoTem_DetalheEClientesNoAlvoComZero()
    {
        var equipe = await Equipe.CriarAsync(api);
        var inativo = await ClienteAsync(equipe, "Academia Fechada", null, "academia");
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{inativo}");

        var criada = await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, Rota, Nova("academia"));

        criada.GetProperty("quantidadeClientes").GetInt32().Should().Be(0);
        var id = Cenarios.Id(criada);
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}/{id}")).GetProperty("quantidadeClientes").GetInt32().Should().Be(0);
        var alvo = await ClientesNoAlvoAsync(equipe, id);
        alvo.GetProperty("quantidade").GetInt32().Should().Be(0);
        alvo.GetProperty("itens").GetArrayLength().Should().Be(0);
    }

    [Fact] // F18-18, F18-19, F18-20, F18-21
    public async Task ClientesNoAlvo_AtivosComAGrafiaExata_PeloNomeComContratoResponsavelEQuantidade()
    {
        var equipe = await Equipe.CriarAsync(api);
        var dono = await UsuarioAsync(equipe);
        var azul = await ClienteAsync(equipe, "Condomínio Azul", dono);
        var bela = await ClienteAsync(equipe, "Condomínio Bela Vista");
        await ClienteAsync(equipe, "Condomínio Central");
        var inativo = await ClienteAsync(equipe, "Condomínio Desativado");
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{inativo}");
        await ClienteAsync(equipe, "Condomínio Maiúsculo", null, "Condomínio");
        var contratoAzul = await ContratoAsync(equipe, azul);
        await ContratoAsync(equipe, bela, "BANCO_HORAS");
        var id = await RecorrenciaAsync(equipe);

        var alvo = await ClientesNoAlvoAsync(equipe, id);

        alvo.GetProperty("quantidade").GetInt32().Should().Be(3, "o inativo e a outra grafia não contam");
        Nomes(alvo).Should().Equal("Condomínio Azul", "Condomínio Bela Vista", "Condomínio Central");
        var itemAzul = Item(alvo, "Condomínio Azul");
        itemAzul.GetProperty("cliente").GetProperty("id").GetGuid().Should().Be(azul);
        itemAzul.GetProperty("temContrato").GetBoolean().Should().BeTrue();
        var contrato = itemAzul.GetProperty("contrato");
        contrato.GetProperty("id").GetGuid().Should().Be(contratoAzul);
        contrato.GetProperty("tipo").GetString().Should().Be("MENSAL_FIXO");
        contrato.GetProperty("inicio").GetString().Should().Be("2026-09-01");
        contrato.GetProperty("fim").GetString().Should().Be("2027-08-31");
        itemAzul.GetProperty("responsavel").GetProperty("id").GetGuid().Should().Be(dono);
        itemAzul.GetProperty("responsavel").GetProperty("nome").GetString().Should().Be("Pessoa da equipe");
        var itemBela = Item(alvo, "Condomínio Bela Vista");
        itemBela.GetProperty("temContrato").GetBoolean().Should().BeFalse("o contrato dela é de outro tipo: horas avulsas");
        itemBela.GetProperty("contrato").ValueKind.Should().Be(JsonValueKind.Null);
        itemBela.GetProperty("responsavel").ValueKind.Should().Be(JsonValueKind.Null, "sem responsável do cliente nem da recorrência");
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}/{id}")).GetProperty("quantidadeClientes").GetInt32().Should().Be(3);
    }

    [Fact] // F18-18 (pergunta 2): sem o responsável do cliente, o da recorrência
    public async Task ClientesNoAlvo_SemResponsavelDoCliente_ODaRecorrencia()
    {
        var equipe = await Equipe.CriarAsync(api);
        var dono = await UsuarioAsync(equipe);
        await ClienteAsync(equipe, "Condomínio Azul");
        var id = await RecorrenciaAsync(equipe, Nova(responsavelId: dono));

        var alvo = await ClientesNoAlvoAsync(equipe, id);

        alvo.GetProperty("itens")[0].GetProperty("responsavel").GetProperty("id").GetGuid().Should().Be(dono);
    }

    [Fact] // D5: na por cliente, o cliente dela com o contrato escolhido nela
    public async Task ClientesNoAlvo_PorCliente_OClienteComOContratoDela()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var contrato = await Cenarios.ContratoAsync(equipe, cliente);
        var id = Cenarios.Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, Rota, new
        {
            clienteId = cliente, contratoId = contrato,
            modelo = new { titulo = "Fechamento mensal", visivelCliente = true },
            regra = new { periodicidade = "MENSAL", diaReferencia = 31, antecedenciaDias = 3, inicio = "2030-01-01" },
        }));

        var alvo = await ClientesNoAlvoAsync(equipe, id);

        alvo.GetProperty("quantidade").GetInt32().Should().Be(1);
        alvo.GetProperty("itens")[0].GetProperty("cliente").GetProperty("id").GetGuid().Should().Be(cliente);
        alvo.GetProperty("itens")[0].GetProperty("contrato").GetProperty("id").GetGuid().Should().Be(contrato);
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}/{id}")).GetProperty("quantidadeClientes").ValueKind
            .Should().Be(JsonValueKind.Null, "a quantidade é só da por etiqueta");
    }

    [Fact] // F18-22, F18-73 (RNF-SEG-01): o cliente de outra empresa com a mesma etiqueta nunca aparece nem conta
    public async Task ClientesNoAlvoEPrevia_ClienteDeOutraEmpresaComAMesmaEtiqueta_NuncaAparece()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        await ClienteAsync(outra, "Condomínio de Fora");
        await ClienteAsync(equipe, "Condomínio Azul");
        var id = await RecorrenciaAsync(equipe);

        var alvo = await ClientesNoAlvoAsync(equipe, id);
        var previa = await PreviaAsync(equipe, $"etiqueta={Uri.EscapeDataString(Condominio)}");

        foreach (var resposta in new[] { alvo, previa })
        {
            resposta.GetProperty("quantidade").GetInt32().Should().Be(1);
            Nomes(resposta).Should().Equal("Condomínio Azul");
        }

        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}/{id}")).GetProperty("quantidadeClientes").GetInt32().Should().Be(1);
    }

    [Fact] // F18-23
    public async Task ClientesNoAlvo_SemClienteVer_RecebeOsNomes()
    {
        var equipe = await Equipe.CriarAsync(api);
        await ClienteAsync(equipe, "Condomínio Azul");
        var id = await RecorrenciaAsync(equipe);
        var semCliente = await PapelAsync(equipe, "Agenda", Permissoes.RecorrenciaVer);

        var alvo = await ClientesNoAlvoAsync(equipe, id, semCliente);

        Nomes(alvo).Should().Equal("Condomínio Azul");
        await equipe.EsperarAsync(HttpStatusCode.Forbidden, HttpMethod.Get, "/api/v1/clientes", token: semCliente);
    }

    [Fact] // F18-24, F18-74
    public async Task ClientesNoAlvoEPrevia_SemRecorrenciaVer_403()
    {
        var equipe = await Equipe.CriarAsync(api);
        var id = await RecorrenciaAsync(equipe);
        var semRecorrencia = await PapelAsync(equipe, "Tarefas", Permissoes.TarefaVer, Permissoes.ContratoVer, Permissoes.ClienteVer);

        await ErroAsync(equipe, HttpStatusCode.Forbidden, "sem-permissao", $"{Rota}/{id}/clientes", semRecorrencia);
        await ErroAsync(equipe, HttpStatusCode.Forbidden, "sem-permissao", $"{Rota}/alvo?etiqueta=x", semRecorrencia);
        // A permissão vem antes dos parâmetros.
        await ErroAsync(equipe, HttpStatusCode.Forbidden, "sem-permissao", $"{Rota}/alvo?etiqueta=&tipoContrato=X", semRecorrencia);
    }

    [Fact] // F18-75
    public async Task ClientesNoAlvoEPrevia_SemContratoVer_TemContratoSemOContrato()
    {
        var equipe = await Equipe.CriarAsync(api);
        var azul = await ClienteAsync(equipe, "Condomínio Azul");
        await ClienteAsync(equipe, "Condomínio Bela Vista");
        await ContratoAsync(equipe, azul);
        var id = await RecorrenciaAsync(equipe);
        var semContrato = await PapelAsync(equipe, "Recorrências", Permissoes.RecorrenciaVer);

        var alvo = await ClientesNoAlvoAsync(equipe, id, semContrato);
        var previa = await PreviaAsync(equipe, $"etiqueta={Uri.EscapeDataString(Condominio)}&tipoContrato=MENSAL_FIXO", semContrato);

        foreach (var resposta in new[] { alvo, previa })
        {
            Item(resposta, "Condomínio Azul").GetProperty("temContrato").GetBoolean().Should().BeTrue();
            Item(resposta, "Condomínio Azul").GetProperty("contrato").ValueKind.Should().Be(JsonValueKind.Null, "sem contrato.ver");
            Item(resposta, "Condomínio Bela Vista").GetProperty("temContrato").GetBoolean().Should().BeFalse("horas avulsas");
        }

        Item(await ClientesNoAlvoAsync(equipe, id), "Condomínio Azul").GetProperty("contrato").ValueKind
            .Should().Be(JsonValueKind.Object, "o Dono tem contrato.ver");
    }

    [Fact] // F18-71
    public async Task Previa_EtiquetaNaoSalva_ClientesComContratoResponsavelEQuantidadeSemGravar()
    {
        var equipe = await Equipe.CriarAsync(api);
        var dono = await UsuarioAsync(equipe);
        var azul = await ClienteAsync(equipe, "Condomínio Azul");
        await ClienteAsync(equipe, "Condomínio Bela Vista");
        var contrato = await ContratoAsync(equipe, azul, "BANCO_HORAS");

        var previa = await PreviaAsync(
            equipe, $"etiqueta={Uri.EscapeDataString("  condomínio ")}&tipoContrato=BANCO_HORAS&responsavelId={dono}");

        previa.GetProperty("quantidade").GetInt32().Should().Be(2);
        Nomes(previa).Should().Equal("Condomínio Azul", "Condomínio Bela Vista");
        Item(previa, "Condomínio Azul").GetProperty("contrato").GetProperty("id").GetGuid().Should().Be(contrato);
        Item(previa, "Condomínio Bela Vista").GetProperty("temContrato").GetBoolean().Should().BeFalse();
        Item(previa, "Condomínio Bela Vista").GetProperty("responsavel").GetProperty("id").GetGuid().Should().Be(dono);
        (await RecorrenciasNaBaseAsync(equipe.TenantId)).Should().Be(0, "a prévia não grava nada");

        var semTipo = await PreviaAsync(equipe, $"etiqueta={Uri.EscapeDataString(Condominio)}&responsavelId={Guid.NewGuid()}");
        semTipo.GetProperty("itens").EnumerateArray().Should().OnlyContain(
            i => !i.GetProperty("temContrato").GetBoolean() && i.GetProperty("responsavel").ValueKind == JsonValueKind.Null,
            "sem tipo de contrato é sem contrato, e o responsável fora da equipe conta como nenhum");
    }

    [Fact] // F18-72
    public async Task Previa_EtiquetaAusenteVaziaSoEspacosOuAcimaDe30_400NaEtiqueta()
    {
        var equipe = await Equipe.CriarAsync(api);

        foreach (var consulta in new[] { string.Empty, "etiqueta=", "etiqueta=%20%20%20", "etiqueta=" + Uri.EscapeDataString("condomínio residencial do bairro") })
            await CampoAsync(equipe, $"{Rota}/alvo?{consulta}", "etiqueta");

        await CampoAsync(equipe, $"{Rota}/alvo?etiqueta=x&tipoContrato=MENSAL", "tipoContrato");
        await CampoAsync(equipe, $"{Rota}/alvo?etiqueta=x&responsavelId=nao-e-id", "responsavelId");
    }

    [Fact] // F18-52
    public async Task Historico_OcorrenciasGeradas_DaMaisRecenteComClienteTarefaESituacaoEFiltroPorCliente()
    {
        var equipe = await Equipe.CriarAsync(api);
        var verde = await ClienteAsync(equipe, "Condomínio Verde");
        var azul = await ClienteAsync(equipe, "Condomínio Azul");
        var id = await RecorrenciaAsync(equipe);
        var (janeiro, fevereiro) = (new DateOnly(2030, 1, 31), new DateOnly(2030, 2, 28));
        var verdeJaneiro = await TarefaGeradaAsync(equipe.TenantId, id, janeiro, verde);
        var azulJaneiro = await TarefaGeradaAsync(equipe.TenantId, id, janeiro, azul);
        var verdeFevereiro = await TarefaGeradaAsync(equipe.TenantId, id, fevereiro, verde);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/tarefas/{azulJaneiro}/inicio");

        var historico = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}/{id}/tarefas");

        historico.GetProperty("total").GetInt32().Should().Be(3);
        var itens = historico.GetProperty("itens").EnumerateArray().ToList();
        itens.Select(i => i.GetProperty("tarefaId").GetGuid()).Should().Equal(verdeFevereiro, azulJaneiro, verdeJaneiro);
        itens[1].GetProperty("dataReferencia").GetString().Should().Be("2030-01-31");
        itens[1].GetProperty("titulo").GetString().Should().Be("Fechamento mensal");
        itens[1].GetProperty("status").GetString().Should().Be("FAZENDO");
        itens[1].GetProperty("cliente").GetProperty("id").GetGuid().Should().Be(azul);
        itens[1].GetProperty("cliente").GetProperty("nome").GetString().Should().Be("Condomínio Azul");
        itens[0].GetProperty("status").GetString().Should().Be("A_FAZER");

        var doVerde = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}/{id}/tarefas?clienteId={verde}");
        doVerde.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("tarefaId").GetGuid()).Should().Equal(verdeFevereiro, verdeJaneiro);

        var semTarefa = await ClienteAsync(equipe, "Condomínio Novo");
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}/{id}/tarefas?clienteId={semTarefa}"))
            .GetProperty("total").GetInt32().Should().Be(0, "cliente da empresa que nunca recebeu tarefa dela: página vazia");

        var pagina = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}/{id}/tarefas?pagina=2&tamanhoPagina=2");
        pagina.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("tarefaId").GetGuid()).Should().Equal(verdeJaneiro);
    }

    [Fact] // F18-68
    public async Task Historico_SemTarefaVerComOuSemRecorrenciaVer_403()
    {
        var equipe = await Equipe.CriarAsync(api);
        var id = await RecorrenciaAsync(equipe);
        var soRecorrencia = await PapelAsync(equipe, "Recorrências", Permissoes.RecorrenciaVer);
        var nenhuma = await PapelAsync(equipe, "Clientes", Permissoes.ClienteVer);
        var soTarefa = await PapelAsync(equipe, "Tarefas", Permissoes.TarefaVer);

        foreach (var token in new[] { soRecorrencia, nenhuma, soTarefa })
            await ErroAsync(equipe, HttpStatusCode.Forbidden, "sem-permissao", $"{Rota}/{id}/tarefas?clienteId=nao-e-id", token);

        // O Leitor tem as duas.
        var leitor = await equipe.ComPapelAsync(Papel.NomeLeitor);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}/{id}/tarefas", token: leitor);
    }

    [Fact] // F18-69
    public async Task Historico_ClienteDeOutraEmpresaOuQueNaoExiste_404IgualSemNadaDaOutra()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        var deFora = await ClienteAsync(outra, "Condomínio de Fora");
        var id = await RecorrenciaAsync(equipe);

        var respostas = new List<string>();
        foreach (var cliente in new[] { deFora, Guid.NewGuid() })
        {
            using var resposta = await equipe.GetAsync($"{Rota}/{id}/tarefas?clienteId={cliente}");
            resposta.StatusCode.Should().Be(HttpStatusCode.NotFound);
            var problema = await Equipe.JsonAsync(resposta);
            problema.GetProperty("type").GetString().Should().Be(Erros + "nao-encontrado");
            respostas.Add(problema.GetProperty("detail").GetString()!);
        }

        respostas.Distinct().Should().ContainSingle("a mesma resposta para o de outra empresa e o inexistente");
        respostas[0].Should().NotContain("Fora");
        await CampoAsync(equipe, $"{Rota}/{id}/tarefas?clienteId=nao-e-id", "clienteId");
    }

    [Fact] // F18-70
    public async Task ClientesNoAlvoEHistorico_RecorrenciaDeOutraEmpresaOuQueNaoExiste_404Igual()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        await ClienteAsync(equipe, "Condomínio Azul");
        var id = await RecorrenciaAsync(equipe);

        foreach (var alvo in new[] { id, Guid.NewGuid() })
        {
            var quem = alvo == id ? outra : equipe;
            await ErroAsync(quem, HttpStatusCode.NotFound, "nao-encontrado", $"{Rota}/{alvo}/clientes");
            // O 404 da recorrência vem antes do clienteId.
            await ErroAsync(quem, HttpStatusCode.NotFound, "nao-encontrado", $"{Rota}/{alvo}/tarefas?clienteId=nao-e-id");
        }
    }

    [Fact] // F18-55
    public async Task Lista_PorEtiquetaEFiltroPorCliente_EtiquetaEQuantidadeNoLugarDoClienteEAsQueOAlcancam()
    {
        var equipe = await Equipe.CriarAsync(api);
        var azul = await ClienteAsync(equipe, "Condomínio Azul");
        await ClienteAsync(equipe, "Condomínio Verde");
        var semEtiqueta = await Cenarios.ClienteAsync(equipe);
        var porEtiqueta = await RecorrenciaAsync(equipe);
        var academia = await RecorrenciaAsync(equipe, Nova("academia"));
        var porCliente = Cenarios.Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, Rota, new
        {
            clienteId = semEtiqueta,
            modelo = new { titulo = "Backup", visivelCliente = true },
            regra = new { periodicidade = "MENSAL", diaReferencia = 10, antecedenciaDias = 0, inicio = "2030-01-01" },
        }));

        var lista = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota);

        lista.GetProperty("total").GetInt32().Should().Be(3);
        var itens = lista.GetProperty("itens").EnumerateArray().ToList();
        var item = itens.Single(i => i.GetProperty("id").GetGuid() == porEtiqueta);
        item.GetProperty("tipoAlvo").GetString().Should().Be("ETIQUETA");
        item.GetProperty("etiqueta").GetString().Should().Be(Condominio);
        item.GetProperty("quantidadeClientes").GetInt32().Should().Be(2);
        item.GetProperty("tipoContrato").GetString().Should().Be("MENSAL_FIXO");
        item.GetProperty("clienteId").ValueKind.Should().Be(JsonValueKind.Null);
        item.GetProperty("clienteNome").ValueKind.Should().Be(JsonValueKind.Null);
        itens.Single(i => i.GetProperty("id").GetGuid() == academia).GetProperty("quantidadeClientes").GetInt32().Should().Be(0);
        var doCliente = itens.Single(i => i.GetProperty("id").GetGuid() == porCliente);
        doCliente.GetProperty("tipoAlvo").GetString().Should().Be("CLIENTE");
        doCliente.GetProperty("clienteNome").GetString().Should().Be("Padaria Bom Grão");
        doCliente.GetProperty("quantidadeClientes").ValueKind.Should().Be(JsonValueKind.Null);

        var doAzul = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?clienteId={azul}");
        doAzul.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).Should().Equal(porEtiqueta);
        var daPadaria = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?clienteId={semEtiqueta}");
        daPadaria.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).Should().Equal(porCliente);

        // O cliente que perde a etiqueta (inativado) deixa de achar a por etiqueta.
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{azul}");
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?clienteId={azul}")).GetProperty("total").GetInt32().Should().Be(0);
    }

    [Fact] // F18-55, RNF-SEG-01: a lista de outra empresa não traz a por etiqueta desta, nem a conta
    public async Task Lista_OutraEmpresa_NaoVeAPorEtiqueta()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        await ClienteAsync(equipe, "Condomínio Azul");
        await RecorrenciaAsync(equipe);
        var daOutra = await RecorrenciaAsync(outra);

        var lista = await outra.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota);

        lista.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).Should().Equal(daOutra);
        lista.GetProperty("itens")[0].GetProperty("quantidadeClientes").GetInt32().Should().Be(0, "o cliente da outra empresa não conta");
    }

    [Fact] // F18-55: a paginação da lista leva a quantidade certa em cada linha, em qualquer página
    public async Task Lista_Paginada_QuantidadePorLinhaCertaEmCadaPagina()
    {
        var equipe = await Equipe.CriarAsync(api);
        await ClienteAsync(equipe, "Condomínio Azul", null, "a", "b");
        await ClienteAsync(equipe, "Condomínio Verde", null, "b");
        var vazia = await RecorrenciaAsync(equipe, Nova("c"));
        var umCliente = await RecorrenciaAsync(equipe, Nova("a"));
        var doisClientes = await RecorrenciaAsync(equipe, Nova("b"));
        var esperado = new Dictionary<Guid, int> { [vazia] = 0, [umCliente] = 1, [doisClientes] = 2 };

        var vistos = new Dictionary<Guid, int>();
        for (var pagina = 1; pagina <= 3; pagina++)
        {
            var lista = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?pagina={pagina}&tamanhoPagina=1");
            lista.GetProperty("total").GetInt32().Should().Be(3);
            lista.GetProperty("itens").GetArrayLength().Should().Be(1);
            var item = lista.GetProperty("itens")[0];
            vistos[item.GetProperty("id").GetGuid()] = item.GetProperty("quantidadeClientes").GetInt32();
        }

        vistos.Should().BeEquivalentTo(esperado);
    }

    [Fact] // D5: paginação malformada no histórico é 400, como nas outras listas
    public async Task Historico_PaginaMalformada_400()
    {
        var equipe = await Equipe.CriarAsync(api);
        var id = await RecorrenciaAsync(equipe);

        using var resposta = await equipe.GetAsync($"{Rota}/{id}/tarefas?pagina=abc");

        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact] // ADR 0015: as leituras seguem no só leitura
    public async Task Leituras_EmpresaSoLeitura_Respondem()
    {
        var equipe = await Equipe.CriarAsync(api);
        await ClienteAsync(equipe, "Condomínio Azul");
        var id = await RecorrenciaAsync(equipe);
        var desde = api.Relogio.Agora.ToUniversalTime();
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            await db.Database.ExecuteSqlAsync(
                $"UPDATE tenants SET situacao = {"VENCIDA"}, somente_leitura_desde = {desde} WHERE id = {equipe.TenantId}");
        }

        (await ClientesNoAlvoAsync(equipe, id)).GetProperty("quantidade").GetInt32().Should().Be(1);
        (await PreviaAsync(equipe, $"etiqueta={Uri.EscapeDataString(Condominio)}")).GetProperty("quantidade").GetInt32().Should().Be(1);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}/{id}/tarefas");
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota)).GetProperty("total").GetInt32().Should().Be(1);
    }
}
