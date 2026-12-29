using System.Net;
using System.Text;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;

namespace Acordu.Api.FunctionalTests;

/// <summary>Aceite da prévia de contatos: arquivos trocados, ligação ao cliente e volta das recusadas (F21d).</summary>
public sealed partial class ImportacaoClientesTests
{
    private async Task<string> RecusaDoArquivoAsync(Equipe equipe, byte[] arquivo, string rota)
    {
        using var formulario = Formulario(arquivo);
        var (status, erro) = await PreverAsync(equipe.Dono, formulario, rota);
        status.Should().Be(HttpStatusCode.BadRequest, "corpo: {0}", erro);
        erro.TryGetProperty("linhas", out _).Should().BeFalse();
        var campo = erro.GetProperty("errors").EnumerateObject().Should().ContainSingle().Subject;
        campo.Name.Should().Be("arquivo");
        return campo.Value[0].GetString()!;
    }

    [Fact] // F21-04: os arquivos que o próprio sistema entrega, cada um na rota do outro
    public async Task Previa_ModeloExportadoERecusadasNaRotaTrocada_400PelasColunasQueFaltam()
    {
        var equipe = await Equipe.CriarAsync(api);
        await CadastrarAsync(equipe, new { nome = "Padaria", documento = "11222333000181" });
        var modelos = new List<byte[]>();
        foreach (var rota in Modelos)
        {
            using var resposta = await equipe.GetAsync(rota);
            modelos.Add(await resposta.Content.ReadAsByteArrayAsync());
        }

        var recusadasDeClientes = Recusadas(await PreviaAsync(equipe, "Nome;E-mail\r\nBar;bar"));
        var recusadasDeContatos = Recusadas(await PreviaDeContatosAsync(equipe, ";Padaria;Ana;ana"));

        foreach (var deClientes in new[] { modelos[0], await ExportarAsync(equipe), recusadasDeClientes })
        {
            (await RecusaDoArquivoAsync(equipe, deClientes, PreviaDeContatos))
                .Should().Contain("Documento do cliente ou Cliente").And.Contain("Nome do contato").And.NotContain("Padaria");
        }

        foreach (var deContatos in new[] { modelos[1], recusadasDeContatos })
            (await RecusaDoArquivoAsync(equipe, deContatos, Previa)).Should().Contain("Falta a coluna Nome na");
    }

    [Fact] // F21-29, F21-30, F21-31: documento em qualquer formato, e exemplo ou outra empresa não criam ambiguidade
    public async Task PreviaDeContatos_DocumentoENome_LigaSoAoClienteRealDaEmpresa()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        await CadastrarAsync(equipe, new { nome = "Alfa", documento = "12.ABC.345/01DE-35" });
        await CadastrarAsync(equipe, new { nome = "  Café   Três Irmãos ", documento = "11222333000181" });
        await MarcarComoExemploAsync(
            equipe, await CadastrarAsync(equipe, new { nome = "Cafe Tres Irmaos", documento = "11222333000181" }));
        await CadastrarAsync(outra, new { nome = "Alfa", documento = "12ABC34501DE35" });
        await CadastrarAsync(outra, new { nome = "Café Três Irmãos", documento = "11222333000181" });

        var previa = await PreviaDeContatosAsync(
            equipe,
            "12abc34501de35;;Ana;a@x.com",
            "12.abc.345/01de-35;Café Três Irmãos;Bia;b@x.com",
            " 11.222.333/0001-81 ;Alfa;Caio;c@x.com",
            ";CAFE TRES IRMAOS;Davi;d@x.com",
            ";alfa;Eva;e@x.com");

