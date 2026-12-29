using System.Text;
using Acordu.Application.Anexos;
using Acordu.Application.Clientes.Importacao;
using Acordu.Application.Common;
using Acordu.Application.UnitTests.Exemplos;
using Acordu.Domain.Acesso;

namespace Acordu.Application.UnitTests.Clientes.Importacao;

/// <summary>A situação de cada linha na prévia de clientes (spec do F21 §2; design, D6, D7 e §1.4).</summary>
public sealed class PreviaImportacaoClientesTests
{
    private const string Cnpj = "11222333000181";

    private const string OutroCnpj = "11222333000262";

    private readonly EmpresaFalsa _empresa = new();

    private Task<PreviaImportacaoDto> PreverComAsync(string texto, params string[] permissoes)
    {
        var bytes = Encoding.UTF8.GetBytes(texto);
        return new PreviaImportacaoClientes(new ContextoDoDono(Guid.NewGuid(), Guid.NewGuid(), permissoes), _empresa)
            .PreverAsync([new ArquivoRecebido("carteira.csv", bytes.Length, () => new MemoryStream(bytes))]);
    }

    private Task<PreviaImportacaoDto> PreverAsync(string texto) => PreverComAsync(texto, Permissoes.ClienteGerenciar);

    private async Task<LinhaDaPreviaDto> LinhaAsync(string cabecalho, string linha) =>
        (await PreverAsync($"{cabecalho}\r\n{linha}")).Linhas.Should().ContainSingle().Subject;

    private static IEnumerable<string> Colunas(LinhaDaPreviaDto linha) => linha.Erros.Select(e => e.Coluna ?? "linha");

    [Fact] // F21-10
    public async Task Prever_CamposAMaisENomeVazio_SoEssasLinhasComErro()
    {
        var previa = await PreverAsync("Nome;Telefone\r\nPadaria;1\r\nOficina;1;x\r\n ;1\r\n;1;x\r\n");

        previa.LinhasDoArquivo.Should().Be(4);
        previa.Novas.Should().Be(1);
        previa.ComErro.Should().Be(3);
        previa.Linhas.Select(l => (l.Numero, l.Nome, l.Situacao)).Should().Equal(
            (2, "Padaria", SituacaoDaLinha.Nova),
            (3, "Oficina", SituacaoDaLinha.ComErro),
            (4, null, SituacaoDaLinha.ComErro),
            (5, null, SituacaoDaLinha.ComErro));
        previa.Linhas.Select(l => string.Join("+", Colunas(l))).Should().Equal("", "linha", "Nome", "linha+Nome");
    }

    [Fact] // F21-10: os valores podem ter mudado de coluna, então nem o "já existe" vale
    public async Task Prever_CamposAMaisDeQuemJaExiste_ComErro()
    {
        _empresa.Cliente("Padaria");

        (await LinhaAsync("Nome;Telefone", "Padaria;1;x")).Situacao.Should().Be(SituacaoDaLinha.ComErro);
    }

    [Fact] // F21-10: cabeçalho completado pela planilha
    public async Task Prever_ValorEmColunaSemTitulo_ComErroQueVenceOJaExiste()
    {
        _empresa.Cliente("Padaria");

        var previa = await PreverAsync("Nome;;Telefone;;\r\nPadaria;;1;x;\r\nBar;y;1;;\r\nMercado;; 1;;\r\n");

        previa.Linhas.Select(l => l.Situacao).Should().Equal(SituacaoDaLinha.ComErro, SituacaoDaLinha.ComErro, SituacaoDaLinha.Nova);
        previa.Linhas[0].ClienteExistente.Should().BeNull();
        previa.Linhas.Take(2).Should().AllSatisfy(l => l.Erros.Should().Equal(new ErroDaLinhaDto(
            null, "A linha tem valor numa coluna sem título. Confira se algum valor mudou de coluna, ou dê um título à coluna.")));
        previa.ColunasIgnoradas.Should().BeEmpty();
    }

