using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Api.Operacao;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F17, F17d (design D3, D4, D10 e §1.2 "Leitura no portal", "DTO do portal" e "Tempo real"; contrato §11e e §12;
/// segurança §3.3, §6 e §7): o download do portal registra a leitura da entrega, pela conta e pelo link, e o portal só diz
/// se o anexo é entrega.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed partial class LeituraEntregaPortalTests(ApiFixture api)
{
    private const string Portal = "/api/v1/portal";
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\nproposta assinada");

    private static string Download(Guid anexo) => $"{Portal}/anexos/{anexo}/download";

    private static string Detalhe(Guid anexo) => $"/api/v1/anexos/{anexo}/entrega";

    private sealed record Cenario(Equipe Equipe, Guid Cliente, Guid Solicitacao, Guid Entrega, Guid Comum);

    /// <summary>Resposta EXTERNA com proposta.pdf marcada como entrega no envio e arte.png comum.</summary>
    private async Task<(Guid Entrega, Guid Comum)> RespostaAsync(Equipe equipe, Guid solicitacao, string visibilidade = "EXTERNA")
    {
        using var formulario = new MultipartFormDataContent
        {
            { new StringContent("Segue a proposta"), "texto" },
            { new StringContent(visibilidade), "visibilidade" },
        };
        if (visibilidade == "EXTERNA")
            formulario.Add(new StringContent("1"), "entregas");
        foreach (var (nome, conteudo) in new[] { ("arte.png", Png), ("proposta.pdf", Pdf) })
        {
            var parte = new ByteArrayContent(conteudo);
            parte.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            formulario.Add(parte, "anexos", nome);
        }

        using var http = api.NovoHttp();
        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri($"/api/v1/solicitacoes/{solicitacao}/interacoes", UriKind.Relative))
        {
            Content = formulario,
        };
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", equipe.Dono);
        using var resposta = await http.SendAsync(pedido);
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.Created, "corpo: {0}", texto);
        var anexos = JsonDocument.Parse(texto).RootElement.GetProperty("anexos").EnumerateArray().ToList();
        Guid Id(string nome) => anexos.Single(a => a.GetProperty("nomeArquivo").GetString() == nome).GetProperty("id").GetGuid();
        return (Id("proposta.pdf"), Id("arte.png"));
    }

    private async Task<Cenario> CenarioAsync()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var solicitacao = await SolicitacaoAsync(equipe, cliente);
        var (entrega, comum) = await RespostaAsync(equipe, solicitacao);
        return new Cenario(equipe, cliente, solicitacao, entrega, comum);
    }

    private async Task<List<LeituraEntrega>> LeiturasAsync(Guid tenant)
    {
        await using var db = api.DaEquipe(tenant);
        return await db.LeiturasEntrega.AsNoTracking().OrderBy(l => l.PrimeiraEm).ThenBy(l => l.Id).ToListAsync();
    }

    private static async Task<string> BaixarAsync(Equipe equipe, Guid anexo, string token) =>
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Download(anexo), token: token)).GetProperty("url").GetString()!;

    /// <summary>Executa com o relógio adiantado (dentro da validade do token de acesso) e o devolve.</summary>
    private async Task<T> DepoisAsync<T>(TimeSpan quanto, Func<Task<T>> acao)
    {
        var inicio = api.Relogio.Agora;
        api.Relogio.Agora = inicio + quanto;
        try
        {
            return await acao();
        }
        finally
        {
            api.Relogio.Agora = inicio;
        }
    }

    private static async Task<(Guid Id, string Email)> ContatoSemContaAsync(Equipe equipe, Guid cliente, string nome)
    {
        var email = $"contato-{Guid.NewGuid():N}@bomgrao.com.br";
        var contato = await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos", new { nome, email });
        return (Id(contato), email);
    }

    /// <summary>Emite o link da solicitação para o contato e troca pela sessão; devolve o token de acesso e o Id do acesso.</summary>
    private async Task<(string Token, Guid AcessoId)> SessaoDeLinkAsync(Equipe equipe, Guid solicitacao, Guid contato)
    {
        var emitido = await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/acessos-portal", new { contatoId = contato });
        var segredo = TokenDoLink().Match(emitido.GetProperty("link").GetString()!).Groups[1].Value;
        using var http = api.NovoHttp();
        using var resposta = await http.PostAsJsonAsync(new Uri("/api/v1/auth/portal/link", UriKind.Relative), new { token = segredo });
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, "corpo: {0}", texto);
        return (JsonDocument.Parse(texto).RootElement.GetProperty("accessToken").GetString()!, emitido.GetProperty("acessoId").GetGuid());
    }

    [Fact] // F17-16
    public async Task Baixar_EntregaPeloContatoComConta_RecebeELeituraRegistradaComMomentoENome()
    {
        var c = await CenarioAsync();
        var contato = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente);

        var url = await BaixarAsync(c.Equipe, c.Entrega, contato.Token);

        url.Should().NotBeNullOrEmpty();
        var leitura = (await LeiturasAsync(c.Equipe.TenantId)).Should().ContainSingle().Subject;
        leitura.ContatoId.Should().Be(contato.Id);
        leitura.Via.Should().Be(ViaLeitura.Portal);
        leitura.PrimeiraEm.Should().Be(api.Relogio.Agora);
        var detalhe = await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Detalhe(c.Entrega));
        var primeira = detalhe.GetProperty("primeiraLeitura");
        primeira.GetProperty("em").GetDateTimeOffset().Should().Be(api.Relogio.Agora);
        primeira.GetProperty("contato").GetProperty("id").GetGuid().Should().Be(contato.Id);
        primeira.GetProperty("contato").GetProperty("nome").GetString().Should().Be("Marina Souza");
        primeira.GetProperty("via").GetString().Should().Be("PORTAL");
    }

    [Fact] // F17-17
    public async Task Baixar_ContatoQueJaLeu_RecebeDeNovoPrimeiraFicaEUltimaPassaAAgora()
    {
        var c = await CenarioAsync();
        var contato = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente);
        await BaixarAsync(c.Equipe, c.Entrega, contato.Token);
        var primeira = api.Relogio.Agora;

        var url = await DepoisAsync(TimeSpan.FromMinutes(10), () => BaixarAsync(c.Equipe, c.Entrega, contato.Token));

        url.Should().NotBeNullOrEmpty();
        var leitura = (await LeiturasAsync(c.Equipe.TenantId)).Should().ContainSingle().Subject;
        leitura.PrimeiraEm.Should().Be(primeira);
        leitura.UltimaEm.Should().Be(primeira.AddMinutes(10));
        var detalhe = await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Detalhe(c.Entrega));
        detalhe.GetProperty("leituras").GetArrayLength().Should().Be(1);
        detalhe.GetProperty("leituras")[0].GetProperty("ultimaEm").GetDateTimeOffset().Should().Be(primeira.AddMinutes(10));
        var sino = await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/notificacoes");
        sino.GetProperty("itens").EnumerateArray().Count(n => n.GetProperty("categoria").GetString() == "ENTREGAS")
            .Should().Be(1, "só a primeira leitura avisa quem marcou (F17-35)");
        api.Emails.Para(c.Equipe.EmailDono).Count(m => m.Categoria == "aviso-entrega-lida").Should().Be(1);
    }

    [Fact] // F17-18
    public async Task Baixar_PelaSessaoDeLink_LeituraEmNomeDoContatoDoLinkPeloLink()
    {
        var c = await CenarioAsync();
        var (contato, _) = await ContatoSemContaAsync(c.Equipe, c.Cliente, "Carlos Prado");
        var (sessao, _) = await SessaoDeLinkAsync(c.Equipe, c.Solicitacao, contato);

        var url = await BaixarAsync(c.Equipe, c.Entrega, sessao);

        url.Should().NotBeNullOrEmpty();
        var leitura = (await LeiturasAsync(c.Equipe.TenantId)).Should().ContainSingle().Subject;
        leitura.ContatoId.Should().Be(contato);
        leitura.Via.Should().Be(ViaLeitura.Link);
        var detalhe = await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Detalhe(c.Entrega));
        detalhe.GetProperty("primeiraLeitura").GetProperty("contato").GetProperty("nome").GetString().Should().Be("Carlos Prado");
        detalhe.GetProperty("primeiraLeitura").GetProperty("via").GetString().Should().Be("LINK");
    }

    [Fact] // F17-18 e design D4: o mesmo contato, com conta e pelo link, deixa uma leitura por via, cada uma com as suas datas
    public async Task Baixar_MesmoContatoPelaContaEPeloLink_UmaLeituraPorViaSemMisturarAsDatas()
    {
        var c = await CenarioAsync();
        var contato = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente);
        var (sessao, _) = await SessaoDeLinkAsync(c.Equipe, c.Solicitacao, contato.Id);
        await BaixarAsync(c.Equipe, c.Entrega, contato.Token);
        var primeira = api.Relogio.Agora;

        await DepoisAsync(TimeSpan.FromMinutes(7), () => BaixarAsync(c.Equipe, c.Entrega, sessao));
        await DepoisAsync(TimeSpan.FromMinutes(9), () => BaixarAsync(c.Equipe, c.Entrega, contato.Token));

        var leituras = await LeiturasAsync(c.Equipe.TenantId);
        leituras.Should().HaveCount(2);
        leituras.Should().OnlyContain(l => l.ContatoId == contato.Id);
        var portal = leituras.Single(l => l.Via == ViaLeitura.Portal);
        portal.PrimeiraEm.Should().Be(primeira);
        portal.UltimaEm.Should().Be(primeira.AddMinutes(9));
        var link = leituras.Single(l => l.Via == ViaLeitura.Link);
        link.PrimeiraEm.Should().Be(primeira.AddMinutes(7));
        link.UltimaEm.Should().Be(primeira.AddMinutes(7));
    }

    [Fact] // F17-22 a F17-25: anexo de nota INTERNA ou id que não existe: 404 e nenhuma leitura
    public async Task Baixar_AnexoDeNotaInternaOuInexistente_404SemLeitura()
    {
        var c = await CenarioAsync();
        var contato = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente);
        var (_, deNotaInterna) = await RespostaAsync(c.Equipe, c.Solicitacao, "INTERNA");

        await c.Equipe.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Get, Download(deNotaInterna), token: contato.Token);
        await c.Equipe.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Get, Download(Guid.NewGuid()), token: contato.Token);

        (await LeiturasAsync(c.Equipe.TenantId)).Should().BeEmpty();
    }

    [Fact] // F17-19
    public async Task Baixar_ColegaDoMesmoClienteComTodasDoCliente_DuasLeiturasCadaUmaComAsSuasDatas()
    {
        var c = await CenarioAsync();
        var contato = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente);
        var colega = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente, nome: "Rita Alves");
        await BaixarAsync(c.Equipe, c.Entrega, contato.Token);
        var primeira = api.Relogio.Agora;

        await DepoisAsync(TimeSpan.FromMinutes(5), () => BaixarAsync(c.Equipe, c.Entrega, colega.Token));

        var detalhe = await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Detalhe(c.Entrega));
        var leituras = detalhe.GetProperty("leituras").EnumerateArray().ToList();
        leituras.Select(l => l.GetProperty("contato").GetProperty("nome").GetString()).Should().Equal("Marina Souza", "Rita Alves");
        leituras.Select(l => l.GetProperty("primeiraEm").GetDateTimeOffset()).Should().Equal(primeira, primeira.AddMinutes(5));
        detalhe.GetProperty("primeiraLeitura").GetProperty("contato").GetProperty("id").GetGuid().Should().Be(contato.Id);
    }

    [Fact] // F17-20
    public async Task Baixar_AnexoDaEquipeSemMarca_RecebeComoHojeENadaRegistrado()
    {
        var c = await CenarioAsync();
        var contato = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente);

        var url = await BaixarAsync(c.Equipe, c.Comum, contato.Token);

        url.Should().NotBeNullOrEmpty();
        (await LeiturasAsync(c.Equipe.TenantId)).Should().BeEmpty();
    }

    [Fact] // F17-21
    public async Task BaixarPelaEquipe_Entrega_RecebeSemLeituraNemMudarASituacao()
    {
        var c = await CenarioAsync();
        var leitor = await c.Equipe.ComPapelAsync(Papel.NomeLeitor);

        await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/anexos/{c.Entrega}/download");
        await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/anexos/{c.Entrega}/download", token: leitor);

        (await LeiturasAsync(c.Equipe.TenantId)).Should().BeEmpty();
        var detalhe = await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Detalhe(c.Entrega));
        detalhe.GetProperty("primeiraLeitura").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact] // F17-22
    public async Task Baixar_SessaoDeLinkDeOutraSolicitacaoRevogadaOuExpirada_NegadoSemLeitura()
    {
        var c = await CenarioAsync();
        var (contato, _) = await ContatoSemContaAsync(c.Equipe, c.Cliente, "Carlos Prado");
        var outra = await SolicitacaoAsync(c.Equipe, c.Cliente);
        var (deOutra, _) = await SessaoDeLinkAsync(c.Equipe, outra, contato);
        var (revogada, acesso) = await SessaoDeLinkAsync(c.Equipe, c.Solicitacao, contato);
        await c.Equipe.EsperarAsync(
            HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/solicitacoes/{c.Solicitacao}/acessos-portal/{acesso}");
        var (expirada, _) = await SessaoDeLinkAsync(c.Equipe, c.Solicitacao, contato);

        await c.Equipe.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Get, Download(c.Entrega), token: deOutra);
        await c.Equipe.EsperarAsync(HttpStatusCode.Unauthorized, HttpMethod.Get, Download(c.Entrega), token: revogada);
        await DepoisAsync(TimeSpan.FromDays(31), () =>
            c.Equipe.EsperarAsync(HttpStatusCode.Unauthorized, HttpMethod.Get, Download(c.Entrega), token: expirada));

        (await LeiturasAsync(c.Equipe.TenantId)).Should().BeEmpty();
    }

    [Fact] // F17-23
    public async Task Baixar_ContatoDeOutroClienteDaMesmaEmpresa_404SemLeitura()
    {
        var c = await CenarioAsync();
        var outroCliente = await ClienteAsync(c.Equipe, "Oficina do Zé");
        var deOutroCliente = await ContatosDoPortal.CriarAsync(api, c.Equipe, outroCliente);

        await c.Equipe.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Get, Download(c.Entrega), token: deOutroCliente.Token);

        (await LeiturasAsync(c.Equipe.TenantId)).Should().BeEmpty();
    }

    [Fact] // F17-24
    public async Task Baixar_EscopoSoAsPropriasNaSolicitacaoDeColega_404SemLeitura()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var colega = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: "Rita Alves");
        var proprias = await ContatosDoPortal.CriarAsync(api, equipe, cliente, "PROPRIAS");
        var daColega = Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/solicitacoes", new
        {
            clienteId = cliente, contatoId = colega.Id, titulo = "Proposta do evento", prioridade = "MEDIA",
        }));
        var (entrega, _) = await RespostaAsync(equipe, daColega);

        await equipe.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Get, Download(entrega), token: proprias.Token);

        (await LeiturasAsync(equipe.TenantId)).Should().BeEmpty();
        await BaixarAsync(equipe, entrega, colega.Token);
        (await LeiturasAsync(equipe.TenantId)).Should().ContainSingle().Which.ContatoId.Should().Be(colega.Id);
    }

    [Fact] // F17-25
    public async Task Baixar_ContatoOuSessaoDeLinkDeOutraEmpresa_404SemLeituraEmNenhuma()
    {
        var c = await CenarioAsync();
        var outra = await Equipe.CriarAsync(api);
        var clienteDaOutra = await ClienteAsync(outra);
        var contatoDaOutra = await ContatosDoPortal.CriarAsync(api, outra, clienteDaOutra);
        var solicitacaoDaOutra = await SolicitacaoAsync(outra, clienteDaOutra);
        var (contatoDoLink, _) = await ContatoSemContaAsync(outra, clienteDaOutra, "Carlos Prado");
        var (linkDaOutra, _) = await SessaoDeLinkAsync(outra, solicitacaoDaOutra, contatoDoLink);

        await c.Equipe.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Get, Download(c.Entrega), token: contatoDaOutra.Token);
        await c.Equipe.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Get, Download(c.Entrega), token: linkDaOutra);

        (await LeiturasAsync(c.Equipe.TenantId)).Should().BeEmpty();
        (await LeiturasAsync(outra.TenantId)).Should().BeEmpty();
    }

    [Theory] // F17-26
    [InlineData("CANCELADA")]
    [InlineData("FECHADA")]
    public async Task Baixar_SolicitacaoEncerrada_RecebeELeituraRegistrada(string status)
    {
        var c = await CenarioAsync();
        var contato = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente);
        if (status == "CANCELADA")
        {
            await c.Equipe.EsperarAsync(
                HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/solicitacoes/{c.Solicitacao}/cancelamento", new { motivo = "Cliente desistiu" });
        }
        else
        {
            await c.Equipe.EsperarAsync(
                HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/solicitacoes/{c.Solicitacao}/resolucao", new { solucao = new { texto = "Feito" } });
            await c.Equipe.EsperarAsync(
                HttpStatusCode.OK, HttpMethod.Post, $"{Portal}/solicitacoes/{c.Solicitacao}/aprovacao", token: contato.Token);
        }

        var solicitacao = await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/solicitacoes/{c.Solicitacao}");
        solicitacao.GetProperty("status").GetString().Should().Be(status);

        await BaixarAsync(c.Equipe, c.Entrega, contato.Token);

        (await LeiturasAsync(c.Equipe.TenantId)).Should().ContainSingle().Which.ContatoId.Should().Be(contato.Id);
    }

    [Fact] // F17-27
    public async Task Detalhe_ContatosQueLeramInativadoOuSemAcesso_LeiturasContinuamComONome()
    {
        var c = await CenarioAsync();
        var contato = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente);
        var colega = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente, nome: "Rita Alves");
        await BaixarAsync(c.Equipe, c.Entrega, contato.Token);
        await BaixarAsync(c.Equipe, c.Entrega, colega.Token);

        await c.Equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{c.Cliente}/contatos/{contato.Id}");
        await c.Equipe.EsperarAsync(
            HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{c.Cliente}/contatos/{colega.Id}/acesso-portal");

        var detalhe = await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Detalhe(c.Entrega));
        detalhe.GetProperty("leituras").EnumerateArray().Select(l => l.GetProperty("contato").GetProperty("nome").GetString())
            .Should().Equal("Marina Souza", "Rita Alves");
        detalhe.GetProperty("primeiraLeitura").GetProperty("contato").GetProperty("nome").GetString().Should().Be("Marina Souza");
        (await LeiturasAsync(c.Equipe.TenantId)).Should().HaveCount(2);
    }

    [Theory] // F17-28 (o "nenhum aviso" no só leitura é o F17-53, no F17e)
    [InlineData("VENCIDA")]
    [InlineData("CANCELADA")]
    public async Task Baixar_EmpresaSomenteLeitura_RecebeELeituraRegistradaEEntregaLida(string situacao)
    {
        var c = await CenarioAsync();
        var contato = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente);
        await SituacaoAsync(c.Equipe.TenantId, situacao);

        var url = await BaixarAsync(c.Equipe, c.Entrega, contato.Token);

        url.Should().NotBeNullOrEmpty();
        (await LeiturasAsync(c.Equipe.TenantId)).Should().ContainSingle().Which.ContatoId.Should().Be(contato.Id);
        var detalhe = await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Detalhe(c.Entrega));
        detalhe.GetProperty("primeiraLeitura").GetProperty("contato").GetProperty("id").GetGuid().Should().Be(contato.Id);
    }

    [Fact] // F17-46: a aprovação vale sem abrir os arquivos e a entrega continua não lida (pergunta 8: sem ligação entre as duas)
    public async Task Aprovar_ComEntregasNaoLidas_AprovaEEntregasContinuamNaoLidas()
    {
        var c = await CenarioAsync();
        var contato = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente);
        await c.Equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/solicitacoes/{c.Solicitacao}/resolucao", new { solucao = new { texto = "Feito" } });

        var aprovada = await c.Equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Post, $"{Portal}/solicitacoes/{c.Solicitacao}/aprovacao", token: contato.Token);

        aprovada.GetProperty("encerrada").GetBoolean().Should().BeTrue("a aprovação vale como sempre (RF-POR-06)");
        var solicitacao = await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/solicitacoes/{c.Solicitacao}");
        solicitacao.GetProperty("status").GetString().Should().Be("FECHADA");
        (await LeiturasAsync(c.Equipe.TenantId)).Should().BeEmpty("aprovar não conta como abrir a entrega");
        var detalhe = await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Detalhe(c.Entrega));
        detalhe.GetProperty("primeiraLeitura").ValueKind.Should().Be(JsonValueKind.Null);
        var naoLidas = await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/solicitacoes?entregaNaoLida=true");
        naoLidas.GetProperty("itens").EnumerateArray().Select(Id).Should().Contain(c.Solicitacao);

        // A tela de aprovação lê as entregas da conversa; depois de aprovar, o contato ainda as abre e só então fica lida.
        var conversa = await c.Equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Get, $"{Portal}/solicitacoes/{c.Solicitacao}/interacoes", token: contato.Token);
        conversa.EnumerateArray().SelectMany(i => i.GetProperty("anexos").EnumerateArray())
            .Where(a => a.GetProperty("entrega").GetBoolean()).Select(a => a.GetProperty("id").GetGuid())
            .Should().Equal(c.Entrega);
    }

    [Fact] // F17-45: nenhuma resposta do portal traz leitura, quem marcou ou quando; nota INTERNA continua fora
    public async Task Portal_ConversaDetalheEDownload_SoDizSeEEntregaSemLeiturasNemQuemMarcou()
    {
        var c = await CenarioAsync();
        await RespostaAsync(c.Equipe, c.Solicitacao, "INTERNA");
        var contato = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente);
        var colega = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente, nome: "Rita Alves");
        await BaixarAsync(c.Equipe, c.Entrega, colega.Token);
        await BaixarAsync(c.Equipe, c.Entrega, contato.Token);

        var conversa = await c.Equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Get, $"{Portal}/solicitacoes/{c.Solicitacao}/interacoes", token: contato.Token);
        var detalhe = await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Portal}/solicitacoes/{c.Solicitacao}", token: contato.Token);
        var download = await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Download(c.Entrega), token: contato.Token);

        conversa.GetArrayLength().Should().Be(1, "a nota INTERNA, com os anexos, não aparece");
        var anexos = conversa[0].GetProperty("anexos").EnumerateArray().ToList();
        anexos.Should().HaveCount(2);
        foreach (var anexo in anexos)
        {
            anexo.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo("id", "nomeArquivo", "tipoConteudo", "tamanhoBytes", "entrega");
        }

        anexos.ToDictionary(a => a.GetProperty("id").GetGuid(), a => a.GetProperty("entrega").GetBoolean())
            .Should().BeEquivalentTo(new Dictionary<Guid, bool> { [c.Entrega] = true, [c.Comum] = false });
        download.EnumerateObject().Select(p => p.Name).Should().Equal("url");
        foreach (var texto in new[] { conversa.GetRawText(), detalhe.GetRawText() })
        {
            texto.Should().NotContainEquivalentOf("leitura").And.NotContainEquivalentOf("marcad").And.NotContainEquivalentOf("lida")
                .And.NotContain("Rita Alves").And.NotContain(colega.Id.ToString());
        }
    }

    [Fact] // F17-47: o log da API não leva nome nem e-mail do contato (RNF-OPS-01); a tabela é conferida na integração
    public async Task Baixar_Entrega_LogSemNomeNemEmailDoContato()
    {
        var c = await CenarioAsync();
        var contato = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente);
        var logs = new LogsCapturados(LogLevel.Information);
        await using var app = await api.NovaApiAsync(
            new Dictionary<string, string?> { ["Logs:Formato"] = "json" },
            servicos: s => s.AddSingleton<ILoggerProvider>(logs));
        logs.Formatador = app.Services.GetServices<ConsoleFormatter>().OfType<FormatadorLogJson>().Single();
        using var http = app.GetTestClient();
        using var pedido = new HttpRequestMessage(HttpMethod.Get, new Uri(Download(c.Entrega), UriKind.Relative));
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", contato.Token);

        using var resposta = await http.SendAsync(pedido);

        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        (await LeiturasAsync(c.Equipe.TenantId)).Should().ContainSingle();
        var todas = string.Join('\n', logs.Linhas.Select(l => l.ToString()));
        todas.Should().NotContain("Marina Souza").And.NotContain(contato.Email);
    }

    [Fact] // F17-50
    public async Task Nome_ContatoQueLeuRenomeado_ConversaEDetalheComONomeAtualEDatasViaEColegaIguais()
    {
        var c = await CenarioAsync();
        var contato = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente);
        var colega = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente, nome: "Rita Alves");
        await BaixarAsync(c.Equipe, c.Entrega, contato.Token);
        await DepoisAsync(TimeSpan.FromMinutes(5), () => BaixarAsync(c.Equipe, c.Entrega, colega.Token));
        var antes = await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Detalhe(c.Entrega));

        await c.Equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Patch, $"/api/v1/clientes/{c.Cliente}/contatos/{contato.Id}",
            new { nome = "Marina Souza Prado", email = contato.Email });

        var depois = await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Detalhe(c.Entrega));
        var leituras = depois.GetProperty("leituras").EnumerateArray().ToList();
        leituras.Select(l => l.GetProperty("contato").GetProperty("nome").GetString()).Should().Equal("Marina Souza Prado", "Rita Alves");
        foreach (var campo in new[] { "primeiraEm", "ultimaEm", "via" })
        {
            leituras.Select(l => l.GetProperty(campo).ToString())
                .Should().Equal(antes.GetProperty("leituras").EnumerateArray().Select(l => l.GetProperty(campo).ToString()));
        }

        depois.GetProperty("primeiraLeitura").GetProperty("em").GetDateTimeOffset()
            .Should().Be(antes.GetProperty("primeiraLeitura").GetProperty("em").GetDateTimeOffset(), "a situação \"lida\" não muda");
        depois.GetProperty("primeiraLeitura").GetProperty("contato").GetProperty("nome").GetString().Should().Be("Marina Souza Prado");
        var conversa = await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/solicitacoes/{c.Solicitacao}/interacoes");
        var naConversa = conversa[0].GetProperty("anexos").EnumerateArray()
            .Single(a => a.GetProperty("id").GetGuid() == c.Entrega).GetProperty("entrega").GetProperty("primeiraLeitura");
        naConversa.GetProperty("contato").GetProperty("nome").GetString().Should().Be("Marina Souza Prado");
        naConversa.GetProperty("via").GetString().Should().Be("PORTAL");
        var naoLidas = await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/solicitacoes?entregaNaoLida=true");
        naoLidas.GetProperty("itens").EnumerateArray().Select(Id).Should()
            .NotContain(c.Solicitacao, "a entrega continua lida e não volta ao filtro \"entrega não lida\" (F17-40)");
    }

    [Fact] // design §1.2 "Tempo real"; contrato §11e: a leitura sinaliza a solicitação para a equipe
    public async Task Baixar_Entrega_SinalDaSolicitacaoPeloTempoReal()
    {
        var c = await CenarioAsync();
        var contato = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente);
        using var http = api.NovoHttp();
        using var pedido = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/v1/eventos", UriKind.Relative));
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", c.Equipe.Dono);
        using var resposta = await http.SendAsync(pedido, HttpCompletionOption.ResponseHeadersRead);
        using var leitor = new StreamReader(await resposta.Content.ReadAsStreamAsync());
        await EsperarLinhaAsync(leitor, "retry:");

        await BaixarAsync(c.Equipe, c.Entrega, contato.Token);

        (await EsperarLinhaAsync(leitor, "data:")).Should().Be($"data: {{\"tipo\":\"solicitacao\",\"id\":\"{c.Solicitacao}\"}}");
    }

    [Fact] // design §1.2 "Tempo real": a leitura repetida (a última leitura mudou) também sinaliza a solicitação
    public async Task Baixar_EntregaDeNovo_SinalDaSolicitacaoPeloTempoRealDeNovo()
    {
        var c = await CenarioAsync();
        var contato = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente);
        await BaixarAsync(c.Equipe, c.Entrega, contato.Token);
        using var http = api.NovoHttp();
        using var pedido = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/v1/eventos", UriKind.Relative));
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", c.Equipe.Dono);
        using var resposta = await http.SendAsync(pedido, HttpCompletionOption.ResponseHeadersRead);
        using var leitor = new StreamReader(await resposta.Content.ReadAsStreamAsync());
        await EsperarLinhaAsync(leitor, "retry:");

        await DepoisAsync(TimeSpan.FromMinutes(3), () => BaixarAsync(c.Equipe, c.Entrega, contato.Token));

        (await EsperarLinhaAsync(leitor, "data:")).Should().Be($"data: {{\"tipo\":\"solicitacao\",\"id\":\"{c.Solicitacao}\"}}");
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

    private async Task SituacaoAsync(Guid tenantId, string situacao)
    {
        var desde = api.Relogio.Agora.ToUniversalTime();
        await using var db = api.DaEquipe(tenantId);
        await db.Database.ExecuteSqlAsync(
            $"UPDATE tenants SET situacao = {situacao}, somente_leitura_desde = {desde} WHERE id = {tenantId}");
    }

    [GeneratedRegex(@"/portal/l/([A-Za-z0-9_-]{43})$")]
    private static partial Regex TokenDoLink();
}
