using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F17, F17b (design D2, D6 e §1.2; contrato §7, §11a, §11e, §13 e §14): <c>PUT</c> e <c>DELETE</c> de
/// <c>/anexos/{id}/entrega</c>, a ordem das conferências, os erros próprios, o mesmo estado, a trilha, o só leitura e o
/// isolamento.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class EntregasFormaisTests(ApiFixture api)
{
    private const string Erros = "https://acordu.app.br/erros/";
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\nproposta assinada");

    private static string Rota(Guid anexo) => $"/api/v1/anexos/{anexo}/entrega";

    private async Task<JsonElement> EnviarAsync(string rota, string token, params (string Campo, string Valor)[] campos)
    {
        using var formulario = new MultipartFormDataContent();
        foreach (var (campo, valor) in campos)
            formulario.Add(new StringContent(valor), campo);
        foreach (var (nome, conteudo) in new[] { ("arte.png", Png), ("proposta.pdf", Pdf) })
        {
            var parte = new ByteArrayContent(conteudo);
            parte.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            formulario.Add(parte, "anexos", nome);
        }

        using var http = api.NovoHttp();
        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri(rota, UriKind.Relative)) { Content = formulario };
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var resposta = await http.SendAsync(pedido);
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.Created, "corpo: {0}", texto);
        return JsonDocument.Parse(texto).RootElement.Clone();
    }

    /// <summary>Uma mensagem da equipe com dois anexos (visibilidade pedida), devolvida pela API.</summary>
    private Task<JsonElement> MensagemAsync(Equipe equipe, Guid solicitacao, string visibilidade = "EXTERNA") =>
        EnviarAsync($"/api/v1/solicitacoes/{solicitacao}/interacoes", equipe.Dono, ("texto", "Segue"), ("visibilidade", visibilidade));

    private static Guid Anexo(JsonElement mensagem, string nome) =>
        mensagem.GetProperty("anexos").EnumerateArray().Single(a => a.GetProperty("nomeArquivo").GetString() == nome).GetProperty("id").GetGuid();

    private async Task<(Equipe Equipe, Guid Cliente, Guid Solicitacao, JsonElement Mensagem)> CenarioAsync()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var solicitacao = await SolicitacaoAsync(equipe, cliente);
        return (equipe, cliente, solicitacao, await MensagemAsync(equipe, solicitacao));
    }

    private async Task<List<EntregaFormal>> EntregasAsync(Guid tenant)
    {
        await using var db = api.DaEquipe(tenant);
        return await db.EntregasFormais.AsNoTracking().ToListAsync();
    }

    private static async Task<List<JsonElement>> TrilhaAsync(Equipe equipe, string acao) =>
        [.. (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/auditoria?acao={acao}")).GetProperty("itens").EnumerateArray()];

    private static async Task ProblemaAsync(Equipe equipe, HttpStatusCode status, string tipo, HttpMethod metodo, Guid anexo, string? token = null)
    {
        var problema = await equipe.EsperarAsync(status, metodo, Rota(anexo), token: token);
        problema.GetProperty("type").GetString().Should().Be(Erros + tipo);
    }

    /// <summary>Uma leitura semeada pelo domínio: a leitura pelo portal é do F17d (design §3, notas da divisão).</summary>
    private async Task LeituraAsync(Guid tenant, Guid anexo, Guid contato)
    {
        await using var db = api.DaEquipe(tenant);
        var entrega = await db.EntregasFormais.SingleAsync(e => e.AnexoId == anexo);
        db.Add(LeituraEntrega.Registrar(Guid.NewGuid(), entrega, contato, ViaLeitura.Portal, api.Relogio.Agora));
        await db.SaveChangesAsync();
    }

    private async Task SituacaoAsync(Guid tenantId, string situacao)
    {
        var desde = api.Relogio.Agora.ToUniversalTime();
        await using var db = api.DaEquipe(tenantId);
        await db.Database.ExecuteSqlAsync(
            $"UPDATE tenants SET situacao = {situacao}, somente_leitura_desde = {desde} WHERE id = {tenantId}");
    }

    [Fact] // F17-02
    public async Task Marcar_AnexoJaEnviado_EntregaNaoLidaComEnviadaEmDaMensagemEMarcadaEmDaMarcacao()
    {
        var (equipe, cliente, solicitacao, mensagem) = await CenarioAsync();
        var anexo = Anexo(mensagem, "proposta.pdf");
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente);
        // O contato baixa antes da marcação: o pedido não conta como leitura.
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/portal/anexos/{anexo}/download", token: contato.Token);
        var eu = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu");
        var inicio = api.Relogio.Agora;
        api.Relogio.Agora = inicio.AddMinutes(10); // dentro da validade do token de acesso
        JsonElement entrega;
        try
        {
            entrega = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Put, Rota(anexo));
        }
        finally
        {
            api.Relogio.Agora = inicio;
        }

        entrega.GetProperty("anexoId").GetGuid().Should().Be(anexo);
        entrega.GetProperty("nomeArquivo").GetString().Should().Be("proposta.pdf");
        entrega.GetProperty("solicitacaoId").GetGuid().Should().Be(solicitacao);
        entrega.GetProperty("enviadaEm").GetDateTimeOffset().Should().Be(mensagem.GetProperty("registradaEm").GetDateTimeOffset());
        entrega.GetProperty("marcadaEm").GetDateTimeOffset().Should().Be(inicio.AddMinutes(10));
        entrega.GetProperty("marcadaPor").GetProperty("id").GetGuid().Should().Be(eu.GetProperty("usuarioId").GetGuid());
        entrega.GetProperty("marcadaPor").GetProperty("nome").GetString().Should().Be("Pessoa da equipe");
        entrega.GetProperty("primeiraLeitura").ValueKind.Should().Be(JsonValueKind.Null);
        entrega.GetProperty("leituras").GetArrayLength().Should().Be(0);
        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.LeiturasEntrega.AnyAsync()).Should().BeFalse("pedidos anteriores à marcação não contam como leitura");
        (await EntregasAsync(equipe.TenantId)).Should().ContainSingle().Which.AnexoId.Should().Be(anexo, "a marca é por anexo");
    }

    [Fact] // F17-03
    public async Task Desmarcar_EntregaSemLeitura_204VoltaAAnexoComumComArquivoEMensagemIntactos()
    {
        var (equipe, _, solicitacao, mensagem) = await CenarioAsync();
        var anexo = Anexo(mensagem, "arte.png");
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Put, Rota(anexo));

        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, Rota(anexo));

        (await EntregasAsync(equipe.TenantId)).Should().BeEmpty();
        var linha = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/solicitacoes/{solicitacao}/interacoes");
        linha.GetArrayLength().Should().Be(1);
        linha[0].GetProperty("texto").GetString().Should().Be("Segue");
        linha[0].GetProperty("anexos").GetArrayLength().Should().Be(2);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/anexos/{anexo}/download");
    }

    [Fact] // F17-04
    public async Task Desmarcar_EntregaComLeitura_409EntregaLidaEEntregaELeituraContinuam()
    {
        var (equipe, cliente, _, mensagem) = await CenarioAsync();
        var anexo = Anexo(mensagem, "proposta.pdf");
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Put, Rota(anexo));
        await LeituraAsync(equipe.TenantId, anexo, contato.Id);

        await ProblemaAsync(equipe, HttpStatusCode.Conflict, "entrega-lida", HttpMethod.Delete, anexo);

        (await EntregasAsync(equipe.TenantId)).Should().ContainSingle();
        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.LeiturasEntrega.CountAsync()).Should().Be(1);
        (await TrilhaAsync(equipe, "entrega.desmarcacao")).Should().BeEmpty();
    }

    [Fact] // F17-05
    public async Task MarcarEDesmarcar_MesmoEstado_SucessoSemMudarNadaNemTrilha()
    {
        var (equipe, _, _, mensagem) = await CenarioAsync();
        var anexo = Anexo(mensagem, "arte.png");
        var primeira = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Put, Rota(anexo));
        var antes = (await EntregasAsync(equipe.TenantId)).Single();

        var segunda = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Put, Rota(anexo));

        segunda.GetProperty("marcadaEm").GetDateTimeOffset().Should().Be(primeira.GetProperty("marcadaEm").GetDateTimeOffset());
        (await EntregasAsync(equipe.TenantId)).Should().ContainSingle().Which.Id.Should().Be(antes.Id);
        (await TrilhaAsync(equipe, "entrega.marcacao")).Should().ContainSingle();

        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, Rota(anexo));
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, Rota(anexo));

        (await EntregasAsync(equipe.TenantId)).Should().BeEmpty();
        (await TrilhaAsync(equipe, "entrega.desmarcacao")).Should().ContainSingle();
    }

    [Fact] // F17-06
    public async Task Marcar_AnexoDeNotaInterna_422EntregaNaoPermitidaENadaMuda()
    {
        var (equipe, _, solicitacao, _) = await CenarioAsync();
        var nota = await MensagemAsync(equipe, solicitacao, "INTERNA");

        await ProblemaAsync(equipe, HttpStatusCode.UnprocessableEntity, "entrega-nao-permitida", HttpMethod.Put, Anexo(nota, "arte.png"));

        (await EntregasAsync(equipe.TenantId)).Should().BeEmpty();
        (await TrilhaAsync(equipe, "entrega.marcacao")).Should().BeEmpty();
    }

    [Fact] // F17-07
    public async Task Marcar_AnexoEnviadoPeloContato_422EntregaNaoPermitidaENadaMuda()
    {
        var (equipe, cliente, solicitacao, _) = await CenarioAsync();
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente);
        var resposta = await EnviarAsync($"/api/v1/portal/solicitacoes/{solicitacao}/interacoes", contato.Token, ("texto", "Assinado"));

        await ProblemaAsync(equipe, HttpStatusCode.UnprocessableEntity, "entrega-nao-permitida", HttpMethod.Put, Anexo(resposta, "proposta.pdf"));

        (await EntregasAsync(equipe.TenantId)).Should().BeEmpty();
    }

    [Fact] // F17-10
    public async Task MarcarEDesmarcar_SolicitacaoCancelada_409SolicitacaoEncerradaENadaMuda()
    {
        var (equipe, _, solicitacao, mensagem) = await CenarioAsync();
        var marcado = Anexo(mensagem, "arte.png");
        var semMarca = Anexo(mensagem, "proposta.pdf");
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Put, Rota(marcado));
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/cancelamento", new { motivo = "Cliente desistiu" });

        await ProblemaAsync(equipe, HttpStatusCode.Conflict, "solicitacao-encerrada", HttpMethod.Put, semMarca);
        await ProblemaAsync(equipe, HttpStatusCode.Conflict, "solicitacao-encerrada", HttpMethod.Delete, marcado);

        (await EntregasAsync(equipe.TenantId)).Should().ContainSingle().Which.AnexoId.Should().Be(marcado);
    }

    [Fact] // F17-10: na RESOLVIDA, marcar e desmarcar funcionam
    public async Task MarcarEDesmarcar_SolicitacaoResolvida_Funcionam()
    {
        var (equipe, _, solicitacao, mensagem) = await CenarioAsync();
        var anexo = Anexo(mensagem, "proposta.pdf");
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/resolucao",
            new { solucao = new { texto = "Proposta enviada" } });

        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Put, Rota(anexo));
        (await EntregasAsync(equipe.TenantId)).Should().ContainSingle();
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, Rota(anexo));

        (await EntregasAsync(equipe.TenantId)).Should().BeEmpty();
    }

    [Fact] // F17-11: 403 antes de qualquer outra conferência, e nada muda
    public async Task MarcarEDesmarcar_Leitor_403SemMudarNada()
    {
        var (equipe, _, _, mensagem) = await CenarioAsync();
        var marcado = Anexo(mensagem, "arte.png");
        var semMarca = Anexo(mensagem, "proposta.pdf");
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Put, Rota(marcado));
        var leitor = await equipe.ComPapelAsync(Papel.NomeLeitor);

        await ProblemaAsync(equipe, HttpStatusCode.Forbidden, "sem-permissao", HttpMethod.Put, semMarca, leitor);
        await ProblemaAsync(equipe, HttpStatusCode.Forbidden, "sem-permissao", HttpMethod.Delete, marcado, leitor);
        await ProblemaAsync(equipe, HttpStatusCode.Forbidden, "sem-permissao", HttpMethod.Put, Guid.NewGuid(), leitor);

        (await EntregasAsync(equipe.TenantId)).Should().ContainSingle().Which.AnexoId.Should().Be(marcado);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/anexos/{marcado}/download", token: leitor);
    }

    [Fact] // F17-12: outra empresa, comentário de tarefa e id inexistente → 404, e nada muda em nenhuma empresa
    public async Task MarcarEDesmarcar_AnexoDeOutraEmpresaDeTarefaOuInexistente_404SemMudarNada()
    {
        var (equipe, _, _, mensagem) = await CenarioAsync();
        var marcado = Anexo(mensagem, "arte.png");
        var semMarca = Anexo(mensagem, "proposta.pdf");
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Put, Rota(marcado));
        var outra = await Equipe.CriarAsync(api);
        var tarefa = await TarefaAsync(equipe);
        var comentario = await EnviarAsync($"/api/v1/tarefas/{tarefa}/comentarios", equipe.Dono, ("texto", "Rascunho"));
        var anexoDeTarefa = Anexo(comentario, "proposta.pdf");

        foreach (var metodo in new[] { HttpMethod.Put, HttpMethod.Delete })
        {
            await ProblemaAsync(outra, HttpStatusCode.NotFound, "nao-encontrado", metodo, semMarca);
            await ProblemaAsync(outra, HttpStatusCode.NotFound, "nao-encontrado", metodo, marcado);
            await ProblemaAsync(equipe, HttpStatusCode.NotFound, "nao-encontrado", metodo, anexoDeTarefa);
            await ProblemaAsync(equipe, HttpStatusCode.NotFound, "nao-encontrado", metodo, Guid.NewGuid());
        }

        (await EntregasAsync(equipe.TenantId)).Should().ContainSingle().Which.AnexoId.Should().Be(marcado);
        (await EntregasAsync(outra.TenantId)).Should().BeEmpty();
        (await TrilhaAsync(outra, "entrega.marcacao")).Should().BeEmpty();
    }

    [Fact] // F17-06, F17-10, F17-04, F17-15: ordem do D6, do 404 ao só leitura
    public async Task MarcarEDesmarcar_VariasConferenciasJuntas_RespeitamAOrdemDoD6()
    {
        var (equipe, cliente, solicitacao, mensagem) = await CenarioAsync();
        var nota = Anexo(await MensagemAsync(equipe, solicitacao, "INTERNA"), "arte.png");
        var lida = Anexo(mensagem, "arte.png");
        var semMarca = Anexo(mensagem, "proposta.pdf");
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Put, Rota(lida));
        await LeituraAsync(equipe.TenantId, lida, contato.Id);
        await SituacaoAsync(equipe.TenantId, "VENCIDA");

        // entrega-lida vem antes do só leitura (409 e não 422)
        await ProblemaAsync(equipe, HttpStatusCode.Conflict, "entrega-lida", HttpMethod.Delete, lida);
        // entrega-nao-permitida vem antes do só leitura, nas duas rotas
        await ProblemaAsync(equipe, HttpStatusCode.UnprocessableEntity, "entrega-nao-permitida", HttpMethod.Put, nota);
        await ProblemaAsync(equipe, HttpStatusCode.UnprocessableEntity, "entrega-nao-permitida", HttpMethod.Delete, nota);
        await ProblemaAsync(equipe, HttpStatusCode.UnprocessableEntity, "empresa-somente-leitura", HttpMethod.Put, semMarca);

        await SituacaoAsync(equipe.TenantId, "ATIVA");
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/cancelamento", new { motivo = "Cliente desistiu" });

        // conversa encerrada vem antes de entrega-lida, do mesmo estado e (nesta ordem) depois de entrega-nao-permitida
        await ProblemaAsync(equipe, HttpStatusCode.Conflict, "solicitacao-encerrada", HttpMethod.Delete, lida);
        await ProblemaAsync(equipe, HttpStatusCode.Conflict, "solicitacao-encerrada", HttpMethod.Delete, semMarca);
        await ProblemaAsync(equipe, HttpStatusCode.Conflict, "solicitacao-encerrada", HttpMethod.Put, lida);
        await ProblemaAsync(equipe, HttpStatusCode.UnprocessableEntity, "entrega-nao-permitida", HttpMethod.Put, nota);
        await ProblemaAsync(equipe, HttpStatusCode.UnprocessableEntity, "entrega-nao-permitida", HttpMethod.Delete, nota);

        (await EntregasAsync(equipe.TenantId)).Should().ContainSingle().Which.AnexoId.Should().Be(lida);
        (await TrilhaAsync(equipe, "entrega.desmarcacao")).Should().BeEmpty();
    }

    [Fact] // F17-11: o contato do portal recebe 403 na rota da equipe (segurança §3) e nada muda
    public async Task MarcarEDesmarcar_ContatoDoPortal_NegadoSemMudarNada()
    {
        var (equipe, cliente, _, mensagem) = await CenarioAsync();
        var marcado = Anexo(mensagem, "arte.png");
        var semMarca = Anexo(mensagem, "proposta.pdf");
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Put, Rota(marcado));
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente);

        using var http = api.NovoHttp();
        foreach (var (metodo, anexo) in new[] { (HttpMethod.Put, semMarca), (HttpMethod.Delete, marcado) })
        {
            using var pedido = new HttpRequestMessage(metodo, new Uri(Rota(anexo), UriKind.Relative));
            pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", contato.Token);
            using var resposta = await http.SendAsync(pedido);
            resposta.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        (await EntregasAsync(equipe.TenantId)).Should().ContainSingle().Which.AnexoId.Should().Be(marcado);
        (await TrilhaAsync(equipe, "entrega.desmarcacao")).Should().BeEmpty();
    }

    [Fact] // F17-13
    public async Task MarcarEDesmarcar_MudaOEstado_TrilhaComQuemQuandoAnexoESolicitacao()
    {
        var (equipe, _, solicitacao, mensagem) = await CenarioAsync();
        var anexo = Anexo(mensagem, "proposta.pdf");
        var eu = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu")).GetProperty("usuarioId").GetGuid();

        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Put, Rota(anexo));
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, Rota(anexo));

        foreach (var acao in new[] { "entrega.marcacao", "entrega.desmarcacao" })
        {
            var linha = (await TrilhaAsync(equipe, acao)).Should().ContainSingle().Subject;
            linha.GetProperty("usuario").GetProperty("id").GetGuid().Should().Be(eu);
            linha.GetProperty("ocorridoEm").GetDateTimeOffset().Should().Be(api.Relogio.Agora);
            linha.GetProperty("alvoTipo").GetString().Should().Be("solicitacao");
            linha.GetProperty("alvoId").GetGuid().Should().Be(solicitacao);
            var dados = linha.GetProperty("dados");
            dados.GetProperty("anexoId").GetGuid().Should().Be(anexo);
            dados.GetProperty("interacaoId").GetGuid().Should().Be(mensagem.GetProperty("id").GetGuid());
            dados.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(["anexoId", "interacaoId"], "sem o nome do arquivo");
        }
    }

    [Fact] // F17-15: depois da permissão e do 404; o mesmo estado continua respondendo sucesso (não grava)
    public async Task MarcarEDesmarcar_EmpresaSomenteLeitura_422DepoisDaPermissaoEDo404ENadaMuda()
    {
        var (equipe, _, _, mensagem) = await CenarioAsync();
        var marcado = Anexo(mensagem, "arte.png");
        var semMarca = Anexo(mensagem, "proposta.pdf");
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Put, Rota(marcado));
        var leitor = await equipe.ComPapelAsync(Papel.NomeLeitor);
        await SituacaoAsync(equipe.TenantId, "VENCIDA");

        await ProblemaAsync(equipe, HttpStatusCode.Forbidden, "sem-permissao", HttpMethod.Put, semMarca, leitor);
        await ProblemaAsync(equipe, HttpStatusCode.NotFound, "nao-encontrado", HttpMethod.Put, Guid.NewGuid());
        await ProblemaAsync(equipe, HttpStatusCode.UnprocessableEntity, "empresa-somente-leitura", HttpMethod.Put, semMarca);
        await ProblemaAsync(equipe, HttpStatusCode.UnprocessableEntity, "empresa-somente-leitura", HttpMethod.Delete, marcado);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Put, Rota(marcado));
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, Rota(semMarca));

        (await EntregasAsync(equipe.TenantId)).Should().ContainSingle().Which.AnexoId.Should().Be(marcado);
        (await TrilhaAsync(equipe, "entrega.marcacao")).Should().ContainSingle("só a marcação de antes do vencimento");
        (await TrilhaAsync(equipe, "entrega.desmarcacao")).Should().BeEmpty();
    }

    [Fact] // design §1.2 "Tempo real"; contrato §11e: a marca e a desmarcação sinalizam a solicitação
    public async Task MarcarEDesmarcar_SinalDaSolicitacaoPeloTempoReal()
    {
        var (equipe, _, solicitacao, mensagem) = await CenarioAsync();
        var anexo = Anexo(mensagem, "arte.png");
        using var http = api.NovoHttp();
        using var pedido = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/v1/eventos", UriKind.Relative));
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", equipe.Dono);
        using var resposta = await http.SendAsync(pedido, HttpCompletionOption.ResponseHeadersRead);
        using var leitor = new StreamReader(await resposta.Content.ReadAsStreamAsync());
        await EsperarLinhaAsync(leitor, "retry:");
        var sinal = $"data: {{\"tipo\":\"solicitacao\",\"id\":\"{solicitacao}\"}}";

        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Put, Rota(anexo));
        (await EsperarLinhaAsync(leitor, "data:")).Should().Be(sinal);
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, Rota(anexo));
        (await EsperarLinhaAsync(leitor, "data:")).Should().Be(sinal);
    }

    private static async Task<string> EsperarLinhaAsync(StreamReader leitor, string trecho)
    {
        using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (true)
        {
            var linha = await leitor.ReadLineAsync(limite.Token) ?? throw new InvalidOperationException("Fluxo fechado.");
            if (linha.Contains(trecho, StringComparison.Ordinal))
                return linha;
        }
    }
}