    [Fact] // F21-15
    public async Task Prever_TresSituacoes_TotaisEMotivos()
    {
        var existente = _empresa.Cliente("Oficina Central", Cnpj, ativo: false);

        var previa = await PreverAsync($"Nome;Documento\r\nPadaria;\r\nOficina;{Cnpj}\r\nBar;123\r\n");

        (previa.LinhasDoArquivo, previa.Novas, previa.JaExistem, previa.ComErro).Should().Be((3, 1, 1, 1));
        previa.Linhas[0].Should().BeEquivalentTo(new LinhaDaPreviaDto(2, "Padaria", SituacaoDaLinha.Nova, null, [], null));
        previa.Linhas[1].Should().BeEquivalentTo(new LinhaDaPreviaDto(
            3, "Oficina", SituacaoDaLinha.JaExiste, "Já existe um cliente com este documento.", [],
            new ClienteExistenteDto(existente.Id, "Oficina Central", false)));
        previa.Linhas[2].Situacao.Should().Be(SituacaoDaLinha.ComErro);
        previa.Linhas[2].ClienteExistente.Should().BeNull();
        previa.Linhas[2].Motivo.Should().BeNull("o motivo está nos erros");
        Colunas(previa.Linhas[2]).Should().Equal("Documento");
    }

    [Fact] // F21-17
    public async Task Prever_VariasColunasComErro_TodasNaOrdemDoModelo()
    {
        var onze = string.Join(",", Enumerable.Range(1, 11));

        var linha = await LinhaAsync(
            "Etiquetas;Responsável;UF;CEP;Telefone;E-mail;Inscrição estadual;Documento;Nome;Exemplo",
            $"{onze};Ninguém;XX;1;{new string('9', 31)};ana;abc;123; ;talvez");

        linha.Situacao.Should().Be(SituacaoDaLinha.ComErro);
        Colunas(linha).Should().Equal(
            "Nome", "Documento", "Inscrição estadual", "E-mail", "Telefone", "CEP", "Logradouro", "Cidade", "UF", "Responsável",
            "Etiquetas", "Exemplo");
    }

    [Fact] // F21-16: a célula enorme para no limite do cadastro
    public async Task Prever_CelulaComMuitasEtiquetas_ErroDoCadastroSoNaLinha()
    {
        var etiquetas = string.Join(",", Enumerable.Range(1, 250_000));

        var previa = await PreverAsync($"Nome;Etiquetas\r\nPadaria;\"{etiquetas}\"\r\nOficina;a,b\r\n");

        previa.Linhas[0].Erros.Should().Equal(new ErroDaLinhaDto("Etiquetas", "No máximo 10 etiquetas por cliente."));
        previa.Linhas[1].Situacao.Should().Be(SituacaoDaLinha.Nova);
    }

    [Theory] // endereço: existe se qualquer das sete colunas tem valor
    [InlineData(";;;;;;", "")]
    [InlineData(" ; ;;;;;", "")]
    [InlineData(";;12;;;;", "CEP+Logradouro+Cidade+UF")]
    [InlineData("01001-000;Praça da Sé;;;;;SP", "Cidade")]
    [InlineData("01001-000;Praça da Sé;s/n;;Sé;São Paulo;sp", "")]
    public async Task Prever_Endereco_ExigeOsQuatroCamposSoQuandoHaEndereco(string endereco, string colunas)
    {
        var linha = await LinhaAsync("CEP;Logradouro;Número;Complemento;Bairro;Cidade;UF;Nome", endereco + ";Padaria");

        string.Join("+", Colunas(linha)).Should().Be(colunas);
    }

    [Theory] // F21-18
    [InlineData("11.222.333/0001-81")]
    [InlineData("11222333000181")]
    [InlineData("12abc34501de35")]
    [InlineData("12.abc.345/01de-35")]
    [InlineData("529.982.247-25")]
    [InlineData("52998224725")]
    [InlineData("")]
    public async Task Prever_DocumentoValido_Nova(string documento) =>
        (await LinhaAsync("Nome;Documento", "Padaria;" + documento)).Situacao.Should().Be(SituacaoDaLinha.Nova);

    [Theory] // F21-19
    [InlineData("1,12223E+13", true)]
    [InlineData("1.12223e+13", true)]
    [InlineData("1234567890", true)] // o CPF 01234567890 sem o zero
    [InlineData("1234567000195", true)] // o CNPJ 01234567000195 sem o zero
    [InlineData("12345000165", true)] // 11 dígitos que só valem como o CNPJ 00012345000165
    [InlineData("11144477736", false)] // CPF digitado errado
    [InlineData("11222333000182", false)] // CNPJ digitado errado
    [InlineData("11.222.333/0001", false)]
    [InlineData("ABC", false)]
    public async Task Prever_DocumentoInvalido_SugereTextoSoQuandoPareceEstragoDaPlanilha(string documento, bool sugere)
    {
        var linha = await LinhaAsync("Nome;Documento", "Padaria;" + documento);

        linha.Situacao.Should().Be(SituacaoDaLinha.ComErro);
        var erro = linha.Erros.Should().ContainSingle().Subject;
        erro.Coluna.Should().Be("Documento");
        erro.Mensagem.Should().StartWith("CPF ou CNPJ inválido.").And.NotContain(documento);
        erro.Mensagem.Contains("formate a coluna como texto", StringComparison.Ordinal).Should().Be(sugere);
    }

