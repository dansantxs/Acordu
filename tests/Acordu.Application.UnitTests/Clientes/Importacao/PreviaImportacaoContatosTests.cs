using System.Text;
using Acordu.Application.Anexos;
using Acordu.Application.Clientes.Importacao;
using Acordu.Application.Common;
using Acordu.Application.UnitTests.Exemplos;
using Acordu.Domain.Acesso;

namespace Acordu.Application.UnitTests.Clientes.Importacao;

/// <summary>A ligação ao cliente e a situação de cada linha na prévia de contatos (spec do F21 §2; design, D6, D7 e §1.4).</summary>
public sealed class PreviaImportacaoContatosTests
{
    private const string Cnpj = "11222333000181";

    private const string OutroCnpj = "11222333000262";

    private const string Cabecalho = "Documento do cliente;Cliente;Nome do contato;E-mail";

    private const string NaoEncontrado = "Cliente não encontrado. Importe os clientes antes.";

    private readonly EmpresaFalsa _empresa = new();

    private Task<PreviaImportacaoContatosDto> PreverComAsync(byte[] arquivo, params string[] permissoes) =>
        new PreviaImportacaoContatos(new ContextoDoDono(Guid.NewGuid(), Guid.NewGuid(), permissoes), _empresa)
            .PreverAsync([new ArquivoRecebido("contatos.csv", arquivo.Length, () => new MemoryStream(arquivo))]);

    private Task<PreviaImportacaoContatosDto> PreverAsync(string texto) =>
        PreverComAsync(Encoding.UTF8.GetBytes(texto), Permissoes.ClienteGerenciar);

    private Task<PreviaImportacaoContatosDto> LinhasAsync(params string[] linhas) =>
        PreverAsync($"{Cabecalho}\r\n{string.Join("\r\n", linhas)}");

    private async Task<LinhaDaPreviaDeContatosDto> LinhaAsync(string linha) =>
        (await LinhasAsync(linha)).Linhas.Should().ContainSingle().Subject;

    private static IEnumerable<string> Colunas(LinhaDaPreviaDeContatosDto linha) => linha.Erros.Select(e => e.Coluna ?? "linha");

    private static void ComErroSo(LinhaDaPreviaDeContatosDto linha, string coluna, string mensagem)
    {
        linha.Situacao.Should().Be(SituacaoDaLinha.ComErro);
        linha.Erros.Should().Equal(new ErroDaLinhaDto(coluna, mensagem));
    }

    [Fact]
    public async Task Prever_TresSituacoes_TotaisMotivoENomeDoCadastrado()
    {
        _empresa.ContatoAtivo(_empresa.Cliente("Padaria", Cnpj), "ana@x.com");

        var previa = await LinhasAsync($"{Cnpj};;Bia;bia@x.com", $"{Cnpj};;Ana;ANA@x.com", $"{Cnpj};;Caio;caio");

        (previa.LinhasDoArquivo, previa.Novas, previa.JaExistem, previa.ComErro).Should().Be((3, 1, 1, 1));
        previa.Linhas[0].Should().BeEquivalentTo(new LinhaDaPreviaDeContatosDto(2, "Bia", "Padaria", SituacaoDaLinha.Nova, null, []));
        previa.Linhas[1].Should().BeEquivalentTo(new LinhaDaPreviaDeContatosDto(
            3, "Ana", "Padaria", SituacaoDaLinha.JaExiste, "O cliente já tem um contato ativo com este e-mail.", []));
        previa.Linhas[2].Should().BeEquivalentTo(new LinhaDaPreviaDeContatosDto(
            4, "Caio", "Padaria", SituacaoDaLinha.ComErro, null, [new("E-mail", "E-mail inválido.")]));
    }

    [Theory] // F21-29
    [InlineData("11.222.333/0001-81", "")]
    [InlineData(Cnpj, "Oficina")]
    [InlineData(Cnpj, "Ninguém")]
    public async Task Prever_ComDocumento_ODocumentoDecideOCliente(string documento, string nome)
    {
        _empresa.Cliente("Oficina");
        _empresa.Cliente("Padaria", Cnpj);

        var linha = await LinhaAsync($"{documento};{nome};Ana;ana@x.com");

        (linha.Situacao, linha.Cliente).Should().Be((SituacaoDaLinha.Nova, "Padaria"));
    }

    [Theory] // F21-30: tenha o cadastrado documento ou não
    [InlineData(null)]
    [InlineData(Cnpj)]
    public async Task Prever_SemDocumento_LigaPeloNome(string? cadastrado)
    {
        _empresa.Cliente("Padaria São João", cadastrado);

        var linha = await LinhaAsync(" ;  PADARIA   sao joao;Ana;ana@x.com");

        (linha.Situacao, linha.Cliente).Should().Be((SituacaoDaLinha.Nova, "Padaria São João"));
    }

