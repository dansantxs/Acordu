using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Api.Jobs;
using Acordu.Api.Operacao;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F15, F15i (F15-23, F15-30 a F15-32, F15-37, F15-40 a F15-45, F15-56, F15-86; RF-SOL-11, RF-SOL-13, RF-POR-05,
/// RF-SOL-09; design D3, D6, D12 e §1.2; contrato §18): o contato responde, pelo programa de e-mail, a um aviso da
/// solicitação; a resposta chega ao endereço da conversa pela rota de entrada, como o Worker entrega, e entra na conversa
/// com os mesmos efeitos de uma resposta pelo portal. F15j (F15-33 a F15-36, F15-38, F15-39, F15-46; design D13 e §1.2):
/// só o texto novo, sem a citação; o colega do cliente responde; quem não é contato do cliente vai à triagem; a encerrada
/// abre outra; os anexos recusados viram a nota do sistema e o aviso a quem respondeu.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class RespostaPorEmailTests(ApiFixture api)
{
    private const string Fronteira = "fronteira-da-resposta";
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

    /// <summary>Empresa com o recebimento ligado, um cliente e um contato (sem conta no portal) com e-mail próprio.</summary>
    private async Task<Cenario> CenarioAsync(bool confirmar = true)
    {
        var equipe = await Equipe.CriarAsync(api, confirmar);
        await EntradaPorEmail.LigarAsync(equipe);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var email = $"carlos-{Guid.NewGuid():N}@bomgrao.com.br";
        var contato = Cenarios.Id(await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos", new { nome = "Carlos Prado", email }));
        return new Cenario(equipe, cliente, contato, email, await EntradaPorEmail.EnderecoAsync(api, equipe.TenantId));
    }

    /// <summary>A solicitação aberta pelo e-mail do contato, com o endereço da conversa (lido do banco: a empresa pode não avisar).</summary>
    private async Task<Aberta> AbertaPorEmailAsync(Cenario c, string? de = null)
    {
        var remetente = de ?? c.Email;
        await EntradaPorEmail.EntregarAsync(
            api, c.Endereco, EntradaPorEmail.Mime($"Carlos Prado <{remetente}>", "Forno parou de novo", EntradaPorEmail.NovoMessageId()),
            remetente);
        var lista = await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/solicitacoes?ordem=-abertaEm");
        var item = lista.GetProperty("itens")[0];
        var id = Cenarios.Id(item);
        return new Aberta(id, item.GetProperty("numero").GetInt32(), await ConversaAsync(c, id));
    }

    private async Task<string> ConversaAsync(Cenario c, Guid solicitacao)
    {
        await using var db = api.DaEquipe(c.Equipe.TenantId);
        var token = (await db.ConversasPorEmail.AsNoTracking().SingleAsync(x => x.SolicitacaoId == solicitacao)).Token;
        return c.Endereco.Replace("@", $"+{token}@", StringComparison.Ordinal);
    }

    /// <summary>A resposta do contato, como o programa de e-mail dele monta: <c>Re:</c> do aviso, para o endereço da conversa.</summary>
    private static byte[] Resposta(
        string de, Aberta aberta, string corpo = "Liguei de novo e nada.", string? messageId = null, string cabecalhos = "") =>
        EntradaPorEmail.Mime(
            $"Carlos Prado <{de}>", $"Re: Re: Forno parou de novo (#{aberta.Numero})", messageId ?? EntradaPorEmail.NovoMessageId(),
            corpo, cabecalhos: cabecalhos, para: aberta.Conversa);

    private async Task ResponderAsync(Cenario c, Aberta aberta, byte[] mime, string? autenticidade = EntradaPorEmail.Autenticado) =>
        await EntradaPorEmail.EntregarAsync(api, aberta.Conversa, mime, c.Email, autenticidade);

    private static async Task<List<JsonElement>> InteracoesAsync(Equipe equipe, Guid solicitacao) =>
        [.. (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/solicitacoes/{solicitacao}/interacoes"))
            .EnumerateArray()];

    private static async Task<JsonElement> DetalheAsync(Equipe equipe, Guid solicitacao) =>
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/solicitacoes/{solicitacao}");

    private static async Task<List<JsonElement>> SeguidasAsync(Equipe equipe, string? token = null) =>
        [.. (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/notificacoes", token: token))
            .GetProperty("itens").EnumerateArray().Where(n => n.GetProperty("categoria").GetString() == "SEGUIDAS")];

    private static async Task ComentarAsync(Equipe equipe, Guid solicitacao, string texto = "Qual o modelo do forno?") =>
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/interacoes",
            new { texto, visibilidade = "EXTERNA" });

    [Fact] // F15-30 (e a resposta ao aviso de solicitação INTERNA, que o F15-51 diz cair aqui)
    public async Task Responder_EmAndamento_MensagemExternaDoContatoNoCanalEmailEOResponsavelEOsSeguidoresAvisados()
    {
        var c = await CenarioAsync();
        var membro = await c.Equipe.ComPapelAsync(Papel.NomeMembro);
        var eu = await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu", token: membro);
        var id = Cenarios.Id(await c.Equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/solicitacoes", new
        {
            clienteId = c.Cliente, contatoId = c.Contato, titulo = "Forno parou de novo", prioridade = "MEDIA",
            responsavelId = eu.GetProperty("usuarioId").GetGuid(),
        }));
        await ComentarAsync(c.Equipe, id);
        await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Put, "/api/v1/notificacoes/preferencias", new
        {
            categorias = new[] { new { categoria = "SEGUIDAS", email = true } },
        }, membro);
        var numero = (await DetalheAsync(c.Equipe, id)).GetProperty("numero").GetInt32();
        var conversa = api.Emails.Para(c.Email).Last(m => m.Categoria == "aviso-mensagem").ResponderPara!;
        var aberta = new Aberta(id, numero, conversa);

        await ResponderAsync(c, aberta, Resposta(c.Email, aberta, "Liguei de novo e nada.\r\nO modelo é o FX-200."));

        var mensagem = (await InteracoesAsync(c.Equipe, id)).Should().ContainSingle(i => i.GetProperty("autorEhCliente").GetBoolean()).Subject;
        mensagem.GetProperty("autorEhCliente").GetBoolean().Should().BeTrue();
        mensagem.GetProperty("autor").GetProperty("nome").GetString().Should().Be("Carlos Prado");
        mensagem.GetProperty("visibilidade").GetString().Should().Be("EXTERNA");
        mensagem.GetProperty("canal").GetString().Should().Be("EMAIL");
        mensagem.GetProperty("texto").GetString().Should().Be("Liguei de novo e nada.\nO modelo é o FX-200.");
        (await DetalheAsync(c.Equipe, id)).GetProperty("status").GetString().Should().Be("EM_ANDAMENTO");
        var titulo = $"O cliente respondeu em #{numero} Forno parou de novo";
        (await SeguidasAsync(c.Equipe, membro)).Should().ContainSingle(n => n.GetProperty("titulo").GetString() == titulo,
            "o responsável segue a solicitação e é avisado como numa resposta pelo portal");
        (await SeguidasAsync(c.Equipe)).Should().ContainSingle(n => n.GetProperty("titulo").GetString() == titulo,
            "quem abriu e comentou também segue");
        api.Emails.Para(eu.GetProperty("email").GetString()!)
            .Should().ContainSingle(m => m.Categoria == "aviso-seguidas" && m.Assunto == titulo, "o e-mail ao seguidor respeita a preferência dele");
        await using var db = api.DaEquipe(c.Equipe.TenantId);
        var registro = await db.EmailsRecebidos.AsNoTracking().SingleAsync();
        registro.Resultado.Should().Be(ResultadoEntradaEmail.Mensagem);
        registro.SolicitacaoId.Should().Be(id);
    }

    [Fact] // F15-31
    public async Task Responder_AguardandoCliente_MensagemEntraEVoltaAEmAndamento()
    {
        var c = await CenarioAsync();
        var aberta = await AbertaPorEmailAsync(c);
        await ComentarAsync(c.Equipe, aberta.Id);
        await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/solicitacoes/{aberta.Id}/aguardando-cliente");

        await ResponderAsync(c, aberta, Resposta(c.Email, aberta, "O modelo é o FX-200."));

        (await DetalheAsync(c.Equipe, aberta.Id)).GetProperty("status").GetString().Should().Be("EM_ANDAMENTO", "como no portal (RF-POR-05)");
        (await InteracoesAsync(c.Equipe, aberta.Id)).Should().ContainSingle(i => i.GetProperty("autorEhCliente").GetBoolean())
            .Which.GetProperty("texto").GetString().Should().Be("O modelo é o FX-200.");
    }

    [Fact] // F15-32
    public async Task Responder_Resolvida_MensagemEntraEContinuaResolvida()
    {
        var c = await CenarioAsync();
        var aberta = await AbertaPorEmailAsync(c);
        await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/solicitacoes/{aberta.Id}/resolucao",
            new { solucao = new { texto = "Resistência trocada" } });
        var resolvidaEm = (await DetalheAsync(c.Equipe, aberta.Id)).GetProperty("resolvidaEm").GetDateTimeOffset();

        await ResponderAsync(c, aberta, Resposta(c.Email, aberta, "Obrigado, mas ainda esquenta pouco."));

        var detalhe = await DetalheAsync(c.Equipe, aberta.Id);
        detalhe.GetProperty("status").GetString().Should().Be("RESOLVIDA", "reabrir é reprovar, com motivo, pelo link do aviso");
        detalhe.GetProperty("resolvidaEm").GetDateTimeOffset().Should().Be(resolvidaEm);
        (await InteracoesAsync(c.Equipe, aberta.Id)).Should().ContainSingle(i => i.GetProperty("autorEhCliente").GetBoolean())
            .Which.GetProperty("texto").GetString().Should().Be("Obrigado, mas ainda esquenta pouco.");
    }

    [Fact] // F15-45: a resposta não zera nem adia o prazo do fechamento automático
    public async Task Diario_ResolvidaComRespostaPorEmail_FechaNoPrazoContadoDaResolucao()
    {
        var c = await CenarioAsync();
        await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Put, "/api/v1/configuracoes/portal", new { diasFechamentoAutomatico = 2 });
        var aberta = await AbertaPorEmailAsync(c);
        await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/solicitacoes/{aberta.Id}/resolucao",
            new { solucao = new { texto = "Resistência trocada" } });
        var resolvidaEm = (await DetalheAsync(c.Equipe, aberta.Id)).GetProperty("resolvidaEm").GetDateTimeOffset();

        // Um dia depois da resolução o contato responde; o diário roda dois dias e uma hora depois da resolução (só um dia
        // e uma hora depois da resposta): se a resposta reiniciasse o prazo, a solicitação ficaria RESOLVIDA.
        var inicio = api.Relogio.Agora;
        JsonElement resultado;
        try
        {
            api.Relogio.Agora = inicio.AddDays(1);
            await ResponderAsync(c, aberta, Resposta(c.Email, aberta, "Ainda esquenta pouco."));
            api.Relogio.Agora = inicio.AddDays(2).AddHours(1);
            using var http = api.NovoHttp();
            using var requisicao = new HttpRequestMessage(HttpMethod.Post, new Uri("/internal/jobs/diario", UriKind.Relative));
            requisicao.Headers.Add(JobsEndpoints.CabecalhoToken, ApiFixture.TokenJobs);
            using var resposta = await http.SendAsync(requisicao);
            resposta.StatusCode.Should().Be(HttpStatusCode.OK);
            resultado = await resposta.Content.ReadFromJsonAsync<JsonElement>();
        }
        finally
        {
            api.Relogio.Agora = inicio;
        }

        resultado.GetProperty("fechadas").GetInt32().Should().BeGreaterThanOrEqualTo(1);
        var detalhe = await DetalheAsync(c.Equipe, aberta.Id);
        detalhe.GetProperty("status").GetString().Should().Be("FECHADA");
        detalhe.GetProperty("resolvidaEm").GetDateTimeOffset().Should().Be(resolvidaEm);
        (await InteracoesAsync(c.Equipe, aberta.Id)).Should().Contain(i => i.GetProperty("autorEhCliente").GetBoolean(),
            "a resposta entrou antes do fechamento");
    }

    [Fact] // F15-23
    public async Task Responder_MesmaRespostaDuasVezes_UmaMensagemEOsAvisosUmaVez()
    {
        var c = await CenarioAsync();
        var aberta = await AbertaPorEmailAsync(c);
        await ComentarAsync(c.Equipe, aberta.Id);
        var mime = Resposta(c.Email, aberta);

        await ResponderAsync(c, aberta, mime);
        await ResponderAsync(c, aberta, mime);

        (await InteracoesAsync(c.Equipe, aberta.Id)).Count(i => i.GetProperty("autorEhCliente").GetBoolean()).Should().Be(1);
        (await SeguidasAsync(c.Equipe)).Count(n => n.GetProperty("titulo").GetString()!.StartsWith("O cliente respondeu", StringComparison.Ordinal))
            .Should().Be(1, "o aviso da mensagem sai uma vez");
        await using var db = api.DaEquipe(c.Equipe.TenantId);
        (await db.EmailsRecebidos.CountAsync(e => e.Resultado == ResultadoEntradaEmail.Mensagem)).Should().Be(1);
    }

    [Fact] // F15-23: a corrida de duas entregas iguais também deixa uma mensagem só
    public async Task Responder_MesmaRespostaEmParalelo_UmaMensagemSo()
    {
        var c = await CenarioAsync();
        var aberta = await AbertaPorEmailAsync(c);
        var mime = Resposta(c.Email, aberta);

        await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => ResponderAsync(c, aberta, mime)));

        await using var db = api.DaEquipe(c.Equipe.TenantId);
        (await db.Interacoes.CountAsync(i => i.SolicitacaoId == aberta.Id)).Should().Be(1);
        (await db.EmailsRecebidos.CountAsync(e => e.Resultado == ResultadoEntradaEmail.Mensagem)).Should().Be(1);
    }

    [Fact] // F15-56: o próprio contato não recebe aviso da mensagem dele
    public async Task Responder_PorEmail_OProprioContatoNaoRecebeAviso()
    {
        var c = await CenarioAsync();
        var aberta = await AbertaPorEmailAsync(c);
        await ComentarAsync(c.Equipe, aberta.Id);
        var antes = api.Emails.Para(c.Email).Count;

        await ResponderAsync(c, aberta, Resposta(c.Email, aberta));

        (await InteracoesAsync(c.Equipe, aberta.Id)).Should().Contain(i => i.GetProperty("autorEhCliente").GetBoolean());
        api.Emails.Para(c.Email).Should().HaveCount(antes, "como na resposta pelo portal");
    }

    [Fact] // F15-37: "#N" no assunto, sem o endereço da conversa, é e-mail novo
    public async Task Entregar_AssuntoComONumeroAoEnderecoDaEmpresa_AbreOutraSemEntrarNaAnterior()
    {
        var c = await CenarioAsync();
        var aberta = await AbertaPorEmailAsync(c);

        await EntradaPorEmail.EntregarAsync(api, c.Endereco, EntradaPorEmail.Mime(
            $"Carlos Prado <{c.Email}>", $"Re: Forno parou de novo (#{aberta.Numero})", EntradaPorEmail.NovoMessageId(), "Mais uma coisa."),
            c.Email);

        var lista = await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/solicitacoes");
        lista.GetProperty("total").GetInt32().Should().Be(2, "segue as regras de e-mail novo (F15-10)");
        var nova = lista.GetProperty("itens").EnumerateArray().Single(s => Cenarios.Id(s) != aberta.Id);
        (await DetalheAsync(c.Equipe, Cenarios.Id(nova))).GetProperty("descricao").GetString().Should().Be("Mais uma coisa.");
        (await InteracoesAsync(c.Equipe, aberta.Id)).Should().BeEmpty("nada entra na #N");
    }

    [Theory] // F15-40: endereço adulterado ou de conversa que não existe mais; na empresa do endereço, segue como e-mail novo
    [InlineData("adulterado")]
    [InlineData("expurgado")]
    public async Task Responder_EnderecoQueNaoEDeConversaNenhuma_SegueComoEmailNovo(string caso)
    {
        var c = await CenarioAsync();
        var aberta = await AbertaPorEmailAsync(c);
        var destino = aberta.Conversa;
        if (caso == "adulterado")
        {
            var mais = destino.IndexOf('+', StringComparison.Ordinal);
            var trocado = destino[mais + 1] == 'a' ? "b" : "a";
            destino = destino.Remove(mais + 1, 1).Insert(mais + 1, trocado);
        }
        else
        {
            await using var db = api.DaEquipe(c.Equipe.TenantId);
            await db.Database.ExecuteSqlAsync($"DELETE FROM conversas_por_email WHERE solicitacao_id = {aberta.Id}");
        }

        await EntradaPorEmail.EntregarAsync(api, destino, Resposta(c.Email, aberta with { Conversa = destino }), c.Email);

        var lista = await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/solicitacoes");
        lista.GetProperty("total").GetInt32().Should().Be(2, "o remetente é conhecido: abre como e-mail novo");
        (await InteracoesAsync(c.Equipe, aberta.Id)).Should().BeEmpty("nada entra na solicitação do token");
    }

    [Fact] // F15-40: o token de uma conversa da empresa B no endereço da empresa A não leva a B
    public async Task Responder_TokenDeOutraEmpresaNoEnderecoDeA_NadaEmBETriagemEmA()
    {
        var a = await CenarioAsync();
        var b = await CenarioAsync();
        var emB = await AbertaPorEmailAsync(b);
        var codigoA = a.Endereco[..a.Endereco.IndexOf('@', StringComparison.Ordinal)];
        var codigoB = b.Endereco[..b.Endereco.IndexOf('@', StringComparison.Ordinal)];
        var destino = emB.Conversa.Replace(codigoB + "+", codigoA + "+", StringComparison.Ordinal);

        await EntradaPorEmail.EntregarAsync(api, destino, Resposta(b.Email, emB with { Conversa = destino }), b.Email);

        (await InteracoesAsync(b.Equipe, emB.Id)).Should().BeEmpty("nada entra em solicitação de outra empresa");
        await using (var dbB = api.DaEquipe(b.Equipe.TenantId))
            (await dbB.EmailsRecebidos.CountAsync()).Should().Be(1, "só o da abertura em B");
        await using var dbA = api.DaEquipe(a.Equipe.TenantId);
        (await dbA.Solicitacoes.CountAsync()).Should().Be(0);
        var item = await dbA.ItensTriagemEmail.AsNoTracking().SingleAsync();
        item.Motivo.Should().Be(MotivoTriagem.Desconhecido, "em A, o remetente não é contato: segue as regras da triagem");
        (await dbA.EmailsRecebidos.AsNoTracking().SingleAsync()).Resultado.Should().Be(ResultadoEntradaEmail.Triagem);
    }

    [Fact] // F15-41
    public async Task Responder_EmpresaNaoLiberada_MensagemEntraSemAvisoAoContato()
    {
        var c = await CenarioAsync(confirmar: false);
        var aberta = await AbertaPorEmailAsync(c);

        await ResponderAsync(c, aberta, Resposta(c.Email, aberta));

        (await InteracoesAsync(c.Equipe, aberta.Id)).Should().ContainSingle(i => i.GetProperty("autorEhCliente").GetBoolean());
        api.Emails.Para(c.Email).Should().BeEmpty("nenhum aviso sai ao contato, como hoje");
    }

    [Theory] // F15-42
    [InlineData("VENCIDA")]
    [InlineData("CANCELADA")]
    public async Task Responder_EmpresaSoLeitura_NadaGravadoNemRespondido(string situacao)
    {
        var c = await CenarioAsync();
        var aberta = await AbertaPorEmailAsync(c);
        var avisos = api.Emails.Para(c.Email).Count;
        var desde = api.Relogio.Agora.ToUniversalTime();
        await using (var db = api.DaEquipe(c.Equipe.TenantId))
        {
            await db.Database.ExecuteSqlAsync(
                $"UPDATE tenants SET situacao = {situacao}, somente_leitura_desde = {desde} WHERE id = {c.Equipe.TenantId}");
        }

        await ResponderAsync(c, aberta, Resposta(c.Email, aberta));

        await using var depois = api.DaEquipe(c.Equipe.TenantId);
        (await depois.Interacoes.CountAsync()).Should().Be(0);
        (await depois.EmailsRecebidos.CountAsync()).Should().Be(1, "só o da abertura");
        api.Emails.Para(c.Email).Should().HaveCount(avisos, "nada é respondido");
    }

    [Fact] // F15-43
    public async Task Responder_RecebimentoDesligadoDepoisDoAviso_NadaGravado()
    {
        var c = await CenarioAsync();
        var aberta = await AbertaPorEmailAsync(c);
        api.Emails.Para(c.Email).Should().Contain(m => m.ResponderPara == aberta.Conversa, "o aviso saiu com o recebimento ligado");
        await EntradaPorEmail.LigarAsync(c.Equipe, ligado: false);

        await ResponderAsync(c, aberta, Resposta(c.Email, aberta));

        await using var db = api.DaEquipe(c.Equipe.TenantId);
        (await db.Interacoes.CountAsync()).Should().Be(0);
        (await db.EmailsRecebidos.CountAsync()).Should().Be(1, "só o da abertura (F15-05)");
    }

    [Fact] // F15-44: o contato com conta vê a mensagem como dele, com os anexos, no canal E-mail
    public async Task Portal_RespostaPorEmailDoContatoComConta_VeComoDeleComOsAnexosNoCanalEmail()
    {
        var c = await CenarioAsync();
        var comConta = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente, "PROPRIAS", "Marina Souza");
        var aberta = await AbertaPorEmailAsync(c, comConta.Email);

        await EntradaPorEmail.EntregarAsync(api, aberta.Conversa, ComFoto(comConta.Email, aberta, "Segue a foto do painel."), comConta.Email);

        var noPortal = await c.Equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/portal/solicitacoes/{aberta.Id}/interacoes", token: comConta.Token);
        var mensagem = noPortal.EnumerateArray().Should().ContainSingle().Subject;
        DeleComAFotoNoCanalEmail(mensagem, "Marina Souza");
    }

    [Fact] // F15-44: pela sessão do link do aviso (contato sem conta), o mesmo
    public async Task Portal_RespostaPorEmailVistaPeloLinkDoAviso_VeComoDeleComOsAnexosNoCanalEmail()
    {
        var c = await CenarioAsync();
        var aberta = await AbertaPorEmailAsync(c);
        var acesso = await TrocarAsync(api.Emails.TokenDe(c.Email, "aviso-recebida"));

        await EntradaPorEmail.EntregarAsync(api, aberta.Conversa, ComFoto(c.Email, aberta, "Segue a foto do painel."), c.Email);

        var noPortal = await c.Equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/portal/solicitacoes/{aberta.Id}/interacoes", token: acesso);
        DeleComAFotoNoCanalEmail(noPortal.EnumerateArray().Should().ContainSingle().Subject, "Carlos Prado");
        await using var db = api.DaEquipe(c.Equipe.TenantId);
        var anexo = (await db.Interacoes.AsNoTracking().SingleAsync(i => i.SolicitacaoId == aberta.Id)).Anexos.Should().ContainSingle().Subject;
        anexo.ChaveArmazenamento.Should().StartWith($"{c.Equipe.TenantId}/{aberta.Id}/", "a chave da solicitação (segurança §7)");
        api.Arquivos.Conteudo(anexo.ChaveArmazenamento).Should().Equal(Png);
    }

    [Theory] // F15-86: a resposta automática ao endereço da conversa é ignorada, sem mensagem nem aviso (sem laço)
    [InlineData("Auto-Submitted: auto-replied\r\n")]
    [InlineData("X-Autoreply: yes\r\n")]
    [InlineData("Precedence: bulk\r\n")]
    public async Task RespostaAutomatica_AoEnderecoDaConversa_IgnoradaSemMensagemNemAviso(string cabecalho)
    {
        var c = await CenarioAsync();
        var aberta = await AbertaPorEmailAsync(c);
        await ComentarAsync(c.Equipe, aberta.Id);
        var aoContato = api.Emails.Para(c.Email).Count;
        var aEquipe = api.Emails.Para(c.Equipe.EmailDono).Count;
        var seguidas = (await SeguidasAsync(c.Equipe)).Count;

        await ResponderAsync(c, aberta, Resposta(c.Email, aberta, "Estou de férias até o dia 20.", cabecalhos: cabecalho));

        (await InteracoesAsync(c.Equipe, aberta.Id)).Should().NotContain(i => i.GetProperty("autorEhCliente").GetBoolean());
        api.Emails.Para(c.Email).Should().HaveCount(aoContato, "nenhum novo aviso sai");
        api.Emails.Para(c.Equipe.EmailDono).Should().HaveCount(aEquipe);
        (await SeguidasAsync(c.Equipe)).Should().HaveCount(seguidas);
        await using var db = api.DaEquipe(c.Equipe.TenantId);
        (await db.EmailsRecebidos.CountAsync(e => e.Resultado == ResultadoEntradaEmail.Ignorado)).Should().Be(1);
    }

    [Fact] // F15-38: o colega C2 (PROPRIAS) responde; a mensagem é dele, os avisos seguem só ao C1, e C2 continua sem ver
    public async Task Responder_ColegaDoCliente_MensagemDoColegaAvisosSoAoContatoEColegaPropriasSemVer()
    {
        var c = await CenarioAsync();
        var aberta = await AbertaPorEmailAsync(c);
        var colega = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente, "PROPRIAS", "Marta Lima");
        var avisosDoColega = api.Emails.Para(colega.Email).Count;

        await EntregarDeAsync(colega.Email, aberta, Resposta(colega.Email, aberta, "Sou a Marta, colega do Carlos. Parou de novo."));

        var mensagem = (await InteracoesAsync(c.Equipe, aberta.Id)).Should().ContainSingle(i => i.GetProperty("autorEhCliente").GetBoolean()).Subject;
        mensagem.GetProperty("autor").GetProperty("id").GetGuid().Should().NotBe(c.Contato);
        mensagem.GetProperty("autor").GetProperty("nome").GetString().Should().Be("Marta Lima");
        mensagem.GetProperty("canal").GetString().Should().Be("EMAIL");
        mensagem.GetProperty("visibilidade").GetString().Should().Be("EXTERNA");
        mensagem.GetProperty("texto").GetString().Should().Be("Sou a Marta, colega do Carlos. Parou de novo.");
        (await DetalheAsync(c.Equipe, aberta.Id)).GetProperty("contato").GetProperty("id").GetGuid().Should().Be(c.Contato);

        await ComentarAsync(c.Equipe, aberta.Id, "Vamos mandar o técnico.");

        api.Emails.Para(c.Email).Should().Contain(m => m.Categoria == "aviso-mensagem", "o aviso vai ao contato da solicitação");
        api.Emails.Para(colega.Email).Should().HaveCount(avisosDoColega, "e só a ele");
        await c.Equipe.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Get, $"/api/v1/portal/solicitacoes/{aberta.Id}", token: colega.Token);
        (await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/portal/solicitacoes", token: colega.Token))
            .GetProperty("itens").EnumerateArray().Should().BeEmpty("PROPRIAS continua sem ver a solicitação do C1 (RNF-SEG-02)");
        await using var db = api.DaEquipe(c.Equipe.TenantId);
        (await db.EmailsRecebidos.AsNoTracking().SingleAsync(e => e.Resultado == ResultadoEntradaEmail.Mensagem)).SolicitacaoId
            .Should().Be(aberta.Id);
    }

    [Theory] // F15-39 (e F15-26): quem não é contato ativo do cliente da solicitação vai à triagem, com a solicitação respondida
    [InlineData("outro-cliente", MotivoTriagem.NaoContatoDaSolicitacao)]
    [InlineData("desconhecido", MotivoTriagem.NaoContatoDaSolicitacao)]
    [InlineData("contato-inativo", MotivoTriagem.NaoContatoDaSolicitacao)]
    [InlineData("cliente-inativo", MotivoTriagem.NaoContatoDaSolicitacao)]
    [InlineData("sem-autenticidade", MotivoTriagem.RemetenteNaoConfirmado)]
    public async Task Responder_QuemNaoEContatoAtivoDoCliente_TriagemComASolicitacaoRespondidaENadaNaSolicitacao(string caso, MotivoTriagem motivo)
    {
        var c = await CenarioAsync();
        var aberta = await AbertaPorEmailAsync(c);
        var remetente = c.Email;
        var autenticidade = EntradaPorEmail.Autenticado;
        switch (caso)
        {
            case "outro-cliente":
                remetente = $"paulo-{Guid.NewGuid():N}@outrapadaria.com.br";
                var outro = await Cenarios.ClienteAsync(c.Equipe, "Outra Padaria");
                await c.Equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{outro}/contatos",
                    new { nome = "Paulo Reis", email = remetente });
                break;
            case "desconhecido":
                remetente = $"estranho-{Guid.NewGuid():N}@exemplo.com";
                break;
            case "contato-inativo":
                await c.Equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{c.Cliente}/contatos/{c.Contato}");
                break;
            case "cliente-inativo":
                await c.Equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{c.Cliente}");
                break;
            default:
                autenticidade = "fail";
                break;
        }
        var avisos = api.Emails.Para(remetente).Count;

        await EntradaPorEmail.EntregarAsync(
            api, aberta.Conversa, Resposta(remetente, aberta, "Liguei de novo e nada.\r\n\r\n> Recebemos sua solicitação"), remetente,
            autenticidade);

        await using var db = api.DaEquipe(c.Equipe.TenantId);
        var item = await db.ItensTriagemEmail.AsNoTracking().SingleAsync();
        item.Motivo.Should().Be(motivo);
        item.SolicitacaoRespondidaId.Should().Be(aberta.Id, "a indicação da solicitação a que ele respondeu");
        item.RemetenteEmail.Should().Be(remetente);
        item.Texto.Should().Be("Liguei de novo e nada.");
        (await db.Interacoes.CountAsync(i => i.SolicitacaoId == aberta.Id)).Should().Be(0, "nada entra na solicitação (isolamento por cliente)");
        (await db.Solicitacoes.CountAsync()).Should().Be(1, "nem abre outra");
        (await db.EmailsRecebidos.CountAsync(e => e.Resultado == ResultadoEntradaEmail.Triagem)).Should().Be(1);
        api.Emails.Para(remetente).Should().HaveCount(avisos, "nada é respondido");
    }

    [Theory] // F15-33 (pergunta 3): nada entra na FECHADA ou CANCELADA; abre-se outra do cliente, de quem respondeu, "Continuação: <título>"
    [InlineData("cancelada", false)]
    [InlineData("fechada", false)]
    [InlineData("cancelada", true)]
    public async Task Responder_SolicitacaoEncerrada_NadaEntraEAbreOutraDeQuemRespondeuEmContinuacao(string status, bool doColega)
    {
        var c = await CenarioAsync();
        var aberta = await AbertaPorEmailAsync(c);
        if (status == "fechada")
            await FecharAsync(c, aberta);
        else
            await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/solicitacoes/{aberta.Id}/cancelamento",
                new { motivo = "Cliente desistiu" });
        var (remetente, contato, nome) = (c.Email, c.Contato, "Carlos Prado");
        if (doColega)
        {
            remetente = $"marta-{Guid.NewGuid():N}@bomgrao.com.br";
            nome = "Marta Lima";
            contato = Cenarios.Id(await c.Equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post,
                $"/api/v1/clientes/{c.Cliente}/contatos", new { nome, email = remetente }));
        }
        var antes = api.Emails.Para(remetente).Count;
        var citacao = $"Em qua., 25 de nov. de 2026 às 10:00, Acordu <{aberta.Conversa}> escreveu:\r\n> Recebemos sua solicitação #{aberta.Numero}";

        await EntregarDeAsync(remetente, aberta, Resposta(remetente, aberta, $"O forno parou outra vez.\r\n\r\n{citacao}"));

        (await InteracoesAsync(c.Equipe, aberta.Id)).Should().NotContain(i => i.GetProperty("autorEhCliente").GetBoolean(),
            "nada entra na encerrada (RF-SOL-13)");
        (await DetalheAsync(c.Equipe, aberta.Id)).GetProperty("status").GetString().Should().Be(status == "fechada" ? "FECHADA" : "CANCELADA");
        var lista = await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/solicitacoes?ordem=-abertaEm");
        lista.GetProperty("itens").GetArrayLength().Should().Be(2);
        var novaId = Cenarios.Id(lista.GetProperty("itens")[0]);
        novaId.Should().NotBe(aberta.Id);
        var nova = await DetalheAsync(c.Equipe, novaId);
        nova.GetProperty("status").GetString().Should().Be("ABERTA");
        nova.GetProperty("origem").GetString().Should().Be("EMAIL");
        nova.GetProperty("cliente").GetProperty("id").GetGuid().Should().Be(c.Cliente);
        nova.GetProperty("contato").GetProperty("id").GetGuid().Should().Be(contato, "quem respondeu é quem escreveu");
        nova.GetProperty("contato").GetProperty("nome").GetString().Should().Be(nome);
        nova.GetProperty("titulo").GetString().Should().Be("Continuação: Forno parou de novo",
            "o título da anterior, não o assunto da resposta (F15-11)");
        nova.GetProperty("descricao").GetString().Should().Be($"Em continuação à solicitação #{aberta.Numero}\n\nO forno parou outra vez.");
        var numero = nova.GetProperty("numero").GetInt32();
        var recebida = api.Emails.Para(remetente).Skip(antes).Should().ContainSingle("o aviso de recebida da nova vai a quem respondeu").Subject;
        recebida.Categoria.Should().Be("aviso-recebida");
        recebida.Texto.Should().Contain($"Recebemos sua solicitação #{numero}");
        await using var db = api.DaEquipe(c.Equipe.TenantId);
        (await db.EmailsRecebidos.AsNoTracking().SingleAsync(e => e.Resultado == ResultadoEntradaEmail.Solicitacao && e.SolicitacaoId == novaId))
            .Should().NotBeNull();
        (await db.ItensTriagemEmail.CountAsync()).Should().Be(0);
    }

    [Fact] // F15-33 com F15-18: empresa não liberada, a nova nasce sem o aviso de recebida
    public async Task Responder_EncerradaEmpresaNaoLiberada_AbreOutraSemAvisoDeRecebida()
    {
        var c = await CenarioAsync(confirmar: false);
        var aberta = await AbertaPorEmailAsync(c);
        await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/solicitacoes/{aberta.Id}/cancelamento",
            new { motivo = "Cliente desistiu" });

        await ResponderAsync(c, aberta, Resposta(c.Email, aberta, "O forno parou outra vez."));

        (await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/solicitacoes"))
            .GetProperty("itens").GetArrayLength().Should().Be(2);
        api.Emails.Para(c.Email).Should().BeEmpty();
    }

    [Theory] // F15-34 (com F15-38): os válidos na mensagem; os recusados na nota do sistema e num aviso a quem respondeu, só com o número, sem link
    [InlineData(false)]
    [InlineData(true)]
    public async Task Responder_ComAnexoRecusado_ValidoNaMensagemNotaDoSistemaEAvisoAQuemRespondeu(bool doColega)
    {
        var c = await CenarioAsync();
        var aberta = await AbertaPorEmailAsync(c);
        var remetente = c.Email;
        if (doColega)
        {
            remetente = $"marta-{Guid.NewGuid():N}@bomgrao.com.br";
            await c.Equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{c.Cliente}/contatos",
                new { nome = "Marta Lima", email = remetente });
        }
        var antesContato = api.Emails.Para(c.Email).Count;
        var antes = api.Emails.Para(remetente).Count;

        await EntregarDeAsync(remetente, aberta, ComFotoEPrograma(remetente, aberta, "Segue a foto do painel."));

        var interacoes = await InteracoesAsync(c.Equipe, aberta.Id);
        var mensagem = interacoes.Should().ContainSingle(i => i.GetProperty("autorEhCliente").GetBoolean()).Subject;
        mensagem.GetProperty("texto").GetString().Should().Be("Segue a foto do painel.");
        mensagem.GetProperty("anexos").EnumerateArray().Should().ContainSingle()
            .Which.GetProperty("nomeArquivo").GetString().Should().Be("painel.png");
        var nota = interacoes.Should().ContainSingle(i => i.GetProperty("autorSistema").GetBoolean()).Subject;
        nota.GetProperty("visibilidade").GetString().Should().Be("INTERNA");
        nota.GetProperty("canal").GetString().Should().Be("EMAIL");
        nota.GetProperty("texto").GetString().Should().Contain("programa.exe").And.Contain("tipo de arquivo não permitido");
        var aviso = api.Emails.Para(remetente).Skip(antes).Should().ContainSingle().Subject;
        aviso.Categoria.Should().Be("aviso-anexos-recusados");
        aviso.Texto.Should().Contain($"Recebemos o seu e-mail na solicitação #{aberta.Numero}.")
            .And.NotContain("Forno parou de novo", "o aviso cita só o número, sem o título")
            .And.Contain("Estes arquivos do seu e-mail não entraram na solicitação:")
            .And.Contain("- programa.exe (tipo de arquivo não permitido)")
            .And.NotContain("painel.png")
            .And.NotContain("/portal/", "sem link de acesso");
        aviso.ResponderPara.Should().Be(aberta.Conversa, "responder ao aviso volta à conversa");
        if (doColega)
            api.Emails.Para(c.Email).Should().HaveCount(antesContato, "o aviso dos recusados é de quem respondeu");
        await using var db = api.DaEquipe(c.Equipe.TenantId);
        var registro = await db.EmailsRecebidos.AsNoTracking().SingleAsync(e => e.Resultado == ResultadoEntradaEmail.Mensagem);
        registro.Recusados!.Itens.Should().ContainSingle().Which.NomeArquivo.Should().Be("programa.exe");
    }

    [Fact] // F15-34 com F15-41: empresa não liberada, a nota fica e nenhum aviso sai
    public async Task Responder_ComAnexoRecusadoEmpresaNaoLiberada_NotaSemAviso()
    {
        var c = await CenarioAsync(confirmar: false);
        var aberta = await AbertaPorEmailAsync(c);

        await ResponderAsync(c, aberta, ComFotoEPrograma(c.Email, aberta, "Segue a foto do painel."));

        (await InteracoesAsync(c.Equipe, aberta.Id)).Should().ContainSingle(i => i.GetProperty("autorSistema").GetBoolean());
        api.Emails.Para(c.Email).Should().BeEmpty();
    }

    [Theory] // F15-35 e F15-46: a mensagem guarda só o texto novo, sem a citação do aviso, e a assinatura fica
    [InlineData("gmail")]
    [InlineData("outlook")]
    [InlineData("html")]
    public async Task Responder_ComACitacaoDoAviso_MensagemSoComOTextoNovoEAAssinatura(string programa)
    {
        var c = await CenarioAsync();
        var aberta = await AbertaPorEmailAsync(c);
        var aviso = api.Emails.Para(c.Email).Last(m => m.Categoria == "aviso-recebida");
        aviso.Texto.Should().StartWith(Acordu.Application.Notificacoes.Canais.CanalEmail.LinhaMarcadora, "o aviso que o contato cita");
        const string Novo = "Liguei de novo e nada.\r\n\r\n--\r\nCarlos Prado\r\nPadaria Bom Grão";
        var citado = string.Join("\r\n", aviso.Texto.Split('\n').Select(l => "> " + l.TrimEnd('\r')));
        var mime = programa switch
        {
            "gmail" => Resposta(c.Email, aberta, $"{Novo}\r\n\r\nEm qua., 25 de nov. de 2026 às 10:00, Acordu <{aberta.Conversa}> escreveu:\r\n{citado}"),
            "outlook" => Resposta(c.Email, aberta, $"{Novo}\r\n\r\n________________________________\r\nDe: Acordu <{aberta.Conversa}>\r\n"
                + $"Enviado: quarta-feira, 25 de novembro de 2026 10:00\r\nPara: Carlos Prado\r\nAssunto: {aviso.Assunto}\r\n\r\n{aviso.Texto}"),
            _ => EntradaPorEmail.Mime(
                $"Carlos Prado <{c.Email}>", $"Re: {aviso.Assunto}", EntradaPorEmail.NovoMessageId(),
                "<div>Liguei de novo e nada.<br><br>--<br>Carlos Prado<br>Padaria Bom Grão</div>"
                + $"<div class=\"gmail_quote\"><div class=\"gmail_attr\">Em qua., Acordu escreveu:</div><blockquote>{aviso.Texto}</blockquote></div>",
                "text/html; charset=utf-8", para: aberta.Conversa),
        };

        await ResponderAsync(c, aberta, mime);

        (await InteracoesAsync(c.Equipe, aberta.Id)).Should().ContainSingle(i => i.GetProperty("autorEhCliente").GetBoolean())
            .Which.GetProperty("texto").GetString().Should().Be("Liguei de novo e nada.\n\n--\nCarlos Prado\nPadaria Bom Grão");
    }

    [Fact] // F15-36: só a citação, sem texto novo nem anexo: nenhuma mensagem, nenhum aviso; só o registro
    public async Task Responder_SoComACitacao_NenhumaMensagemNemAviso()
    {
        var c = await CenarioAsync();
        var aberta = await AbertaPorEmailAsync(c);
        await ComentarAsync(c.Equipe, aberta.Id);
        var aviso = api.Emails.Para(c.Email).Last(m => m.Categoria == "aviso-mensagem");
        var citado = string.Join("\r\n", aviso.Texto.Split('\n').Select(l => "> " + l.TrimEnd('\r')));
        var avisos = api.Emails.Para(c.Email).Count;
        var seguidas = (await SeguidasAsync(c.Equipe)).Count;

        await ResponderAsync(c, aberta, Resposta(c.Email, aberta, $"\r\nEm qua., 25 de nov. de 2026 às 10:00, Acordu escreveu:\r\n{citado}"));

        (await InteracoesAsync(c.Equipe, aberta.Id)).Should().NotContain(i => i.GetProperty("autorEhCliente").GetBoolean());
        (await SeguidasAsync(c.Equipe)).Should().HaveCount(seguidas, "ninguém é avisado");
        api.Emails.Para(c.Email).Should().HaveCount(avisos);
        await using var db = api.DaEquipe(c.Equipe.TenantId);
        (await db.ItensTriagemEmail.CountAsync()).Should().Be(0);
        (await db.Solicitacoes.CountAsync()).Should().Be(1);
        (await db.EmailsRecebidos.CountAsync(e => e.Resultado == ResultadoEntradaEmail.Ignorado)).Should().Be(1, "só o registro");
    }

    [Theory] // F15-39 antes de F15-36 e F15-33: quem não é contato do cliente vai à triagem, mesmo vazia, da encerrada ou com dois From
    [InlineData("vazia")]
    [InlineData("encerrada")]
    [InlineData("varios-from")]
    public async Task Responder_NaoContatoComRespostaVaziaEncerradaOuVariosFrom_TriagemSemAbrirOutraNemIgnorar(string caso)
    {
        var c = await CenarioAsync();
        var aberta = await AbertaPorEmailAsync(c);
        var remetente = $"estranho-{Guid.NewGuid():N}@exemplo.com";
        var de = remetente;
        var corpo = "Posso ajudar?";
        switch (caso)
        {
            case "vazia":
                corpo = string.Empty;
                break;
            case "encerrada":
                await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/solicitacoes/{aberta.Id}/cancelamento",
                    new { motivo = "Cliente desistiu" });
                break;
            default:
                de = $"{remetente}, {c.Email}";
                break;
        }
        var mime = EntradaPorEmail.Mime(
            $"Fulano <{de}>", $"Re: Forno parou de novo (#{aberta.Numero})", EntradaPorEmail.NovoMessageId(), corpo, para: aberta.Conversa);

        await EntradaPorEmail.EntregarAsync(api, aberta.Conversa, mime, remetente);

        await using var db = api.DaEquipe(c.Equipe.TenantId);
        var item = await db.ItensTriagemEmail.AsNoTracking().SingleAsync();
        item.Motivo.Should().Be(MotivoTriagem.NaoContatoDaSolicitacao);
        item.SolicitacaoRespondidaId.Should().Be(aberta.Id);
        (await db.Interacoes.CountAsync(i => i.SolicitacaoId == aberta.Id && i.AutorEhCliente)).Should().Be(0);
        (await db.Solicitacoes.CountAsync()).Should().Be(1, "nem abre outra");
        (await db.EmailsRecebidos.CountAsync(e => e.Resultado == ResultadoEntradaEmail.Triagem)).Should().Be(1);
        api.Emails.Para(remetente).Should().BeEmpty("nada é respondido");
    }

    [Fact] // F15-34 e RNF-SEG-03: a nota do sistema e a citação nunca chegam ao portal, só a mensagem e os anexos válidos
    public async Task Portal_RespostaComAnexoRecusado_NotaDoSistemaECitacaoNuncaAparecem()
    {
        var c = await CenarioAsync();
        var comConta = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente, "PROPRIAS", "Marina Souza");
        var aberta = await AbertaPorEmailAsync(c, comConta.Email);

        await EntregarDeAsync(comConta.Email, aberta, ComFotoEPrograma(comConta.Email, aberta, "Segue a foto do painel.\r\n\r\n> Recebemos sua solicitação"));

        (await InteracoesAsync(c.Equipe, aberta.Id)).Should().Contain(i => i.GetProperty("autorSistema").GetBoolean(), "a equipe vê a nota");
        var noPortal = await c.Equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/portal/solicitacoes/{aberta.Id}/interacoes", token: comConta.Token);
        var mensagem = noPortal.EnumerateArray().Should().ContainSingle().Subject;
        mensagem.GetProperty("daEquipe").GetBoolean().Should().BeFalse();
        mensagem.GetProperty("texto").GetString().Should().Be("Segue a foto do painel.");
        mensagem.TryGetProperty("autorSistema", out _).Should().BeFalse("o DTO do portal não tem campos internos");
        noPortal.GetRawText().Should().NotContain("programa.exe").And.NotContain("não permitido");
    }

    /// <summary>Entrega a resposta de <paramref name="remetente"/> ao endereço da conversa, autenticada.</summary>
    private async Task EntregarDeAsync(string remetente, Aberta aberta, byte[] mime) =>
        await EntradaPorEmail.EntregarAsync(api, aberta.Conversa, mime, remetente);

    /// <summary>Resolve e deixa o diário fechar a solicitação (RF-SOL-09), com o relógio adiantado só durante o job.</summary>
    private async Task FecharAsync(Cenario c, Aberta aberta)
    {
        await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Put, "/api/v1/configuracoes/portal", new { diasFechamentoAutomatico = 2 });
        await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/solicitacoes/{aberta.Id}/resolucao",
            new { solucao = new { texto = "Resistência trocada" } });
        var inicio = api.Relogio.Agora;
        try
        {
            api.Relogio.Agora = inicio.AddDays(2).AddHours(1);
            using var http = api.NovoHttp();
            using var requisicao = new HttpRequestMessage(HttpMethod.Post, new Uri("/internal/jobs/diario", UriKind.Relative));
            requisicao.Headers.Add(JobsEndpoints.CabecalhoToken, ApiFixture.TokenJobs);
            using var resposta = await http.SendAsync(requisicao);
            resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        }
        finally
        {
            api.Relogio.Agora = inicio;
        }

        (await DetalheAsync(c.Equipe, aberta.Id)).GetProperty("status").GetString().Should().Be("FECHADA");
    }

    [Fact] // não regressão do portal: a resposta pelo portal volta de AGUARDANDO_CLIENTE, avisa a equipe e não o próprio contato
    public async Task Portal_RespostaPeloPortal_RetomaAvisaAEquipeESemAvisoAoContato()
    {
        var c = await CenarioAsync();
        var comConta = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente, "PROPRIAS", "Marina Souza");
        var aberta = await AbertaPorEmailAsync(c, comConta.Email);
        await ComentarAsync(c.Equipe, aberta.Id);
        await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/solicitacoes/{aberta.Id}/aguardando-cliente");
        var avisos = api.Emails.Para(comConta.Email).Count;

        await c.Equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/portal/solicitacoes/{aberta.Id}/interacoes",
            new { texto = "Liguei de novo e nada." }, comConta.Token);

        (await DetalheAsync(c.Equipe, aberta.Id)).GetProperty("status").GetString().Should().Be("EM_ANDAMENTO");
        (await InteracoesAsync(c.Equipe, aberta.Id)).Should().ContainSingle(i => i.GetProperty("autorEhCliente").GetBoolean())
            .Which.GetProperty("canal").GetString().Should().Be("PORTAL");
        (await SeguidasAsync(c.Equipe)).Should().ContainSingle(
            n => n.GetProperty("titulo").GetString() == $"O cliente respondeu em #{aberta.Numero} Forno parou de novo");
        api.Emails.Para(comConta.Email).Should().HaveCount(avisos);
    }

    [Fact] // não regressão do portal: na RESOLVIDA a resposta pelo portal entra e nada muda na resolução
    public async Task Portal_RespostaPeloPortalComSolicitacaoResolvida_EntraEContinuaResolvida()
    {
        var c = await CenarioAsync();
        var comConta = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente, "PROPRIAS", "Marina Souza");
        var aberta = await AbertaPorEmailAsync(c, comConta.Email);
        await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/solicitacoes/{aberta.Id}/resolucao",
            new { solucao = new { texto = "Resistência trocada" } });
        var resolvidaEm = (await DetalheAsync(c.Equipe, aberta.Id)).GetProperty("resolvidaEm").GetDateTimeOffset();

        await c.Equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/portal/solicitacoes/{aberta.Id}/interacoes",
            new { texto = "Ainda esquenta pouco." }, comConta.Token);

        var detalhe = await DetalheAsync(c.Equipe, aberta.Id);
        detalhe.GetProperty("status").GetString().Should().Be("RESOLVIDA");
        detalhe.GetProperty("resolvidaEm").GetDateTimeOffset().Should().Be(resolvidaEm);
        (await InteracoesAsync(c.Equipe, aberta.Id)).Should().ContainSingle(i => i.GetProperty("autorEhCliente").GetBoolean());
    }

    [Fact] // convenções §5 (e o F15-109, fechado no F15n): o log da resposta diz só o desfecho, sem endereço nem token
    public async Task Responder_PorEmail_LogSoComODesfecho()
    {
        var c = await CenarioAsync();
        var aberta = await AbertaPorEmailAsync(c);
        var logs = new LogsCapturados(LogLevel.Information);
        await using var app = await api.NovaApiAsync(
            new Dictionary<string, string?> { ["Logs:Formato"] = "json" },
            servicos: s => s.AddSingleton<ILoggerProvider>(logs));
        logs.Formatador = app.Services.GetServices<ConsoleFormatter>().OfType<FormatadorLogJson>().Single();
        using var http = app.GetTestClient();
        using var conteudo = new ByteArrayContent(Resposta(c.Email, aberta, "Texto confidencial da resposta."));
        conteudo.Headers.ContentType = new MediaTypeHeaderValue("message/rfc822");
        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri(EntradaPorEmail.Rota, UriKind.Relative)) { Content = conteudo };
        pedido.Headers.TryAddWithoutValidation("X-Email-Token", ApiFixture.TokenEntrada);
        pedido.Headers.TryAddWithoutValidation("X-Email-Destinatario", aberta.Conversa);
        pedido.Headers.TryAddWithoutValidation("X-Email-Remetente", c.Email);
        pedido.Headers.TryAddWithoutValidation("X-Email-Filtro", "ok");
        pedido.Headers.TryAddWithoutValidation("X-Email-Autenticidade", EntradaPorEmail.Autenticado);

        using var resposta = await http.SendAsync(pedido);

        resposta.StatusCode.Should().Be(HttpStatusCode.Accepted);
        var todas = string.Join('\n', logs.Linhas.Select(l => l.ToString()));
        todas.Should().Contain("Entrada por e-mail: Respondida");
        var token = aberta.Conversa[(aberta.Conversa.IndexOf('+', StringComparison.Ordinal) + 1)..aberta.Conversa.IndexOf('@', StringComparison.Ordinal)];
        todas.Should().NotContain(c.Email).And.NotContain(token).And.NotContain("confidencial").And.NotContain("Forno parou de novo");
    }

    private static void DeleComAFotoNoCanalEmail(JsonElement mensagem, string nome)
    {
        mensagem.GetProperty("daEquipe").GetBoolean().Should().BeFalse("a mensagem é dele");
        mensagem.GetProperty("autorNome").GetString().Should().Be(nome);
        mensagem.GetProperty("canal").GetString().Should().Be("EMAIL");
        mensagem.GetProperty("texto").GetString().Should().Be("Segue a foto do painel.");
        mensagem.GetProperty("anexos").EnumerateArray().Should().ContainSingle()
            .Which.GetProperty("nomeArquivo").GetString().Should().Be("painel.png");
    }

    /// <summary>A resposta com o texto e uma foto anexada, em <c>multipart/mixed</c>.</summary>
    private static byte[] ComFoto(string de, Aberta aberta, string texto) =>
        Encoding.UTF8.GetBytes(
            $"From: Carlos Prado <{de}>\r\n"
            + $"To: {aberta.Conversa}\r\n"
            + $"Subject: Re: Forno parou de novo (#{aberta.Numero})\r\n"
            + $"Message-ID: {EntradaPorEmail.NovoMessageId()}\r\n"
            + "Date: Tue, 06 Oct 2026 10:00:00 -0300\r\n"
            + "MIME-Version: 1.0\r\n"
            + $"Content-Type: multipart/mixed; boundary=\"{Fronteira}\"\r\n"
            + "\r\n"
            + $"--{Fronteira}\r\n"
            + "Content-Type: text/plain; charset=utf-8\r\n"
            + "\r\n"
            + texto + "\r\n"
            + $"--{Fronteira}\r\n"
            + "Content-Type: image/png; name=\"painel.png\"\r\n"
            + "Content-Disposition: attachment; filename=\"painel.png\"\r\n"
            + "Content-Transfer-Encoding: base64\r\n"
            + "\r\n"
            + Convert.ToBase64String(Png) + "\r\n"
            + $"--{Fronteira}--\r\n");

    /// <summary>A resposta com o texto, uma foto (válida) e um executável (fora da política), em <c>multipart/mixed</c>.</summary>
    private static byte[] ComFotoEPrograma(string de, Aberta aberta, string texto) =>
        Encoding.UTF8.GetBytes(
            $"From: Marta <{de}>\r\n"
            + $"To: {aberta.Conversa}\r\n"
            + $"Subject: Re: Forno parou de novo (#{aberta.Numero})\r\n"
            + $"Message-ID: {EntradaPorEmail.NovoMessageId()}\r\n"
            + "Date: Tue, 06 Oct 2026 10:00:00 -0300\r\n"
            + "MIME-Version: 1.0\r\n"
            + $"Content-Type: multipart/mixed; boundary=\"{Fronteira}\"\r\n"
            + "\r\n"
            + $"--{Fronteira}\r\n"
            + "Content-Type: text/plain; charset=utf-8\r\n"
            + "\r\n"
            + texto + "\r\n"
            + $"--{Fronteira}\r\n"
            + "Content-Type: image/png; name=\"painel.png\"\r\n"
            + "Content-Disposition: attachment; filename=\"painel.png\"\r\n"
            + "Content-Transfer-Encoding: base64\r\n"
            + "\r\n"
            + Convert.ToBase64String(Png) + "\r\n"
            + $"--{Fronteira}\r\n"
            + "Content-Type: application/octet-stream; name=\"programa.exe\"\r\n"
            + "Content-Disposition: attachment; filename=\"programa.exe\"\r\n"
            + "Content-Transfer-Encoding: base64\r\n"
            + "\r\n"
            + Convert.ToBase64String([0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00]) + "\r\n"
            + $"--{Fronteira}--\r\n");

    private async Task<string> TrocarAsync(string token)
    {
        using var http = api.NovoHttp();
        using var resposta = await http.PostAsJsonAsync(new Uri("/api/v1/auth/portal/link", UriKind.Relative), new { token });
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, "corpo: {0}", texto);
        return JsonDocument.Parse(texto).RootElement.GetProperty("accessToken").GetString()!;
    }

    private sealed record Cenario(Equipe Equipe, Guid Cliente, Guid Contato, string Email, string Endereco);

    /// <param name="Conversa">O endereço da conversa (<c>{código}+{token}@{domínio}</c>), o Reply-To dos avisos.</param>
    private sealed record Aberta(Guid Id, int Numero, string Conversa);
}