    // Documento do cadastrado, da linha, e a situação da linha com o mesmo nome (a menos de maiúsculas, acentos e espaços).
    [Theory] // F21-20 a F21-22
    [InlineData(null, "", SituacaoDaLinha.JaExiste)]
    [InlineData(null, Cnpj, SituacaoDaLinha.JaExiste)]
    [InlineData(Cnpj, "", SituacaoDaLinha.JaExiste)]
    [InlineData(Cnpj, "11.222.333/0001-81", SituacaoDaLinha.JaExiste)]
    [InlineData(Cnpj, OutroCnpj, SituacaoDaLinha.Nova)]
    [InlineData(null, "123", SituacaoDaLinha.JaExiste)]
    [InlineData(Cnpj, "123", SituacaoDaLinha.ComErro)]
    public async Task Prever_MesmoNome_JaExisteSoSemDocumentosDiferentes(string? cadastrado, string daLinha, SituacaoDaLinha situacao)
    {
        var existente = _empresa.Cliente("Padaria São João", cadastrado);

        var linha = await LinhaAsync("Nome;Documento", "  PADARIA   sao joao;" + daLinha);

        linha.Situacao.Should().Be(situacao);
        (linha.ClienteExistente?.Id).Should().Be(situacao == SituacaoDaLinha.JaExiste ? existente.Id : null);
    }

    [Fact] // F21-20: o documento decide antes do nome
    public async Task Prever_DocumentoDeUmENomeDeOutro_MostraODoDocumento()
    {
        _empresa.Cliente("Padaria");
        var doDocumento = _empresa.Cliente("Oficina", Cnpj);

        (await LinhaAsync("Nome;Documento", $"Padaria;{Cnpj}")).ClienteExistente!.Id.Should().Be(doDocumento.Id);
    }

    [Fact] // spec §2: nada da linha seria gravado
    public async Task Prever_JaExisteComOutrosErrosERepetida_JaExisteSemErros()
    {
        _empresa.Cliente("Padaria");

        var previa = await PreverAsync("Nome;E-mail;Responsável;Exemplo\r\nPadaria;ana;Ninguém;talvez\r\nPadaria;ana;;Não");

        previa.JaExistem.Should().Be(2);
        previa.Linhas.Should().OnlyContain(l => l.Erros.Count == 0 && l.Motivo == "Já existe um cliente com este nome.");
    }

    [Fact] // F21-23
    public async Task Prever_LinhasRepetidas_APrimeiraSemErroSegueEAsDemaisCitamALinhaDela()
    {
        var previa = await PreverAsync(
            "Nome;Documento;E-mail\r\n"
            + "Padaria;;ana\r\n" // 2: com erro, não conta como a primeira
            + "Padaria;;\r\n" // 3: a primeira sem outro erro
            + $"PADARIA;{Cnpj};\r\n" // 4: repete pelo nome
            + "padária;;ana\r\n" // 5: repete e tem outro erro
            + $"Bar;{Cnpj};\r\n" // 6: a linha 4 não entrou
            + $"Outro bar;{Cnpj};\r\n" // 7: repete pelo documento
            + $"Bar;{OutroCnpj};\r\n"); // 8: mesmo nome, outro documento

        previa.Linhas.Where(l => l.Situacao == SituacaoDaLinha.Nova).Select(l => l.Numero).Should().Equal(3, 6, 8);
        Colunas(previa.Linhas[0]).Should().Equal("E-mail");
        previa.Linhas[2].Erros.Should().Equal(new ErroDaLinhaDto("Nome", "É o mesmo cliente da linha 3. Deixe só uma das duas."));
        Colunas(previa.Linhas[3]).Should().Equal("E-mail", "Nome");
        previa.Linhas[5].Erros.Should().Equal(new ErroDaLinhaDto("Documento", "É o mesmo cliente da linha 6. Deixe só uma das duas."));
    }

    [Fact] // F21-23: a primeira tem documento e a repetida não
    public async Task Prever_RepetidaSemDocumentoDepoisDeUmaComDocumento_ComErroNoNome()
    {
        var previa = await PreverAsync($"Nome;Documento\r\nPadaria;{Cnpj}\r\n padaria ;");

        previa.Linhas[0].Situacao.Should().Be(SituacaoDaLinha.Nova);
        previa.Linhas[1].Erros.Should().Equal(new ErroDaLinhaDto("Nome", "É o mesmo cliente da linha 2. Deixe só uma das duas."));
    }