    [Theory] // F21-31
    [InlineData(OutroCnpj, "", "Documento do cliente")]
    [InlineData(OutroCnpj, "Ninguém", "Documento do cliente")]
    [InlineData("", "Ninguém", "Cliente")]
    public async Task Prever_ClienteNaoEncontrado_PedeParaImportarOsClientesAntes(string documento, string nome, string coluna)
    {
        _empresa.Cliente("Padaria", Cnpj);

        var linha = await LinhaAsync($"{documento};{nome};Ana;ana@x.com");

        ComErroSo(linha, coluna, NaoEncontrado);
        linha.Cliente.Should().BeNull();
    }

    [Theory] // F21-72, também sem a coluna no arquivo
    [InlineData(Cabecalho, " ; ;Ana;ana@x.com")]
    [InlineData("Cliente;Nome do contato;E-mail", ";Ana;ana@x.com")]
    public async Task Prever_SemDocumentoNemNome_UmErroSo(string cabecalho, string linha)
    {
        _empresa.Cliente("Padaria");

        var previa = await PreverAsync($"{cabecalho}\r\n{linha}");

        ComErroSo(
            previa.Linhas[0], "Documento do cliente", "Falta dizer de que cliente é o contato. Preencha o documento ou o nome do cliente.");
    }

    [Fact] // F21-73
    public async Task Prever_DocumentoSemClienteENomeCadastrado_SugereDeixarODocumentoVazio()
    {
        _empresa.Cliente("Padaria");

        var linha = await LinhaAsync($"{Cnpj};padaria;Ana;ana@x.com");

        ComErroSo(
            linha,
            "Documento do cliente",
            "Cliente não encontrado por este documento. Para ligar pelo nome da coluna Cliente, deixe o documento vazio.");
        linha.Cliente.Should().BeNull();
        (await LinhaAsync(";padaria;Ana;ana@x.com")).Situacao.Should().Be(SituacaoDaLinha.Nova, "a sugestão funciona");
    }

    [Fact] // F21-73, spec §2: mesmo nome com documentos diferentes pode ser outra empresa
    public async Task Prever_DocumentoSemClienteENomeDeQuemTemOutroDocumento_AvisaSemMostrarODocumento()
    {
        _empresa.Cliente("Padaria", OutroCnpj);

        var linha = await LinhaAsync($"{Cnpj};padaria;Ana;ana@x.com");

        ComErroSo(
            linha,
            "Documento do cliente",
            "Cliente não encontrado por este documento. O cliente com o nome da coluna Cliente tem outro documento: confira se é o mesmo e corrija o documento, ou deixe-o vazio para ligar pelo nome.");
        linha.Cliente.Should().BeNull();
    }

    [Fact] // F21-73: com dois clientes do mesmo nome, deixar o documento vazio não resolveria
    public async Task Prever_DocumentoSemClienteENomeDeDois_NaoSugereONome()
    {
        _empresa.Cliente("Padaria");
        _empresa.Cliente("PADARIA");

        ComErroSo(await LinhaAsync($"{Cnpj};Padaria;Ana;ana@x.com"), "Documento do cliente", NaoEncontrado);
    }

    [Theory] // F21-32: também quando só um dos dois está ativo
    [InlineData(true)]
    [InlineData(false)]
    public async Task Prever_MaisDeUmClienteComODado_ComErro(bool outroAtivo)
    {
        _empresa.Cliente("Padaria", Cnpj);
        _empresa.Cliente("Oficina", Cnpj, outroAtivo);
        _empresa.Cliente("OFICINA");

        var previa = await LinhasAsync($"{Cnpj};Padaria;Ana;ana@x.com", ";oficina;Ana;ana@x.com", ";Padaria;Ana;ana@x.com");

        Colunas(previa.Linhas[0]).Should().Equal("Documento do cliente");
        previa.Linhas[0].Erros[0].Mensagem.Should().StartWith("Há mais de um cliente com este documento.");
        Colunas(previa.Linhas[1]).Should().Equal("Cliente");
        previa.Linhas[1].Erros[0].Mensagem.Should().StartWith("Há mais de um cliente com este nome.");
        previa.Linhas.Take(2).Should().OnlyContain(l => l.Cliente == null);
        previa.Linhas[2].Situacao.Should().Be(SituacaoDaLinha.Nova, "o nome é de um só");
    }

