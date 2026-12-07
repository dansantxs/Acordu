using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Api.Operacao;
using Acordu.Application.EntradaEmail;
using Acordu.Application.Notificacoes;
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
/// Spec do F15, F15n (F15-90, F15-91, F15-92, F15-109; design D12; ADR 0016, item 9; contrato §18): os limites por
/// remetente, por empresa e por solicitação retêm o excedente sem criar nada nem responder, e avisam no sino, uma vez por
/// hora na empresa, quem tem <c>solicitacao.criar</c>; o log da entrada guarda só o desfecho de cada e-mail, em todos os
/// caminhos. Cada teste sobe uma Api com limites pequenos (variáveis <c>EmailEntrada__*</c>), sobre o mesmo banco.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class LimitesEntradaEmailTests(ApiFixture api)
{
    /// <summary>Uma Api com os limites pedidos e o log em JSON capturado a partir de Information.</summary>
    private async Task<(WebApplication App, LogsCapturados Logs)> ApiComLimitesAsync(
        int remetente = 10, int empresa = 300, int solicitacao = 30, long? tamanhoMaximo = null)
    {
        var logs = new LogsCapturados(LogLevel.Information);
        var extras = new Dictionary<string, string?>
        {
            ["Logs:Formato"] = "json",
            ["EmailEntrada:NovasPorRemetentePorHora"] = remetente.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["EmailEntrada:PorEmpresaPorDia"] = empresa.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["EmailEntrada:RespostasPorSolicitacaoPorHora"] = solicitacao.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
        if (tamanhoMaximo is { } maximo)
            extras["EmailEntrada:TamanhoMaximoBytes"] = maximo.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var app = await api.NovaApiAsync(extras, servicos: s => s.AddSingleton<ILoggerProvider>(logs));
        logs.Formatador = app.Services.GetServices<ConsoleFormatter>().OfType<FormatadorLogJson>().Single();
        return (app, logs);
    }

    /// <summary>Empresa com o recebimento ligado (ou não), um cliente e um contato com e-mail próprio.</summary>
    private async Task<Cenario> CenarioAsync(bool ligar = true)
    {
        var equipe = await Equipe.CriarAsync(api);
        if (ligar)
            await EntradaPorEmail.LigarAsync(equipe);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var email = $"carlos-{Guid.NewGuid():N}@bomgrao.com.br";
        var contato = Cenarios.Id(await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos", new { nome = "Carlos Prado", email }));
        return new Cenario(equipe, cliente, contato, email, await EntradaPorEmail.EnderecoAsync(api, equipe.TenantId));
    }

    /// <summary>Entrega como o Worker, pela Api de <paramref name="http"/>; devolve o status (o corpo é sempre vazio).</summary>
    private static async Task<HttpStatusCode> EntregarAsync(
        HttpClient http,
        string destino,
        byte[] mime,
        string envelope,
        string? autenticidade = EntradaPorEmail.Autenticado,
        string filtro = "ok",
        bool emPartes = false)
    {
        using var conteudo = new StreamContent(new MemoryStream(mime));
        conteudo.Headers.ContentType = new MediaTypeHeaderValue("message/rfc822");
        if (!emPartes)
            conteudo.Headers.ContentLength = mime.Length;
        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri(EntradaPorEmail.Rota, UriKind.Relative)) { Content = conteudo };
        if (emPartes)
            pedido.Headers.TransferEncodingChunked = true;
        pedido.Headers.TryAddWithoutValidation("X-Email-Token", ApiFixture.TokenEntrada);
        pedido.Headers.TryAddWithoutValidation("X-Email-Destinatario", destino);
        pedido.Headers.TryAddWithoutValidation("X-Email-Remetente", envelope);
        pedido.Headers.TryAddWithoutValidation("X-Email-Filtro", filtro);
        if (autenticidade is not null)
            pedido.Headers.TryAddWithoutValidation("X-Email-Autenticidade", autenticidade);
        using var resposta = await http.SendAsync(pedido);
        if (resposta.StatusCode == HttpStatusCode.Accepted)
            (await resposta.Content.ReadAsStringAsync()).Should().BeEmpty("a rota não diz o que fez com o e-mail");
        return resposta.StatusCode;
    }

    /// <summary>Um e-mail novo do contato do cenário, com assunto e corpo próprios.</summary>
    private static byte[] DoContato(Cenario c, string assunto = "Forno parou de novo", string corpo = "O forno parou de novo hoje cedo.") =>
        EntradaPorEmail.Mime($"Carlos Prado <{c.Email}>", assunto, EntradaPorEmail.NovoMessageId(), corpo);

    /// <summary>A resposta do contato ao endereço da conversa.</summary>
    private static byte[] Resposta(Cenario c, string conversa, string corpo = "Liguei de novo e nada.", string? anexo = null) =>
        anexo is null
            ? EntradaPorEmail.Mime($"Carlos Prado <{c.Email}>", "Re: Forno parou de novo (#1)", EntradaPorEmail.NovoMessageId(), corpo, para: conversa)
            : Encoding.UTF8.GetBytes(
                $"From: Carlos Prado <{c.Email}>\r\n"
                + $"To: {conversa}\r\n"
                + "Subject: Re: Forno parou de novo (#1)\r\n"
                + $"Message-ID: {EntradaPorEmail.NovoMessageId()}\r\n"
                + "MIME-Version: 1.0\r\n"
                + "Content-Type: multipart/mixed; boundary=\"limite\"\r\n"
                + "\r\n"
                + "--limite\r\n"
                + "Content-Type: text/plain; charset=utf-8\r\n"
                + "\r\n"
                + corpo + "\r\n"
                + "--limite\r\n"
                + $"Content-Type: application/octet-stream; name=\"{anexo}\"\r\n"
                + $"Content-Disposition: attachment; filename=\"{anexo}\"\r\n"
                + "Content-Transfer-Encoding: base64\r\n"
                + "\r\n"
                + Convert.ToBase64String([0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00]) + "\r\n"
                + "--limite--\r\n");

    /// <summary>Um e-mail de um remetente que não é contato da empresa (vai à triagem).</summary>
    private static (byte[] Mime, string Remetente) DeDesconhecido()
    {
        var remetente = $"estranho-{Guid.NewGuid():N}@exemplo.com";
        return (EntradaPorEmail.Mime($"Estranho <{remetente}>", "Orçamento de forno", EntradaPorEmail.NovoMessageId()), remetente);
    }

    private async Task<string> ConversaAsync(Cenario c, Guid solicitacao)
    {
        await using var db = api.DaEquipe(c.Equipe.TenantId);
        var token = (await db.ConversasPorEmail.AsNoTracking().SingleAsync(x => x.SolicitacaoId == solicitacao)).Token;
        return c.Endereco.Replace("@", $"+{token}@", StringComparison.Ordinal);
    }

    /// <summary>O que a entrada gravou na empresa: solicitações, mensagens do contato, itens da triagem e os registros por resultado.</summary>
    private async Task<Gravado> GravadoAsync(Guid tenantId)
    {
        await using var db = api.DaEquipe(tenantId);
        var resultados = await db.EmailsRecebidos.AsNoTracking().Select(e => e.Resultado).ToListAsync();
        return new Gravado(
            await db.Solicitacoes.CountAsync(),
            await db.Interacoes.CountAsync(i => i.AutorEhCliente),
            await db.Interacoes.CountAsync(),
            await db.ItensTriagemEmail.CountAsync(),
            resultados.Count(r => r == ResultadoEntradaEmail.Retido));
    }

    private static async Task<List<JsonElement>> SinoAsync(Equipe equipe, string? token = null) =>
        [.. (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/notificacoes", token: token))
            .GetProperty("itens").EnumerateArray()];

    private static async Task<int> AvisosDeRetidosAsync(Equipe equipe, string? token = null) =>
        (await SinoAsync(equipe, token)).Count(n => n.GetProperty("titulo").GetString() == AvisoDeEmailsRetidos.Titulo);

    private static async Task<Guid> UnicaSolicitacaoAsync(Equipe equipe) =>
        Cenarios.Id((await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/solicitacoes")).GetProperty("itens")[0]);

    private static List<string> LinhasDaEntrada(LogsCapturados logs) =>
        logs.Linhas
            .Select(l => l.TryGetProperty("message", out var m) ? m.GetString() ?? string.Empty : string.Empty)
            .Where(m => m.StartsWith("Entrada por e-mail:", StringComparison.Ordinal))
            .ToList();

    [Fact] // F15-90
    public async Task Entregar_RemetenteNoLimiteDaHora_RetidoSemAbrirNemTriagemNemResposta_AvisoNoSinoAQuemTemSolicitacaoCriar()
    {
        var c = await CenarioAsync();
        var membro = await c.Equipe.ComPapelAsync(Papel.NomeMembro);
        var leitor = await c.Equipe.ComPapelAsync(Papel.NomeLeitor);
        var (app, logs) = await ApiComLimitesAsync(remetente: 2);
        await using var montada = app;
        using var http = app.GetTestClient();
        await EntregarAsync(http, c.Endereco, DoContato(c), c.Email);
        await EntregarAsync(http, c.Endereco, DoContato(c), c.Email);
        var emailsAoContato = api.Emails.Para(c.Email).Count;
        (await GravadoAsync(c.Equipe.TenantId)).Solicitacoes.Should().Be(2);

        var status = await EntregarAsync(http, c.Endereco, DoContato(c, "Mais um problema"), c.Email);
        await EntregarAsync(http, c.Endereco, DoContato(c, "E mais outro"), c.Email);

        status.Should().Be(HttpStatusCode.Accepted, "a mesma resposta de qualquer e-mail");
        var gravado = await GravadoAsync(c.Equipe.TenantId);
        gravado.Solicitacoes.Should().Be(2, "o excedente não abre solicitação");
        gravado.Triagem.Should().Be(0, "nem vai à triagem");
        gravado.Retidos.Should().Be(2);
        api.Emails.Para(c.Email).Should().HaveCount(emailsAoContato, "nada é respondido");
        (await AvisosDeRetidosAsync(c.Equipe)).Should().Be(1, "o Dono tem solicitacao.criar; uma vez na hora");
        (await AvisosDeRetidosAsync(c.Equipe, membro)).Should().Be(1, "o Membro também");
        (await AvisosDeRetidosAsync(c.Equipe, leitor)).Should().Be(0, "o Leitor não tem solicitacao.criar");
        var aviso = (await SinoAsync(c.Equipe)).Single(n => n.GetProperty("titulo").GetString() == AvisoDeEmailsRetidos.Titulo);
        aviso.GetProperty("link").ValueKind.Should().Be(JsonValueKind.Null);
        LinhasDaEntrada(logs).Should().EndWith(["Entrada por e-mail: RetidaPeloRemetente.", "Entrada por e-mail: RetidaPeloRemetente."]);
    }

    [Fact] // F15-91, com o isolamento entre tenants nos contadores e no aviso
    public async Task Entregar_EmpresaNoLimiteDoDia_RetidoSemGravarNemResponder_OutraEmpresaRecebeNormalmente()
    {
        var a = await CenarioAsync();
        var b = await CenarioAsync();
        var (app, _) = await ApiComLimitesAsync(empresa: 2);
        await using var montada = app;
        using var http = app.GetTestClient();
        foreach (var _ in Enumerable.Range(0, 2))
        {
            var (mime, remetente) = DeDesconhecido();
            await EntregarAsync(http, a.Endereco, mime, remetente);
        }

        await EntregarAsync(http, a.Endereco, DoContato(a), a.Email);
        var (outro, deOutro) = DeDesconhecido();
        await EntregarAsync(http, a.Endereco, outro, deOutro);
        await EntregarAsync(http, b.Endereco, DoContato(b), b.Email);

        var emA = await GravadoAsync(a.Equipe.TenantId);
        emA.Should().Be(new Gravado(0, 0, 0, 2, 2), "em A, só as duas da triagem de antes e os dois retidos");
        api.Emails.Para(a.Email).Should().BeEmpty("nada é respondido ao remetente retido");
        (await AvisosDeRetidosAsync(a.Equipe)).Should().Be(1);
        var emB = await GravadoAsync(b.Equipe.TenantId);
        emB.Solicitacoes.Should().Be(1, "a outra empresa recebe normalmente (isolamento entre tenants)");
        emB.Retidos.Should().Be(0);
        api.Emails.Para(b.Email).Should().NotBeEmpty("o aviso de recebida de B sai");
        (await AvisosDeRetidosAsync(b.Equipe)).Should().Be(0, "o aviso é só da empresa que reteve");
    }

    [Fact] // F15-92
    public async Task Responder_SolicitacaoNoLimiteDaHora_RespostaNaoEntraNenhumAvisoSaiEContaParaOSino()
    {
        var c = await CenarioAsync();
        var (app, logs) = await ApiComLimitesAsync(solicitacao: 2);
        await using var montada = app;
        using var http = app.GetTestClient();
        await EntregarAsync(http, c.Endereco, DoContato(c), c.Email);
        var solicitacao = await UnicaSolicitacaoAsync(c.Equipe);
        // O Dono comenta: passa a seguir a solicitação e seria avisado de cada resposta do cliente.
        await c.Equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/interacoes",
            new { texto = "Qual o modelo do forno?", visibilidade = "EXTERNA" });
        var conversa = await ConversaAsync(c, solicitacao);
        await EntregarAsync(http, conversa, Resposta(c, conversa, "É o FX-200."), c.Email);
        await EntregarAsync(http, conversa, Resposta(c, conversa, "Comprado em 2020."), c.Email);
        var antes = await GravadoAsync(c.Equipe.TenantId);
        var sinoAntes = (await SinoAsync(c.Equipe)).Count;
        var emailsAntes = api.Emails.Para(c.Email).Count;
        var emailsDoDono = api.Emails.Para(c.Equipe.EmailDono).Count;
        antes.MensagensDoContato.Should().Be(2, "as duas respostas (a abertura sem anexo não vira mensagem)");
        var status = (await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/solicitacoes/{solicitacao}"))
            .GetProperty("status").GetString();

        await EntregarAsync(http, conversa, Resposta(c, conversa, "Agora fez barulho.", anexo: "programa.exe"), c.Email);

        var depois = await GravadoAsync(c.Equipe.TenantId);
        depois.MensagensDoContato.Should().Be(2, "a resposta além do limite não entra");
        depois.Interacoes.Should().Be(antes.Interacoes, "nem a nota do sistema dos anexos recusados");
        depois.Retidos.Should().Be(1);
        api.Emails.Para(c.Email).Should().HaveCount(emailsAntes, "nenhum aviso sai ao contato (nem o dos anexos recusados)");
        api.Emails.Para(c.Equipe.EmailDono).Should().HaveCount(emailsDoDono, "nem à equipe");
        var sino = await SinoAsync(c.Equipe);
        sino.Should().HaveCount(sinoAntes + 1, "no sino, só o aviso dos retidos");
        sino.Count(n => n.GetProperty("titulo").GetString() == AvisoDeEmailsRetidos.Titulo).Should().Be(1);
        (await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/solicitacoes/{solicitacao}"))
            .GetProperty("status").GetString().Should().Be(status, "a solicitação não muda");
        LinhasDaEntrada(logs).Should().EndWith("Entrada por e-mail: RetidaPelaSolicitacao.");
    }

    [Fact] // F15-90: no máximo um aviso por hora na empresa, qualquer que seja o limite que reteve
    public async Task Entregar_RetidosPorLimitesDiferentesNaMesmaHora_UmAvisoSo_NaHoraSeguinteOutro()
    {
        var c = await CenarioAsync();
        var (app, _) = await ApiComLimitesAsync(remetente: 1, solicitacao: 1);
        await using var montada = app;
        using var http = app.GetTestClient();
        var inicio = api.Relogio.Agora;
        try
        {
            await EntregarAsync(http, c.Endereco, DoContato(c), c.Email);
            var conversa = await ConversaAsync(c, await UnicaSolicitacaoAsync(c.Equipe));
            await EntregarAsync(http, c.Endereco, DoContato(c, "Outro"), c.Email); // retido pelo remetente
            await EntregarAsync(http, conversa, Resposta(c, conversa), c.Email); // entra
            await EntregarAsync(http, conversa, Resposta(c, conversa, "De novo."), c.Email); // retido pela solicitação
            (await GravadoAsync(c.Equipe.TenantId)).Retidos.Should().Be(2);
            (await AvisosDeRetidosAsync(c.Equipe)).Should().Be(1, "dois limites, a mesma hora: um aviso");

            // Na hora cheia seguinte, depois da janela do remetente: abre de novo, e o próximo retido avisa outra vez.
            api.Relogio.Agora = inicio.AddMinutes(61);
            await EntregarAsync(http, c.Endereco, DoContato(c, "Na outra hora"), c.Email);
            (await GravadoAsync(c.Equipe.TenantId)).Solicitacoes.Should().Be(2, "a janela de uma hora passou");
            await EntregarAsync(http, c.Endereco, DoContato(c, "Na outra hora, de novo"), c.Email);
        }
        finally
        {
            api.Relogio.Agora = inicio;
        }

        (await GravadoAsync(c.Equipe.TenantId)).Retidos.Should().Be(3);
        (await AvisosDeRetidosAsync(c.Equipe)).Should().Be(2, "um aviso por hora");
    }

    [Fact] // F15-90/F15-91, isolamento: duas empresas retidas na mesma hora recebem, cada uma, o seu aviso, só à sua equipe
    public async Task Entregar_DuasEmpresasRetidasNaMesmaHora_CadaUmaAvisaASuaEquipe()
    {
        var a = await CenarioAsync();
        var b = await CenarioAsync();
        var (app, _) = await ApiComLimitesAsync(remetente: 1);
        await using var montada = app;
        using var http = app.GetTestClient();

        await EntregarAsync(http, a.Endereco, DoContato(a), a.Email);
        await EntregarAsync(http, a.Endereco, DoContato(a, "Outro"), a.Email);
        (await AvisosDeRetidosAsync(a.Equipe)).Should().Be(1);
        (await AvisosDeRetidosAsync(b.Equipe)).Should().Be(0, "o retido da A não avisa a equipe da B");

        await EntregarAsync(http, b.Endereco, DoContato(b), b.Email);
        await EntregarAsync(http, b.Endereco, DoContato(b, "Outro"), b.Email);

        (await AvisosDeRetidosAsync(b.Equipe)).Should().Be(1, "o aviso da A não segura o da B na mesma hora");
        (await AvisosDeRetidosAsync(a.Equipe)).Should().Be(1, "e o da B não duplica o da A");
        (await GravadoAsync(a.Equipe.TenantId)).Retidos.Should().Be(1);
        (await GravadoAsync(b.Equipe.TenantId)).Retidos.Should().Be(1);
    }

    [Fact] // F15-91, borda: o máximo do dia entra, o seguinte é retido, e passadas as 24 horas a empresa recebe de novo
    public async Task Entregar_EmpresaDepoisDasVinteEQuatroHoras_RecebeDeNovoEAvisaDeNovo()
    {
        var c = await CenarioAsync();
        var (app, _) = await ApiComLimitesAsync(empresa: 1);
        await using var montada = app;
        using var http = app.GetTestClient();
        var original = api.Relogio.Agora;
        var inicio = original;
        try
        {
            // Fixa o início numa hora cheia: o relógio da fixture é compartilhado e outros testes o deixam em qualquer minuto,
            // e a conta dos avisos (um por hora cheia) depende de em que minuto da hora o dia começa.
            api.Relogio.Agora = LimitesDeEntrada.InicioDaHora(inicio).AddHours(1);
            inicio = api.Relogio.Agora;
            var (primeiro, remetente1) = DeDesconhecido();
            await EntregarAsync(http, c.Endereco, primeiro, remetente1); // o máximo entra
            var (segundo, remetente2) = DeDesconhecido();
            await EntregarAsync(http, c.Endereco, segundo, remetente2); // um acima: retido
            (await GravadoAsync(c.Equipe.TenantId)).Should().Be(new Gravado(0, 0, 0, 1, 1));

            api.Relogio.Agora = inicio.AddHours(23).AddMinutes(59);
            var (terceiro, remetente3) = DeDesconhecido();
            await EntregarAsync(http, c.Endereco, terceiro, remetente3); // ainda dentro do dia: retido
            (await GravadoAsync(c.Equipe.TenantId)).Should().Be(new Gravado(0, 0, 0, 1, 2), "23h59 depois, o dia ainda não passou");

            api.Relogio.Agora = inicio.AddHours(24).AddMinutes(1);
            var (quarto, remetente4) = DeDesconhecido();
            await EntregarAsync(http, c.Endereco, quarto, remetente4); // a janela passou: entra
            (await GravadoAsync(c.Equipe.TenantId)).Should().Be(new Gravado(0, 0, 0, 2, 2), "passadas as 24 horas, entra de novo");
            var (quinto, remetente5) = DeDesconhecido();
            await EntregarAsync(http, c.Endereco, quinto, remetente5); // e o limite volta a valer
        }
        finally
        {
            api.Relogio.Agora = original;
        }

        (await GravadoAsync(c.Equipe.TenantId)).Should().Be(new Gravado(0, 0, 0, 2, 3));
        (await AvisosDeRetidosAsync(c.Equipe)).Should().Be(3, "um aviso por hora cheia com retido: a do início, a de 23h59 depois e a do dia seguinte");
    }

    [Fact] // F15-92, borda: a janela da solicitação é de uma hora; passada, as respostas entram de novo
    public async Task Responder_SolicitacaoDepoisDeUmaHora_RespostaEntraDeNovo()
    {
        var c = await CenarioAsync();
        var (app, _) = await ApiComLimitesAsync(solicitacao: 1);
        await using var montada = app;
        using var http = app.GetTestClient();
        await EntregarAsync(http, c.Endereco, DoContato(c), c.Email);
        var conversa = await ConversaAsync(c, await UnicaSolicitacaoAsync(c.Equipe));
        var inicio = api.Relogio.Agora;
        try
        {
            await EntregarAsync(http, conversa, Resposta(c, conversa, "A primeira."), c.Email); // o máximo entra
            await EntregarAsync(http, conversa, Resposta(c, conversa, "A segunda."), c.Email); // um acima: retida
            (await GravadoAsync(c.Equipe.TenantId)).Should().Be(new Gravado(1, 1, 1, 0, 1));

            api.Relogio.Agora = inicio.AddMinutes(61);
            await EntregarAsync(http, conversa, Resposta(c, conversa, "A terceira."), c.Email);
            (await GravadoAsync(c.Equipe.TenantId)).Should().Be(new Gravado(1, 2, 2, 0, 1), "passada a hora, a resposta entra");
        }
        finally
        {
            api.Relogio.Agora = inicio;
        }
    }

    [Fact] // F15-109: todos os resultados da entrada, cada um numa linha só com o desfecho
    public async Task Entregar_TodosOsResultadosDaEntrada_LogSoComODesfechoSemEnderecoAssuntoNemConteudo()
    {
        var c = await CenarioAsync();
        var cheia = await CenarioAsync();
        var desligada = await CenarioAsync(ligar: false);
        var vencida = await CenarioAsync();
        await using (var db = api.DaEquipe(vencida.Equipe.TenantId))
        {
            var desde = api.Relogio.Agora.ToUniversalTime();
            await db.Database.ExecuteSqlAsync(
                $"UPDATE tenants SET situacao = 'VENCIDA', somente_leitura_desde = {desde} WHERE id = {vencida.Equipe.TenantId}");
        }

        var (app, logs) = await ApiComLimitesAsync(remetente: 1, empresa: 4, solicitacao: 1, tamanhoMaximo: 8192);
        await using var montada = app;
        using var http = app.GetTestClient();
        var (desconhecido, estranho) = DeDesconhecido();
        var aberta = DoContato(c, "Assunto que não pode ir ao log", "Conteúdo que não pode ir ao log.");
        var grande = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(DoContato(c)) + new string('x', 9000));
        var esperado = new List<string>();
        var entregues = new List<string>();

        async Task Entregar(string desfecho, string destino, byte[] mime, string envelope, string filtro = "ok", bool emPartes = false)
        {
            await EntregarAsync(http, destino, mime, envelope, filtro: filtro, emPartes: emPartes);
            esperado.Add($"Entrada por e-mail: {desfecho}.");
            entregues.Add(destino);
        }

        await Entregar("Desconhecida", $"zzzzzzzz@{ApiFixture.DominioEntrada}", DoContato(c), c.Email);
        await Entregar("Desligada", desligada.Endereco, DoContato(desligada), desligada.Email);
        await Entregar("SomenteLeitura", vencida.Endereco, DoContato(vencida), vencida.Email);
        await Entregar("GrandeDemais", c.Endereco, grande, c.Email);
        await Entregar("GrandeDemais", c.Endereco, grande, c.Email, emPartes: true);
        await Entregar("Malformada", c.Endereco, "\0\0 isto não é um e-mail \u0001"u8.ToArray(), c.Email);
        await Entregar("Automatica", c.Endereco, EntradaPorEmail.Mime(
            $"Carlos Prado <{c.Email}>", "Ausente", EntradaPorEmail.NovoMessageId(), cabecalhos: "Auto-Submitted: auto-replied\r\n"), c.Email);
        await Entregar("Laco", c.Endereco, EntradaPorEmail.Mime(
            "Avisos <nao-responda@send.acordu.app.br>", "Laço", EntradaPorEmail.NovoMessageId()), "nao-responda@send.acordu.app.br");
        await Entregar("Filtrada", c.Endereco, DoContato(c), c.Email, filtro: "spam");
        await Entregar("Triagem", c.Endereco, desconhecido, estranho);
        await Entregar("Aberta", c.Endereco, aberta, c.Email);
        await Entregar("Repetida", c.Endereco, aberta, c.Email);
        await Entregar("RetidaPeloRemetente", c.Endereco, DoContato(c, "Outro assunto"), c.Email);
        var conversa = await ConversaAsync(c, await UnicaSolicitacaoAsync(c.Equipe));
        await Entregar("Respondida", conversa, Resposta(c, conversa, "Resposta que não pode ir ao log."), c.Email);
        await Entregar("RetidaPelaSolicitacao", conversa, Resposta(c, conversa, "Mais uma."), c.Email);
        await Entregar("RespostaVazia", conversa, Resposta(c, conversa, string.Empty), c.Email);
        foreach (var _ in Enumerable.Range(0, 4))
        {
            var (mime, remetente) = DeDesconhecido();
            await Entregar("Triagem", cheia.Endereco, mime, remetente);
        }

        await Entregar("RetidaPelaEmpresa", cheia.Endereco, DoContato(cheia), cheia.Email);

        LinhasDaEntrada(logs).Should().Equal(esperado, "uma linha por e-mail, só com o desfecho, em todos os caminhos");
        Enum.GetValues<DesfechoEntrada>()
            .Select(d => $"Entrada por e-mail: {d}.").Should().BeSubsetOf(esperado, "o teste percorre todos os resultados");
        var bruto = string.Join("\n", logs.Linhas.Select(l => l.GetRawText()));
        string[] proibidos =
        [
            c.Email, cheia.Email, desligada.Email, vencida.Email, estranho, "bomgrao", "exemplo.com", "nao-responda",
            "Assunto que não pode", "Conteúdo que não pode", "Resposta que não pode", "Forno parou", "Orçamento",
            .. entregues.Select(d => d.Split('@')[0]), ApiFixture.DominioEntrada,
        ];
        foreach (var proibido in proibidos)
            bruto.Should().NotContain(proibido, "o log não guarda endereço, assunto nem conteúdo (RNF-SEG-11, RNF-OPS-01)");
    }

    private sealed record Cenario(Equipe Equipe, Guid Cliente, Guid Contato, string Email, string Endereco);

    private sealed record Gravado(int Solicitacoes, int MensagensDoContato, int Interacoes, int Triagem, int Retidos);
}
