using System.Text;
using Acordu.Application.Anexos;
using Acordu.Application.Clientes.Importacao;
using Acordu.Application.Common.Csv;

namespace Acordu.Application.UnitTests.Clientes.Importacao;

/// <summary>Leitura do arquivo da importação e as recusas do arquivo inteiro, na ordem do design do F21, §1.4.</summary>
public sealed class LeituraDoArquivoTests
{
    private static readonly EsquemaImportacao Clientes = ColunasImportacao.Clientes;

    private static ArquivoRecebido Arquivo(byte[] bytes) => new("carteira.csv", bytes.Length, () => new MemoryStream(bytes));

    private static Task<ArquivoImportado> LerAsync(byte[] bytes, EsquemaImportacao? esquema = null) =>
        LeituraDoArquivo.LerAsync(esquema ?? Clientes, [Arquivo(bytes)]);

    private static Task<ArquivoImportado> LerAsync(string texto, EsquemaImportacao? esquema = null) =>
        LerAsync(Encoding.UTF8.GetBytes(texto), esquema);

    private static async Task<string> RecusaAsync(Func<Task> ler)
    {
        var erro = (await ler.Should().ThrowExactlyAsync<ArgumentException>()).Which;
        erro.ParamName.Should().Be("arquivo");
        return erro.Message;
    }

    [Fact] // F21-02
    public async Task Ler_OutraOrdemSemAcentoEmMaiusculasESemOpcionais_ReconhecePeloCabecalho()
    {
        var arquivo = await LerAsync("RAZAO SOCIAL;etiquetas; nome \r\nBom Grão Ltda;Varejo;Padaria\r\n");

        arquivo.ColunasIgnoradas.Should().BeEmpty();
        var linha = arquivo.Linhas.Should().ContainSingle().Subject;
        linha.Valor("Nome").Should().Be("Padaria");
        linha.Valor("Razão social").Should().Be("Bom Grão Ltda");
        linha.Valor("Etiquetas").Should().Be("Varejo");
        linha.Valor("Documento").Should().BeEmpty("a coluna que falta conta como vazia");
    }

    [Fact]
    public async Task Ler_LinhaComMenosCampos_OsQueFaltamVazios()
    {
        var linha = (await LerAsync("Nome;Documento;UF\r\nPadaria\r\n")).Linhas.Single();

        linha.TemCamposAMais.Should().BeFalse();
        linha.Valor("UF").Should().BeEmpty();
    }

    [Theory] // F21-03
    [InlineData("Documento;UF\r\n1;SP\r\n", "*Falta a coluna Nome na primeira linha*")]
    [InlineData("Nome;Documento;NOME\r\nA;1;B\r\n", "*A coluna Nome aparece mais de uma vez*")]
    [InlineData("Nome;Apelido;UF;apelido\r\nA;a;SP;b\r\n", "*A 2ª e a 4ª coluna têm o mesmo título*")]
    [InlineData("Linha;Nome;Linha\r\n2;A;3\r\n", "*A coluna Linha aparece mais de uma vez*")]
    public async Task Ler_ColunaQueFaltaOuSeRepete_RecusaDizendoQual(string texto, string esperada) =>
        (await RecusaAsync(() => LerAsync(texto))).Should().Match(esperada);

    [Fact]
    public async Task Ler_TituloDesconhecidoRepetido_ForaDaMensagem() => // a mensagem vai ao log da exceção
        (await RecusaAsync(() => LerAsync("Nome;Segredo;Segredo\r\nA;b;c"))).Should().NotContain("Segredo");

    [Fact] // a regra de contatos, com uma das duas colunas do cliente
    public async Task Ler_EsquemaDeContatos_ExigeOContatoOEmailEUmaDasColunasDoCliente()
    {
        (await RecusaAsync(() => LerAsync("Telefone;Cargo\r\n1;x", ColunasImportacao.Contatos)))
            .Should().Contain("Faltam as colunas Documento do cliente ou Cliente, Nome do contato, E-mail na primeira linha");
        (await LerAsync("Cliente;Nome do contato;E-mail\r\nA;Ana;a@b.com", ColunasImportacao.Contatos)).Linhas.Should().ContainSingle();
        (await LerAsync("Documento do cliente;Nome do contato;E-mail\r\n1;Ana;a@b.com", ColunasImportacao.Contatos))
            .Linhas.Should().ContainSingle();
    }

    [Fact] // F21-05; coluna sem título não tem o que mostrar nem conta como repetida
    public async Task Ler_ColunasDesconhecidas_IgnoradasComoVieram()
    {
        var arquivo = await LerAsync("Nome;Apelido ;;Inativo;;Exemplo;Linha;Erros\r\nPadaria;Pada;;Não; ;Não;2;nenhum\r\n");

        arquivo.ColunasIgnoradas.Should().Equal("Apelido", "Inativo");
        arquivo.Linhas.Single().TemCamposAMais.Should().BeFalse();
    }