    [Theory] // F21-33
    [InlineData(Cnpj, "Documento do cliente")]
    [InlineData("", "Cliente")]
    public async Task Prever_ClienteInativo_PedeParaReativar(string documento, string coluna)
    {
        _empresa.Cliente("Padaria", Cnpj, ativo: false);

        var linha = await LinhaAsync($"{documento};Padaria;Ana;ana@x.com");

        ComErroSo(linha, coluna, "O cliente está inativo. Reative o cliente antes de importar os contatos dele.");
        linha.Cliente.Should().Be("Padaria");
    }

    [Theory] // F21-19 na coluna do contato: não cai no nome
    [InlineData("1,12223E+13", true)]
    [InlineData("1234567890", true)]
    [InlineData("11222333000182", false)]
    public async Task Prever_DocumentoInvalido_MensagemDoCadastroSemUsarONome(string documento, bool sugere)
    {
        _empresa.Cliente("Padaria");

        var linha = await LinhaAsync($"\"{documento}\";Padaria;Ana;ana@x.com");

        Colunas(linha).Should().Equal("Documento do cliente");
        linha.Erros[0].Mensagem.Should().StartWith("CPF ou CNPJ inválido.").And.NotContain(documento);
        linha.Erros[0].Mensagem.Contains("formate a coluna como texto", StringComparison.Ordinal).Should().Be(sugere);
        linha.Cliente.Should().BeNull();
    }

    [Fact] // F21-34, F21-17: o erro do cliente se soma aos das colunas, na ordem do modelo
    public async Task Prever_VariasColunasComErro_TodasNaOrdemDoModelo()
    {
        var previa = await PreverAsync(
            $"Cargo;Telefone;E-mail;Nome do contato;Cliente\r\n{new string('c', 500)};{new string('9', 31)};ana; ;Ninguém\r\n");

        Colunas(previa.Linhas[0]).Should().Equal("Cliente", "Nome do contato", "E-mail", "Telefone", "Cargo");
        previa.Linhas[0].Nome.Should().BeNull();
    }

    [Fact] // F21-35, spec §2: nada da linha seria gravado, então o "já existe" vence os outros erros
    public async Task Prever_JaExisteComOutrosErrosRepetidaOuClienteInativo_JaExisteSemErros()
    {
        _empresa.ContatoAtivo(_empresa.Cliente("Padaria"), "ana@x.com");
        _empresa.ContatoAtivo(_empresa.Cliente("Oficina", ativo: false), "ana@x.com");

        var previa = await LinhasAsync(";Padaria;;ana@x.com", ";Padaria;Ana; ANA@X.com ", ";Oficina;Ana;ana@x.com");

        previa.JaExistem.Should().Be(3);
        previa.Linhas.Should().OnlyContain(l => l.Erros.Count == 0 && l.Motivo != null);
        previa.ArquivoRecusadas.Should().BeNull();
    }

    [Fact] // F21-10: os valores podem ter mudado de coluna, então nem o "já existe" nem o cliente valem
    public async Task Prever_CamposAMaisDeQuemJaExiste_ComErroNaLinha()
    {
        _empresa.ContatoAtivo(_empresa.Cliente("Padaria"), "ana@x.com");

        var previa = await PreverAsync(
            "Cliente;Nome do contato;E-mail;\r\nPadaria;Ana;ana@x.com;x\r\nPadaria;Ana;ana@x.com;;\r\nPadaria;Ana;ana@x.com;\r\n");

        previa.Linhas.Select(l => l.Situacao).Should().Equal(SituacaoDaLinha.ComErro, SituacaoDaLinha.ComErro, SituacaoDaLinha.JaExiste);
        previa.Linhas.Take(2).Should().OnlyContain(l => l.Cliente == null && l.Erros.Count == 1 && l.Erros[0].Coluna == null);
    }

    [Fact] // F21-36
    public async Task Prever_EmailDeContatoDeOutroCliente_Nova()
    {
        _empresa.Cliente("Padaria");
        _empresa.ContatoAtivo(_empresa.Cliente("Oficina"), "ana@x.com");

        var previa = await LinhasAsync(";Padaria;Ana;ana@x.com", ";Oficina;Bia;bia@x.com");

        previa.Novas.Should().Be(2);
    }

