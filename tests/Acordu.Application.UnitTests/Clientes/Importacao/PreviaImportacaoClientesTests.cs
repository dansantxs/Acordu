using System.Text;
using Acordu.Application.Anexos;
using Acordu.Application.Clientes.Importacao;
using Acordu.Application.Common;
using Acordu.Application.UnitTests.Exemplos;
using Acordu.Domain.Acesso;
using Acordu.Domain.Entities;

namespace Acordu.Application.UnitTests.Clientes.Importacao;

/// <summary>Prévia de clientes no F21a: a situação que só a leitura do arquivo dá a cada linha.</summary>
public sealed class PreviaImportacaoClientesTests
{
    private static Task<PreviaImportacaoDto> PreverAsync(string texto, params string[] permissoes)
    {
        var bytes = Encoding.UTF8.GetBytes(texto);
        return new PreviaImportacaoClientes(new ContextoDoDono(Guid.NewGuid(), Guid.NewGuid(), permissoes))
            .PreverAsync([new ArquivoRecebido("carteira.csv", bytes.Length, () => new MemoryStream(bytes))]);
    }

    [Fact] // F21-10
    public async Task Prever_CamposAMaisENomeVazio_SoEssasLinhasComErro()
    {
        var previa = await PreverAsync("Nome;UF\r\nPadaria;SP\r\nOficina;SP;x\r\n ;SP\r\n;SP;x\r\n", Permissoes.ClienteGerenciar);

        previa.LinhasDoArquivo.Should().Be(4);
        previa.Novas.Should().Be(1);
        previa.ComErro.Should().Be(3);
        previa.Linhas.Select(l => (l.Numero, l.Nome, l.Situacao)).Should().Equal(
            (2, "Padaria", SituacaoDaLinha.Nova),
            (3, "Oficina", SituacaoDaLinha.ComErro),
            (4, null, SituacaoDaLinha.ComErro),
            (5, null, SituacaoDaLinha.ComErro));
        previa.Linhas.Select(l => string.Join("+", l.Erros.Select(e => e.Coluna ?? "linha"))).Should().Equal("", "linha", "Nome", "linha+Nome");
    }

    [Fact]
    public async Task Prever_NomeVazio_MesmaMensagemDoCadastro()
    {
        var doCadastro = FluentActions.Invoking(() => Cliente.Criar(Guid.NewGuid(), Guid.NewGuid(), " ", null, null))
            .Should().Throw<ArgumentException>().Which.Message;

        var erro = (await PreverAsync("Nome;UF\r\n;SP", Permissoes.ClienteGerenciar)).Linhas.Single().Erros.Single();

        doCadastro.Should().StartWith(erro.Mensagem);
    }

    [Fact] // F21-47: antes de olhar o arquivo, que aqui seria recusado
    public async Task Prever_SemClienteGerenciar_AcessoNegado() =>
        await FluentActions.Awaiting(() => PreverAsync("", Permissoes.ClienteVer)).Should().ThrowAsync<AcessoNegadoException>();
}
