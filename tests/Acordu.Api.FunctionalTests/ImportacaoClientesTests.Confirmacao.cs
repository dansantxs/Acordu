using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Api.Operacao;
using Acordu.Application.Auditoria;
using Acordu.Domain.Entities;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Persistence.Auditoria;
using Acordu.Infrastructure.Persistence.Outbox;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;

namespace Acordu.Api.FunctionalTests;

/// <summary>A confirmação da importação de clientes e o CSV das linhas recusadas (contrato §4.4; F21c).</summary>
public sealed partial class ImportacaoClientesTests
{
    private const string Confirmacao = "/api/v1/importacoes/clientes";

    private static readonly string[] Quantidades = ["gravadas", "puladas", "recusadas"];

    private static async Task<(HttpStatusCode Status, JsonElement Corpo)> ConfirmarAsync(HttpClient http, string token, HttpContent? corpo)
    {
        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri(Confirmacao, UriKind.Relative)) { Content = corpo };
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var resposta = await http.SendAsync(pedido);
        return (resposta.StatusCode, await Equipe.JsonAsync(resposta));
    }

    private async Task<(HttpStatusCode Status, JsonElement Corpo)> ConfirmarAsync(string token, byte[] arquivo)
    {
        using var http = api.NovoHttp();
        using var formulario = Formulario(arquivo);
        return await ConfirmarAsync(http, token, formulario);
    }

    private async Task<JsonElement> ImportarAsync(Equipe equipe, byte[] arquivo)
    {
        var (status, corpo) = await ConfirmarAsync(equipe.Dono, arquivo);
        status.Should().Be(HttpStatusCode.OK, "corpo: {0}", corpo);
        return corpo;
    }

    private Task<JsonElement> ImportarAsync(Equipe equipe, string texto) => ImportarAsync(equipe, Encoding.UTF8.GetBytes(texto));

    private static IEnumerable<int> Contagem(JsonElement resultado) => Quantidades.Select(q => resultado.GetProperty(q).GetInt32());

    private static byte[] Recusadas(JsonElement resposta) => resposta.GetProperty("arquivoRecusadas").GetBytesFromBase64();

    private async Task<List<Cliente>> ClientesDaAsync(Equipe equipe)
    {
        await using var db = api.DaEquipe(equipe.TenantId);
        return await db.Clientes.AsNoTracking().OrderBy(c => c.Nome).ToListAsync();
    }

    private async Task<int> TrilhasDaImportacaoAsync(Equipe equipe)
    {
        await using var db = api.DaEquipe(equipe.TenantId);
        return await db.Set<RegistroAuditoria>().CountAsync(r => r.Acao == AcoesAuditoria.ClienteImportacao);
    }

    [Fact] // F21-38, F21-26, F21-40 e a parte gravada do F21-24 e do F21-28
    public async Task Confirmar_TresSituacoes_GravaSoAsNovasComTodosOsCampos()
    {
        var equipe = await Equipe.CriarAsync(api);
        await RenomearAsync(equipe, equipe.Dono, "José da Silva");
        var dono = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu")).GetProperty("usuarioId").GetGuid();
        var existente = await CadastrarAsync(equipe, new { nome = "Oficina", documento = "11222333000181", telefone = "1" });
        const string arquivo =
            "Nome;Razão social;Documento;Inscrição estadual;E-mail;Telefone;CEP;Logradouro;Número;Complemento;Bairro;Cidade;UF;Observações;Responsável;Etiquetas;Inativo\r\n"
            + "Padaria;Pão Ltda;529.982.247-25;isento;Ola@Pao.com.br;+55 11;01001-000;Rua A;10;fundos;Sé;São Paulo;sp;Boa;jose da SILVA; vip ,mensal,VIP;Sim\r\n"
            + "Oficina Nova;Outra;11.222.333/0001-81;;x@y.com;2;;;;;;;;mudou;;nova;\r\n"
            + "Bar;;123;;;;;;;;;;;;;;\r\n";
        var previa = await PreviaAsync(equipe, arquivo);

        var resultado = await ImportarAsync(equipe, arquivo);

        Contagem(resultado).Should().Equal(1, 1, 1);
        Linhas(resultado).Should().Equal((2, "Padaria", "GRAVADA"), (3, "Oficina Nova", "JA_EXISTE"), (4, "Bar", "COM_ERRO"));
        for (var i = 1; i <= 2; i++)
            resultado.GetProperty("linhas")[i].GetRawText().Should().Be(previa.GetProperty("linhas")[i].GetRawText());
        Recusadas(resultado).Should().Equal(Recusadas(previa));
        var clientes = await ClientesDaAsync(equipe);
        clientes.Select(c => c.Nome).Should().Equal("Oficina", "Padaria");
        var oficina = clientes[0];
        (oficina.Id, oficina.RazaoSocial, oficina.Email, oficina.Telefone, oficina.Observacoes, oficina.Etiquetas.Count)
            .Should().Be((existente, null, null, "1", null, 0), "quem já existe não muda (F21-40)");
        var padaria = clientes[1];
        (padaria.RazaoSocial, padaria.Documento, padaria.InscricaoEstadual, padaria.Email, padaria.Telefone, padaria.Observacoes)
            .Should().Be(("Pão Ltda", "52998224725", "ISENTO", "ola@pao.com.br", "+55 11", "Boa"));
        padaria.Endereco.Should().Be(new Domain.ValueObjects.Endereco("01001000", "Rua A", "10", "fundos", "Sé", "São Paulo", "SP"));
        padaria.Ativo.Should().BeTrue("a coluna Inativo é ignorada");
        padaria.Exemplo.Should().BeFalse();
        padaria.ResponsavelId.Should().Be(dono);
        padaria.Etiquetas.Should().Equal("vip", "mensal");
        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.Set<MensagemOutbox>().CountAsync(m => m.TenantId == equipe.TenantId && m.Tipo.Contains("Cliente"))).Should().Be(0);
    }

    [Fact] // F21-41, F21-57: o banco recusa o último lote, depois de os primeiros já terem sido enviados
    public async Task Confirmar_FalhaNoMeioDaGravacao_NadaGravadoNemNoLogEDaParaTentarDeNovo()
    {
        var equipe = await Equipe.CriarAsync(api);
        var logs = new LogsCapturados(LogLevel.Debug);
        await using var app = await api.NovaApiAsync(
            new Dictionary<string, string?> { ["Logs:Formato"] = "json" },
            servicos: s =>
            {
                s.AddSingleton<ILoggerProvider>(logs);
                s.ConfigureDbContext<AcorduDbContext>((_, opcoes) => opcoes.AddInterceptors(new UltimoClienteInvalido()));
            });
        logs.Formatador = app.Services.GetServices<ConsoleFormatter>().OfType<FormatadorLogJson>().Single();
        using var http = app.GetTestClient();
        var arquivo = Encoding.UTF8.GetBytes(
            "Nome;Telefone\r\n" + string.Concat(Enumerable.Range(1, 200).Select(i => $"valor-secreto {i};fone-secreto\r\n")));
        using var formulario = Formulario(arquivo, "nome-secreto.csv");

        var (status, erro) = await ConfirmarAsync(http, equipe.Dono, formulario);

        status.Should().Be(HttpStatusCode.InternalServerError);
        erro.GetProperty("type").GetString().Should().Be(BaseTipos + "erro-interno");
        erro.GetRawText().Should().NotContain("secret");
        logs.Linhas.Select(l => l.GetRawText()).Should()
            .Contain(l => l.Contains("22001", StringComparison.Ordinal), "a falha é do banco, no meio da gravação")
            .And.NotContain(l => l.Contains("secret", StringComparison.OrdinalIgnoreCase));
        (await ClientesDaAsync(equipe)).Should().BeEmpty();
        (await TrilhasDaImportacaoAsync(equipe)).Should().Be(0);

        Contagem(await ImportarAsync(equipe, arquivo)).Should().Equal(200, 0, 0);
        (await ClientesDaAsync(equipe)).Should().HaveCount(200);
    }

    [Fact] // F21-42
    public async Task Confirmar_MudouDepoisDaPrevia_CadaLinhaConferidaDeNovo()
    {
        var equipe = await Equipe.CriarAsync(api);
        var membro = await equipe.ComPapelAsync("Membro");
        await RenomearAsync(equipe, membro, "Bruno Lima");
        const string arquivo = "Nome;Responsável\r\nPadaria;\r\nOficina;Bruno Lima\r\nBar;\r\n";
        (await PreviaAsync(equipe, arquivo)).GetProperty("novas").GetInt32().Should().Be(3);
        await CadastrarAsync(equipe, new { nome = "PADARIA" });
        var usuario = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu", token: membro))
            .GetProperty("usuarioId").GetGuid();
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/usuarios/{usuario}");

        var resultado = await ImportarAsync(equipe, arquivo);

        Contagem(resultado).Should().Equal(1, 1, 1);
        Linhas(resultado).Should().Equal((2, "Padaria", "JA_EXISTE"), (3, "Oficina", "COM_ERRO"), (4, "Bar", "GRAVADA"));
        UnicoErro(LinhaDe(resultado, "Oficina")).Coluna.Should().Be("Responsável");
        (await ClientesDaAsync(equipe)).Select(c => c.Nome).Should().BeEquivalentTo("PADARIA", "Bar");
    }

    [Fact] // F21-43 (parte do F21c)
    public async Task Confirmar_MesmoArquivoJuntoEDeNovo_NadaDuplicado()
    {
        var equipe = await Equipe.CriarAsync(api);
        var arquivo = Encoding.UTF8.GetBytes(
            "Nome;Documento\r\nComDocumento;11222333000181\r\n" + string.Concat(Enumerable.Range(1, 99).Select(i => $"Cliente {i};\r\n")));

        var juntas = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => ImportarAsync(equipe, arquivo)));
        var deNovo = await ImportarAsync(equipe, arquivo);

        juntas.Select(r => string.Join(',', Contagem(r))).Should().BeEquivalentTo("100,0,0", "0,100,0", "0,100,0", "0,100,0");
        Contagem(deNovo).Should().Equal(0, 100, 0);
        (await ClientesDaAsync(equipe)).Should().HaveCount(100);
        (await TrilhasDaImportacaoAsync(equipe)).Should().Be(1, "só a que gravou vai à trilha");
    }

    [Fact] // F21-44, F21-45, F21-77
    public async Task Confirmar_LinhasRecusadas_CsvDoModeloQueSeReenviaCorrigido()
    {
        var equipe = await Equipe.CriarAsync(api);
        const string arquivo = "Exemplo;Apelido;UF;Nome;CEP;Logradouro;Cidade\r\nNão;a;SP;Padaria;01001000;Rua A;SP\r\n;b;XX;Bar;01001-000;Rua B;SP\r\nSim;c;;Fictício;;;\r\n";

        var resultado = await ImportarAsync(equipe, arquivo);

        var bytes = Recusadas(resultado);
        var texto = Encoding.UTF8.GetString(bytes);
        texto.Should().Be(
            "\uFEFFNome;Razão social;Documento;Inscrição estadual;E-mail;Telefone;CEP;Logradouro;Número;Complemento;Bairro;Cidade;UF;Observações;Responsável;Etiquetas;Exemplo;Linha;Erros\r\n"
            + "Bar;;;;;;01001-000;Rua B;;;;SP;XX;;;;;3;UF: UF inválida.\r\n"
            + "Fictício;;;;;;;;;;;;;;;;Sim;4;Exemplo: Cliente de exemplo não é importado. Tire a linha do arquivo.\r\n");
        Contagem(await ImportarAsync(equipe, bytes)).Should().Equal(0, 0, 2);

        var corrigido = await ImportarAsync(equipe, texto.Replace(";XX;", ";RJ;", StringComparison.Ordinal));

        Contagem(corrigido).Should().Equal(1, 0, 1);
        (await ClientesDaAsync(equipe)).Select(c => c.Nome).Should().Equal("Bar", "Padaria");
        (await ImportarAsync(equipe, "Nome\r\nOficina")).GetProperty("arquivoRecusadas").ValueKind.Should().Be(JsonValueKind.Null);
    }

    /// <summary>
    /// O arquivo como a planilha o salva: toda linha com o mesmo número de campos, inclusive o cabeçalho, e sem as aspas de
    /// que não precisa (nenhum valor destes testes precisa).
    /// </summary>
    private static string ComoAPlanilhaSalva(byte[] arquivo)
    {
        var linhas = Encoding.UTF8.GetString(arquivo).TrimStart('\uFEFF').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        var campos = linhas.Max(l => l.Count(c => c == ';'));
        return string.Concat(linhas.Select(l => l + new string(';', campos - l.Count(c => c == ';')) + "\r\n"));
    }

    [Fact] // F21-10, F21-44, F21-45: a planilha completa o cabeçalho com títulos vazios ao salvar
    public async Task Confirmar_CabecalhoCompletadoPelaPlanilha_ValorSemTituloSoEntraCorrigido()
    {
        var equipe = await Equipe.CriarAsync(api);
        const string arquivo = "Nome;Telefone;;\r\nPadaria;1;;\r\nBar;Rua A;11;a mais\r\n";
        Linhas(await PreviaAsync(equipe, arquivo)).Should().Equal((2, "Padaria", "NOVA"), (3, "Bar", "COM_ERRO"));

        var recusadas = await ImportarAsync(equipe, arquivo);

        Contagem(recusadas).Should().Equal(1, 0, 1);
        for (var volta = 0; volta < 3; volta++)
        {
            var salvo = ComoAPlanilhaSalva(Recusadas(recusadas));
            salvo.Split("\r\n")[0].Should().EndWith(";Linha;Erros;;");
            recusadas = await ImportarAsync(equipe, salvo);
            Contagem(recusadas).Should().Equal([0, 0, 1], "sem correção, na volta {0}", volta);
            Encoding.UTF8.GetString(Recusadas(recusadas)).Should().EndWith(";11;a mais\r\n");
        }

        (await ClientesDaAsync(equipe)).Select(c => c.Nome).Should().Equal("Padaria");
        var corrigido = ComoAPlanilhaSalva(Recusadas(recusadas))
            .Replace("Rua A", "11", StringComparison.Ordinal).Replace(";11;a mais", ";;", StringComparison.Ordinal);
        Contagem(await ImportarAsync(equipe, corrigido)).Should().Equal(1, 0, 0);
        (await ClientesDaAsync(equipe)).Select(c => (c.Nome, c.Telefone)).Should().Equal(("Bar", "11"), ("Padaria", "1"));
    }

    [Theory] // F21-52
    [InlineData("VENCIDA")]
    [InlineData("CANCELADA")]
    public async Task Confirmar_EmpresaSoLeitura_422DepoisDaPermissaoEDoArquivo(string situacao)
    {
        var equipe = await Equipe.CriarAsync(api);
        var leitor = await equipe.ComPapelAsync("Leitor");
        await CadastrarAsync(equipe, new { nome = "Oficina" });
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            var desde = api.Relogio.Agora.ToUniversalTime();
            DateTimeOffset? cancelada = situacao == "CANCELADA" ? desde : null;
            await db.Database.ExecuteSqlAsync(
                $"UPDATE tenants SET situacao = {situacao}, somente_leitura_desde = {desde}, cancelada_em = {cancelada} WHERE id = {equipe.TenantId}");
        }

        foreach (var arquivo in new[] { "Nome\r\nPadaria", "Nome\r\nOficina" })
        {
            var (status, erro) = await ConfirmarAsync(equipe.Dono, Encoding.UTF8.GetBytes(arquivo));
            status.Should().Be(HttpStatusCode.UnprocessableEntity, "também sem linha nova");
            erro.GetProperty("type").GetString().Should().Be(BaseTipos + "empresa-somente-leitura");
        }

        (await ConfirmarAsync(leitor, "Nome\r\nPadaria"u8.ToArray())).Status.Should().Be(HttpStatusCode.Forbidden);
        (await ConfirmarAsync(equipe.Dono, "Documento\r\n1"u8.ToArray())).Status.Should().Be(HttpStatusCode.BadRequest);
        (await ClientesDaAsync(equipe)).Select(c => c.Nome).Should().Equal("Oficina");
    }

    [Fact] // F21-53
    public async Task Confirmar_ComESemLinhaNova_UmRegistroNaTrilhaSoComAsQuantidades()
    {
        var equipe = await Equipe.CriarAsync(api);
        var dono = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu")).GetProperty("usuarioId").GetGuid();
        const string arquivo = "Nome;Documento;E-mail\r\nPadaria;11222333000181;ola@padaria.com.br\r\nBar;;\r\nPADARIA;11222333000181;\r\n";
        await ImportarAsync(equipe, arquivo);
        Contagem(await ImportarAsync(equipe, arquivo)).Should().Equal(0, 3, 0);

        var trilha = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auditoria?acao=cliente.importacao");
        using var csv = await equipe.GetAsync("/api/v1/auditoria.csv?acao=cliente.importacao");

        var registro = trilha.GetProperty("itens").EnumerateArray().Should().ContainSingle().Subject;
        registro.GetProperty("usuario").GetProperty("id").GetGuid().Should().Be(dono);
        registro.GetProperty("ocorridoEm").GetDateTimeOffset().Should().Be(api.Relogio.Agora);
        registro.GetProperty("alvoTipo").GetString().Should().Be("importacao");
        registro.GetProperty("alvoId").ValueKind.Should().Be(JsonValueKind.Null);
        registro.GetProperty("frase").GetString().Should().Be("importou 2 clientes (1 linha recusada)");
        var dados = registro.GetProperty("dados");
        dados.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo("tipo", "gravadas", "puladas", "recusadas");
        dados.GetProperty("tipo").GetString().Should().Be("CLIENTES");
        Contagem(dados).Should().Equal(2, 0, 1);
        (await csv.Content.ReadAsStringAsync()).Should().Contain("importou 2 clientes (1 linha recusada);Importação\r\n");
    }

    [Fact] // F21-54, F21-55
    public async Task Confirmar_InicioDeFormula_GuardaOOriginalESaiNeutralizado()
    {
        var equipe = await Equipe.CriarAsync(api);
        const string arquivo =
            "Nome;Razão social;Telefone;Etiquetas;UF\r\n=SOMA(1);'-Pão;'+55 11;@a,b;\r\n'=JUNTO();;+55 11;;XX\r\n'Kombi;;;;\r\n";

        var resultado = await ImportarAsync(equipe, arquivo);

        Contagem(resultado).Should().Equal(2, 0, 1);
        var clientes = await ClientesDaAsync(equipe);
        clientes.Select(c => c.Nome).Should().BeEquivalentTo("=SOMA(1)", "'Kombi");
        var formula = clientes.Single(c => c.Nome == "=SOMA(1)");
        (formula.RazaoSocial, formula.Telefone).Should().Be(("-Pão", "+55 11"));
        formula.Etiquetas.Should().Equal("@a", "b");
        Encoding.UTF8.GetString(Recusadas(resultado)).Should().Contain("\r\n'=JUNTO();;;;;'+55 11;");
        var exportado = await ExportarAsync(equipe);
        Encoding.UTF8.GetString(exportado).Should().Contain("'=SOMA(1);'-Pão;").And.Contain(";'@a, b");
        Contagem(await ImportarAsync(equipe, exportado)).Should().Equal(0, 2, 0);
    }

    [Fact] // F21-57: nem o conteúdo nem o nome do arquivo, no log e na trilha
    public async Task Confirmar_Aceita_NadaDoArquivoNoLogNemNaTrilha()
    {
        var equipe = await Equipe.CriarAsync(api);
        var logs = new LogsCapturados(LogLevel.Debug);
        await using var app = await api.NovaApiAsync(
            new Dictionary<string, string?> { ["Logs:Formato"] = "json" }, servicos: s => s.AddSingleton<ILoggerProvider>(logs));
        logs.Formatador = app.Services.GetServices<ConsoleFormatter>().OfType<FormatadorLogJson>().Single();
        using var http = app.GetTestClient();
        using var formulario = Formulario("Nome;Coluna-secreta;UF\r\nvalor-secreto;x;\r\nerro-secreto;x;XX"u8.ToArray(), "nome-secreto.csv");

        var (status, _) = await ConfirmarAsync(http, equipe.Dono, formulario);

        status.Should().Be(HttpStatusCode.OK);
        logs.Linhas.Should().NotBeEmpty();
        logs.Linhas.Select(l => l.GetRawText()).Should().NotContain(l => l.Contains("secret", StringComparison.OrdinalIgnoreCase));
        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.Set<RegistroAuditoria>().Where(r => r.TenantId == equipe.TenantId).Select(r => r.Dados).ToListAsync())
            .Should().NotContain(d => d != null && d.Contains("secret"));
    }

    [Fact] // F21-71 (parte do F21c)
    public async Task Confirmar_ArquivoQueAPreviaRecusa_MesmaRespostaENadaGravado()
    {
        var equipe = await Equipe.CriarAsync(api);
        var bom = "Nome\r\nPadaria\r\n"u8.ToArray();
        byte[][] arquivos =
        [
            "Documento;UF\r\n1;SP"u8.ToArray(),
            "Nome;UF;Nome\r\nA;SP;B"u8.ToArray(),
            "Cliente;Nome do contato;E-mail\r\nPadaria;Ana;a@b.com"u8.ToArray(),
            [],
            "Nome;UF\r\n"u8.ToArray(),
            [0x50, 0x4B, 0x03, 0x04, .. "x"u8],
            Encoding.UTF8.GetBytes("Nome\r\n" + string.Concat(Enumerable.Repeat("A\r\n", 1001))),
            new byte[(2 * 1024 * 1024) + 1],
            "Nome;UF\r\nA;SP\r\n\"B;SP\r\n"u8.ToArray(),
        ];
        var envios = arquivos.Select(a => (Func<HttpContent?>)(() => Formulario(a)))
            .Append(() => null)
            .Append(() => JsonContent.Create(new { arquivo = "x" }))
            .Append(() => Formulario(bom, campo: "anexos"))
            .Append(() => new MultipartFormDataContent
            {
                { new ByteArrayContent(bom), "arquivo", "a.csv" }, { new ByteArrayContent(bom), "arquivo", "b.csv" },
            });
        using var http = api.NovoHttp();

        foreach (var envio in envios)
        {
            using var paraPrevia = envio();
            using var paraConfirmar = envio();
            var (statusDaPrevia, daPrevia) = await PreverAsync(equipe.Dono, paraPrevia);
            var (status, corpo) = await ConfirmarAsync(http, equipe.Dono, paraConfirmar);

            ((int)status).Should().BeOneOf(400, 413);
            status.Should().Be(statusDaPrevia);
            foreach (var campo in new[] { "type", "title", "detail" })
                corpo.GetProperty(campo).GetString().Should().Be(daPrevia.GetProperty(campo).GetString());
            corpo.TryGetProperty("errors", out var erros).Should().Be(daPrevia.TryGetProperty("errors", out var errosDaPrevia));
            if (erros.ValueKind != JsonValueKind.Undefined)
                erros.GetRawText().Should().Be(errosDaPrevia.GetRawText());
        }

        (await ClientesDaAsync(equipe)).Should().BeEmpty();
    }

    [Fact] // F21-47, F21-48 (parte do F21c): a permissão vem antes do corpo, que aqui passaria do limite
    public async Task Confirmar_LeitorEContatoDoPortal_403SemGravar()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        string[] tokens =
        [
            await equipe.ComPapelAsync("Leitor"),
            (await ContatosDoPortal.CriarAsync(api, equipe, cliente)).Token,
            await SessaoDeLinkAsync(equipe, cliente),
        ];

        foreach (var token in tokens)
        {
            (await ConfirmarAsync(token, new byte[(2 * 1024 * 1024) + 1])).Status.Should().Be(HttpStatusCode.Forbidden);
            (await ConfirmarAsync(token, "Nome\r\nPadaria"u8.ToArray())).Status.Should().Be(HttpStatusCode.Forbidden);
        }

        (await ClientesDaAsync(equipe)).Should().ContainSingle();
        var membro = await equipe.ComPapelAsync("Membro");
        (await ConfirmarAsync(membro, "Nome\r\nPadaria"u8.ToArray())).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact] // F21-49 (parte do F21c)
    public async Task Confirmar_ClienteIgualEmOutraEmpresa_GravaNaPropriaSemMudarAOutra()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        await CadastrarAsync(outra, new { nome = "Padaria da Outra", documento = "11222333000181" });
        await CadastrarAsync(outra, new { nome = "Oficina" });

        var resultado = await ImportarAsync(equipe, "Nome;Documento\r\nPadaria;11222333000181\r\nOficina;\r\n");

        Contagem(resultado).Should().Equal(2, 0, 0);
        resultado.GetRawText().Should().NotContain("da Outra");
        (await ClientesDaAsync(equipe)).Select(c => c.Nome).Should().Equal("Oficina", "Padaria");
        (await ClientesDaAsync(outra)).Select(c => c.Nome).Should().Equal("Oficina", "Padaria da Outra");
    }

    /// <summary>
    /// Troca o nome do último cliente a ser gravado por um maior que a coluna: o Postgres recusa (<c>22001</c>) um lote depois
    /// de aceitar os anteriores.
    /// </summary>
    private sealed class UltimoClienteInvalido : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            var ultimo = eventData.Context!.ChangeTracker.Entries<Cliente>().Where(e => e.State == EntityState.Added).MaxBy(e => e.Entity.Id);
            if (ultimo is not null)
                ultimo.Property(c => c.Nome).CurrentValue = "valor-secreto" + new string('x', 300);
            return new(result);
        }
    }
}