    [Fact] // F21-37
    public async Task Prever_LinhasRepetidas_APrimeiraSemErroSegueEAsDemaisCitamALinhaDela()
    {
        _empresa.Cliente("Padaria", Cnpj);
        _empresa.Cliente("Oficina");

        var previa = await LinhasAsync(
            ";Padaria;;ana@x.com", // 2: com erro, não conta como a primeira
            $"{Cnpj};;Ana;ana@x.com", // 3: a primeira sem outro erro
            ";padaria;Ana Souza;ANA@x.com", // 4: o mesmo cliente, agora pelo nome
            ";Padaria;;ana@x.com", // 5: repete e tem outro erro
            ";Oficina;Ana;ana@x.com", // 6: outro cliente
            ";Padaria;Bia;bia@x.com"); // 7: outro e-mail

        previa.Linhas.Where(l => l.Situacao == SituacaoDaLinha.Nova).Select(l => l.Numero).Should().Equal(3, 6, 7);
        Colunas(previa.Linhas[0]).Should().Equal("Nome do contato");
        ComErroSo(previa.Linhas[2], "E-mail", "É o mesmo contato da linha 3. Deixe só uma das duas.");
        Colunas(previa.Linhas[3]).Should().Equal("Nome do contato", "E-mail");
    }

    [Fact] // F21-44, F21-45
    public async Task Prever_LinhasRecusadas_FormatoDoModeloQueSeReenviaCorrigido()
    {
        _empresa.Cliente("Padaria");

        var previa = await PreverAsync(
            "Telefone;Apelido;E-mail;Nome do contato;Cliente\r\n+55 11;x;ana;Ana;Padaria\r\n1;y;bia@x.com;Bia;Padaria\r\n");

        previa.ColunasIgnoradas.Should().Equal("Apelido");
        var texto = Encoding.UTF8.GetString(previa.ArquivoRecusadas!);
        texto.Should().Be(
            "\uFEFFDocumento do cliente;Cliente;Nome do contato;E-mail;Telefone;Cargo;Linha;Erros\r\n"
            + ";Padaria;Ana;ana;'+55 11;;2;E-mail: E-mail inválido.\r\n");
        var corrigida = await PreverAsync(texto.Replace(";ana;", ";ana@x.com;", StringComparison.Ordinal));
        corrigida.Novas.Should().Be(1);
        corrigida.ColunasIgnoradas.Should().BeEmpty();
    }

    [Fact] // F21-04
    public async Task Prever_ArquivoDeClientes_RecusadoSemLerAEmpresa()
    {
        var recusa = await FluentActions.Awaiting(() => PreverAsync("Nome;Documento;E-mail\r\nPadaria;;a@x.com"))
            .Should().ThrowAsync<ArgumentException>();

        recusa.Which.ParamName.Should().Be("arquivo");
        ErroDeCampo.Mensagem(recusa.Which).Should().StartWith("Faltam as colunas Documento do cliente ou Cliente, Nome do contato na primeira");
        _empresa.Chamadas.Should().BeEmpty();
    }

    [Fact]
    public async Task Prever_MilLinhas_DuasLeiturasSemTrava()
    {
        for (var i = 0; i < 1000; i++)
            _empresa.Cliente($"Cliente {i}");

        var previa = await LinhasAsync([.. Enumerable.Range(0, 1000).Select(i => $";Cliente {i};Ana;ana@x.com")]);

        previa.Novas.Should().Be(1000);
        _empresa.Chamadas.Should().Equal("clientes", "contatos");
    }

    [Theory] // custo linear: uma célula de cerca de 2 MB em qualquer coluna
    [InlineData("{0};Padaria;Ana;ana@x.com", '1', "Documento do cliente")]
    [InlineData(";{0};Ana;ana@x.com", '\u0301', "Documento do cliente")]
    [InlineData(";Padaria;{0};ana@x.com", 'a', "Nome do contato")]
    [InlineData(";Padaria;Ana;{0}", '@', "E-mail")]
    public async Task Prever_CelulaEnorme_ErroSoNaLinhaSemDemorar(string linha, char caractere, string coluna)
    {
        _empresa.Cliente("Padaria");
        var celula = new string(caractere, caractere < 128 ? 2_000_000 : 1_000_000);

        var previa = await LinhasAsync(string.Format(System.Globalization.CultureInfo.InvariantCulture, linha, celula), ";Padaria;Bia;bia@x.com")
            .WaitAsync(TimeSpan.FromSeconds(10));

        Colunas(previa.Linhas[0]).Should().Equal(coluna);
        previa.Linhas[1].Situacao.Should().Be(SituacaoDaLinha.Nova);
    }

    [Fact] // F21-47
    public async Task Prever_SemClienteGerenciar_RecusaAntesDoArquivo() =>
        await FluentActions.Awaiting(() => PreverComAsync([], Permissoes.ClienteVer)).Should().ThrowAsync<AcessoNegadoException>();
}
