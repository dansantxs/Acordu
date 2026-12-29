using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Api.Operacao;
using Acordu.Application.Clientes.Importacao;
using Acordu.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;

namespace Acordu.Api.FunctionalTests;

/// <summary>A prévia de contatos (contrato §4.4; F21d).</summary>
public sealed partial class ImportacaoClientesTests
{
    private const string CabecalhoDeContatos = "Documento do cliente;Cliente;Nome do contato;E-mail\r\n";

    private async Task<JsonElement> PreviaDeContatosAsync(Equipe equipe, byte[] arquivo)
    {
        using var formulario = Formulario(arquivo);
        var (status, corpo) = await PreverAsync(equipe.Dono, formulario, PreviaDeContatos);
        status.Should().Be(HttpStatusCode.OK, "corpo: {0}", corpo);
        return corpo;
    }

    private Task<JsonElement> PreviaDeContatosAsync(Equipe equipe, params string[] linhas) =>
        PreviaDeContatosAsync(equipe, Encoding.UTF8.GetBytes(CabecalhoDeContatos + string.Join("\r\n", linhas)));

    private static async Task<Guid> ContatoAsync(Equipe equipe, Guid cliente, string email) => Id(await equipe.EsperarAsync(
        HttpStatusCode.Created, HttpMethod.Post, $"{Clientes}/{cliente}/contatos", new { nome = "Ana", email }));

    private static string? ClienteLigado(JsonElement linha) => linha.GetProperty("cliente").GetString();

