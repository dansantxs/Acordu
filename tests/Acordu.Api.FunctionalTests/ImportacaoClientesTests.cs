using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Api.Operacao;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;

namespace Acordu.Api.FunctionalTests;

/// <summary>Contrato §4.4 no F21a: os modelos e a leitura do arquivo pela rota da prévia de clientes.</summary>
[Collection(ColecaoApi.Nome)]
public sealed partial class ImportacaoClientesTests(ApiFixture api)
{
    private const string Previa = "/api/v1/importacoes/clientes/previa";

    private const string PreviaDeContatos = "/api/v1/importacoes/contatos/previa";

    private const string BaseTipos = "https://acordu.app.br/erros/";

    private static readonly string[] Modelos = ["/api/v1/importacoes/clientes/modelo.csv", "/api/v1/importacoes/contatos/modelo.csv"];

    private static readonly Encoding Windows1252 = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

    private static async Task<HttpResponseMessage> EnviarAsync(HttpClient http, string token, HttpContent? corpo, string rota = Previa)
    {
        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri(rota, UriKind.Relative)) { Content = corpo };
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await http.SendAsync(pedido);
    }

    private async Task<(HttpStatusCode Status, JsonElement Corpo)> PreverAsync(string token, HttpContent? corpo, string rota = Previa)
    {
        using var http = api.NovoHttp();
        using var resposta = await EnviarAsync(http, token, corpo, rota);
        return (resposta.StatusCode, await Equipe.JsonAsync(resposta));
    }

    private static MultipartFormDataContent Formulario(byte[] arquivo, string nome = "carteira.csv", string campo = "arquivo") =>
        new() { { new ByteArrayContent(arquivo), campo, nome } };

    private async Task<JsonElement> PreviaAsync(Equipe equipe, byte[] arquivo)
    {
        using var formulario = Formulario(arquivo);
        var (status, corpo) = await PreverAsync(equipe.Dono, formulario);
        status.Should().Be(HttpStatusCode.OK, "corpo: {0}", corpo);
        return corpo;
    }

    private Task<JsonElement> PreviaAsync(Equipe equipe, string texto) => PreviaAsync(equipe, Encoding.UTF8.GetBytes(texto));

    /// <summary>A recusa do arquivo inteiro: <c>400 validacao</c> só com <c>errors.arquivo</c>, sem linha nenhuma.</summary>
    private async Task<string> RecusaAsync(Equipe equipe, HttpContent? corpo)
    {
        var (status, erro) = await PreverAsync(equipe.Dono, corpo);
        status.Should().Be(HttpStatusCode.BadRequest, "corpo: {0}", erro);
        erro.GetProperty("type").GetString().Should().Be(BaseTipos + "validacao");
        erro.TryGetProperty("linhas", out _).Should().BeFalse();
        var campo = erro.GetProperty("errors").EnumerateObject().Should().ContainSingle().Subject;
        campo.Name.Should().Be("arquivo");
        return campo.Value[0].GetString()!;
    }

    private async Task<string> RecusaAsync(Equipe equipe, string texto)
    {
        using var formulario = Formulario(Encoding.UTF8.GetBytes(texto));
        return await RecusaAsync(equipe, formulario);
    }

    private static IEnumerable<(int, string?, string?)> Linhas(JsonElement previa) => previa.GetProperty("linhas").EnumerateArray()
        .Select(l => (l.GetProperty("numero").GetInt32(), l.GetProperty("nome").GetString(), l.GetProperty("situacao").GetString()));

    [Fact] // F21-01
    public async Task Modelo_ClientesEContatos_CsvSoComOCabecalho()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cabecalhos = new[]
        {
            "Nome;Razão social;Documento;Inscrição estadual;E-mail;Telefone;CEP;Logradouro;Número;Complemento;Bairro;Cidade;UF;Observações;Responsável;Etiquetas\r\n",
            "Documento do cliente;Cliente;Nome do contato;E-mail;Telefone;Cargo\r\n",
        };

        for (var i = 0; i < Modelos.Length; i++)
        {
            using var resposta = await equipe.GetAsync(Modelos[i]);

            resposta.StatusCode.Should().Be(HttpStatusCode.OK);
            resposta.Content.Headers.ContentType!.ToString().Should().Be("text/csv; charset=utf-8");
            resposta.Content.Headers.ContentDisposition!.DispositionType.Should().Be("attachment");
            resposta.Content.Headers.ContentDisposition.FileName.Should().Be(i == 0 ? "modelo-clientes.csv" : "modelo-contatos.csv");
            resposta.Headers.CacheControl!.NoStore.Should().BeTrue();
            (await resposta.Content.ReadAsByteArrayAsync()).Should().Equal([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(cabecalhos[i])]);
        }
    }

    [Fact] // F21-02, F21-05
    public async Task Previa_OutraOrdemSemAcentoEColunaDesconhecida_ReconheceEDizAsIgnoradas()
    {
        var equipe = await Equipe.CriarAsync(api);

        var previa = await PreviaAsync(equipe, "RAZAO SOCIAL;Apelido;nome\r\nBom Grão Ltda;Pada;Padaria Bom Grão\r\n");

        previa.GetProperty("linhasDoArquivo").GetInt32().Should().Be(1);
        previa.GetProperty("novas").GetInt32().Should().Be(1);
        previa.GetProperty("comErro").GetInt32().Should().Be(0);
        previa.GetProperty("colunasIgnoradas").EnumerateArray().Select(c => c.GetString()).Should().Equal("Apelido");
        Linhas(previa).Should().Equal((2, "Padaria Bom Grão", "NOVA"));
        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.Clientes.CountAsync()).Should().Be(0, "a prévia não grava");
    }

    [Theory] // F21-03, F21-11, F21-75
    [InlineData("Documento;UF\r\n1;SP", "Falta a coluna Nome")]
    [InlineData("Nome;UF;Nome\r\nA;SP;B", "A coluna Nome aparece mais de uma vez")]
    [InlineData("", "nenhuma linha")]
    [InlineData("Nome;UF\r\n", "nenhuma linha")]
    [InlineData("Nome;UF\r\nA;SP\r\n\"B;SP\r\n", "A linha 3 tem aspas")]
    public async Task Previa_ArquivoRecusado_400NoArquivo(string texto, string mensagem)
    {
        var equipe = await Equipe.CriarAsync(api);

        (await RecusaAsync(equipe, texto)).Should().Contain(mensagem);
    }

    [Fact] // F21-06, F21-07
    public async Task Previa_Windows1252EVirgula_MesmaRespostaDoUtf8()
    {
        var equipe = await Equipe.CriarAsync(api);
        const string texto = "Nome;Observações\r\nPão de Açúcar – “São João”;€ 10\r\n";
        var bytes = Encoding.UTF8.GetBytes(texto);

        var esperada = (await PreviaAsync(equipe, bytes)).GetRawText();

        esperada.Should().Contain("Açúcar");
        (await PreviaAsync(equipe, [0xEF, 0xBB, 0xBF, .. bytes])).GetRawText().Should().Be(esperada);
        (await PreviaAsync(equipe, Windows1252.GetBytes(texto))).GetRawText().Should().Be(esperada);
        (await PreviaAsync(equipe, texto.Replace(';', ','))).GetRawText().Should().Be(esperada);
    }

    [Fact] // F21-08, F21-09, F21-10
    public async Task Previa_AspasLinhasEmBrancoECamposAMais_NumeroDaPlanilhaESoALinhaComErro()
    {
        var equipe = await Equipe.CriarAsync(api);

        var previa = await PreviaAsync(
            equipe, "Nome;Observações\r\n\"Silva; \"\"Souza\"\"\";\"um\r\ndois\"\r\n\r\nOficina;a;b\r\n;\r\nPadaria;x\r\n\r\n");

        previa.GetProperty("linhasDoArquivo").GetInt32().Should().Be(3);
        Linhas(previa).Should().Equal((2, "Silva; \"Souza\"", "NOVA"), (4, "Oficina", "COM_ERRO"), (6, "Padaria", "NOVA"));
        var erro = previa.GetProperty("linhas")[1].GetProperty("erros").EnumerateArray().Should().ContainSingle().Subject;
        erro.GetProperty("coluna").ValueKind.Should().Be(JsonValueKind.Null);
        erro.GetProperty("mensagem").GetString().Should().Contain("mais campos do que o cabeçalho");
    }

    [Fact] // F21-12
    public async Task Previa_PlanilhaComNomeDeCsv_PedeCsvSemMostrarOConteudo()
    {
        var equipe = await Equipe.CriarAsync(api);
        using var planilha = Formulario([0x50, 0x4B, 0x03, 0x04, .. "conteudo-secreto"u8], "nome-secreto.csv");

        var (status, erro) = await PreverAsync(equipe.Dono, planilha);

        status.Should().Be(HttpStatusCode.BadRequest);
        erro.GetProperty("errors").GetProperty("arquivo")[0].GetString().Should().Contain("não é um CSV");
        erro.GetRawText().Should().NotContain("secreto");
    }

    [Fact] // F21-12: o U+FFFE no título é UTF-8 válido, mas a comparação dos títulos não o aceita
    public async Task Previa_CaractereInvalidoNoTitulo_400SoNoArquivoSemOConteudo()
    {
        var equipe = await Equipe.CriarAsync(api);
        using var formulario = Formulario(Encoding.UTF8.GetBytes("Nome;Titulo-secreto\uFFFE\r\nvalor-secreto;x"));

        var (status, erro) = await PreverAsync(equipe.Dono, formulario);

        status.Should().Be(HttpStatusCode.BadRequest);
        var campo = erro.GetProperty("errors").EnumerateObject().Should().ContainSingle().Subject;
        campo.Name.Should().Be("arquivo");
        campo.Value[0].GetString().Should().Contain("não é um CSV");
        erro.GetRawText().Should().NotContain("secreto");
    }

    [Fact] // F21-13
    public async Task Previa_MaisDeMilLinhas_RecusadoInteiro()
    {
        var equipe = await Equipe.CriarAsync(api);
        var mil = "Nome\r\n" + string.Concat(Enumerable.Range(1, 1000).Select(i => $"Cliente {i}\r\n"));

        (await PreviaAsync(equipe, mil)).GetProperty("novas").GetInt32().Should().Be(1000);
        (await RecusaAsync(equipe, mil + "Mais um")).Should().Contain("1.000 linhas").And.Contain("Divida");
    }

    [Fact] // F21-14
    public async Task Previa_ArquivoAcimaDe2Mb_413ArquivoGrandeDemais()
    {
        var equipe = await Equipe.CriarAsync(api);
        using var formulario = Formulario(new byte[(2 * 1024 * 1024) + 1]);

        var (status, erro) = await PreverAsync(equipe.Dono, formulario);

        status.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        erro.GetProperty("type").GetString().Should().Be(BaseTipos + "arquivo-grande-demais");
        erro.GetProperty("detail").GetString().Should().Contain("2 MB");
    }

    [Fact] // F21-76
    public async Task Previa_SemArquivo_400NoArquivo()
    {
        var equipe = await Equipe.CriarAsync(api);
        using var json = JsonContent.Create(new { arquivo = "x" });
        using var outroCampo = Formulario("Nome\r\nA"u8.ToArray(), campo: "anexos");
        using var urlEncoded = new FormUrlEncodedContent([new("arquivo", "x")]);
        using var semDelimitador = new ByteArrayContent("x"u8.ToArray());
        semDelimitador.Headers.ContentType = new MediaTypeHeaderValue("multipart/form-data");
        using var cortado = new ByteArrayContent("--x\r\nContent-Disposition: form-data; name=\"arquivo\"; filename=\"a.csv\"\r\n\r\nNome"u8.ToArray());
        cortado.Headers.ContentType = MediaTypeHeaderValue.Parse("multipart/form-data; boundary=x");

        foreach (var corpo in new HttpContent?[] { null, json, outroCampo, urlEncoded, semDelimitador, cortado })
            (await RecusaAsync(equipe, corpo)).Should().Contain("Escolha o arquivo");

        using var dois = Formulario("Nome\r\nA"u8.ToArray());
        dois.Add(new ByteArrayContent("Nome\r\nB"u8.ToArray()), "arquivo", "outra.csv");
        (await RecusaAsync(equipe, dois)).Should().Contain("um arquivo de cada vez");
    }

    [Fact] // F21-47 (parte do F21a): a permissão vem antes de ler o corpo, que aqui passaria do limite
    public async Task ModelosEPrevia_Leitor_403AntesDoArquivo()
    {
        var equipe = await Equipe.CriarAsync(api);
        var leitor = await equipe.ComPapelAsync("Leitor");
        var membro = await equipe.ComPapelAsync("Membro");

        await RecusarSemPermissaoAsync(equipe, leitor);

        using var formulario = Formulario("Nome\r\nPadaria"u8.ToArray());
        (await PreverAsync(membro, formulario)).Status.Should().Be(HttpStatusCode.OK);
    }

    [Theory] // F21-48 (parte do F21a)
    [InlineData("conta")]
    [InlineData("link")]
    public async Task ModelosEPrevia_ContatoDoPortal_403(string sessao)
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var token = sessao == "conta"
            ? (await ContatosDoPortal.CriarAsync(api, equipe, cliente)).Token
            : await SessaoDeLinkAsync(equipe, cliente);

        await RecusarSemPermissaoAsync(equipe, token);
    }

    [Fact] // F21-52 (parte do F21a): o modelo e a prévia são leitura
    public async Task ModelosEPrevia_EmpresaSoLeitura_Funcionam()
    {
        var equipe = await Equipe.CriarAsync(api);
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            var desde = api.Relogio.Agora.ToUniversalTime();
            await db.Database.ExecuteSqlAsync(
                $"UPDATE tenants SET situacao = 'VENCIDA', somente_leitura_desde = {desde} WHERE id = {equipe.TenantId}");
        }

        foreach (var modelo in Modelos)
        {
            using var resposta = await equipe.GetAsync(modelo);
            resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        (await PreviaAsync(equipe, "Nome\r\nPadaria")).GetProperty("novas").GetInt32().Should().Be(1);
    }

    [Fact] // design §1.4, "Log": nem o conteúdo nem o nome do arquivo, na leitura aceita e na recusada
    public async Task Previa_AceitaERecusada_NadaDoArquivoNoLog()
    {
        var equipe = await Equipe.CriarAsync(api);
        var logs = new LogsCapturados(LogLevel.Debug);
        await using var app = await api.NovaApiAsync(
            new Dictionary<string, string?> { ["Logs:Formato"] = "json" }, servicos: s => s.AddSingleton<ILoggerProvider>(logs));
        logs.Formatador = app.Services.GetServices<ConsoleFormatter>().OfType<FormatadorLogJson>().Single();
        using var http = app.GetTestClient();
        using var aceito = Formulario("Nome;Coluna-secreta\r\nvalor-secreto;x"u8.ToArray(), "nome-secreto.csv");
        using var recusado = Formulario("Nome;Coluna-secreta;Coluna-secreta\r\nvalor-secreto;x;y"u8.ToArray(), "nome-secreto.csv");

        using var ok = await EnviarAsync(http, equipe.Dono, aceito);
        using var erro = await EnviarAsync(http, equipe.Dono, recusado);

        ok.StatusCode.Should().Be(HttpStatusCode.OK);
        erro.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        logs.Linhas.Should().NotBeEmpty();
        logs.Linhas.Select(l => l.GetRawText()).Should().NotContain(l => l.Contains("secret", StringComparison.OrdinalIgnoreCase));
    }

    public static TheoryData<string, byte[]> ArquivosQueNaoSaoCsv => new()
    {
        { "xlsx", [0x50, 0x4B, 0x03, 0x04, 0x14, 0x00, 0x06, 0x00, .. "conteudo-secreto"u8] },
        { "png", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. "conteudo-secreto"u8] },
        { "pdf", [.. "%PDF-1.7\nNome;conteudo-secreto\n"u8] },
        { "utf-16", [0xFF, 0xFE, .. Encoding.Unicode.GetBytes("Nome;conteudo-secreto\r\nsecreto;x")] },
        { "binário", [.. "Nome;conteudo-secreto\r\nsecreto"u8, 0x00, 0x01, 0x02] },
    };

    [Theory] // F21-12
    [MemberData(nameof(ArquivosQueNaoSaoCsv))]
    public async Task Previa_NaoECsvComNomeDeCsv_PedeParaSalvarComoCsvSemOConteudo(string caso, byte[] arquivo)
    {
        var equipe = await Equipe.CriarAsync(api);
        using var formulario = Formulario(arquivo, "nome-secreto.csv");

        var (status, erro) = await PreverAsync(equipe.Dono, formulario);

        status.Should().Be(HttpStatusCode.BadRequest, caso);
        erro.GetProperty("errors").GetProperty("arquivo")[0].GetString().Should().Contain("Salvar como").And.Contain("CSV");
        erro.GetRawText().Should().NotContain("secret", caso);
    }

    [Fact] // F21-14: o limite em si passa pela rota
    public async Task Previa_Exatamente2Mb_Aceita()
    {
        var equipe = await Equipe.CriarAsync(api);
        var arquivo = new byte[2 * 1024 * 1024];
        arquivo.AsSpan().Fill((byte)'a');
        "Nome\r\n"u8.CopyTo(arquivo);

        (await PreviaAsync(equipe, arquivo)).GetProperty("linhasDoArquivo").GetInt32().Should().Be(1);
    }

    [Fact] // F21-52 (parte do F21a): só leitura também é a empresa cancelada
    public async Task ModelosEPrevia_EmpresaCancelada_Funcionam()
    {
        var equipe = await Equipe.CriarAsync(api);
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            var quando = api.Relogio.Agora.ToUniversalTime();
            await db.Database.ExecuteSqlAsync(
                $"UPDATE tenants SET situacao = 'CANCELADA', somente_leitura_desde = {quando}, cancelada_em = {quando} WHERE id = {equipe.TenantId}");
        }

        foreach (var modelo in Modelos)
        {
            using var resposta = await equipe.GetAsync(modelo);
            resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        (await PreviaAsync(equipe, "Nome\r\nPadaria")).GetProperty("novas").GetInt32().Should().Be(1);
    }

    [Fact] // design §1.4, "Log": nas demais recusas, também sem o conteúdo nem o nome do arquivo
    public async Task Previa_CadaRecusa_NadaDoArquivoNoLogNemGravado()
    {
        var equipe = await Equipe.CriarAsync(api);
        var logs = new LogsCapturados(LogLevel.Debug);
        await using var app = await api.NovaApiAsync(
            new Dictionary<string, string?> { ["Logs:Formato"] = "json" }, servicos: s => s.AddSingleton<ILoggerProvider>(logs));
        logs.Formatador = app.Services.GetServices<ConsoleFormatter>().OfType<FormatadorLogJson>().Single();
        using var http = app.GetTestClient();
        var grande = new byte[(2 * 1024 * 1024) + 1];
        "Nome\r\nvalor-secreto"u8.CopyTo(grande);
        byte[][] arquivos =
        [
            [0x50, 0x4B, 0x03, 0x04, .. "valor-secreto"u8],
            "Coluna-secreta\r\nvalor-secreto"u8.ToArray(),
            "Nome\r\n\"valor-secreto"u8.ToArray(),
            Encoding.UTF8.GetBytes("Nome\r\n" + string.Concat(Enumerable.Repeat("valor-secreto\r\n", 1001))),
            grande,
        ];

        foreach (var arquivo in arquivos)
        {
            using var formulario = Formulario(arquivo, "nome-secreto.csv");
            using var resposta = await EnviarAsync(http, equipe.Dono, formulario);
            ((int)resposta.StatusCode).Should().BeOneOf(400, 413);
            (await resposta.Content.ReadAsStringAsync()).Should().NotContain("secret");
        }

        logs.Linhas.Should().NotBeEmpty();
        logs.Linhas.Select(l => l.GetRawText()).Should().NotContain(l => l.Contains("secret", StringComparison.OrdinalIgnoreCase));
        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.Clientes.CountAsync()).Should().Be(0);
    }

    private async Task RecusarSemPermissaoAsync(Equipe equipe, string token)
    {
        foreach (var modelo in Modelos)
        {
            using var resposta = await equipe.GetAsync(modelo, token);
            resposta.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        foreach (var rota in new[] { Previa, PreviaDeContatos })
        {
            using var grande = Formulario(new byte[(2 * 1024 * 1024) + 1]);
            (await PreverAsync(token, grande, rota)).Status.Should().Be(HttpStatusCode.Forbidden, rota);
            using var json = JsonContent.Create(new { arquivo = "x" });
            (await PreverAsync(token, json, rota)).Status.Should().Be(HttpStatusCode.Forbidden, rota);
            (await PreverAsync(token, null, rota)).Status.Should().Be(HttpStatusCode.Forbidden, rota);
        }
    }

    private async Task<string> SessaoDeLinkAsync(Equipe equipe, Guid cliente)
    {
        var solicitacao = await SolicitacaoAsync(equipe, cliente);
        var contato = Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos", new
        {
            nome = "Carlos Prado", email = $"contato-{Guid.NewGuid():N}@bomgrao.com.br",
        }));
        var link = (await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/acessos-portal", new { contatoId = contato }))
            .GetProperty("link").GetString()!;
        using var http = api.NovoHttp();
        using var troca = await http.PostAsJsonAsync(
            new Uri("/api/v1/auth/portal/link", UriKind.Relative), new { token = TokenDoLink().Match(link).Groups[1].Value });
        troca.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await Equipe.JsonAsync(troca)).GetProperty("accessToken").GetString()!;
    }

    [GeneratedRegex(@"/portal/l/([A-Za-z0-9_-]{43})$")]
    private static partial Regex TokenDoLink();
}