    [Fact] // F21-18, F21-20: CNPJ alfanumérico em minúsculas casa com o guardado
    public async Task Prever_CnpjAlfanumericoEmMinusculasDeQuemJaExiste_JaExiste()
    {
        _empresa.Cliente("Padaria", "12ABC34501DE35");

        var linha = await LinhaAsync("Nome;Documento", "Outro nome;12.abc.345/01de-35");

        linha.Situacao.Should().Be(SituacaoDaLinha.JaExiste);
        linha.Motivo.Should().Be("Já existe um cliente com este documento.");
    }

    [Theory] // F21-24, F21-25
    [InlineData("JOSE  da silva", null)]
    [InlineData("", null)]
    [InlineData("Ninguém", "Não há ninguém da equipe")]
    [InlineData("Ana Souza", "Mais de uma pessoa da equipe")]
    public async Task Prever_Responsavel_SoOQueIdentificaUmaPessoa(string responsavel, string? erro)
    {
        _empresa.Equipe.AddRange([new(Guid.NewGuid(), "José da Silva"), new(Guid.NewGuid(), "Ana Souza"), new(Guid.NewGuid(), "ANA SOUZA")]);

        var linha = await LinhaAsync("Nome;Responsável", "Padaria;" + responsavel);

        if (erro is null)
            linha.Situacao.Should().Be(SituacaoDaLinha.Nova);
        else
            linha.Erros.Should().ContainSingle(e => e.Coluna == "Responsável" && e.Mensagem.StartsWith(erro, StringComparison.Ordinal));
    }

    [Theory] // F21-77
    [InlineData("Sim", "Cliente de exemplo não é importado. Tire a linha do arquivo.")]
    [InlineData(" SIM ", "Cliente de exemplo não é importado. Tire a linha do arquivo.")]
    [InlineData("talvez", "Use Sim ou Não.")]
    [InlineData("Não", null)]
    [InlineData("nao", null)]
    [InlineData("", null)]
    public async Task Prever_Exemplo_SoSimEValorDesconhecidoSaoErro(string exemplo, string? erro)
    {
        var linha = await LinhaAsync("Nome;Exemplo", "Padaria;" + exemplo);

        linha.Erros.Should().Equal(erro is null ? [] : [new ErroDaLinhaDto("Exemplo", erro)]);
    }

    [Fact] // F21-77: vence o "já existe"
    public async Task Prever_ExemploQueCoincideComClienteReal_ComErroSemMostrarOCliente()
    {
        _empresa.Cliente("Padaria", Cnpj);

        var linha = await LinhaAsync("Nome;Documento;Exemplo", $"Padaria;{Cnpj};Sim");

        linha.Situacao.Should().Be(SituacaoDaLinha.ComErro);
        Colunas(linha).Should().Equal("Exemplo");
        linha.ClienteExistente.Should().BeNull();
    }

    [Fact] // F21-28
    public async Task Prever_ColunaInativo_EntreAsIgnoradas()
    {
        var previa = await PreverAsync("Nome;Inativo;Exemplo\r\nPadaria;Sim;Não");

        previa.ColunasIgnoradas.Should().Equal("Inativo");
        previa.Novas.Should().Be(1);
    }

    [Fact] // F21-44: o conteúdo do arquivo está em LinhasRecusadasTests
    public async Task Prever_ComESemLinhaComErro_ArquivoDasRecusadasSoComErro()
    {
        (await PreverAsync("Nome\r\nPadaria")).ArquivoRecusadas.Should().BeNull();
        (await PreverAsync("Nome;UF\r\nPadaria;XX")).ArquivoRecusadas.Should().NotBeNull();
    }

    [Fact] // F21-47: antes de olhar o arquivo, que aqui seria recusado
    public async Task Prever_SemClienteGerenciar_AcessoNegado() =>
        await FluentActions.Awaiting(() => PreverComAsync("", Permissoes.ClienteVer)).Should().ThrowAsync<AcessoNegadoException>();

    [Fact] // design §1.4: a recusa do arquivo vem antes de qualquer leitura da empresa
    public async Task Prever_ArquivoRecusado_NaoLeAEmpresa()
    {
        await FluentActions.Awaiting(() => PreverAsync("Documento\r\n1")).Should().ThrowAsync<ArgumentException>();

        _empresa.Leituras.Should().Be(0);
    }
}