        Linhas(previa).Select(l => l.Item3).Should().AllBe("NOVA");
        previa.GetProperty("linhas").EnumerateArray().Select(l => ClienteLigado(l)!.Trim()).Should()
            .Equal("Alfa", "Alfa", "Café   Três Irmãos", "Café   Três Irmãos", "Alfa");
    }

    [Fact] // F21-44, F21-45, F21-54: Windows-1252 com vírgula, campos a mais e a planilha completando as colunas
    public async Task PreviaDeContatos_RecusadasSalvasPelaPlanilha_SoEntramCorrigidas()
    {
        var equipe = await Equipe.CriarAsync(api);
        await CadastrarAsync(equipe, new { nome = "=Açougue" });
        const string arquivo = "Cliente,Nome do contato,E-mail,Cargo\r\n=Açougue,João,joao,Sócio\r\n\r\n"
            + "=Açougue,Zé,ze@x.com,,sobra\r\n=Açougue,Bia,bia@x.com,\r\n";

        var previa = await PreviaDeContatosAsync(equipe, Windows1252.GetBytes(arquivo));

        Linhas(previa).Should().Equal((2, "João", "COM_ERRO"), (4, "Zé", "COM_ERRO"), (5, "Bia", "NOVA"));
        var recusadas = Recusadas(previa);
        Encoding.UTF8.GetString(recusadas).Should()
            .Contain("\r\n;'=Açougue;João;joao;;Sócio;2;E-mail: E-mail inválido.\r\n")
            .And.Contain("\r\n;'=Açougue;Zé;ze@x.com;;;4;").And.EndWith(";sobra\r\n").And.NotContain("Bia");

        var salvo = ComoAPlanilhaSalva(recusadas);
        var semCorrigir = await PreviaDeContatosAsync(equipe, Encoding.UTF8.GetBytes(salvo));
        Linhas(semCorrigir).Should().Equal((2, "João", "COM_ERRO"), (3, "Zé", "COM_ERRO"));

        var corrigida = await PreviaDeContatosAsync(equipe, Encoding.UTF8.GetBytes(salvo
            .Replace(";joao;", ";joao@x.com;", StringComparison.Ordinal)
            .Replace(";sobra", ";", StringComparison.Ordinal)));
        Linhas(corrigida).Should().Equal((2, "João", "NOVA"), (3, "Zé", "NOVA"));
        corrigida.GetProperty("linhas").EnumerateArray().Select(ClienteLigado).Should().Equal("=Açougue", "=Açougue");
        corrigida.GetProperty("colunasIgnoradas").GetArrayLength().Should().Be(0);
        corrigida.GetProperty("arquivoRecusadas").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact] // F21-73: a mensagem conforme o cliente do nome, também inativo, e o que sai nas recusadas
    public async Task PreviaDeContatos_DocumentoSemClienteComNomeNaColuna_MensagemConformeOCadastroSemODocumentoDele()
    {
        const string semCliente = "Cliente não encontrado por este documento. ";
        const string sugere = semCliente + "Para ligar pelo nome da coluna Cliente, deixe o documento vazio.";
        const string avisa = semCliente + "O cliente com o nome da coluna Cliente tem outro documento: confira se é o mesmo e "
            + "corrija o documento, ou deixe-o vazio para ligar pelo nome.";
        const string nenhum = "Cliente não encontrado. Importe os clientes antes.";
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        await CadastrarAsync(equipe, new { nome = "Sem" });
        await CadastrarAsync(equipe, new { nome = "Com", documento = "52998224725" });
        var semInativo = await CadastrarAsync(equipe, new { nome = "Sem inativo" });
        var comInativo = await CadastrarAsync(equipe, new { nome = "Com inativo", documento = "11222333000262" });
        foreach (var id in new[] { semInativo, comInativo })
            await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"{Clientes}/{id}");
        await CadastrarAsync(equipe, new { nome = "Dois" });
        await CadastrarAsync(equipe, new { nome = "Dois", documento = "11144477735" });
        await MarcarComoExemploAsync(equipe, await CadastrarAsync(equipe, new { nome = "Exemplar", documento = "11144477735" }));
        await CadastrarAsync(outra, new { nome = "Só da outra", documento = "52998224725" });
        (string Nome, string Mensagem)[] casos =
        [
            ("Sem", sugere), ("Com", avisa), ("Sem inativo", sugere), ("Com inativo", avisa), ("Dois", nenhum),
            ("Ninguém", nenhum), ("Exemplar", nenhum), ("Só da outra", nenhum), ("", nenhum),
        ];

        var previa = await PreviaDeContatosAsync(
            equipe, [.. casos.Select(c => $"11222333000181;{c.Nome};Ana;ana@x.com")]);

        var linhas = previa.GetProperty("linhas").EnumerateArray().ToList();
        linhas.Select(UnicoErro).Should().Equal(casos.Select(c => ((string?)"Documento do cliente", c.Mensagem)));
        linhas.Select(ClienteLigado).Should().AllSatisfy(c => c.Should().BeNull());
        var csv = Encoding.UTF8.GetString(Recusadas(previa));
        foreach (var (nome, _) in casos)
            csv.Should().Contain($"\r\n11222333000181;{nome};Ana;ana@x.com;;;");
        csv.Should().Contain($";3;Documento do cliente: {avisa}\r\n");
        foreach (var cadastrado in new[] { "52998224725", "529.982.247-25", "11222333000262", "11.222.333/0002-62", "11144477735" })
        {
            previa.GetRawText().Should().NotContain(cadastrado);
            csv.Should().NotContain(cadastrado);
        }

        var corrigida = await PreviaDeContatosAsync(equipe, ";Com;Ana;ana@x.com", "529.982.247-25;Com;Bia;bia@x.com");
        Linhas(corrigida).Select(l => l.Item3).Should().Equal("NOVA", "NOVA");
    }
}
