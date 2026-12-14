using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// F18d (design D4; contrato §9 e §12; read side §4): as horas da tarefa gerada por etiqueta consomem o contrato do tipo da
/// recorrência do cliente da tarefa, vigente na data do apontamento, e ficam congeladas; o contato vê só as horas do próprio
/// cliente no extrato, sem a etiqueta nem a recorrência. Até o F18e a recorrência e a tarefa gerada são semeadas pelo
/// domínio (design §3, notas da divisão). Datas em 2030: não dependem do relógio da fixture.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class HorasRecorrenciaPorEtiquetaTests(ApiFixture api)
{
    private const string Condominio = "condomínio";
    private const string Titulo = "Vistoria das bombas";
    private const string Portal = "/api/v1/portal";
    private static readonly DateOnly Inicio = new(2030, 3, 4);

    private static async Task<Guid> ClienteAsync(Equipe equipe, string nome) =>
        Cenarios.Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", new
        {
            nome, etiquetas = new[] { Condominio },
        }));

    private static async Task<Guid> ContratoAsync(
        Equipe equipe, Guid cliente, string tipo = "MENSAL_FIXO", string inicio = "2030-01-01", string? fim = null) =>
        Cenarios.Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/contratos", new
        {
            clienteId = cliente, tipo, inicio, fim, franquiaMinutos = tipo == "AVULSO" ? (int?)null : 600, sla = Cenarios.Sla(),
        }));

    /// <summary>Recorrência por etiqueta semanal (segunda-feira), semeada pelo domínio.</summary>
    private async Task<RecorrenciaTarefa> RecorrenciaAsync(Guid tenantId, TipoContrato? tipo, bool visivelCliente = true)
    {
        var recorrencia = RecorrenciaTarefa.CriarPorEtiqueta(
            Guid.NewGuid(), tenantId, Condominio, tipo,
            new ModeloTarefa(Titulo, "Conferir pressão", null, [], Duracao.FromMinutos(60), visivelCliente),
            new RegraRecorrencia(Periodicidade.Semanal, 1, 0, Inicio, null), Inicio);
        await using var db = api.DaEquipe(tenantId);
        db.Add(recorrencia);
        await db.SaveChangesAsync();
        return recorrencia;
    }

    /// <summary>Tarefa da ocorrência de <see cref="Inicio"/> para o cliente, como a geração (F18b) a cria.</summary>
    private async Task<Guid> TarefaGeradaAsync(Guid tenantId, RecorrenciaTarefa recorrencia, Guid cliente)
    {
        var tarefa = Tarefa.CriarDeRecorrencia(Guid.NewGuid(), recorrencia, Inicio, cliente, null);
        await using var db = api.DaEquipe(tenantId);
        db.Add(tarefa);
        await db.SaveChangesAsync();
        return tarefa.Id;
    }

    private static Task<JsonElement> ApontarAsync(Equipe equipe, Guid tarefa, string data, int minutos = 90) =>
        equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/apontamentos", new
        {
            tarefaId = tarefa, data, duracaoMinutos = minutos, descricao = "Troca do selo da bomba 2",
            descricaoExterna = "Manutenção preventiva", faturavel = true,
        });

    private static Guid? ContratoDe(JsonElement apontamento) =>
        apontamento.GetProperty("contratoId").ValueKind == JsonValueKind.Null ? null : apontamento.GetProperty("contratoId").GetGuid();

    [Fact] // F18-47
    public async Task Registrar_TarefaGeradaComMensalFixoDoCliente_ConsomeOContratoDeleNuncaODoOutro()
    {
        var equipe = await Equipe.CriarAsync(api);
        var azul = await ClienteAsync(equipe, "Condomínio Azul");
        var verde = await ClienteAsync(equipe, "Condomínio Verde");
        var mensalAzul = await ContratoAsync(equipe, azul);
        var mensalVerde = await ContratoAsync(equipe, verde);
        await ContratoAsync(equipe, azul, "BANCO_HORAS");
        var recorrencia = await RecorrenciaAsync(equipe.TenantId, TipoContrato.MensalFixo);
        var tarefaAzul = await TarefaGeradaAsync(equipe.TenantId, recorrencia, azul);
        var tarefaVerde = await TarefaGeradaAsync(equipe.TenantId, recorrencia, verde);

        var doAzul = await ApontarAsync(equipe, tarefaAzul, "2030-03-04");
        var doVerde = await ApontarAsync(equipe, tarefaVerde, "2030-03-04");

        ContratoDe(doAzul).Should().Be(mensalAzul);
        doAzul.GetProperty("clienteId").GetGuid().Should().Be(azul);
        ContratoDe(doVerde).Should().Be(mensalVerde);
        var consumo = await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/contratos/{mensalAzul}/consumo?periodo=2030-03");
        consumo.GetProperty("consumidoMinutos").GetInt32().Should().Be(90);
    }

    [Fact] // F18-48
    public async Task Registrar_ClienteSemContratoDoTipoOuComEleSuspenso_Avulso()
    {
        var equipe = await Equipe.CriarAsync(api);
        var semContrato = await ClienteAsync(equipe, "Condomínio Sol");
        var suspenso = await ClienteAsync(equipe, "Condomínio Lua");
        await ContratoAsync(equipe, semContrato, "BANCO_HORAS");
        var contratoSuspenso = await ContratoAsync(equipe, suspenso);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/contratos/{contratoSuspenso}/suspensao");
        var recorrencia = await RecorrenciaAsync(equipe.TenantId, TipoContrato.MensalFixo);

        var doSemContrato = await ApontarAsync(equipe, await TarefaGeradaAsync(equipe.TenantId, recorrencia, semContrato), "2030-03-04");
        var doSuspenso = await ApontarAsync(equipe, await TarefaGeradaAsync(equipe.TenantId, recorrencia, suspenso), "2030-03-04");

        ContratoDe(doSemContrato).Should().BeNull("o cliente só tem BANCO_HORAS, e a recorrência é MENSAL_FIXO");
        ContratoDe(doSuspenso).Should().BeNull("o MENSAL_FIXO dele está SUSPENSO");
    }

    [Fact] // F18-48
    public async Task Registrar_DataForaDaVigenciaDoContratoDoTipo_Avulso()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe, "Condomínio Azul");
        await ContratoAsync(equipe, cliente, inicio: "2030-04-01");
        var recorrencia = await RecorrenciaAsync(equipe.TenantId, TipoContrato.MensalFixo);

        var apontamento = await ApontarAsync(equipe, await TarefaGeradaAsync(equipe.TenantId, recorrencia, cliente), "2030-03-04");

        ContratoDe(apontamento).Should().BeNull();
    }

    [Fact] // F18-49
    public async Task Registrar_RecorrenciaSemContrato_AvulsoParaTodoCliente()
    {
        var equipe = await Equipe.CriarAsync(api);
        var azul = await ClienteAsync(equipe, "Condomínio Azul");
        var verde = await ClienteAsync(equipe, "Condomínio Verde");
        await ContratoAsync(equipe, azul);
        await ContratoAsync(equipe, verde, "BANCO_HORAS");
        await ContratoAsync(equipe, verde, "AVULSO");
        var recorrencia = await RecorrenciaAsync(equipe.TenantId, null);

        var doAzul = await ApontarAsync(equipe, await TarefaGeradaAsync(equipe.TenantId, recorrencia, azul), "2030-03-04");
        var doVerde = await ApontarAsync(equipe, await TarefaGeradaAsync(equipe.TenantId, recorrencia, verde), "2030-03-04");

        ContratoDe(doAzul).Should().BeNull();
        ContratoDe(doVerde).Should().BeNull();
    }

    [Fact] // F18-50
    public async Task Registrar_ContratoRenovadoNaViradaDoMes_ConsomeOVigenteNaDataDoApontamento()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe, "Condomínio Azul");
        var novembro = await ContratoAsync(equipe, cliente, fim: "2030-11-30");
        var dezembro = await ContratoAsync(equipe, cliente, inicio: "2030-12-01");
        var recorrencia = await RecorrenciaAsync(equipe.TenantId, TipoContrato.MensalFixo);
        var tarefa = await TarefaGeradaAsync(equipe.TenantId, recorrencia, cliente);

        var emNovembro = await ApontarAsync(equipe, tarefa, "2030-11-30");
        var emDezembro = await ApontarAsync(equipe, tarefa, "2030-12-02");

        ContratoDe(emNovembro).Should().Be(novembro);
        ContratoDe(emDezembro).Should().Be(dezembro, "a recorrência não foi editada; vale o contrato vigente na data");
    }

    [Fact] // F18-47
    public async Task PararCronometro_TarefaGeradaComContratoDoTipo_ConsomeOVigenteNoDiaDoInicio()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe, "Condomínio Azul");
        var mensal = await ContratoAsync(equipe, cliente, inicio: "2026-01-01");
        var recorrencia = await RecorrenciaAsync(equipe.TenantId, TipoContrato.MensalFixo);
        var tarefa = await TarefaGeradaAsync(equipe.TenantId, recorrencia, cliente);

        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/cronometro/inicio", new { tarefaId = tarefa });
        var apontamento = await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, "/api/v1/cronometro/parada", new { duracaoMinutos = 30 });

        ContratoDe(apontamento).Should().Be(mensal);
    }

    [Fact] // F18-51
    public async Task Registrar_DepoisMudamOTipoDaRecorrenciaEOContrato_ApontamentoMantemOQueConsumiu()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe, "Condomínio Azul");
        var mensal = await ContratoAsync(equipe, cliente);
        await ContratoAsync(equipe, cliente, "BANCO_HORAS");
        var recorrencia = await RecorrenciaAsync(equipe.TenantId, TipoContrato.MensalFixo);
        var tarefa = await TarefaGeradaAsync(equipe.TenantId, recorrencia, cliente);
        var apontamento = Cenarios.Id(await ApontarAsync(equipe, tarefa, "2030-03-04"));

        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            (await db.Recorrencias.SingleAsync(r => r.Id == recorrencia.Id)).AlterarTipoContrato(TipoContrato.BancoHoras);
            await db.SaveChangesAsync();
        }

        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/contratos/{mensal}/suspensao");
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Patch, $"/api/v1/apontamentos/{apontamento}", new
        {
            data = "2030-03-05", duracaoMinutos = 120, descricao = "Troca do selo da bomba 2", faturavel = true, visivelCliente = false,
        });

        var item = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/apontamentos/{apontamento}");
        ContratoDe(item).Should().Be(mensal, "o contrato fica congelado no apontamento (ADR 0004)");
        item.GetProperty("duracaoMinutos").GetInt32().Should().Be(120);
    }

    [Fact] // F18-53
    public async Task Extrato_ContatoDoClienteA_SoAsHorasDeleComOTituloSemEtiquetaNemOutrosClientes()
    {
        var equipe = await Equipe.CriarAsync(api);
        var azul = await ClienteAsync(equipe, "Condomínio Azul");
        var verde = await ClienteAsync(equipe, "Condomínio Verde");
        var mensalAzul = await ContratoAsync(equipe, azul);
        var mensalVerde = await ContratoAsync(equipe, verde);
        var recorrencia = await RecorrenciaAsync(equipe.TenantId, TipoContrato.MensalFixo);
        await ApontarAsync(equipe, await TarefaGeradaAsync(equipe.TenantId, recorrencia, azul), "2030-03-04", 90);
        await ApontarAsync(equipe, await TarefaGeradaAsync(equipe.TenantId, recorrencia, verde), "2030-03-04", 45);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, azul);

        using var resposta = await equipe.GetAsync($"{Portal}/contratos/{mensalAzul}/extrato?periodo=2030-03", contato.Token);
        var texto = await resposta.Content.ReadAsStringAsync();
        var alheio = await equipe.EsperarAsync(
            HttpStatusCode.NotFound, HttpMethod.Get, $"{Portal}/contratos/{mensalVerde}/extrato?periodo=2030-03", token: contato.Token);

        resposta.StatusCode.Should().Be(HttpStatusCode.OK, "corpo: {0}", texto);
        var extrato = JsonDocument.Parse(texto).RootElement;
        extrato.GetProperty("consumidoMinutos").GetInt32().Should().Be(90);
        var item = extrato.GetProperty("itens").EnumerateArray().Should().ContainSingle().Subject;
        item.GetProperty("solicitacaoTitulo").GetString().Should().Be(Titulo);
        item.GetProperty("solicitacaoNumero").ValueKind.Should().Be(JsonValueKind.Null);
        item.GetProperty("descricao").GetString().Should().Be("Manutenção preventiva");
        item.GetProperty("duracaoMinutos").GetInt32().Should().Be(90);
        // "condom" pega a etiqueta e os nomes dos clientes, com ou sem o "í" escapado no JSON.
        texto.ToLowerInvariant().Should().NotContain("condom").And.NotContain("verde").And.NotContain(recorrencia.Id.ToString())
            .And.NotContain("recorrencia", "o DTO do portal não diz de onde a tarefa veio");
        alheio.GetProperty("type").GetString().Should().EndWith("/nao-encontrado");
    }

    [Fact] // F18-54
    public async Task Extrato_ModeloNaoVisivelAoCliente_NuncaMostraATarefa()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe, "Condomínio Azul");
        var mensal = await ContratoAsync(equipe, cliente);
        var recorrencia = await RecorrenciaAsync(equipe.TenantId, TipoContrato.MensalFixo, visivelCliente: false);
        await ApontarAsync(equipe, await TarefaGeradaAsync(equipe.TenantId, recorrencia, cliente), "2030-03-04", 90);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente);

        using var resposta = await equipe.GetAsync($"{Portal}/contratos/{mensal}/extrato?periodo=2030-03", contato.Token);
        var texto = await resposta.Content.ReadAsStringAsync();
        var solicitacoes = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Portal}/solicitacoes", token: contato.Token);

        resposta.StatusCode.Should().Be(HttpStatusCode.OK, "corpo: {0}", texto);
        var item = JsonDocument.Parse(texto).RootElement.GetProperty("itens").EnumerateArray().Should().ContainSingle().Subject;
        item.GetProperty("solicitacaoTitulo").GetString().Should().Be("Atendimento", "a tarefa não visível vira a linha genérica");
        item.GetProperty("duracaoMinutos").GetInt32().Should().Be(90, "o total continua conferível linha a linha");
        texto.Should().NotContain("Vistoria");
        texto.ToLowerInvariant().Should().NotContain("condom");
        solicitacoes.GetProperty("itens").GetArrayLength().Should().Be(0);
    }

    [Fact] // F18-48, F18-50
    public async Task Registrar_ContratoEncerradoRetroativoNaVigenciaEOutroNaDataDoApontamento_CadaDataComOSeu()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe, "Condomínio Azul");
        var antigo = await ContratoAsync(equipe, cliente, fim: "2030-12-31");
        await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/contratos/{antigo}/encerramento", new { data = "2030-06-30" });
        var novo = await ContratoAsync(equipe, cliente, inicio: "2030-07-01");
        var recorrencia = await RecorrenciaAsync(equipe.TenantId, TipoContrato.MensalFixo);
        var tarefa = await TarefaGeradaAsync(equipe.TenantId, recorrencia, cliente);

        var retroativo = await ApontarAsync(equipe, tarefa, "2030-05-10");
        var depois = await ApontarAsync(equipe, tarefa, "2030-07-10");

        ContratoDe(retroativo).Should().Be(antigo, "o ENCERRADO conta até o fim da vigência");
        ContratoDe(depois).Should().Be(novo);
    }

    [Fact] // F18-48
    public async Task Registrar_ContratoDoTipoSuspensoEOutroDoMesmoTipoAtivo_ConsomeOAtivo()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe, "Condomínio Azul");
        var suspenso = await ContratoAsync(equipe, cliente, fim: "2030-06-30");
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/contratos/{suspenso}/suspensao");
        var ativo = await ContratoAsync(equipe, cliente, inicio: "2030-07-01");
        var recorrencia = await RecorrenciaAsync(equipe.TenantId, TipoContrato.MensalFixo);
        var tarefa = await TarefaGeradaAsync(equipe.TenantId, recorrencia, cliente);

        var naVigenciaDoSuspenso = await ApontarAsync(equipe, tarefa, "2030-05-10");
        var naDoAtivo = await ApontarAsync(equipe, tarefa, "2030-07-10");

        ContratoDe(naVigenciaDoSuspenso).Should().BeNull("o suspenso não consome e não há outro vigente nessa data");
        ContratoDe(naDoAtivo).Should().Be(ativo);
    }

    [Fact] // F18-47 (isolamento por tenant)
    public async Task Registrar_OutraEmpresaComContratoDoTipo_NaoConsomeContratoAlheio()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe, "Condomínio Azul");
        var clienteDaOutra = await ClienteAsync(outra, "Condomínio Azul");
        await ContratoAsync(outra, clienteDaOutra);
        var recorrencia = await RecorrenciaAsync(equipe.TenantId, TipoContrato.MensalFixo);

        var apontamento = await ApontarAsync(equipe, await TarefaGeradaAsync(equipe.TenantId, recorrencia, cliente), "2030-03-04");

        ContratoDe(apontamento).Should().BeNull();
    }

    [Fact] // F18-53 (isolamento por cliente)
    public async Task Extrato_ContatoDoOutroCliente_SoAsHorasDeleENotFoundNoContratoAlheio()
    {
        var equipe = await Equipe.CriarAsync(api);
        var azul = await ClienteAsync(equipe, "Condomínio Azul");
        var verde = await ClienteAsync(equipe, "Condomínio Verde");
        var mensalAzul = await ContratoAsync(equipe, azul);
        var mensalVerde = await ContratoAsync(equipe, verde);
        var recorrencia = await RecorrenciaAsync(equipe.TenantId, TipoContrato.MensalFixo);
        await ApontarAsync(equipe, await TarefaGeradaAsync(equipe.TenantId, recorrencia, azul), "2030-03-04", 90);
        await ApontarAsync(equipe, await TarefaGeradaAsync(equipe.TenantId, recorrencia, verde), "2030-03-04", 45);
        var contatoVerde = await ContatosDoPortal.CriarAsync(api, equipe, verde);

        var proprio = await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Get, $"{Portal}/contratos/{mensalVerde}/extrato?periodo=2030-03", token: contatoVerde.Token);
        await equipe.EsperarAsync(
            HttpStatusCode.NotFound, HttpMethod.Get, $"{Portal}/contratos/{mensalAzul}/extrato?periodo=2030-03", token: contatoVerde.Token);

        proprio.GetProperty("consumidoMinutos").GetInt32().Should().Be(45);
        proprio.GetProperty("itens").GetArrayLength().Should().Be(1);
    }

    [Fact] // F18-53 (permissão)
    public async Task Extrato_SessaoDeLink_403()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe, "Condomínio Azul");
        var mensal = await ContratoAsync(equipe, cliente);
        var recorrencia = await RecorrenciaAsync(equipe.TenantId, TipoContrato.MensalFixo);
        await ApontarAsync(equipe, await TarefaGeradaAsync(equipe.TenantId, recorrencia, cliente), "2030-03-04");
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
        var link = (await troca.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString();

        await equipe.EsperarAsync(
            HttpStatusCode.Forbidden, HttpMethod.Get, $"{Portal}/contratos/{mensal}/extrato?periodo=2030-03", token: link);
    }
}