    private async Task MarcarComoExemploAsync(Equipe equipe, Guid cliente)
    {
        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.Clientes.Where(c => c.Id == cliente).ExecuteUpdateAsync(s => s.SetProperty(c => c.Exemplo, true))).Should().Be(1);
    }

    [Fact] // F21-29, F21-30, F21-35, F21-36, F21-37
    public async Task PreviaDeContatos_TresSituacoes_LigadasAoClienteCadastradoENadaGravado()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await CadastrarAsync(equipe, new { nome = "Padaria São João", documento = "11.222.333/0001-81" });
        var oficina = await CadastrarAsync(equipe, new { nome = "Oficina" });
        await ContatoAsync(equipe, padaria, "ana@x.com");
        var inativo = await ContatoAsync(equipe, padaria, "bia@x.com");
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"{Clientes}/{padaria}/contatos/{inativo}");
        await ContatoAsync(equipe, oficina, "caio@x.com");

        var previa = await PreviaDeContatosAsync(
            equipe,
            "11222333000181;Oficina;Ana;ANA@x.com",
            ";padaria  SAO joao;Bia;bia@x.com",
            "11222333000181;;Caio;caio@x.com",
            ";Padaria São João;Outro Caio;Caio@x.com",
            ";Oficina;Davi;davi");

        Totais.Select(c => previa.GetProperty(c).GetInt32()).Should().Equal(5, 2, 1, 2);
        Linhas(previa).Should().Equal(
            (2, "Ana", "JA_EXISTE"), (3, "Bia", "NOVA"), (4, "Caio", "NOVA"), (5, "Outro Caio", "COM_ERRO"), (6, "Davi", "COM_ERRO"));
        previa.GetProperty("linhas").EnumerateArray().Select(ClienteLigado).Should()
            .Equal("Padaria São João", "Padaria São João", "Padaria São João", "Padaria São João", "Oficina");
        previa.GetProperty("linhas")[0].GetProperty("motivo").GetString().Should().Be("O cliente já tem um contato ativo com este e-mail.");
        previa.GetProperty("linhas")[1].GetProperty("motivo").ValueKind.Should().Be(JsonValueKind.Null);
        UnicoErro(previa.GetProperty("linhas")[3]).Should().Be(("E-mail", "É o mesmo contato da linha 4. Deixe só uma das duas."));
        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.Clientes.SelectMany(c => c.Contatos).CountAsync()).Should().Be(3, "a prévia não grava");
    }

    [Fact] // F21-31, F21-32, F21-33, F21-72, F21-73, F21-19
    public async Task PreviaDeContatos_ClienteQueNaoServe_ErroNaColunaQueOIdentifica()
    {
        var equipe = await Equipe.CriarAsync(api);
        await CadastrarAsync(equipe, new { nome = "Sem documento" });
        await CadastrarAsync(equipe, new { nome = "Gêmeo", documento = "11222333000262" });
        var gemeo = await CadastrarAsync(equipe, new { nome = "GEMEO", documento = "11222333000262" });
        var inativo = await CadastrarAsync(equipe, new { nome = "Inativo", documento = "52998224725" });
        foreach (var id in new[] { gemeo, inativo })
            await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"{Clientes}/{id}");
        await MarcarComoExemploAsync(equipe, await CadastrarAsync(equipe, new { nome = "Fictício", documento = "11144477735" }));
        (string Linha, string Coluna, string Mensagem)[] casos =
        [
            ("11222333000181;;Ana;ana@x.com", "Documento do cliente", "Cliente não encontrado. Importe os clientes antes."),
            (";Ninguém;Ana;ana@x.com", "Cliente", "Cliente não encontrado. Importe os clientes antes."),
            ("11144477735;Fictício;Ana;ana@x.com", "Documento do cliente", "Cliente não encontrado. Importe os clientes antes."),
            (";Fictício;Ana;ana@x.com", "Cliente", "Cliente não encontrado. Importe os clientes antes."),
            ("11222333000181;sem DOCUMENTO;Ana;ana@x.com", "Documento do cliente", "deixe o documento vazio"),
            (";;Ana;ana@x.com", "Documento do cliente", "Falta dizer de que cliente"),
            ("11222333000262;;Ana;ana@x.com", "Documento do cliente", "Há mais de um cliente com este documento."),
            (";gemeo;Ana;ana@x.com", "Cliente", "Há mais de um cliente com este nome."),
            ("52998224725;;Ana;ana@x.com", "Documento do cliente", "O cliente está inativo. Reative o cliente"),
            (";Inativo;Ana;ana@x.com", "Cliente", "O cliente está inativo. Reative o cliente"),
            ("1,12223E+13;Sem documento;Ana;ana@x.com", "Documento do cliente", "formate a coluna como texto"),
        ];

        var previa = await PreviaDeContatosAsync(equipe, [.. casos.Select(c => c.Linha)]);

        previa.GetProperty("comErro").GetInt32().Should().Be(casos.Length);
        for (var i = 0; i < casos.Length; i++)
        {
            var (coluna, mensagem) = UnicoErro(previa.GetProperty("linhas")[i]);
            coluna.Should().Be(casos[i].Coluna, casos[i].Linha);
            mensagem.Should().Contain(casos[i].Mensagem, casos[i].Linha);
        }
    }

    [Fact] // F21-34 (design D7): a mesma mensagem do POST /clientes/{id}/contatos, coluna a coluna
    public async Task PreviaDeContatos_ValorQueOCadastroRecusa_MesmaMensagemDoCadastro()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await CadastrarAsync(equipe, new { nome = "Padaria" });
        (string Coluna, string Campo, string Valor)[] casos =
        [
            ("Nome do contato", "nome", " "),
            ("Nome do contato", "nome", new string('a', 201)),
            ("E-mail", "email", ""),
            ("E-mail", "email", "ana"),
            ("E-mail", "email", "sérgio@x.com"),
            ("E-mail", "email", new string('a', 255)),
            ("Telefone", "telefone", new string('9', 31)),
            ("Cargo", "cargo", new string('c', 500)),
        ];
        casos.Select(c => c.Coluna).Distinct().Should().BeEquivalentTo(
            ColunasImportacao.Contatos.Colunas.Except(["Documento do cliente", "Cliente"]));

        foreach (var (coluna, campo, valor) in casos)
        {
            var corpo = new Dictionary<string, string> { ["nome"] = "Ana", ["email"] = "ana@x.com", ["telefone"] = "", ["cargo"] = "" };
            corpo[campo] = valor;
            var doCadastro = await equipe.EsperarAsync(HttpStatusCode.BadRequest, HttpMethod.Post, $"{Clientes}/{cliente}/contatos", corpo);

            var previa = await PreviaDeContatosAsync(equipe, Encoding.UTF8.GetBytes(
                $"Cliente;Nome do contato;E-mail;Telefone;Cargo\r\nPadaria;{corpo["nome"]};{corpo["email"]};{corpo["telefone"]};{corpo["cargo"]}"));

            UnicoErro(previa.GetProperty("linhas")[0]).Should().Be(
                (coluna, doCadastro.GetProperty("errors").GetProperty(campo)[0].GetString()!), "caso {0}", campo);
        }
    }

    [Fact] // F21-04
    public async Task Previa_ArquivoTrocado_400DizendoAsColunasQueFaltam()
    {
        var equipe = await Equipe.CriarAsync(api);
        using var deClientes = Formulario("Nome;Documento;E-mail;Telefone\r\nPadaria;;a@x.com;1"u8.ToArray());

        (await RecusaAsync(equipe, CabecalhoDeContatos + ";Padaria;Ana;ana@x.com")).Should().Contain("Falta a coluna Nome na");
        var (status, erro) = await PreverAsync(equipe.Dono, deClientes, PreviaDeContatos);

        status.Should().Be(HttpStatusCode.BadRequest);
        erro.GetProperty("type").GetString().Should().Be(BaseTipos + "validacao");
        erro.TryGetProperty("linhas", out _).Should().BeFalse();
        var campo = erro.GetProperty("errors").EnumerateObject().Should().ContainSingle().Subject;
        campo.Name.Should().Be("arquivo");
        campo.Value[0].GetString().Should().Contain("Documento do cliente ou Cliente").And.Contain("Nome do contato");
    }

    [Fact] // F21-50, F21-49 (parte do F21d)
    public async Task PreviaDeContatos_ClienteEContatoDeOutraEmpresa_MesmaRespostaDeQuandoNaoExistem()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        await CadastrarAsync(equipe, new { nome = "Oficina" });
        string[] linhas =
        [
            "11222333000181;;Ana;ana@x.com", ";Padaria da Outra;Ana;ana@x.com", "11222333000181;Padaria da Outra;Ana;ana@x.com",
            ";Oficina;Ana;ana@x.com",
        ];
        var antes = (await PreviaDeContatosAsync(equipe, linhas)).GetRawText();
        await ContatoAsync(outra, await CadastrarAsync(outra, new { nome = "Padaria da Outra", documento = "11222333000181" }), "ana@x.com");
        await ContatoAsync(outra, await CadastrarAsync(outra, new { nome = "Oficina" }), "ana@x.com");

        var depois = await PreviaDeContatosAsync(equipe, linhas);

        depois.GetRawText().Should().Be(antes);
        Linhas(depois).Select(l => l.Item3).Should().Equal("COM_ERRO", "COM_ERRO", "COM_ERRO", "NOVA");
        (await PreviaDeContatosAsync(outra, linhas)).GetProperty("jaExistem").GetInt32().Should().Be(4, "nada mudou na outra");
    }

    [Fact] // F21-44, F21-45, F21-54
    public async Task PreviaDeContatos_LinhasRecusadas_CsvDoModeloQueSeReenviaCorrigido()
    {
        var equipe = await Equipe.CriarAsync(api);
        await CadastrarAsync(equipe, new { nome = "Padaria" });

        var previa = await PreviaDeContatosAsync(
            equipe, "Cargo;E-mail;Cliente;Nome do contato;Telefone\r\n=Dona;ana;Padaria;Ana;+55 11\r\n;bia@x.com;Padaria;Bia;\r\n"u8.ToArray());

        var texto = Encoding.UTF8.GetString(Recusadas(previa));
        texto.Should().Be(
            "\uFEFFDocumento do cliente;Cliente;Nome do contato;E-mail;Telefone;Cargo;Linha;Erros\r\n"
            + ";Padaria;Ana;ana;'+55 11;'=Dona;2;E-mail: E-mail inválido.\r\n");
        var corrigida = await PreviaDeContatosAsync(
            equipe, Encoding.UTF8.GetBytes(texto.Replace(";ana;", ";ana@x.com;", StringComparison.Ordinal)));
        Linhas(corrigida).Should().Equal((2, "Ana", "NOVA"));
        corrigida.GetProperty("colunasIgnoradas").GetArrayLength().Should().Be(0);
        corrigida.GetProperty("arquivoRecusadas").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact] // F21-57 (parte do F21d): nem o conteúdo nem o nome do arquivo, na prévia aceita e na recusada
    public async Task PreviaDeContatos_AceitaERecusada_NadaDoArquivoNoLog()
    {
        var equipe = await Equipe.CriarAsync(api);
        await CadastrarAsync(equipe, new { nome = "Padaria" });
        var logs = new LogsCapturados(LogLevel.Debug);
        await using var app = await api.NovaApiAsync(
            new Dictionary<string, string?> { ["Logs:Formato"] = "json" }, servicos: s => s.AddSingleton<ILoggerProvider>(logs));
        logs.Formatador = app.Services.GetServices<ConsoleFormatter>().OfType<FormatadorLogJson>().Single();
        using var http = app.GetTestClient();
        using var aceito = Formulario(
            "Cliente;Nome do contato;E-mail\r\nPadaria;Secreto;secreto@x.com\r\nSecreto;Secreto;secreto"u8.ToArray(), "nome-secreto.csv");
        using var recusado = Formulario("Cliente;Coluna-secreta\r\nsecreto;x"u8.ToArray(), "nome-secreto.csv");

        using var ok = await EnviarAsync(http, equipe.Dono, aceito, PreviaDeContatos);
        using var erro = await EnviarAsync(http, equipe.Dono, recusado, PreviaDeContatos);

        ok.StatusCode.Should().Be(HttpStatusCode.OK);
        erro.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        logs.Linhas.Should().NotBeEmpty();
        logs.Linhas.Select(l => l.GetRawText()).Should().NotContain(l => l.Contains("secret", StringComparison.OrdinalIgnoreCase));
    }

    [Fact] // design D6: nenhuma consulta por linha, também com mil clientes citados
    public async Task PreviaDeContatos_UmaOuMilLinhas_MesmasConsultas()
    {
        var equipe = await Equipe.CriarAsync(api);
        await ImportarAsync(equipe, "Nome\r\n" + string.Concat(Enumerable.Range(1, 1000).Select(i => $"Cliente {i}\r\n")));
        var comandos = new ComandosDaPrevia();
        await using var app = await api.NovaApiAsync(
            new Dictionary<string, string?>(),
            servicos: s => s.ConfigureDbContext<AcorduDbContext>((_, opcoes) => opcoes.AddInterceptors(comandos)));
        using var http = app.GetTestClient();

        async Task<List<string>> ContarAsync(int linhas)
        {
            comandos.Lidos.Clear();
            using var formulario = Formulario(Encoding.UTF8.GetBytes(
                CabecalhoDeContatos + string.Concat(Enumerable.Range(1, linhas).Select(i => $";Cliente {i};Ana;ana@x.com\r\n"))));
            using var resposta = await EnviarAsync(http, equipe.Dono, formulario, PreviaDeContatos);
            resposta.StatusCode.Should().Be(HttpStatusCode.OK);
            (await Equipe.JsonAsync(resposta)).GetProperty("novas").GetInt32().Should().Be(linhas);
            return [.. comandos.Lidos];
        }

        var uma = await ContarAsync(1);
        var mil = await ContarAsync(1000);

        uma.Should().ContainSingle(c => c.Contains("contatos", StringComparison.Ordinal));
        mil.Should().BeEquivalentTo(uma);
    }

    [Fact] // F21-52 (parte do F21d): a prévia é leitura
    public async Task PreviaDeContatos_EmpresaSoLeitura_Funciona()
    {
        var equipe = await Equipe.CriarAsync(api);
        await CadastrarAsync(equipe, new { nome = "Padaria" });
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            var desde = api.Relogio.Agora.ToUniversalTime();
            await db.Database.ExecuteSqlAsync(
                $"UPDATE tenants SET situacao = 'VENCIDA', somente_leitura_desde = {desde} WHERE id = {equipe.TenantId}");
        }

        (await PreviaDeContatosAsync(equipe, ";Padaria;Ana;ana@x.com")).GetProperty("novas").GetInt32().Should().Be(1);
    }
}
