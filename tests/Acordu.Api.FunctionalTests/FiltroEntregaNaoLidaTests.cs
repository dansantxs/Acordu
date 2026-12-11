using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F17, F17f (design D8 e notas da divisão; contrato §7; read side §8e e §11): o filtro <c>entregaNaoLida</c> da
/// lista de solicitações. O plano da consulta (F17-43 na CI) fica em <c>PlanoFiltroEntregaNaoLidaTests</c>, nos testes de
/// integração.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class FiltroEntregaNaoLidaTests(ApiFixture api)
{
    private const string Erros = "https://acordu.app.br/erros/";
    private const string Lista = "/api/v1/solicitacoes";
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\nproposta assinada");

    private static IEnumerable<Guid> Ids(JsonElement pagina) => pagina.GetProperty("itens").EnumerateArray().Select(Id);

    private static async Task<Guid> SolicitacaoAsync(Equipe equipe, Guid cliente, string titulo = "Ajustar banner da campanha") =>
        Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, Lista, new { clienteId = cliente, titulo, prioridade = "MEDIA" }));

    /// <summary>Resposta EXTERNA com <paramref name="arquivos"/> PDFs; os das posições em <paramref name="entregas"/> vão marcados como entrega.</summary>
    private async Task<List<Guid>> RespostaAsync(Equipe equipe, Guid solicitacao, int arquivos, params int[] entregas)
    {
        using var formulario = new MultipartFormDataContent
        {
            { new StringContent("Segue o material"), "texto" },
            { new StringContent("EXTERNA"), "visibilidade" },
        };
        foreach (var posicao in entregas)
            formulario.Add(new StringContent(posicao.ToString(System.Globalization.CultureInfo.InvariantCulture)), "entregas");
        for (var i = 0; i < arquivos; i++)
        {
            var parte = new ByteArrayContent(Pdf);
            parte.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            formulario.Add(parte, "anexos", $"arquivo-{i}.pdf");
        }

        using var http = api.NovoHttp();
        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri($"{Lista}/{solicitacao}/interacoes", UriKind.Relative))
        {
            Content = formulario,
        };
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", equipe.Dono);
        using var resposta = await http.SendAsync(pedido);
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.Created, "corpo: {0}", texto);
        var anexos = JsonDocument.Parse(texto).RootElement.GetProperty("anexos").EnumerateArray().ToList();
        return [.. Enumerable.Range(0, arquivos)
            .Select(i => anexos.Single(a => a.GetProperty("nomeArquivo").GetString() == $"arquivo-{i}.pdf").GetProperty("id").GetGuid())];
    }

    /// <summary>O contato pede o arquivo pelo portal: a leitura da entrega fica registrada (F17d).</summary>
    private static Task<JsonElement> LerAsync(Equipe equipe, Guid anexo, ContatoComAcesso contato) =>
        equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/portal/anexos/{anexo}/download", token: contato.Token);

    /// <summary>Solicitação com uma entrega que ninguém leu.</summary>
    private async Task<Guid> ComEntregaNaoLidaAsync(Equipe equipe, Guid cliente, string titulo = "Proposta comercial")
    {
        var solicitacao = await SolicitacaoAsync(equipe, cliente, titulo);
        await RespostaAsync(equipe, solicitacao, 1, 0);
        return solicitacao;
    }

    [Fact] // F17-40
    public async Task Listar_EntregaNaoLida_SoAsComAoMenosUmaEntregaSemNenhumaLeitura()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente);
        var colega = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: "Rita Alves");

        var naoLida = await ComEntregaNaoLidaAsync(equipe, cliente, "Entrega não lida");

        var lida = await SolicitacaoAsync(equipe, cliente, "Entrega lida por um contato só");
        var deLida = (await RespostaAsync(equipe, lida, 1, 0)).Single();
        await LerAsync(equipe, deLida, contato);

        var todasLidas = await SolicitacaoAsync(equipe, cliente, "Duas entregas, cada uma lida por um contato");
        var deTodasLidas = await RespostaAsync(equipe, todasLidas, 2, 0, 1);
        await LerAsync(equipe, deTodasLidas[0], contato);
        await LerAsync(equipe, deTodasLidas[1], colega);

        var mista = await SolicitacaoAsync(equipe, cliente, "Uma entrega lida e outra não");
        var deMista = await RespostaAsync(equipe, mista, 2, 0, 1);
        await LerAsync(equipe, deMista[0], contato);

        var desmarcada = await SolicitacaoAsync(equipe, cliente, "Entrega desmarcada");
        var deDesmarcada = (await RespostaAsync(equipe, desmarcada, 1, 0)).Single();
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/anexos/{deDesmarcada}/entrega");

        var semEntrega = await SolicitacaoAsync(equipe, cliente, "Anexo comum, sem entrega");
        await RespostaAsync(equipe, semEntrega, 1);
        var semNada = await SolicitacaoAsync(equipe, cliente, "Sem mensagem");

        var filtradas = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Lista}?entregaNaoLida=true");
        var semFiltro = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Lista}?entregaNaoLida=false");

        Ids(filtradas).Should().BeEquivalentTo([naoLida, mista]);
        filtradas.GetProperty("total").GetInt32().Should().Be(2, "o total da página segue o filtro");
        Ids(semFiltro).Should().BeEquivalentTo([naoLida, lida, todasLidas, mista, desmarcada, semEntrega, semNada], "false não filtra");
    }

    [Fact] // F17-41
    public async Task Listar_EntregaNaoLidaComStatusResponsavelECliente_SoAsQuePassamEmTodos()
    {
        var equipe = await Equipe.CriarAsync(api);
        var eu = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu")).GetProperty("usuarioId").GetGuid();
        var padaria = await ClienteAsync(equipe);
        var oficina = await ClienteAsync(equipe, "Oficina Dois Irmãos");

        // A resposta ao cliente já põe a solicitação EM_ANDAMENTO.
        async Task<Guid> ComigoAsync(Guid id)
        {
            await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Patch, $"{Lista}/{id}", new
            {
                titulo = "Proposta comercial", prioridade = "MEDIA", responsavelId = eu,
            });
            return id;
        }

        var todos = await ComigoAsync(await ComEntregaNaoLidaAsync(equipe, padaria));
        var aguardandoTerceiro = await ComEntregaNaoLidaAsync(equipe, padaria);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"{Lista}/{aguardandoTerceiro}/aguardando-terceiro");
        var deOutroCliente = await ComigoAsync(await ComEntregaNaoLidaAsync(equipe, oficina));
        var semEntrega = await SolicitacaoAsync(equipe, padaria);
        await RespostaAsync(equipe, semEntrega, 1);
        await ComigoAsync(semEntrega);

        var porStatus = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Lista}?entregaNaoLida=true&status=EM_ANDAMENTO");
        var porResponsavel = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Lista}?entregaNaoLida=true&responsavelId={eu}");
        var porCliente = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Lista}?entregaNaoLida=true&clienteId={padaria}");
        var semResponsavel = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Lista}?entregaNaoLida=true&semResponsavel=true");
        var tudoJunto = await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Get, $"{Lista}?entregaNaoLida=true&status=EM_ANDAMENTO&responsavelId={eu}&clienteId={padaria}");

        Ids(porStatus).Should().BeEquivalentTo([todos, deOutroCliente]);
        Ids(porResponsavel).Should().BeEquivalentTo([todos, deOutroCliente]);
        Ids(porCliente).Should().BeEquivalentTo([todos, aguardandoTerceiro]);
        Ids(semResponsavel).Should().Equal(aguardandoTerceiro);
        Ids(tudoJunto).Should().Equal(todos);
        tudoJunto.GetProperty("total").GetInt32().Should().Be(1);
    }

    [Fact] // F17-42
    public async Task Listar_EntregaNaoLidaEmDuasEmpresas_CadaUmaVeSoAsSuas()
    {
        var empresa = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        var daEmpresa = await ComEntregaNaoLidaAsync(empresa, await ClienteAsync(empresa));
        var daOutra = await ComEntregaNaoLidaAsync(outra, await ClienteAsync(outra));

        var vistaPelaEmpresa = await empresa.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Lista}?entregaNaoLida=true");
        var vistaPelaOutra = await outra.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Lista}?entregaNaoLida=true");

        Ids(vistaPelaEmpresa).Should().Equal(daEmpresa);
        Ids(vistaPelaOutra).Should().Equal(daOutra);
    }

    [Theory] // F17-40: bordas do valor do filtro
    [InlineData("", false)]
    [InlineData("False", false)]
    [InlineData("TRUE", true)]
    [InlineData("True", true)]
    public async Task Listar_EntregaNaoLidaComValorVazioOuEmOutraCaixa_SoOTrueFiltra(string valor, bool filtra)
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente);
        var naoLida = await ComEntregaNaoLidaAsync(equipe, cliente, "Entrega não lida");
        var lida = await SolicitacaoAsync(equipe, cliente, "Entrega lida");
        await LerAsync(equipe, (await RespostaAsync(equipe, lida, 1, 0)).Single(), contato);

        var pagina = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Lista}?entregaNaoLida={valor}");

        if (filtra)
            Ids(pagina).Should().Equal(naoLida);
        else
            Ids(pagina).Should().BeEquivalentTo([naoLida, lida], "vazio e false não filtram");
    }

    [Fact] // F17-40: paginação e total com o filtro
    public async Task Listar_EntregaNaoLidaPaginada_TotalSegueOFiltroEAsPaginasNaoRepetem()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente);
        var naoLidas = new List<Guid>();
        for (var i = 0; i < 3; i++)
            naoLidas.Add(await ComEntregaNaoLidaAsync(equipe, cliente, $"Entrega não lida {i}"));
        var lida = await SolicitacaoAsync(equipe, cliente, "Entrega lida");
        await LerAsync(equipe, (await RespostaAsync(equipe, lida, 1, 0)).Single(), contato);

        var primeira = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Lista}?entregaNaoLida=true&pagina=1&tamanhoPagina=2");
        var segunda = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Lista}?entregaNaoLida=true&pagina=2&tamanhoPagina=2");

        Ids(primeira).Should().HaveCount(2);
        Ids(segunda).Should().HaveCount(1);
        primeira.GetProperty("total").GetInt32().Should().Be(3);
        segunda.GetProperty("total").GetInt32().Should().Be(3);
        Ids(primeira).Concat(Ids(segunda)).Should().BeEquivalentTo(naoLidas).And.NotContain(lida);
    }

    [Theory] // F17-51
    [InlineData("TALVEZ")]
    [InlineData("0")]
    [InlineData("%20")]
    public async Task Listar_EntregaNaoLidaComOutroValorInvalido_400NoCampo(string valor)
    {
        var equipe = await Equipe.CriarAsync(api);

        var corpo = await equipe.EsperarAsync(HttpStatusCode.BadRequest, HttpMethod.Get, $"{Lista}?entregaNaoLida={valor}");

        corpo.GetProperty("errors").TryGetProperty("entregaNaoLida", out _).Should().BeTrue();
    }

    [Theory] // F17-51
    [InlineData("talvez")]
    [InlineData("1")]
    [InlineData("sim")]
    public async Task Listar_EntregaNaoLidaComValorInvalido_400NoCampoENadaListado(string valor)
    {
        var equipe = await Equipe.CriarAsync(api);
        await ComEntregaNaoLidaAsync(equipe, await ClienteAsync(equipe));

        var corpo = await equipe.EsperarAsync(HttpStatusCode.BadRequest, HttpMethod.Get, $"{Lista}?entregaNaoLida={valor}");

        corpo.GetProperty("type").GetString().Should().Be(Erros + "validacao");
        corpo.GetProperty("errors").TryGetProperty("entregaNaoLida", out _).Should().BeTrue("o erro vem no campo do filtro");
        corpo.TryGetProperty("itens", out _).Should().BeFalse("nada é listado");
    }
}