    [Theory] // F21-07
    [InlineData("Nome,Razão social,Etiquetas\r\nPadaria,\"Bom, Grão; Ltda\",\"Varejo, Centro\"\r\n")]
    [InlineData("Nome;Razão social;Etiquetas\r\nPadaria;\"Bom, Grão; Ltda\";Varejo, Centro\r\n")]
    public async Task Ler_VirgulaOuPontoEVirgula_MesmaLeitura(string texto)
    {
        var linha = (await LerAsync(texto)).Linhas.Should().ContainSingle().Subject;

        linha.Valor("Nome").Should().Be("Padaria");
        linha.Valor("Razão social").Should().Be("Bom, Grão; Ltda");
        linha.Valor("Etiquetas").Should().Be("Varejo, Centro");
    }

    [Fact] // D5: no empate vale o ponto e vírgula, e a vírgula do valor não separa
    public async Task Ler_UmaColunaSo_VirgulaNoValorNaoSepara() =>
        (await LerAsync("Nome\r\nSilva, Souza e Cia\r\n")).Linhas.Single().Valor("Nome").Should().Be("Silva, Souza e Cia");

    [Fact] // D5: título desconhecido com vírgulas não troca o separador
    public async Task Ler_VirgulaDentroDeUmTitulo_ContinuaNoPontoEVirgula() =>
        (await LerAsync("Nome;Rua, número, bairro;UF\r\nPadaria;x;SP\r\n")).Linhas.Single().Valor("UF").Should().Be("SP");

    [Fact] // F21-09
    public async Task Ler_LinhasEmBranco_NaoContamENumeroContinuaODaPlanilha()
    {
        var arquivo = await LerAsync("Nome;UF\r\nA;SP\r\n\r\n;\r\n ; \r\nB;SP\r\n;\r\n\r\n");

        arquivo.Linhas.Select(l => (l.Numero, l.Valor("Nome"))).Should().Equal((2, "A"), (6, "B"));
    }

    [Theory] // F21-10
    [InlineData("A;SP;x")]
    [InlineData("A;SP;")]
    public async Task Ler_MaisCamposDoQueOCabecalho_MarcaSoALinha(string linha) =>
        (await LerAsync($"Nome;UF\r\nB;SP\r\n{linha}\r\n")).Linhas.Select(l => l.TemCamposAMais).Should().Equal(false, true);

    [Theory] // F21-10: a planilha completa o cabeçalho com colunas sem título; também no meio, e nos dois arquivos
    [InlineData("A;SP;;", false)]
    [InlineData("A;SP; ;\t", false)]
    [InlineData("A;SP", false)]
    [InlineData("A;SP;;x", true)]
    [InlineData("A;SP;x", true)]
    public async Task Ler_ColunaSemTitulo_SoOValorPreenchidoMarcaALinha(string linha, bool marcada)
    {
        (await LerAsync($"Nome;UF;;\r\n{linha}\r\n")).Linhas.Single().TemCamposAMais.Should().Be(marcada);
        (await LerAsync($"Cliente;Nome do contato;;;E-mail\r\n{linha}\r\n", ColunasImportacao.Contatos))
            .Linhas.Single().TemCamposAMais.Should().Be(marcada);
    }

    [Theory] // F21-11
    [InlineData("")]
    [InlineData("\uFEFF")]
    [InlineData("\r\n \r\n")]
    [InlineData("Nome;Documento")]
    [InlineData("Nome;Documento\r\n;\r\n\r\n")]
    public async Task Ler_VazioOuSoComOCabecalho_SemLinhaParaImportar(string texto) =>
        (await RecusaAsync(() => LerAsync(texto))).Should().Contain("não tem nenhuma linha para importar");

    [Fact] // F21-12
    public async Task Ler_NaoECsv_PedeParaSalvarComoCsvAntesDeOlharAsColunas() =>
        (await RecusaAsync(() => LerAsync([0x50, 0x4B, 0x03, 0x04, .. "segredo"u8])))
            .Should().Contain("não é um CSV").And.Contain("Salvar como").And.NotContain("segredo");

    [Theory] // F21-13
    [InlineData(1000)]
    [InlineData(1001)]
    public async Task Ler_LimiteDeLinhas_AceitaMilERecusaMilEUma(int linhas)
    {
        // Em branco no meio, para provar que não contam.
        var texto = "Nome\r\n\r\n" + string.Concat(Enumerable.Range(1, linhas).Select(i => $"Cliente {i}\r\n\r\n"));

        if (linhas == LeituraDoArquivo.MaximoLinhas)
            (await LerAsync(texto)).Linhas.Should().HaveCount(1000);
        else
            (await RecusaAsync(() => LerAsync(texto))).Should().Contain("mais de 1.000 linhas").And.Contain("Divida");
    }

