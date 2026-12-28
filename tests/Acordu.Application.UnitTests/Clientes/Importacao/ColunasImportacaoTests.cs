using System.Text;
using Acordu.Application.Clientes;
using Acordu.Application.Clientes.Importacao;

namespace Acordu.Application.UnitTests.Clientes.Importacao;

/// <summary>As colunas dos dois arquivos (spec do F21 §2) e os modelos (F21-01).</summary>
public sealed class ColunasImportacaoTests
{
    private const string CabecalhoClientes =
        "Nome;Razão social;Documento;Inscrição estadual;E-mail;Telefone;CEP;Logradouro;Número;Complemento;Bairro;Cidade;UF;"
        + "Observações;Responsável;Etiquetas\r\n";

    private const string CabecalhoContatos = "Documento do cliente;Cliente;Nome do contato;E-mail;Telefone;Cargo\r\n";

    [Fact] // F21-01
    public void Modelo_ClientesEContatos_SoOCabecalhoEmUtf8ComBom()
    {
        var clientes = ColunasImportacao.Clientes.Modelo();
        var contatos = ColunasImportacao.Contatos.Modelo();

        clientes.Nome.Should().Be("modelo-clientes.csv");
        clientes.Conteudo.Should().Equal([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(CabecalhoClientes)]);
        contatos.Nome.Should().Be("modelo-contatos.csv");
        contatos.Conteudo.Should().Equal([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(CabecalhoContatos)]);
    }

    [Fact] // spec §2: a coluna que também sai na exportação tem o mesmo cabeçalho
    public void Reconhecer_CabecalhosDaExportacaoDeClientes_TodosMenosInativo()
    {
        var exportados = CsvClientes.Catalogo.Colunas.SelectMany(c => c.Cabecalhos).ToList();

        exportados.Where(c => ColunasImportacao.Clientes.Reconhecer(c) != c).Should().Equal("Inativo");
    }

    [Theory]
    [InlineData("razao social", "Razão social")]
    [InlineData(" INSCRIÇÃO  ESTADUAL ", "Inscrição estadual")]
    [InlineData("Exemplo", "Exemplo")]
    [InlineData("Linha", "Linha")]
    [InlineData("erros", "Erros")]
    [InlineData("Apelido", null)]
    [InlineData("", null)]
    public void Reconhecer_Titulo_AMenosDeMaiusculasAcentosEEspacos(string titulo, string? esperada) =>
        ColunasImportacao.Clientes.Reconhecer(titulo).Should().Be(esperada);

    [Fact] // "Exemplo" só existe no arquivo de clientes
    public void Reconhecer_ExemploNoArquivoDeContatos_Desconhecida()
    {
        ColunasImportacao.Contatos.Reconhecer("Exemplo").Should().BeNull();
        ColunasImportacao.Contatos.Reconhecer("Linha").Should().Be("Linha");
    }
}
