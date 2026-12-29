using System.Text;
using Acordu.Application.Anexos;
using Acordu.Application.Clientes.Importacao;
using Acordu.Application.UnitTests.Exemplos;
using Acordu.Domain.Acesso;

namespace Acordu.Application.UnitTests.Clientes.Importacao;

/// <summary>Aceite do testador para o F21-10 com coluna sem título (devolução 1 do F21c; design do F21, §1.4).</summary>
public sealed class ColunaSemTituloTests
{
    private const string PassaDoCabecalho = "A linha tem mais campos do que o cabeçalho. Confira se algum valor mudou de coluna.";

    private const string SemTitulo =
        "A linha tem valor numa coluna sem título. Confira se algum valor mudou de coluna, ou dê um título à coluna.";

    private readonly EmpresaFalsa _empresa = new();

    private Task<PreviaImportacaoDto> PreverAsync(byte[] bytes) =>
        new PreviaImportacaoClientes(
                new ContextoDoDono(Guid.NewGuid(), Guid.NewGuid(), Permissoes.ClienteGerenciar), _empresa)
            .PreverAsync([new ArquivoRecebido("carteira.csv", bytes.Length, () => new MemoryStream(bytes))]);

    private Task<PreviaImportacaoDto> PreverAsync(string texto) => PreverAsync(Encoding.UTF8.GetBytes(texto));

    [Theory] // título vazio, só espaços, aspas vazias ou espaço inquebrável; no começo, no meio, no fim e várias
    [InlineData("Nome;", "Padaria;{0}")]
    [InlineData("Nome;   ", "Padaria;{0}")]
    [InlineData("Nome;\"\"", "Padaria;{0}")]
    [InlineData("Nome;\"  \"", "Padaria;{0}")]
    [InlineData("Nome;\u00A0", "Padaria;{0}")]
    [InlineData(";Nome", "{0};Padaria")]
    [InlineData("Nome;;Telefone", "Padaria;{0};1")]
    [InlineData(";Nome;;;Telefone;;", ";Padaria;;{0};1;")]
    public async Task Prever_ColunaSemTitulo_CelulaEmBrancoPassaEValorERecusado(string cabecalho, string linha)
    {
        foreach (var branco in new[] { "", "   ", "\t", "\u00A0", "\"\"", "\"  \"" })
        {
            var aceita = await PreverAsync($"{cabecalho}\r\n{string.Format(null, linha, branco)}\r\n");
            aceita.Linhas.Single().Situacao.Should().Be(SituacaoDaLinha.Nova, "célula '{0}'", branco);
            aceita.ColunasIgnoradas.Should().BeEmpty();
        }

        var recusada = (await PreverAsync($"{cabecalho}\r\n{string.Format(null, linha, "sobra")}\r\n")).Linhas.Single();

        recusada.Situacao.Should().Be(SituacaoDaLinha.ComErro);
        recusada.Erros.Should().Equal(new ErroDaLinhaDto(null, SemTitulo));
    }

    [Theory] // com os dois problemas na mesma linha, um erro só: dar um título à coluna não resolveria
    [InlineData("A;x;y")]
    [InlineData("A;x;")]
    public async Task Prever_ValorSemTituloEMaisCamposQueOCabecalho_SoAMensagemDoCabecalho(string linha)
    {
        var previa = await PreverAsync($"Nome;\r\n{linha}\r\n");

        previa.Linhas.Single().Erros.Should().Equal(new ErroDaLinhaDto(null, PassaDoCabecalho));
        // O valor sem título e o que passa do cabeçalho vão os dois para o fim da linha recusada.
        Encoding.UTF8.GetString(previa.ArquivoRecusadas!).Should().EndWith(";" + linha["A;".Length..] + "\r\n");
    }

    [Fact] // ordem do contrato §4.4: linha inteira, colunas na ordem do modelo, "Exemplo" e linha repetida
    public async Task Prever_ValorSemTituloEOutrosErros_NaOrdemDoContrato()
    {
        var previa = await PreverAsync("UF;;Exemplo;Nome;E-mail;CEP;Logradouro;Cidade\r\n;;;Padaria\r\nXX;x;Sim;PADARIA;ruim;01001000;Rua A;SP\r\n");

        var erros = previa.Linhas[1].Erros;
        erros.Select(e => e.Coluna).Should().Equal(null, "E-mail", "UF", "Exemplo", "Nome");
        erros[0].Mensagem.Should().Be(SemTitulo);
    }

    [Fact] // a linha marcada não conta para a repetição (como na de F21-10) e vence o "já existe"
    public async Task Prever_LinhaMarcada_NaoSeguraASeguinteEVenceOJaExiste()
    {
        _empresa.Cliente("Oficina");

        var previa = await PreverAsync("Nome;\r\nPadaria;x\r\nPadaria;\r\nOficina;x\r\nOficina;\r\n");

        previa.Linhas.Select(l => l.Situacao).Should().Equal(
            SituacaoDaLinha.ComErro, SituacaoDaLinha.Nova, SituacaoDaLinha.ComErro, SituacaoDaLinha.JaExiste);
        previa.Linhas[2].Erros.Should().Equal(new ErroDaLinhaDto(null, SemTitulo));
    }

    [Fact] // linha completada só com separadores continua em branco: não conta nem tira o número das outras
    public async Task Prever_LinhaEmBrancoCompletadaPelaPlanilha_NaoConta()
    {
        var previa = await PreverAsync("Nome;Telefone;;\r\n;;;\r\nPadaria;1;;\r\n;; ;\u00A0\r\n;;;;;;\r\n;;x;\r\n");

        previa.LinhasDoArquivo.Should().Be(2);
        previa.Linhas.Select(l => l.Numero).Should().Equal(3, 6);
        previa.Linhas[1].Erros.Select(e => e.Coluna).Should().Equal(null, "Nome");
    }

    [Fact] // campos a mais todos vazios: depois da planilha a linha é aceita, e nenhum valor das colunas do modelo some
    public async Task Prever_CamposAMaisVaziosDepoisDaPlanilha_AceitaComOsMesmosValores()
    {
        var primeira = await PreverAsync("Nome;Telefone\r\nPadaria;123;;\r\n");
        primeira.Linhas.Single().Erros.Should().Equal(new ErroDaLinhaDto(null, PassaDoCabecalho));
        var recusadas = Encoding.UTF8.GetString(primeira.ArquivoRecusadas!).TrimStart('\uFEFF').Split("\r\n");
        recusadas[1].Should().StartWith("Padaria;;;;;123;").And.EndWith(";;");

        var salvo = $"{recusadas[0]};;\r\n{recusadas[1]}\r\n";
        var depois = await PreverAsync(salvo);

        depois.Linhas.Single().Situacao.Should().Be(SituacaoDaLinha.Nova);
        depois.ColunasIgnoradas.Should().BeEmpty();
        var linha = (await LeituraDoArquivo.LerAsync(
            ColunasImportacao.Clientes,
            [new ArquivoRecebido("c.csv", Encoding.UTF8.GetByteCount(salvo), () => new MemoryStream(Encoding.UTF8.GetBytes(salvo)))]))
            .Linhas.Single();
        (linha.Valor("Nome"), linha.Valor("Telefone")).Should().Be(("Padaria", "123"));
    }
}