    [Fact] // F21-14: recusado pelo tamanho, sem abrir o conteúdo
    public async Task Ler_AcimaDe2Mb_RecusaSemAbrir()
    {
        var aberto = false;
        var arquivo = new ArquivoRecebido("carteira.csv", LeituraDoArquivo.TamanhoMaximoBytes + 1, () =>
        {
            aberto = true;
            return Stream.Null;
        });

        (await FluentActions.Awaiting(() => LeituraDoArquivo.LerAsync(Clientes, [arquivo])).Should().ThrowAsync<CsvGrandeDemaisException>())
            .WithMessage("*2 MB*");
        aberto.Should().BeFalse();
    }

    [Fact] // F21-14: o limite em si é aceito
    public async Task Ler_Exatamente2Mb_Aceita()
    {
        var bytes = new byte[LeituraDoArquivo.TamanhoMaximoBytes];
        bytes.AsSpan().Fill((byte)'a');
        "Nome\r\n"u8.CopyTo(bytes);

        (await LerAsync(bytes)).Linhas.Should().ContainSingle();
    }

    [Theory] // F21-75
    [InlineData("Nome;UF\r\nA;SP\r\n\r\n\"B;SP\r\nC;SP\r\n", 4)]
    [InlineData("\"Nome;UF\r\nA;SP\r\n", 1)]
    [InlineData("Nome,\"UF\r\nA,SP\r\n", 1)]
    public async Task Ler_AspasNuncaFechadas_DizALinhaEmQueAbrem(string texto, int linha) =>
        (await RecusaAsync(() => LerAsync(texto))).Should().Contain($"A linha {linha} tem aspas que abrem e não fecham");

    [Theory] // F21-08, F21-09
    [InlineData("\r\n", ';')]
    [InlineData("\n", ';')]
    [InlineData("\r", ';')]
    [InlineData("\r\n", ',')]
    [InlineData("\n", ',')]
    [InlineData("\r", ',')]
    public async Task Ler_CampoComAspasEmQualquerQuebraDeLinha_LidoInteiroSemDeslocarAsSeguintes(string quebra, char separador)
    {
        var texto = string.Join(
            quebra,
            $"Nome{separador}Observações{separador}UF",
            $"\"Silva; Souza, \"\"Irmãos\"\"\"{separador}\"um{quebra}{quebra}dois\"{separador}SP",
            "",
            $"Padaria{separador}\"a{separador}b\"{separador}RJ",
            "");

        var arquivo = await LerAsync(texto);

        arquivo.Linhas.Select(l => (l.Numero, l.Valor("Nome"), l.Valor("Observações"), l.Valor("UF"))).Should().Equal(
            (2, "Silva; Souza, \"Irmãos\"", $"um{quebra}{quebra}dois", "SP"),
            (4, "Padaria", $"a{separador}b", "RJ"));
    }

    [Theory] // F21-75: o número é o da planilha, depois de um campo de várias linhas, com LF e com CR
    [InlineData("\n")]
    [InlineData("\r")]
    public async Task Ler_AspasAbertasDepoisDeCampoMultilinha_DizALinhaDaPlanilha(string quebra) =>
        (await RecusaAsync(() => LerAsync(string.Join(quebra, "Nome", "\"A", "B\"", "C", "\"D", "E"))))
            .Should().Contain("A linha 4 tem aspas");

    [Theory] // F21-03: "o mesmo cabeçalho" é a menos de maiúsculas, acentos e espaços
    [InlineData("Nome;Razão social; RAZAO  SOCIAL \r\nA;b;c", "*A coluna Razão social aparece mais de uma vez*")]
    [InlineData("Nome;Título;titulo\r\nA;b;c", "*A 2ª e a 3ª coluna têm o mesmo título*")]
    public async Task Ler_CabecalhoRepetidoPorAcentoEEspacos_Recusa(string texto, string esperada) =>
        (await RecusaAsync(() => LerAsync(texto))).Should().Match(esperada);

    [Fact] // F21-13: o limite conta linhas da planilha, e um campo com quebra de linha ocupa uma só
    public async Task Ler_MilLinhasComCampoMultilinha_Aceita()
    {
        var texto = "Nome;Observações\r\n" + string.Concat(Enumerable.Range(1, 1000).Select(i => $"C{i};\"a\r\nb\r\nc\"\r\n"));

        var arquivo = await LerAsync(texto);

        arquivo.Linhas.Should().HaveCount(1000);
        arquivo.Linhas[^1].Numero.Should().Be(1001);
    }

    [Fact] // F21-76
    public async Task Ler_SemArquivoOuComMaisDeUm_RecusaNoArquivo()
    {
        var arquivo = Arquivo("Nome\r\nA"u8.ToArray());

        (await RecusaAsync(() => LeituraDoArquivo.LerAsync(Clientes, []))).Should().Contain("Escolha o arquivo");
        (await RecusaAsync(() => LeituraDoArquivo.LerAsync(Clientes, [arquivo, arquivo]))).Should().Contain("um arquivo de cada vez");
    }
}
