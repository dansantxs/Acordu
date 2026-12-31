using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Api.Jobs;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;
using static Acordu.Api.FunctionalTests.Apoio.TrocaDeContato;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F23, F23a (F23-64 a F23-74, F23-80 a F23-88, F23-100, F23-103; design D8; contrato §7): a troca do contato pela
/// API, a ordem das recusas e o que cada contato passa a ver no portal. As corridas estão no
/// <see cref="TrocaDeContatoSimultaneaTests"/>.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class TrocaDeContatoTests(ApiFixture api)
{
    private const string Erros = "https://acordu.app.br/erros/";

    private sealed record Cenario(Equipe Equipe, Guid Cliente, Guid Antigo, Guid Novo, Guid Solicitacao);

    /// <summary>Solicitação do antigo, os dois sem conta no portal.</summary>
    private async Task<Cenario> CenarioAsync()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var antigo = await ContatoAsync(equipe, cliente, "Carlos Prado");
        var novo = await ContatoAsync(equipe, cliente, "Bia Lima");
        return new Cenario(equipe, cliente, antigo.Id, novo.Id, await SolicitacaoDeAsync(equipe, cliente, antigo.Id));
    }

    private async Task<Resposta> TentarAsync(Cenario c, object corpo, string? token = null, string? ifMatch = null, Guid? solicitacao = null)
    {
        using var http = api.NovoHttp();
        return await PedirAsync(http, HttpMethod.Put, Rota(solicitacao ?? c.Solicitacao), token ?? c.Equipe.Dono, corpo, ifMatch);
    }

    private static string ErroNoContato(Resposta resposta)
    {
        resposta.Status.Should().Be(HttpStatusCode.BadRequest);
        resposta.Tipo.Should().Be(Erros + "validacao");
        return resposta.Corpo.GetProperty("errors").GetProperty("contatoId")[0].GetString()!;
    }

    private static void Recusada(Resposta resposta, string tipo)
    {
        resposta.Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        resposta.Tipo.Should().Be(Erros + tipo);
    }

    private Task<string> FotoAsync(Cenario c) => Anonimizacao.FotoAsync(api, c.Equipe.TenantId);

    private async Task SituacaoAsync(Guid tenantId, string situacao)
    {
        var desde = api.Relogio.Agora.ToUniversalTime();
        await using var db = api.DaEquipe(tenantId);
        await db.Database.ExecuteSqlAsync($"UPDATE tenants SET situacao = {situacao}, somente_leitura_desde = {desde} WHERE id = {tenantId}");
    }

    private static async Task FecharAsync(Equipe equipe, Guid solicitacao, string tokenDoContato)
    {
        await PorEmAsync(equipe, solicitacao, StatusSolicitacao.Resolvida);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"{Portal}/solicitacoes/{solicitacao}/aprovacao", token: tokenDoContato);
    }

    // ---- a troca -------------------------------------------------------------------------------------------------------

    [Theory] // F23-64
    [InlineData(StatusSolicitacao.Aberta)]
    [InlineData(StatusSolicitacao.EmAndamento)]
    [InlineData(StatusSolicitacao.AguardandoCliente)]
    [InlineData(StatusSolicitacao.AguardandoTerceiro)]
    [InlineData(StatusSolicitacao.Resolvida)]
    public async Task Trocar_SolicitacaoNaoEncerrada_SoOContatoMuda(StatusSolicitacao status)
    {
        var equipe = await Equipe.CriarAsync(api);
        var membro = await equipe.ComPapelAsync(Papel.NomeMembro);
        var cliente = await ClienteAsync(equipe);
        var antigo = await ContatoAsync(equipe, cliente, "Carlos Prado");
        var novo = await ContatoAsync(equipe, cliente, "Bia Lima");
        var solicitacao = await SolicitacaoDeAsync(equipe, cliente, antigo.Id, await ContratoAsync(equipe, cliente));
        await PorEmAsync(equipe, solicitacao, status);
        var antes = await DetalheAsync(equipe, solicitacao);

        var trocada = await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Put, Rota(solicitacao), new { contatoId = novo.Id }, membro, antes.GetProperty("versao").GetString());

        trocada.GetProperty("contato").GetProperty("id").GetGuid().Should().Be(novo.Id);
        trocada.GetProperty("contato").GetProperty("nome").GetString().Should().Be("Bia Lima");
        antes.GetProperty("sla").ValueKind.Should().Be(JsonValueKind.Object);
        SemContatoNemVersao(trocada).Should().Be(SemContatoNemVersao(antes), "número, status, origem, SLA, contrato, responsável e prazos ficam");
        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.Solicitacoes.AsNoTracking().SingleAsync(s => s.Id == solicitacao)).ContatoTrocadoEm.Should().Be(api.Relogio.Agora);
        var registro = (await TrilhaAsync(equipe)).Should().ContainSingle().Subject;
        registro.GetProperty("alvoId").GetGuid().Should().Be(solicitacao);
        registro.GetProperty("dados").GetProperty("de").GetGuid().Should().Be(antigo.Id);
        registro.GetProperty("dados").GetProperty("para").GetGuid().Should().Be(novo.Id);
        registro.GetProperty("frase").GetString().Should().Be("trocou o contato da solicitação");
    }

    private static string SemContatoNemVersao(JsonElement solicitacao)
    {
        var objeto = JsonNode.Parse(solicitacao.GetRawText())!.AsObject();
        objeto.Remove("contato").Should().BeTrue();
        objeto.Remove("versao").Should().BeTrue();
        return objeto.ToJsonString();
    }

    [Fact] // F23-65
    public async Task Trocar_SolicitacaoSemContato_DefineOContatoComOsMesmosEfeitos()
    {
        var c = await CenarioAsync();
        var semContato = await SolicitacaoAsync(c.Equipe, c.Cliente);
        ContatoDe(await DetalheAsync(c.Equipe, semContato)).Should().BeNull();

        ContatoDe(await TrocarAsync(c.Equipe, semContato, c.Novo)).Should().Be(c.Novo);

        var dados = (await TrilhaAsync(c.Equipe)).Should().ContainSingle().Subject.GetProperty("dados");
        dados.GetProperty("para").GetGuid().Should().Be(c.Novo);
        (dados.TryGetProperty("de", out var de) && de.ValueKind != JsonValueKind.Null).Should().BeFalse();
        await using var db = api.DaEquipe(c.Equipe.TenantId);
        (await db.Solicitacoes.AsNoTracking().SingleAsync(s => s.Id == semContato)).ContatoTrocadoEm.Should().Be(api.Relogio.Agora);
    }

    [Theory] // F23-66
    [InlineData("ativo")]
    [InlineData("inativo")]
    [InlineData("anonimizado")]
    public async Task Trocar_AntigoEmQualquerSituacao_Funciona(string situacao)
    {
        var c = await CenarioAsync();
        await LinkAsync(api, c.Equipe, c.Solicitacao, c.Antigo);
        if (situacao == "inativo")
            await c.Equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{c.Cliente}/contatos/{c.Antigo}");
        if (situacao == "anonimizado")
            await Anonimizacao.AnonimizarAsync(c.Equipe, c.Cliente, c.Antigo);

        ContatoDe(await TrocarAsync(c.Equipe, c.Solicitacao, c.Novo)).Should().Be(c.Novo);

        (await LinksAsync(api, c.Equipe, c.Solicitacao)).Should().OnlyContain(l => l.Revogado);
        (await TrilhaAsync(c.Equipe)).Should().ContainSingle();
    }

    // ---- recusas -------------------------------------------------------------------------------------------------------

    [Theory] // F23-67
    [InlineData(true)]
    [InlineData(false)]
    public async Task Trocar_FechadaOuCancelada_422ENadaMuda(bool fechada)
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var antigo = await ContatosDoPortal.CriarAsync(api, equipe, cliente);
        var novo = await ContatoAsync(equipe, cliente, "Bia Lima");
        var solicitacao = await SolicitacaoDeAsync(equipe, cliente, antigo.Id);
        if (fechada)
            await FecharAsync(equipe, solicitacao, antigo.Token);
        else
            await PorEmAsync(equipe, solicitacao, StatusSolicitacao.Cancelada);
        var c = new Cenario(equipe, cliente, antigo.Id, novo.Id, solicitacao);
        var antes = await FotoAsync(c);

        Recusada(await TentarAsync(c, new { contatoId = novo.Id }), "transicao-invalida");

        (await FotoAsync(c)).Should().Be(antes);
    }

    [Fact] // F23-68: a mesma resposta em todos os casos
    public async Task Trocar_ContatoQueNaoPodeSer_400IgualEmTodosOsCasosENadaMuda()
    {
        var c = await CenarioAsync();
        var inativo = await ContatoAsync(c.Equipe, c.Cliente, "Davi Rocha");
        await c.Equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{c.Cliente}/contatos/{inativo.Id}");
        var anonimizado = await ContatoAsync(c.Equipe, c.Cliente, "Eva Nunes");
        await Anonimizacao.AnonimizarAsync(c.Equipe, c.Cliente, anonimizado.Id);
        var deOutroCliente = await ContatoAsync(c.Equipe, await ClienteAsync(c.Equipe, "Oficina do Zé"), "Fábio Reis");
        var outra = await Equipe.CriarAsync(api);
        var deOutraEmpresa = await ContatoAsync(outra, await ClienteAsync(outra), "Gil Torres");
        var antes = await FotoAsync(c);

        var mensagens = new List<string>();
        foreach (var contato in new[] { inativo.Id, anonimizado.Id, deOutroCliente.Id, deOutraEmpresa.Id, Guid.NewGuid(), Guid.Empty })
            mensagens.Add(ErroNoContato(await TentarAsync(c, new { contatoId = contato })));

        mensagens.Distinct().Should().Equal("Contato não encontrado entre os ativos do cliente.");
        (await FotoAsync(c)).Should().Be(antes);
    }

    [Fact] // F23-69
    public async Task Trocar_ClienteInativo_422ENadaMuda()
    {
        var c = await CenarioAsync();
        await c.Equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{c.Cliente}");
        var antes = await FotoAsync(c);

        Recusada(await TentarAsync(c, new { contatoId = c.Novo }), "transicao-invalida");

        (await FotoAsync(c)).Should().Be(antes);
    }

    [Fact] // F23-70: também na solicitação que já não tem contato, em que "nenhum" não é "o mesmo"
    public async Task Trocar_SemDizerOContato_400NoCampoENadaMuda()
    {
        var c = await CenarioAsync();
        var semContato = await SolicitacaoAsync(c.Equipe, c.Cliente);
        var antes = await FotoAsync(c);

        foreach (var solicitacao in new[] { c.Solicitacao, semContato })
        {
            ErroNoContato(await TentarAsync(c, new { }, solicitacao: solicitacao)).Should().Be("Escolha o contato da solicitação.");
            ErroNoContato(await TentarAsync(c, new { contatoId = (Guid?)null }, solicitacao: solicitacao)).Should().Be("Escolha o contato da solicitação.");
        }

        (await FotoAsync(c)).Should().Be(antes);
    }

    [Theory] // F23-71: antes das recusas, com o contato em qualquer situação e com a versão velha
    [InlineData("ativo")]
    [InlineData("inativo")]
    [InlineData("anonimizado")]
    [InlineData("cliente inativo")]
    [InlineData("cancelada")]
    [InlineData("só leitura")]
    public async Task Trocar_MesmoContato_200SemGravarNada(string situacao)
    {
        var c = await CenarioAsync();
        await LinkAsync(api, c.Equipe, c.Solicitacao, c.Antigo);
        var velha = await VersaoAsync(c.Equipe, c.Solicitacao);
        await PorEmAsync(c.Equipe, c.Solicitacao, situacao == "cancelada" ? StatusSolicitacao.Cancelada : StatusSolicitacao.EmAndamento);
        if (situacao == "inativo")
            await c.Equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{c.Cliente}/contatos/{c.Antigo}");
        if (situacao == "anonimizado")
            await Anonimizacao.AnonimizarAsync(c.Equipe, c.Cliente, c.Antigo);
        if (situacao == "cliente inativo")
            await c.Equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{c.Cliente}");
        if (situacao == "só leitura")
            await SituacaoAsync(c.Equipe.TenantId, "VENCIDA");
        var antes = await FotoAsync(c);

        var resposta = await TentarAsync(c, new { contatoId = c.Antigo }, ifMatch: velha);

        resposta.Status.Should().Be(HttpStatusCode.OK);
        ContatoDe(resposta.Corpo).Should().Be(c.Antigo);
        (await FotoAsync(c)).Should().Be(antes, "nem a versão da linha muda");
    }

    [Fact] // F23-72
    public async Task Trocar_LeitorOuContatoDoPortal_403ENadaMuda()
    {
        var c = await CenarioAsync();
        var leitor = await c.Equipe.ComPapelAsync(Papel.NomeLeitor);
        var conta = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente);
        var (_, link) = await LinkAsync(api, c.Equipe, c.Solicitacao, c.Antigo);
        var antes = await FotoAsync(c);

        foreach (var token in new[] { leitor, conta.Token, link })
        {
            (await TentarAsync(c, new { contatoId = c.Novo }, token)).Status.Should().Be(HttpStatusCode.Forbidden);
            (await TentarAsync(c, new { }, token, solicitacao: Guid.NewGuid())).Status.Should().Be(
                HttpStatusCode.Forbidden, "a permissão vem antes do 404 e da validação");
        }

        (await FotoAsync(c)).Should().Be(antes);
    }

    [Fact] // F23-73 (isolamento por tenant)
    public async Task Trocar_SolicitacaoDeOutraEmpresa_404IgualAInexistente()
    {
        var c = await CenarioAsync();
        var outra = await Equipe.CriarAsync(api);
        var antes = await FotoAsync(c);

        var deOutra = await TentarAsync(c, new { contatoId = c.Novo }, outra.Dono);
        var semContato = await TentarAsync(c, new { }, outra.Dono);
        var inexistente = await TentarAsync(c, new { contatoId = c.Novo }, outra.Dono, solicitacao: Guid.NewGuid());

        deOutra.Status.Should().Be(HttpStatusCode.NotFound);
        semContato.Status.Should().Be(HttpStatusCode.NotFound, "o 404 vem antes da validação do campo");
        inexistente.Status.Should().Be(HttpStatusCode.NotFound);
        deOutra.Corpo.GetProperty("detail").GetString().Should().Be(inexistente.Corpo.GetProperty("detail").GetString());
        (await FotoAsync(c)).Should().Be(antes);
    }

    [Theory] // F23-74
    [InlineData("VENCIDA")]
    [InlineData("CANCELADA")]
    public async Task Trocar_EmpresaSoLeitura_422ENemContatoNemLinksMudam(string situacao)
    {
        var c = await CenarioAsync();
        var (segredo, _) = await LinkAsync(api, c.Equipe, c.Solicitacao, c.Antigo);
        await SituacaoAsync(c.Equipe.TenantId, situacao);
        var antes = await FotoAsync(c);

        Recusada(await TentarAsync(c, new { contatoId = c.Novo }), "empresa-somente-leitura");

        (await FotoAsync(c)).Should().Be(antes);
        (await AbrirLinkAsync(api, segredo)).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact] // design D8: a ordem das recusas, quando mais de uma serve
    public async Task Trocar_MaisDeUmaRecusa_SegueAOrdemDoContrato()
    {
        var c = await CenarioAsync();
        var velha = await VersaoAsync(c.Equipe, c.Solicitacao);
        await PorEmAsync(c.Equipe, c.Solicitacao, StatusSolicitacao.EmAndamento);
        var cancelada = await SolicitacaoDeAsync(c.Equipe, c.Cliente, c.Antigo);
        await PorEmAsync(c.Equipe, cancelada, StatusSolicitacao.Cancelada);

        ErroNoContato(await TentarAsync(c, new { }, solicitacao: cancelada));
        Recusada(await TentarAsync(c, new { contatoId = Guid.NewGuid() }, solicitacao: cancelada), "transicao-invalida");
        ErroNoContato(await TentarAsync(c, new { contatoId = Guid.NewGuid() }, ifMatch: velha));

        await SituacaoAsync(c.Equipe.TenantId, "VENCIDA");
        Recusada(await TentarAsync(c, new { contatoId = c.Novo }, solicitacao: cancelada), "transicao-invalida");
        ErroNoContato(await TentarAsync(c, new { contatoId = Guid.NewGuid() }));
        Recusada(await TentarAsync(c, new { contatoId = c.Novo }, ifMatch: velha), "empresa-somente-leitura");
    }

    // ---- o que cada contato vê -----------------------------------------------------------------------------------------

    private static Task<JsonElement> VerAsync(Equipe equipe, string rota, string token, HttpStatusCode status = HttpStatusCode.OK) =>
        equipe.EsperarAsync(status, HttpMethod.Get, $"{Portal}{rota}", token: token);

    /// <summary>Resposta do contato com um anexo; devolve o Id do anexo.</summary>
    private async Task<Guid> ResponderComAnexoAsync(Guid solicitacao, string token, string texto)
    {
        using var http = api.NovoHttp();
        using var corpo = ComAnexo(texto);
        var resposta = await PedirAsync(http, HttpMethod.Post, $"{Portal}/solicitacoes/{solicitacao}/interacoes", token, corpo);
        resposta.Status.Should().Be(HttpStatusCode.Created);
        var conversa = await PedirAsync(http, HttpMethod.Get, $"{Portal}/solicitacoes/{solicitacao}/interacoes", token);
        return Id(conversa.Corpo.EnumerateArray().Single(i => i.GetProperty("texto").GetString() == texto).GetProperty("anexos")[0]);
    }

    private static async Task SemAcessoAsync(Equipe equipe, Guid solicitacao, Guid anexo, string token)
    {
        await VerAsync(equipe, $"/solicitacoes/{solicitacao}", token, HttpStatusCode.NotFound);
        await VerAsync(equipe, $"/solicitacoes/{solicitacao}/interacoes", token, HttpStatusCode.NotFound);
        await VerAsync(equipe, $"/anexos/{anexo}/download", token, HttpStatusCode.NotFound);
        foreach (var (acao, corpo) in new (string, object?)[] { ("interacoes", new { texto = "Oi" }), ("aprovacao", null), ("reprovacao", new { motivo = "Não" }) })
        {
            await equipe.EsperarAsync(
                HttpStatusCode.NotFound, HttpMethod.Post, $"{Portal}/solicitacoes/{solicitacao}/{acao}", corpo, token);
        }
    }

    [Fact] // F23-80 e F23-81, com o escopo "só as próprias" dos dois lados
    public async Task Portal_SoAsProprias_NovoVeTudoEAntigoNaoVeMais()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var antigo = await ContatosDoPortal.CriarAsync(api, equipe, cliente, "PROPRIAS");
        var novo = await ContatosDoPortal.CriarAsync(api, equipe, cliente, "PROPRIAS", "Bia Lima");
        var solicitacao = await SolicitacaoDeAsync(equipe, cliente, antigo.Id);
        var outraDoAntigo = await SolicitacaoDeAsync(equipe, cliente, antigo.Id);
        await ComentarAsync(equipe, solicitacao, "Pode mandar a logo?");
        var anexo = await ResponderComAnexoAsync(solicitacao, antigo.Token, "Segue a logo");
        await SemAcessoAsync(equipe, solicitacao, anexo, novo.Token);

        await TrocarAsync(equipe, solicitacao, novo.Id);

        var lista = await VerAsync(equipe, "/solicitacoes", novo.Token);
        lista.GetProperty("total").GetInt32().Should().Be(1);
        Id(lista.GetProperty("itens")[0]).Should().Be(solicitacao);
        await VerAsync(equipe, $"/solicitacoes/{solicitacao}", novo.Token);
        (await VerAsync(equipe, $"/solicitacoes/{solicitacao}/interacoes", novo.Token)).EnumerateArray()
            .Select(i => i.GetProperty("texto").GetString()).Should().Equal("Pode mandar a logo?", "Segue a logo");
        (await VerAsync(equipe, $"/anexos/{anexo}/download", novo.Token)).GetProperty("url").GetString().Should().NotBeNullOrEmpty();
        await ResponderComAnexoAsync(solicitacao, novo.Token, "Agora falo eu");

        var doAntigo = await VerAsync(equipe, "/solicitacoes", antigo.Token);
        doAntigo.GetProperty("total").GetInt32().Should().Be(1, "nem na contagem");
        Id(doAntigo.GetProperty("itens")[0]).Should().Be(outraDoAntigo);
        await SemAcessoAsync(equipe, solicitacao, anexo, antigo.Token);
    }

    [Theory] // F23-82
    [InlineData(true)]
    [InlineData(false)]
    public async Task Portal_TodasDoCliente_AntigoENovoContinuamVendoRespondendoEAprovando(bool antigoAprova)
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var antigo = await ContatosDoPortal.CriarAsync(api, equipe, cliente);
        var novo = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: "Bia Lima");
        var solicitacao = await SolicitacaoDeAsync(equipe, cliente, antigo.Id);

        await TrocarAsync(equipe, solicitacao, novo.Id);

        foreach (var contato in new[] { antigo, novo })
        {
            (await VerAsync(equipe, "/solicitacoes", contato.Token)).GetProperty("total").GetInt32().Should().Be(1);
            await VerAsync(equipe, $"/solicitacoes/{solicitacao}", contato.Token);
            await ResponderComAnexoAsync(solicitacao, contato.Token, $"De {contato.Email}");
        }

        await FecharAsync(equipe, solicitacao, antigoAprova ? antigo.Token : novo.Token);
        (await DetalheAsync(equipe, solicitacao)).GetProperty("status").GetString().Should().Be("FECHADA");
    }

    [Fact] // F23-83 e F23-84
    public async Task Links_DepoisDaTroca_CaemSoOsDoAntigoNestaSolicitacao()
    {
        var c = await CenarioAsync();
        var terceiro = await ContatoAsync(c.Equipe, c.Cliente, "Davi Rocha");
        var outraSolicitacao = await SolicitacaoDeAsync(c.Equipe, c.Cliente, c.Antigo);
        var daTrocada = await LinkAsync(api, c.Equipe, c.Solicitacao, c.Antigo);
        var daOutra = await LinkAsync(api, c.Equipe, outraSolicitacao, c.Antigo);
        var doTerceiro = await LinkAsync(api, c.Equipe, c.Solicitacao, terceiro.Id);

        await TrocarAsync(c.Equipe, c.Solicitacao, c.Novo);

        (await AbrirLinkAsync(api, daTrocada.Segredo)).Status.Should().Be(HttpStatusCode.Unauthorized);
        await VerAsync(c.Equipe, $"/solicitacoes/{c.Solicitacao}", daTrocada.Sessao, HttpStatusCode.Unauthorized);
        await c.Equipe.EsperarAsync(
            HttpStatusCode.Unauthorized, HttpMethod.Post, $"{Portal}/solicitacoes/{c.Solicitacao}/interacoes", new { texto = "Oi" }, daTrocada.Sessao);
        foreach (var (link, solicitacao) in new[] { (daOutra, outraSolicitacao), (doTerceiro, c.Solicitacao) })
        {
            (await AbrirLinkAsync(api, link.Segredo)).Status.Should().Be(HttpStatusCode.OK);
            await VerAsync(c.Equipe, $"/solicitacoes/{solicitacao}", link.Sessao);
        }
    }

    [Theory] // F23-85
    [InlineData("conta")]
    [InlineData("link")]
    public async Task Portal_NovoAbre_NadaInternoNemATroca(string acesso)
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var antigo = await ContatoAsync(equipe, cliente, "Carlos Prado");
        var novo = await ContatosDoPortal.CriarAsync(api, equipe, cliente, "PROPRIAS", "Bia Lima");
        var solicitacao = await SolicitacaoDeAsync(equipe, cliente, antigo.Id);
        await ComentarAsync(equipe, solicitacao, "O Carlos saiu da empresa", "INTERNA");
        var tarefa = Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/tarefas", new
        {
            titulo = "Conferir com o financeiro",
            solicitacaoId = solicitacao,
            visivelCliente = false,
        }));
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/apontamentos", new
        {
            tarefaId = tarefa,
            data = "2026-10-06",
            duracaoMinutos = 45,
            descricao = "Conferência interna",
        });

        await TrocarAsync(equipe, solicitacao, novo.Id);

        var token = acesso == "conta" ? novo.Token : (await LinkAsync(api, equipe, solicitacao, novo.Id)).Sessao;
        var detalhe = await VerAsync(equipe, $"/solicitacoes/{solicitacao}", token);
        detalhe.GetProperty("tarefasVisiveis").GetArrayLength().Should().Be(0);
        detalhe.GetProperty("tempoVisivelMinutos").GetInt32().Should().Be(0);
        var conversa = await VerAsync(equipe, $"/solicitacoes/{solicitacao}/interacoes", token);
        conversa.GetArrayLength().Should().Be(0);
        foreach (var texto in new[] { detalhe.GetRawText(), conversa.GetRawText() })
        {
            foreach (var interno in new[] { "Carlos", "financeiro", "trocad", "trocou", antigo.Id.ToString(), "Pessoa da equipe" })
                texto.Should().NotContain(interno);
        }
    }

    [Fact] // F23-86 (isolamento por cliente e por tenant)
    public async Task Portal_ContatoDeOutroClienteOuEmpresa_404AntesEDepois()
    {
        var c = await CenarioAsync();
        var deOutroCliente = await ContatosDoPortal.CriarAsync(api, c.Equipe, await ClienteAsync(c.Equipe, "Oficina do Zé"));
        var outra = await Equipe.CriarAsync(api);
        var deOutraEmpresa = await ContatosDoPortal.CriarAsync(api, outra, await ClienteAsync(outra));
        var (_, sessao) = await LinkAsync(api, c.Equipe, c.Solicitacao, c.Antigo);
        var anexo = await ResponderComAnexoAsync(c.Solicitacao, sessao, "Segue a logo");

        foreach (var trocar in new[] { false, true })
        {
            if (trocar)
                await TrocarAsync(c.Equipe, c.Solicitacao, c.Novo);
            await SemAcessoAsync(c.Equipe, c.Solicitacao, anexo, deOutroCliente.Token);
            await SemAcessoAsync(c.Equipe, c.Solicitacao, anexo, deOutraEmpresa.Token);
        }
    }

    [Theory] // F23-87
    [InlineData("aprovacao", "FECHADA")]
    [InlineData("reprovacao", "EM_ANDAMENTO")]
    public async Task Resolvida_DepoisDaTroca_ONovoDecide(string acao, string status)
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var antigo = await ContatosDoPortal.CriarAsync(api, equipe, cliente, "PROPRIAS");
        var novo = await ContatosDoPortal.CriarAsync(api, equipe, cliente, "PROPRIAS", "Bia Lima");
        var solicitacao = await SolicitacaoDeAsync(equipe, cliente, antigo.Id);
        await PorEmAsync(equipe, solicitacao, StatusSolicitacao.Resolvida);
        await TrocarAsync(equipe, solicitacao, novo.Id);
        var rota = $"{Portal}/solicitacoes/{solicitacao}/{acao}";
        object? corpo = acao == "reprovacao" ? new { motivo = "Faltou o favicon" } : null;

        await equipe.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Post, rota, corpo, antigo.Token);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, rota, corpo, novo.Token);

        (await DetalheAsync(equipe, solicitacao)).GetProperty("status").GetString().Should().Be(status);
    }

    [Fact] // F23-87: o prazo conta da resolução, não da troca (padrão de 5 dias)
    public async Task Resolvida_TrocadaNoMeioDoPrazo_FechaSozinhaNoDiaDeAntes()
    {
        var c = await CenarioAsync();
        await PorEmAsync(c.Equipe, c.Solicitacao, StatusSolicitacao.Resolvida);
        var inicio = api.Relogio.Agora;
        try
        {
            // Pela Api, o token do Dono venceria com o relógio adiantado: a troca é gravada pelo domínio.
            await using (var db = api.DaEquipe(c.Equipe.TenantId))
            {
                (await db.Solicitacoes.SingleAsync(s => s.Id == c.Solicitacao)).TrocarContato(c.Novo, inicio.AddDays(4));
                await db.SaveChangesAsync();
            }

            api.Relogio.Agora = inicio.AddDays(5);
            using var http = api.NovoHttp();
            using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri("/internal/jobs/fechamento-automatico", UriKind.Relative));
            pedido.Headers.Add(JobsEndpoints.CabecalhoToken, ApiFixture.TokenJobs);
            using var resposta = await http.SendAsync(pedido);
            resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        }
        finally
        {
            api.Relogio.Agora = inicio;
        }

        (await DetalheAsync(c.Equipe, c.Solicitacao)).GetProperty("status").GetString().Should().Be("FECHADA");
    }

    [Fact] // F23-88
    public async Task EntregaFormal_DepoisDaTroca_LeituraDoAntigoFicaEADoNovoSeSoma()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var antigo = await ContatosDoPortal.CriarAsync(api, equipe, cliente, "PROPRIAS", "Carlos Prado");
        var novo = await ContatosDoPortal.CriarAsync(api, equipe, cliente, "PROPRIAS", "Bia Lima");
        var solicitacao = await SolicitacaoDeAsync(equipe, cliente, antigo.Id);
        var lida = await EntregaAsync(equipe, solicitacao, "Primeira entrega");
        var naoLida = await EntregaAsync(equipe, solicitacao, "Segunda entrega");
        await VerAsync(equipe, $"/anexos/{lida}/download", antigo.Token);
        var antes = await EntregaDetalheAsync(equipe, lida);

        await TrocarAsync(equipe, solicitacao, novo.Id);

        (await EntregaDetalheAsync(equipe, lida)).GetRawText().Should().Be(antes.GetRawText());
        antes.GetProperty("primeiraLeitura").GetProperty("contato").GetProperty("nome").GetString().Should().Be("Carlos Prado");
        (await EntregaDetalheAsync(equipe, naoLida)).GetProperty("primeiraLeitura").ValueKind.Should().Be(JsonValueKind.Null);

        await VerAsync(equipe, $"/anexos/{lida}/download", novo.Token);
        await VerAsync(equipe, $"/anexos/{naoLida}/download", novo.Token);

        var depois = await EntregaDetalheAsync(equipe, lida);
        depois.GetProperty("primeiraLeitura").GetRawText().Should().Be(antes.GetProperty("primeiraLeitura").GetRawText());
        depois.GetProperty("leituras").EnumerateArray().Select(l => l.GetProperty("contato").GetProperty("nome").GetString())
            .Should().BeEquivalentTo("Carlos Prado", "Bia Lima");
        (await EntregaDetalheAsync(equipe, naoLida)).GetProperty("primeiraLeitura").GetProperty("contato").GetProperty("id").GetGuid()
            .Should().Be(novo.Id);
    }

    private static Task<JsonElement> EntregaDetalheAsync(Equipe equipe, Guid anexo) =>
        equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/anexos/{anexo}/entrega");

    /// <summary>Resposta da equipe com um arquivo marcado como entrega formal; devolve o Id do anexo.</summary>
    private async Task<Guid> EntregaAsync(Equipe equipe, Guid solicitacao, string texto)
    {
        using var http = api.NovoHttp();
        using var corpo = ComAnexo(texto);
        corpo.Add(new StringContent("EXTERNA"), "visibilidade");
        var resposta = await PedirAsync(http, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/interacoes", equipe.Dono, corpo);
        resposta.Status.Should().Be(HttpStatusCode.Created);
        var anexo = Id(resposta.Corpo.GetProperty("anexos")[0]);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Put, $"/api/v1/anexos/{anexo}/entrega");
        return anexo;
    }

    // ---- histórico -----------------------------------------------------------------------------------------------------

    [Fact] // F23-100: mensagens pela conta e pelo link, anexo e leitura
    public async Task Conversa_DepoisDaTroca_IgualParaAEquipeEComONomeDeQuemEscreveuParaONovo()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var antigo = await ContatosDoPortal.CriarAsync(api, equipe, cliente, "PROPRIAS", "Carlos Prado");
        var novo = await ContatosDoPortal.CriarAsync(api, equipe, cliente, "PROPRIAS", "Bia Lima");
        var solicitacao = await SolicitacaoDeAsync(equipe, cliente, antigo.Id);
        await ResponderComAnexoAsync(solicitacao, antigo.Token, "Pela conta");
        await ResponderComAnexoAsync(solicitacao, (await LinkAsync(api, equipe, solicitacao, antigo.Id)).Sessao, "Pelo link");
        await VerAsync(equipe, $"/anexos/{await EntregaAsync(equipe, solicitacao, "Entrega")}/download", antigo.Token);
        var daEquipe = $"/api/v1/solicitacoes/{solicitacao}/interacoes";
        var antes = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, daEquipe);
        var doPortal = await VerAsync(equipe, $"/solicitacoes/{solicitacao}/interacoes", antigo.Token);

        await TrocarAsync(equipe, solicitacao, novo.Id);

        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, daEquipe)).GetRawText().Should().Be(antes.GetRawText());
        (await VerAsync(equipe, $"/solicitacoes/{solicitacao}/interacoes", novo.Token)).GetRawText().Should().Be(doPortal.GetRawText());
        doPortal.EnumerateArray().Where(i => !i.GetProperty("daEquipe").GetBoolean())
            .Select(i => (i.GetProperty("texto").GetString(), i.GetProperty("autorNome").GetString()))
            .Should().BeEquivalentTo([("Pela conta", "Carlos Prado"), ("Pelo link", "Carlos Prado")]);
    }

    [Fact] // F23-103
    public async Task PreviaDaAnonimizacao_SolicitacaoTrocada_ContaParaONovoENaoParaOAntigo()
    {
        var c = await CenarioAsync();
        async Task<int> EmAbertoAsync(Guid contato) =>
            (await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Anonimizacao.Rota(c.Cliente, contato)))
                .GetProperty("solicitacoesEmAberto").GetInt32();
        (await EmAbertoAsync(c.Antigo)).Should().Be(1);
        (await EmAbertoAsync(c.Novo)).Should().Be(0);

        await TrocarAsync(c.Equipe, c.Solicitacao, c.Novo);

        (await EmAbertoAsync(c.Antigo)).Should().Be(0);
        (await EmAbertoAsync(c.Novo)).Should().Be(1);
    }
}
