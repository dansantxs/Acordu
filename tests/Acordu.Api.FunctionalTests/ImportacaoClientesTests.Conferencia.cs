using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Text;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;

namespace Acordu.Api.FunctionalTests;

/// <summary>A conferência das linhas de clientes na prévia (contrato §4.4; F21b).</summary>
public sealed partial class ImportacaoClientesTests
{
    private const string Clientes = "/api/v1/clientes";

    private static readonly string[] Totais = ["linhasDoArquivo", "novas", "jaExistem", "comErro"];

    private static readonly string[] EtiquetasDoExportado = ["+a", "b"];

    private static readonly string[] ComDocumentoEstragado = ["D", "E"];

    private static async Task<Guid> CadastrarAsync(Equipe equipe, object cliente) =>
        Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, Clientes, cliente));

    /// <summary>Troca o nome de uma pessoa: as contas dos testes nascem todas com o mesmo.</summary>
    private async Task RenomearAsync(Equipe equipe, string token, string nome)
    {
        var usuario = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu", token: token))
            .GetProperty("usuarioId").GetGuid();
        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.Users.Where(u => u.Id == usuario).ExecuteUpdateAsync(s => s.SetProperty(u => u.Nome, nome))).Should().Be(1);
    }

    private static async Task<byte[]> ExportarAsync(Equipe equipe)
    {
        using var resposta = await equipe.GetAsync("/api/v1/clientes.csv");
        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        return await resposta.Content.ReadAsByteArrayAsync();
    }

    private static JsonElement LinhaDe(JsonElement previa, string nome) =>
        previa.GetProperty("linhas").EnumerateArray().Single(l => l.GetProperty("nome").GetString() == nome);

    private static string? Situacao(JsonElement linha) => linha.GetProperty("situacao").GetString();

    private static (string? Coluna, string Mensagem) UnicoErro(JsonElement linha)
    {
        var erro = linha.GetProperty("erros").EnumerateArray().Should().ContainSingle().Subject;
        return (erro.GetProperty("coluna").GetString(), erro.GetProperty("mensagem").GetString()!);
    }

    [Fact] // F21-15, F21-20
    public async Task Previa_TresSituacoes_TotaisMotivosENadaGravado()
    {
        var equipe = await Equipe.CriarAsync(api);
        var inativo = await CadastrarAsync(equipe, new { nome = "Oficina Central", documento = "11.222.333/0001-81" });
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"{Clientes}/{inativo}");

        var previa = await PreviaAsync(equipe, "Nome;Documento\r\nPadaria;\r\nOficina;11222333000181\r\nBar;123\r\n");

        Totais.Select(c => previa.GetProperty(c).GetInt32()).Should().Equal(3, 1, 1, 1);
        Linhas(previa).Should().Equal((2, "Padaria", "NOVA"), (3, "Oficina", "JA_EXISTE"), (4, "Bar", "COM_ERRO"));
        var (nova, existe, erro) = (previa.GetProperty("linhas")[0], previa.GetProperty("linhas")[1], previa.GetProperty("linhas")[2]);
        nova.GetProperty("motivo").ValueKind.Should().Be(JsonValueKind.Null);
        nova.GetProperty("clienteExistente").ValueKind.Should().Be(JsonValueKind.Null);
        existe.GetProperty("motivo").GetString().Should().Be("Já existe um cliente com este documento.");
        existe.GetProperty("erros").GetArrayLength().Should().Be(0);
        Id(existe.GetProperty("clienteExistente")).Should().Be(inativo);
        existe.GetProperty("clienteExistente").GetProperty("nome").GetString().Should().Be("Oficina Central");
        existe.GetProperty("clienteExistente").GetProperty("ativo").GetBoolean().Should().BeFalse();
        UnicoErro(erro).Coluna.Should().Be("Documento");
        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.Clientes.CountAsync()).Should().Be(1, "a prévia não grava");
    }

    private static object Endereco(
        string cep = "01001000", string logradouro = "x", string? numero = null, string? complemento = null, string? bairro = null,
        string cidade = "x", string uf = "SP") => new { cep, logradouro, numero, complemento, bairro, cidade, uf };

    [Fact] // F21-16 (design D7): a mesma mensagem do POST /clientes, coluna a coluna
    public async Task Previa_ValorQueOCadastroRecusa_MesmaMensagemDoCadastro()
    {
        var equipe = await Equipe.CriarAsync(api);
        static string Longo(int limite) => new('a', limite + 1);
        var onze = Enumerable.Range(1, 11).Select(i => $"e{i}").ToArray();
        (string Coluna, string Valor, string Campo, object Corpo)[] casos =
        [
            ("Nome", " ", "nome", new { nome = " " }),
            ("Nome", Longo(200), "nome", new { nome = Longo(200) }),
            ("Razão social", Longo(200), "razaoSocial", new { nome = "x", razaoSocial = Longo(200) }),
            ("Documento", "11222333000182", "documento", new { nome = "x", documento = "11222333000182" }),
            ("Documento", "529.982.247-26", "documento", new { nome = "x", documento = "529.982.247-26" }),
            ("Inscrição estadual", "abc", "inscricaoEstadual", new { nome = "x", inscricaoEstadual = "abc" }),
            ("Inscrição estadual", Longo(20), "inscricaoEstadual", new { nome = "x", inscricaoEstadual = Longo(20) }),
            ("E-mail", "ana", "email", new { nome = "x", email = "ana" }),
            ("E-mail", "sérgio@x.com", "email", new { nome = "x", email = "sérgio@x.com" }),
            ("E-mail", Longo(254), "email", new { nome = "x", email = Longo(254) }),
            ("Telefone", Longo(30), "telefone", new { nome = "x", telefone = Longo(30) }),
            ("CEP", "123", "endereco.cep", new { nome = "x", endereco = Endereco(cep: "123") }),
            ("CEP", "", "endereco.cep", new { nome = "x", endereco = Endereco(cep: "") }),
            ("Logradouro", "", "endereco.logradouro", new { nome = "x", endereco = Endereco(logradouro: "") }),
            ("Logradouro", Longo(200), "endereco.logradouro", new { nome = "x", endereco = Endereco(logradouro: Longo(200)) }),
            ("Número", Longo(20), "endereco.numero", new { nome = "x", endereco = Endereco(numero: Longo(20)) }),
            ("Complemento", Longo(100), "endereco.complemento", new { nome = "x", endereco = Endereco(complemento: Longo(100)) }),
            ("Bairro", Longo(100), "endereco.bairro", new { nome = "x", endereco = Endereco(bairro: Longo(100)) }),
            ("Cidade", "", "endereco.cidade", new { nome = "x", endereco = Endereco(cidade: "") }),
            ("Cidade", Longo(100), "endereco.cidade", new { nome = "x", endereco = Endereco(cidade: Longo(100)) }),
            ("UF", "XX", "endereco.uf", new { nome = "x", endereco = Endereco(uf: "XX") }),
            ("UF", "", "endereco.uf", new { nome = "x", endereco = Endereco(uf: "") }),
            ("Observações", Longo(2000), "observacoes", new { nome = "x", observacoes = Longo(2000) }),
            ("Etiquetas", string.Join(", ", onze), "etiquetas", new { nome = "x", etiquetas = onze }),
            ("Etiquetas", "a," + Longo(30), "etiquetas", new { nome = "x", etiquetas = new[] { "a", Longo(30) } }),
        ];
        // O modelo inteiro menos o Responsável: o cadastro o recebe pelo Id e a importação, pelo nome (F21-25).
        casos.Select(c => c.Coluna).Distinct().Should().BeEquivalentTo(
            Acordu.Application.Clientes.Importacao.ColunasImportacao.Clientes.Colunas.Except(["Responsável"]));
        string[] doEndereco = ["CEP", "Logradouro", "Número", "Complemento", "Bairro", "Cidade", "UF"];

        foreach (var (coluna, valor, campo, corpo) in casos)
        {
            var valores = new Dictionary<string, string> { ["Nome"] = "x" };
            if (doEndereco.Contains(coluna))
                (valores["CEP"], valores["Logradouro"], valores["Cidade"], valores["UF"]) = ("01001000", "x", "x", "SP");
            valores[coluna] = valor;
            var arquivo = $"{string.Join(';', valores.Keys)}\r\n{string.Join(';', valores.Values)}\r\n";
            // Só com o Nome, a linha precisa de outro valor para não contar como em branco.
            if (coluna == "Nome")
                arquivo = $"Nome;Telefone\r\n{valor};1\r\n";

            var doCadastro = await equipe.EsperarAsync(HttpStatusCode.BadRequest, HttpMethod.Post, Clientes, corpo);
            var linha = (await PreviaAsync(equipe, arquivo)).GetProperty("linhas")[0];

            Situacao(linha).Should().Be("COM_ERRO", coluna);
            UnicoErro(linha).Should().Be((coluna, doCadastro.GetProperty("errors").GetProperty(campo)[0].GetString()!), "caso {0}", campo);
        }
    }

    [Fact] // F21-17, F21-18, F21-19
    public async Task Previa_VariosErrosEDocumentos_TodasAsColunasEASugestaoDoTexto()
    {
        var equipe = await Equipe.CriarAsync(api);

        var previa = await PreviaAsync(
            equipe,
            "Nome;Documento;E-mail;UF\r\nA;123;ana;XX\r\nB;12.abc.345/01de-35;;\r\nC;52998224725;;\r\nD;1,12223E+13;;\r\nE;1234567890;;\r\n");

        previa.GetProperty("linhas")[0].GetProperty("erros").EnumerateArray().Select(e => e.GetProperty("coluna").GetString())
            .Should().Equal("Documento", "E-mail", "CEP", "Logradouro", "Cidade", "UF");
        Situacao(LinhaDe(previa, "B")).Should().Be("NOVA");
        Situacao(LinhaDe(previa, "C")).Should().Be("NOVA");
        foreach (var estragado in ComDocumentoEstragado)
            UnicoErro(LinhaDe(previa, estragado)).Mensagem.Should().Contain("formate a coluna como texto").And.NotContain("12223");
    }

    [Fact] // F21-21, F21-22, F21-23
    public async Task Previa_MesmoNomeERepetidas_JaExisteNovaOuRepetida()
    {
        var equipe = await Equipe.CriarAsync(api);
        await CadastrarAsync(equipe, new { nome = "Padaria São João" });
        await CadastrarAsync(equipe, new { nome = "Oficina", documento = "11222333000181" });

        var previa = await PreviaAsync(
            equipe,
            "Nome;Documento\r\n PADARIA  sao joao;11222333000262\r\noficina;\r\nOficina;52998224725\r\nBar;\r\nBAR;11144477735\r\n");

        Linhas(previa).Select(l => l.Item3).Should().Equal("JA_EXISTE", "JA_EXISTE", "NOVA", "NOVA", "COM_ERRO");
        UnicoErro(previa.GetProperty("linhas")[4]).Mensagem.Should().Contain("linha 5");
    }

    [Fact] // F21-74, F21-27, F21-28, F21-77
    public async Task Previa_CsvExportadoComExemplos_JaExistemMenosOsDeExemplo()
    {
        var equipe = await Equipe.CriarAsync(api);
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Post, "/api/v1/configuracoes/exemplos");
        var deExemplo = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Clientes + "?tamanhoPagina=50"))
            .GetProperty("itens").EnumerateArray().ToList();
        var responsavel = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu")).GetProperty("usuarioId").GetGuid();
        await CadastrarAsync(equipe, new
        {
            nome = "=Padaria; \"São João\"", razaoSocial = "-Pão", documento = "12ABC34501DE35", responsavelId = responsavel, etiquetas = EtiquetasDoExportado,
        });
        await CadastrarAsync(equipe, new { nome = "Sem documento" });
        var inativo = await CadastrarAsync(equipe, new { nome = "Inativo", documento = "52998224725" });
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"{Clientes}/{inativo}");
        // Cliente real com o nome de um de exemplo: a linha de exemplo continua com erro.
        var nomeDeExemplo = deExemplo[0].GetProperty("nome").GetString()!;
        await CadastrarAsync(equipe, new { nome = nomeDeExemplo });

        var previa = await PreviaAsync(equipe, await ExportarAsync(equipe));

        previa.GetProperty("colunasIgnoradas").EnumerateArray().Select(c => c.GetString()).Should().Equal("Inativo");
        previa.GetProperty("jaExistem").GetInt32().Should().Be(4);
        previa.GetProperty("novas").GetInt32().Should().Be(0);
        previa.GetProperty("comErro").GetInt32().Should().Be(deExemplo.Count);
        foreach (var linha in previa.GetProperty("linhas").EnumerateArray().Where(l => Situacao(l) == "COM_ERRO"))
            linha.GetProperty("erros").EnumerateArray().Select(e => e.GetProperty("coluna").GetString()).Should().Contain("Exemplo");

        // F21-74: quem só coincide com um cliente de exemplo, pelo nome ou pelo documento, é novo.
        var outro = deExemplo[1];
        var soExemplo = await PreviaAsync(
            equipe, $"Nome;Documento\r\n\"{outro.GetProperty("nome").GetString()}\";\r\nOutro nome;{outro.GetProperty("documento").GetString()}\r\n");
        Linhas(soExemplo).Select(l => l.Item3).Should().OnlyContain(s => s == "NOVA");
    }

    [Fact] // F21-24, F21-25, F21-51
    public async Task Previa_Responsavel_SoQuemEDaEquipeESemAmbiguidade()
    {
        var equipe = await Equipe.CriarAsync(api);
        var membro = await equipe.ComPapelAsync("Membro");
        var outra = await Equipe.CriarAsync(api);
        await RenomearAsync(equipe, equipe.Dono, "José da Silva");
        await RenomearAsync(outra, outra.Dono, "Só da Outra");
        var cliente = await ClienteAsync(equipe);
        await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: "Marina Souza");
        const string arquivo = "Nome;Responsável\r\nA;JOSE da  silva\r\nB;Só da Outra\r\nC;Marina Souza\r\n";

        var previa = await PreviaAsync(equipe, arquivo);

        Situacao(LinhaDe(previa, "A")).Should().Be("NOVA");
        var deOutra = UnicoErro(LinhaDe(previa, "B"));
        deOutra.Coluna.Should().Be("Responsável");
        deOutra.Mensagem.Should().Contain("Não há ninguém da equipe");
        UnicoErro(LinhaDe(previa, "C")).Should().Be(deOutra, "o contato do portal não é da equipe");

        await RenomearAsync(equipe, membro, "Jose da Silva");
        var ambigua = UnicoErro(LinhaDe(await PreviaAsync(equipe, arquivo), "A"));
        ambigua.Coluna.Should().Be("Responsável");
        ambigua.Mensagem.Should().Contain("Mais de uma pessoa");
    }

    [Fact] // F21-78
    public async Task Previa_CsvExportadoDeOutraEmpresa_ResponsavelDeForaSoPassaVazio()
    {
        var origem = await Equipe.CriarAsync(api);
        var destino = await Equipe.CriarAsync(api);
        await RenomearAsync(origem, origem.Dono, "Pessoa da Origem");
        var responsavel = (await origem.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu")).GetProperty("usuarioId").GetGuid();
        await CadastrarAsync(origem, new { nome = "Padaria", responsavelId = responsavel });
        await CadastrarAsync(origem, new { nome = "Oficina" });
        var exportado = Encoding.UTF8.GetString(await ExportarAsync(origem));

        var previa = await PreviaAsync(destino, exportado);
        var semResponsavel = await PreviaAsync(destino, exportado.Replace("Pessoa da Origem", "", StringComparison.Ordinal));

        UnicoErro(LinhaDe(previa, "Padaria")).Coluna.Should().Be("Responsável");
        Situacao(LinhaDe(previa, "Oficina")).Should().Be("NOVA");
        semResponsavel.GetProperty("novas").GetInt32().Should().Be(2);
    }

    [Fact] // F21-49 (parte do F21b)
    public async Task Previa_ClienteIgualEmOutraEmpresa_MesmaRespostaDeQuandoNaoExiste()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        const string arquivo = "Nome;Documento\r\nPadaria;11222333000181\r\nOficina;\r\n";
        var antes = (await PreviaAsync(equipe, arquivo)).GetRawText();
        await CadastrarAsync(outra, new { nome = "Padaria da Outra", documento = "11222333000181" });
        await CadastrarAsync(outra, new { nome = "Oficina" });

        var depois = await PreviaAsync(equipe, arquivo);

        depois.GetRawText().Should().Be(antes);
        depois.GetProperty("novas").GetInt32().Should().Be(2);
        (await PreviaAsync(outra, arquivo)).GetProperty("jaExistem").GetInt32().Should().Be(2);
    }

    [Fact] // F21-74: os clientes da carga de exemplo não têm documento, então aqui um cadastrado com documento é marcado
    public async Task Previa_SoUmClienteDeExemploComEsteDocumentoOuNome_Nova()
    {
        var equipe = await Equipe.CriarAsync(api);
        var exemplo = await CadastrarAsync(equipe, new { nome = "Padaria Modelo", documento = "11222333000181" });
        const string arquivo = "Nome;Documento\r\nOutro nome;11222333000181\r\npadaria  MODELO;\r\n";
        (await PreviaAsync(equipe, arquivo)).GetProperty("jaExistem").GetInt32().Should().Be(2, "antes de ser de exemplo");
        await using (var db = api.DaEquipe(equipe.TenantId))
            (await db.Clientes.Where(c => c.Id == exemplo).ExecuteUpdateAsync(s => s.SetProperty(c => c.Exemplo, true))).Should().Be(1);

        var previa = await PreviaAsync(equipe, arquivo);

        Linhas(previa).Should().Equal((2, "Outro nome", "NOVA"), (3, "padaria  MODELO", "NOVA"));
        previa.GetProperty("linhas").EnumerateArray().Should()
            .OnlyContain(l => l.GetProperty("clienteExistente").ValueKind == JsonValueKind.Null);
    }

    [Fact] // F21-25: quem saiu da equipe já não é responsável de ninguém
    public async Task Previa_ResponsavelRemovidoDaEquipe_ComErro()
    {
        var equipe = await Equipe.CriarAsync(api);
        var membro = await equipe.ComPapelAsync("Membro");
        await RenomearAsync(equipe, membro, "Bruno Lima");
        const string arquivo = "Nome;Responsável\r\nPadaria;Bruno Lima\r\n";
        Situacao(LinhaDe(await PreviaAsync(equipe, arquivo), "Padaria")).Should().Be("NOVA");
        var usuario = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu", token: membro))
            .GetProperty("usuarioId").GetGuid();
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/usuarios/{usuario}");

        var (coluna, mensagem) = UnicoErro(LinhaDe(await PreviaAsync(equipe, arquivo), "Padaria"));

        coluna.Should().Be("Responsável");
        mensagem.Should().Contain("Não há ninguém da equipe");
    }

    [Fact] // F21-77 ("em qualquer empresa"): o exportado com exemplos, levado a outra
    public async Task Previa_CsvComExemplosEmOutraEmpresa_LinhasDeExemploComErro()
    {
        var origem = await Equipe.CriarAsync(api);
        var destino = await Equipe.CriarAsync(api);
        await origem.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Post, "/api/v1/configuracoes/exemplos");
        await CadastrarAsync(origem, new { nome = "Cliente real" });

        var previa = await PreviaAsync(destino, await ExportarAsync(origem));

        Situacao(LinhaDe(previa, "Cliente real")).Should().Be("NOVA");
        previa.GetProperty("novas").GetInt32().Should().Be(1);
        var deExemplo = previa.GetProperty("linhas").EnumerateArray().Where(l => l.GetProperty("nome").GetString() != "Cliente real").ToList();
        deExemplo.Should().NotBeEmpty().And.OnlyContain(l => Situacao(l) == "COM_ERRO");
        foreach (var linha in deExemplo)
        {
            linha.GetProperty("erros").EnumerateArray().Should().Contain(e =>
                e.GetProperty("coluna").GetString() == "Exemplo"
                && e.GetProperty("mensagem").GetString() == "Cliente de exemplo não é importado. Tire a linha do arquivo.");
        }
    }

    [Fact] // F21-27: a exportação só com a coluna fixa não leva o documento, e os clientes casam pelo nome
    public async Task Previa_CsvExportadoSoComONome_JaExistem()
    {
        var equipe = await Equipe.CriarAsync(api);
        await CadastrarAsync(equipe, new { nome = "Padaria", documento = "11222333000181" });
        await CadastrarAsync(equipe, new { nome = "Padaria", documento = "11222333000262" });
        await CadastrarAsync(equipe, new { nome = "@Oficina" });
        using var resposta = await equipe.GetAsync("/api/v1/clientes.csv?colunas=nome");
        resposta.StatusCode.Should().Be(HttpStatusCode.OK);

        var previa = await PreviaAsync(equipe, await resposta.Content.ReadAsByteArrayAsync());

        previa.GetProperty("linhasDoArquivo").GetInt32().Should().Be(3);
        previa.GetProperty("jaExistem").GetInt32().Should().Be(3);
    }

    [Fact] // design D6: nenhuma consulta por linha
    public async Task Previa_UmaOuMilLinhas_MesmasConsultas()
    {
        var equipe = await Equipe.CriarAsync(api);
        await CadastrarAsync(equipe, new { nome = "Cliente 1", documento = "11222333000181" });
        var comandos = new ComandosDaPrevia();
        await using var app = await api.NovaApiAsync(
            new Dictionary<string, string?>(),
            servicos: s => s.ConfigureDbContext<AcorduDbContext>((_, opcoes) => opcoes.AddInterceptors(comandos)));
        using var http = app.GetTestClient();

        async Task<List<string>> ContarAsync(int linhas)
        {
            comandos.Lidos.Clear();
            using var formulario = Formulario(Encoding.UTF8.GetBytes(
                "Nome;Documento;Responsável\r\n" + string.Concat(Enumerable.Range(1, linhas).Select(i => $"Cliente {i};;Pessoa da equipe\r\n"))));
            using var resposta = await EnviarAsync(http, equipe.Dono, formulario);
            resposta.StatusCode.Should().Be(HttpStatusCode.OK);
            return [.. comandos.Lidos];
        }

        var uma = await ContarAsync(1);
        var mil = await ContarAsync(1000);

        uma.Should().ContainSingle(c => c.Contains("FROM clientes", StringComparison.Ordinal));
        mil.Should().BeEquivalentTo(uma);
    }

    private sealed class ComandosDaPrevia : DbCommandInterceptor
    {
        public ConcurrentQueue<string> Lidos { get; } = new();

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Lidos.Enqueue(command.CommandText);
            return new(result);
        }
    }
}
