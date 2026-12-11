using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Domain.Acesso;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F17, F17c (design D5, D6 e §1.2 "DTOs da equipe" e "Trilha"; contrato §7; read side §8c e §8e): o campo
/// <c>entregas</c> no envio da resposta, a entrega nos anexos da conversa e o <c>GET /anexos/{id}/entrega</c>.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class EntregasNaConversaTests(ApiFixture api)
{
    private const string Erros = "https://acordu.app.br/erros/";
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\nproposta assinada");

    private static string Rota(Guid anexo) => $"/api/v1/anexos/{anexo}/entrega";

    private static string Conversa(Guid solicitacao) => $"/api/v1/solicitacoes/{solicitacao}/interacoes";

    /// <summary>Envia a mensagem com os dois arquivos (arte.png na posição 0, proposta.pdf na 1) e os campos pedidos.</summary>
    private async Task<(HttpStatusCode Status, JsonElement Corpo)> EnviarAsync(
        Equipe equipe, Guid solicitacao, params (string Campo, string Valor)[] campos)
    {
        using var formulario = new MultipartFormDataContent();
        formulario.Add(new StringContent("Segue"), "texto");
        foreach (var (campo, valor) in campos)
            formulario.Add(new StringContent(valor), campo);
        foreach (var (nome, conteudo) in new[] { ("arte.png", Png), ("proposta.pdf", Pdf) })
        {
            var parte = new ByteArrayContent(conteudo);
            parte.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            formulario.Add(parte, "anexos", nome);
        }

        using var http = api.NovoHttp();
        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri(Conversa(solicitacao), UriKind.Relative)) { Content = formulario };
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", equipe.Dono);
        using var resposta = await http.SendAsync(pedido);
        var texto = await resposta.Content.ReadAsStringAsync();
        return (resposta.StatusCode, JsonDocument.Parse(texto).RootElement.Clone());
    }

    private async Task<JsonElement> MensagemAsync(Equipe equipe, Guid solicitacao, params (string Campo, string Valor)[] campos)
    {
        var (status, corpo) = await EnviarAsync(equipe, solicitacao, campos);
        status.Should().Be(HttpStatusCode.Created, "corpo: {0}", corpo);
        return corpo;
    }

    private static JsonElement AnexoDe(JsonElement mensagem, string nome) =>
        mensagem.GetProperty("anexos").EnumerateArray().Single(a => a.GetProperty("nomeArquivo").GetString() == nome);

    private static Guid Anexo(JsonElement mensagem, string nome) => AnexoDe(mensagem, nome).GetProperty("id").GetGuid();

    private async Task<(Equipe Equipe, Guid Cliente, Guid Solicitacao)> CenarioAsync()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        return (equipe, cliente, await SolicitacaoAsync(equipe, cliente));
    }

    private async Task<List<EntregaFormal>> EntregasAsync(Guid tenant)
    {
        await using var db = api.DaEquipe(tenant);
        return await db.EntregasFormais.AsNoTracking().ToListAsync();
    }

    private static async Task<List<JsonElement>> TrilhaAsync(Equipe equipe, string acao) =>
        [.. (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/auditoria?acao={acao}")).GetProperty("itens").EnumerateArray()];

    /// <summary>Uma leitura semeada pelo domínio: a leitura pelo portal é do F17d (design §3, notas da divisão).</summary>
    private async Task LeituraAsync(Guid tenant, Guid anexo, Guid contato, ViaLeitura via, DateTimeOffset em)
    {
        await using var db = api.DaEquipe(tenant);
        var entrega = await db.EntregasFormais.SingleAsync(e => e.AnexoId == anexo);
        db.Add(LeituraEntrega.Registrar(Guid.NewGuid(), entrega, contato, via, em));
        await db.SaveChangesAsync();
    }

    private static async Task<Guid> ContatoAsync(Equipe equipe, Guid cliente, string nome) =>
        Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos",
            new { nome, email = $"contato-{Guid.NewGuid():N}@bomgrao.com.br" }));

    /// <summary>Nada gravado (nenhuma interação, entrega ou linha de trilha) e nenhum arquivo no armazenamento.</summary>
    private async Task NadaGravadoAsync(Equipe equipe, Guid solicitacao)
    {
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Conversa(solicitacao))).GetArrayLength().Should().Be(0);
        (await EntregasAsync(equipe.TenantId)).Should().BeEmpty();
        (await TrilhaAsync(equipe, "entrega.marcacao")).Should().BeEmpty();
        api.Arquivos.ComPrefixo($"{equipe.TenantId}/").Should().Be(0, "o arquivo nem chega ao armazenamento");
    }

    private static void ErroNoCampo(HttpStatusCode status, JsonElement corpo)
    {
        status.Should().Be(HttpStatusCode.BadRequest, "corpo: {0}", corpo);
        corpo.GetProperty("type").GetString().Should().Be(Erros + "validacao");
        corpo.GetProperty("errors").TryGetProperty("entregas", out _).Should().BeTrue("o erro vem no campo da marca");
    }

    [Fact] // F17-01
    public async Task Enviar_RespostaExternaComDoisAnexosMarcandoUm_SoOMarcadoViraEntregaNaoLidaComMarcadaEmDaMensagem()
    {
        var (equipe, _, solicitacao) = await CenarioAsync();
        var eu = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu")).GetProperty("usuarioId").GetGuid();

        var mensagem = await MensagemAsync(equipe, solicitacao, ("visibilidade", "EXTERNA"), ("entregas", "1"));

        // a interação é registrada como hoje
        mensagem.GetProperty("visibilidade").GetString().Should().Be("EXTERNA");
        mensagem.GetProperty("texto").GetString().Should().Be("Segue");
        mensagem.GetProperty("anexos").GetArrayLength().Should().Be(2);
        var enviadaEm = mensagem.GetProperty("registradaEm").GetDateTimeOffset();
        AnexoDe(mensagem, "arte.png").GetProperty("entrega").ValueKind.Should().Be(JsonValueKind.Null, "a marca é por anexo");
        var entrega = AnexoDe(mensagem, "proposta.pdf").GetProperty("entrega");
        entrega.GetProperty("enviadaEm").GetDateTimeOffset().Should().Be(enviadaEm);
        entrega.GetProperty("marcadaEm").GetDateTimeOffset().Should().Be(enviadaEm);
        entrega.GetProperty("marcadaPor").GetProperty("id").GetGuid().Should().Be(eu);
        entrega.GetProperty("marcadaPor").GetProperty("nome").GetString().Should().Be("Pessoa da equipe");
        entrega.GetProperty("primeiraLeitura").ValueKind.Should().Be(JsonValueKind.Null, "nasce não lida");

        var gravada = (await EntregasAsync(equipe.TenantId)).Should().ContainSingle().Subject;
        gravada.AnexoId.Should().Be(Anexo(mensagem, "proposta.pdf"));
        gravada.InteracaoId.Should().Be(Id(mensagem));
        gravada.MarcadaEm.Should().Be(gravada.EnviadaEm);
        gravada.MarcadaPorId.Should().Be(eu);

        var linha = (await TrilhaAsync(equipe, "entrega.marcacao")).Should().ContainSingle("uma linha por entrega").Subject;
        linha.GetProperty("usuario").GetProperty("id").GetGuid().Should().Be(eu);
        linha.GetProperty("alvoTipo").GetString().Should().Be("solicitacao");
        linha.GetProperty("alvoId").GetGuid().Should().Be(solicitacao);
        linha.GetProperty("dados").GetProperty("anexoId").GetGuid().Should().Be(gravada.AnexoId);
        linha.GetProperty("dados").GetProperty("interacaoId").GetGuid().Should().Be(Id(mensagem));

        var conversa = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Conversa(solicitacao));
        var naConversa = AnexoDe(conversa[0], "proposta.pdf").GetProperty("entrega");
        naConversa.GetProperty("marcadaEm").GetDateTimeOffset().Should().Be(enviadaEm);
        AnexoDe(conversa[0], "arte.png").GetProperty("entrega").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact] // F17-01: as duas marcadas, cada uma com a sua linha na trilha
    public async Task Enviar_DuasEntregas_DuasEntregasEDuasLinhasNaTrilha()
    {
        var (equipe, _, solicitacao) = await CenarioAsync();

        var mensagem = await MensagemAsync(equipe, solicitacao, ("visibilidade", "EXTERNA"), ("entregas", "0"), ("entregas", "1"));

        (await EntregasAsync(equipe.TenantId)).Select(e => e.AnexoId).Should()
            .BeEquivalentTo([Anexo(mensagem, "arte.png"), Anexo(mensagem, "proposta.pdf")]);
        (await TrilhaAsync(equipe, "entrega.marcacao")).Should().HaveCount(2);
    }

    [Theory] // F17-08: nota INTERNA (explícita ou pelo padrão) pedindo entrega
    [InlineData("INTERNA")]
    [InlineData(null)]
    public async Task Enviar_NotaInternaComEntrega_400NoCampoENadaGravadoNemArmazenado(string? visibilidade)
    {
        var (equipe, _, solicitacao) = await CenarioAsync();
        (string, string)[] campos = visibilidade is null ? [("entregas", "0")] : [("visibilidade", visibilidade), ("entregas", "0")];

        var (status, corpo) = await EnviarAsync(equipe, solicitacao, campos);

        ErroNoCampo(status, corpo);
        await NadaGravadoAsync(equipe, solicitacao);
    }

    [Theory] // F17-09: valor que não é inteiro, repetido ou fora das posições dos arquivos enviados
    [InlineData("x")]
    [InlineData("1.0")]
    [InlineData("-1")]
    [InlineData("+1")]
    [InlineData(" 1")]
    [InlineData("")]
    [InlineData("2")]
    [InlineData("99999999999")]
    [InlineData("0", "0")]
    public async Task Enviar_EntregaInvalidaOuForaDaMensagem_400NoCampoENadaGravadoNemArmazenado(params string[] valores)
    {
        var (equipe, _, solicitacao) = await CenarioAsync();
        (string, string)[] campos = [("visibilidade", "EXTERNA"), .. valores.Select(v => ("entregas", v))];

        var (status, corpo) = await EnviarAsync(equipe, solicitacao, campos);

        ErroNoCampo(status, corpo);
        await NadaGravadoAsync(equipe, solicitacao);
    }

    [Fact] // F17-09: sem arquivo na mensagem, nenhuma posição existe
    public async Task Enviar_EntregaSemArquivo_400NoCampoENadaGravado()
    {
        var (equipe, _, solicitacao) = await CenarioAsync();
        using var formulario = new MultipartFormDataContent
        {
            { new StringContent("Segue"), "texto" },
            { new StringContent("EXTERNA"), "visibilidade" },
            { new StringContent("0"), "entregas" },
        };
        using var http = api.NovoHttp();
        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri(Conversa(solicitacao), UriKind.Relative)) { Content = formulario };
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", equipe.Dono);
        using var resposta = await http.SendAsync(pedido);

        ErroNoCampo(resposta.StatusCode, JsonDocument.Parse(await resposta.Content.ReadAsStringAsync()).RootElement.Clone());
        await NadaGravadoAsync(equipe, solicitacao);
    }

    [Fact] // contrato §2: o 400 do campo vem antes do 409 da conversa encerrada; sem a marca, o 409 continua
    public async Task Enviar_EntregaInvalidaNaSolicitacaoCancelada_400AntesDo409()
    {
        var (equipe, _, solicitacao) = await CenarioAsync();
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/cancelamento", new { motivo = "Cliente desistiu" });

        var (status, corpo) = await EnviarAsync(equipe, solicitacao, ("visibilidade", "EXTERNA"), ("entregas", "5"));
        ErroNoCampo(status, corpo);
        (await EnviarAsync(equipe, solicitacao, ("visibilidade", "EXTERNA"), ("entregas", "0"))).Status.Should().Be(HttpStatusCode.Conflict);

        (await EntregasAsync(equipe.TenantId)).Should().BeEmpty();
        api.Arquivos.ComPrefixo($"{equipe.TenantId}/").Should().Be(0);
    }

    [Fact] // F17-30 (API; a tela é do F17g), F17-27 e D10: detalhe com as leituras pela primeiraEm e os nomes do cadastro
    public async Task Detalhar_EntregaLidaPorDoisContatos_200ComLeiturasDaPrimeiraParaAUltimaENomesDoCadastro()
    {
        var (equipe, cliente, solicitacao) = await CenarioAsync();
        var mensagem = await MensagemAsync(equipe, solicitacao, ("visibilidade", "EXTERNA"), ("entregas", "1"));
        var anexo = Anexo(mensagem, "proposta.pdf");
        var marina = await ContatoAsync(equipe, cliente, "Marina Souza");
        var joao = await ContatoAsync(equipe, cliente, "João Lima");
        var agora = api.Relogio.Agora;
        await LeituraAsync(equipe.TenantId, anexo, joao, ViaLeitura.Link, agora.AddMinutes(30));
        await LeituraAsync(equipe.TenantId, anexo, marina, ViaLeitura.Portal, agora.AddMinutes(5));
        // o contato inativado continua com o nome (F17-27)
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{cliente}/contatos/{marina}");

        var detalhe = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota(anexo));

        detalhe.GetProperty("anexoId").GetGuid().Should().Be(anexo);
        detalhe.GetProperty("nomeArquivo").GetString().Should().Be("proposta.pdf");
        detalhe.GetProperty("solicitacaoId").GetGuid().Should().Be(solicitacao);
        detalhe.GetProperty("marcadaEm").GetDateTimeOffset().Should().Be(mensagem.GetProperty("registradaEm").GetDateTimeOffset());
        var leituras = detalhe.GetProperty("leituras").EnumerateArray().ToList();
        leituras.Select(l => l.GetProperty("contato").GetProperty("nome").GetString()).Should().Equal("Marina Souza", "João Lima");
        leituras.Select(l => l.GetProperty("via").GetString()).Should().Equal("PORTAL", "LINK");
        leituras[0].GetProperty("primeiraEm").GetDateTimeOffset().Should().Be(agora.AddMinutes(5));
        leituras[0].GetProperty("ultimaEm").GetDateTimeOffset().Should().Be(agora.AddMinutes(5));
        var primeira = detalhe.GetProperty("primeiraLeitura");
        primeira.GetProperty("em").GetDateTimeOffset().Should().Be(agora.AddMinutes(5));
        primeira.GetProperty("contato").GetProperty("id").GetGuid().Should().Be(marina);
        primeira.GetProperty("via").GetString().Should().Be("PORTAL");

        // a conversa traz só a primeira leitura, com o mesmo nome
        var conversa = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Conversa(solicitacao));
        var naConversa = AnexoDe(conversa[0], "proposta.pdf").GetProperty("entrega").GetProperty("primeiraLeitura");
        naConversa.GetProperty("em").GetDateTimeOffset().Should().Be(agora.AddMinutes(5));
        naConversa.GetProperty("contato").GetProperty("nome").GetString().Should().Be("Marina Souza");
        naConversa.GetProperty("via").GetString().Should().Be("PORTAL");
    }

    [Fact] // F17-29 (API; a tela é do F17g): o Leitor vê a situação na conversa e o detalhe
    public async Task ConversaEDetalhe_Leitor_200ComASituacao()
    {
        var (equipe, _, solicitacao) = await CenarioAsync();
        var anexo = Anexo(await MensagemAsync(equipe, solicitacao, ("visibilidade", "EXTERNA"), ("entregas", "0")), "arte.png");
        var leitor = await equipe.ComPapelAsync(Papel.NomeLeitor);

        var conversa = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Conversa(solicitacao), token: leitor);
        AnexoDe(conversa[0], "arte.png").GetProperty("entrega").ValueKind.Should().Be(JsonValueKind.Object);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota(anexo), token: leitor);
    }

    [Fact] // F17-31
    public async Task ConversaEDetalhe_SemSolicitacaoVer_403()
    {
        var (equipe, cliente, solicitacao) = await CenarioAsync();
        var anexo = Anexo(await MensagemAsync(equipe, solicitacao, ("visibilidade", "EXTERNA"), ("entregas", "0")), "arte.png");
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/papeis", new
        {
            nome = "Só tarefas", permissoes = new[] { Permissoes.TarefaVer },
        });
        var semVer = await equipe.ComPapelAsync("Só tarefas");
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente);

        foreach (var token in new[] { semVer, contato.Token })
        {
            foreach (var rota in new[] { Conversa(solicitacao), Rota(anexo), Rota(Guid.NewGuid()) })
            {
                using var resposta = await equipe.EnviarAsync(HttpMethod.Get, rota, token: token);
                resposta.StatusCode.Should().Be(HttpStatusCode.Forbidden, "rota {0}", rota);
            }
        }
    }

    [Fact] // F17-32
    public async Task Detalhar_EntregaDeOutraEmpresa_404()
    {
        var (equipe, cliente, solicitacao) = await CenarioAsync();
        var anexo = Anexo(await MensagemAsync(equipe, solicitacao, ("visibilidade", "EXTERNA"), ("entregas", "1")), "proposta.pdf");
        await LeituraAsync(equipe.TenantId, anexo, await ContatoAsync(equipe, cliente, "Marina Souza"), ViaLeitura.Portal, api.Relogio.Agora);
        var outra = await Equipe.CriarAsync(api);

        var problema = await outra.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Get, Rota(anexo));

        problema.GetProperty("type").GetString().Should().Be(Erros + "nao-encontrado");
        problema.GetRawText().Should().NotContain("Marina").And.NotContain("proposta");
    }

    [Fact] // F17-52: nunca foi entrega, foi desmarcada, é de nota INTERNA ou não existe → 404, sem revelar leitura nem marca
    public async Task Detalhar_AnexoQueNaoEEntrega_404()
    {
        var (equipe, _, solicitacao) = await CenarioAsync();
        var mensagem = await MensagemAsync(equipe, solicitacao, ("visibilidade", "EXTERNA"), ("entregas", "0"));
        var desmarcada = Anexo(mensagem, "arte.png");
        var nuncaFoi = Anexo(mensagem, "proposta.pdf");
        var nota = Anexo(await MensagemAsync(equipe, solicitacao, ("visibilidade", "INTERNA")), "arte.png");
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, Rota(desmarcada));

        foreach (var anexo in new[] { nuncaFoi, desmarcada, nota, Guid.NewGuid() })
        {
            var problema = await equipe.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Get, Rota(anexo));
            problema.GetProperty("type").GetString().Should().Be(Erros + "nao-encontrado");
            problema.TryGetProperty("marcadaEm", out _).Should().BeFalse();
            problema.TryGetProperty("leituras", out _).Should().BeFalse();
        }

        // F17-33 (API): o desmarcado aparece na conversa como anexo comum
        var conversa = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Conversa(solicitacao));
        AnexoDe(conversa[0], "arte.png").GetProperty("entrega").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact] // design §1.2 "DTOs da equipe": comentários de tarefa continuam com o AnexoDto, sem entrega
    public async Task ComentarioDeTarefa_Anexos_SemCampoEntrega()
    {
        var (equipe, _, _) = await CenarioAsync();
        var tarefa = await TarefaAsync(equipe);
        using var formulario = new MultipartFormDataContent { { new StringContent("Rascunho"), "texto" } };
        var parte = new ByteArrayContent(Pdf);
        parte.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        formulario.Add(parte, "anexos", "proposta.pdf");
        using var http = api.NovoHttp();
        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri($"/api/v1/tarefas/{tarefa}/comentarios", UriKind.Relative)) { Content = formulario };
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", equipe.Dono);
        using var resposta = await http.SendAsync(pedido);
        resposta.StatusCode.Should().Be(HttpStatusCode.Created);

        var comentario = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync()).RootElement;
        comentario.GetProperty("anexos")[0].TryGetProperty("entrega", out _).Should().BeFalse();
    }
}
