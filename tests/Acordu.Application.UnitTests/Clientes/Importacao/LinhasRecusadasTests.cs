using System.Text;
using Acordu.Application.Anexos;
using Acordu.Application.Clientes.Importacao;
using Acordu.Application.UnitTests.Exemplos;
using Acordu.Domain.Acesso;

namespace Acordu.Application.UnitTests.Clientes.Importacao;

/// <summary>O CSV das linhas recusadas (design do F21, D9 e §1.4), pela prévia.</summary>
public sealed class LinhasRecusadasTests
{
    private const string DoModelo =
        "Nome;Razão social;Documento;Inscrição estadual;E-mail;Telefone;CEP;Logradouro;Número;Complemento;Bairro;Cidade;UF;Observações;Responsável;Etiquetas";

    private static async Task<PreviaImportacaoDto> PreverAsync(byte[] arquivo) =>
        await new PreviaImportacaoClientes(
                new ContextoDoDono(Guid.NewGuid(), Guid.NewGuid(), Permissoes.ClienteGerenciar), new EmpresaFalsa())
            .PreverAsync([new ArquivoRecebido("carteira.csv", arquivo.Length, () => new MemoryStream(arquivo))]);

    private static async Task<string[]> RecusadasAsync(string texto)
    {
        var arquivo = (await PreverAsync(Encoding.UTF8.GetBytes(texto))).ArquivoRecusadas!;
        arquivo.Should().StartWith(Encoding.UTF8.GetPreamble());
        return Encoding.UTF8.GetString(arquivo.AsSpan(3)).Split("\r\n");
    }

    [Fact] // F21-44: ordem do modelo, valores como enviados, sem a coluna desconhecida e sem as linhas aceitas
    public async Task Escrever_OutraOrdemEColunaIgnorada_FormatoDoModeloComLinhaEErros()
    {
        var linhas = await RecusadasAsync("Apelido;documento;NOME;UF\r\nx;;Padaria;\r\ny;1.2;  Bar  ;XX\r\n");

        linhas.Should().HaveCount(3).And.EndWith("");
        linhas[0].Should().Be(DoModelo + ";Linha;Erros");
        linhas[1].Should().StartWith("  Bar  ;;1.2;;;;;;;;;;XX;;;;3;Documento: ").And.Contain(" UF: UF inválida.");
    }

    [Theory] // F21-44, F21-77
    [InlineData("Sim")]
    [InlineData("talvez")]
    public async Task Escrever_ArquivoComExemplo_ColunaVemJunto(string exemplo)
    {
        var linhas = await RecusadasAsync($"Nome;Exemplo\r\nPadaria;{exemplo}\r\nBar;Não");

        linhas[0].Should().Be(DoModelo + ";Exemplo;Linha;Erros");
        linhas[1].Should().StartWith($"Padaria;;;;;;;;;;;;;;;;{exemplo};2;Exemplo: ");
    }

    [Fact] // F21-54, F21-55
    public async Task Escrever_InicioDeFormula_ApostrofoUmaVezSo()
    {
        var linhas = await RecusadasAsync("Nome;Telefone;Observações;UF\r\n'=A;+55 11;\"-1; \"\"x\"\"\";@x");

        linhas[1].Should().StartWith("'=A;;;;;'+55 11;;;;;;;'@x;\"'-1; \"\"x\"\"\";;;2;");
    }

    [Fact] // F21-45, F21-10: a linha reenviada sem correção não passa a ser aceita
    public async Task Escrever_Reenviado_MesmosErrosAteCorrigir()
    {
        const string enviado = "Nome;Telefone;UF;Exemplo\r\nPadaria;1;;;a mais\r\n;1;;\r\nBar;;XX;\r\nExemplo;;;Sim\r\nBar 2;;;\r\nBAR 2;;;\r\n";
        var primeira = await PreverAsync(Encoding.UTF8.GetBytes(enviado));

        var segunda = await PreverAsync(primeira.ArquivoRecusadas!);

        segunda.ColunasIgnoradas.Should().BeEmpty();
        segunda.Linhas.Select(l => l.Nome).Should().Equal("Padaria", null, "Bar", "Exemplo", "BAR 2");
        segunda.Linhas.Select(l => l.Situacao).Should().Equal(
            [.. Enumerable.Repeat(SituacaoDaLinha.ComErro, 4), SituacaoDaLinha.Nova], "a repetida ficou sozinha no arquivo novo");
        segunda.Linhas[0].Erros.Should().BeEquivalentTo(primeira.Linhas[0].Erros);
    }

    [Fact] // F21-45
    public async Task Escrever_CorrigidoEReenviadoComAsDuasColunas_LinhaNova()
    {
        var recusadas = (await PreverAsync(Encoding.UTF8.GetBytes("Nome;UF;CEP;Logradouro;Cidade\r\nBar;XX;01001000;Rua A;SP"))).ArquivoRecusadas!;

        var corrigido = await PreverAsync(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(recusadas).Replace(";XX;", ";SP;", StringComparison.Ordinal)));

        corrigido.Linhas.Should().ContainSingle().Which.Situacao.Should().Be(SituacaoDaLinha.Nova);
        corrigido.ColunasIgnoradas.Should().BeEmpty();
    }
}
