namespace Acordu.Application.Clientes.Importacao;

/// <summary>
/// As colunas dos dois arquivos da importação (spec do F21 §2; design do F21, §1.4), fonte única do modelo e da leitura. As
/// que também saem na exportação de Clientes têm o cabeçalho dela (<see cref="CsvClientes"/>).
/// </summary>
public static class ColunasImportacao
{
    public const string Nome = "Nome";
    public const string RazaoSocial = "Razão social";
    public const string Documento = "Documento";
    public const string InscricaoEstadual = "Inscrição estadual";
    public const string Email = "E-mail";
    public const string Telefone = "Telefone";
    public const string Cep = "CEP";
    public const string Logradouro = "Logradouro";
    public const string Numero = "Número";
    public const string Complemento = "Complemento";
    public const string Bairro = "Bairro";
    public const string Cidade = "Cidade";
    public const string Uf = "UF";
    public const string Observacoes = "Observações";
    public const string Responsavel = "Responsável";
    public const string Etiquetas = "Etiquetas";

    public const string DocumentoDoCliente = "Documento do cliente";
    public const string Cliente = "Cliente";
    public const string NomeDoContato = "Nome do contato";
    public const string Cargo = "Cargo";

    /// <summary>Só na leitura do arquivo de clientes: vem da exportação e não está no modelo (F21-77).</summary>
    public const string Exemplo = "Exemplo";

    /// <summary>
    /// As duas colunas que o CSV das linhas recusadas acrescenta (<see cref="LinhasRecusadas"/>): aceitas no reenvio e
    /// ignoradas sem aviso (F21-45).
    /// </summary>
    public const string Linha = "Linha";

    public const string Erros = "Erros";

    private static readonly string[] DasRecusadas = [Linha, Erros];

    /// <summary>
    /// "Exemplo" vem da exportação: é conhecida, para não sair entre as ignoradas, mas não está no modelo (F21-77). "Inativo"
    /// fica de fora de propósito e sai entre as ignoradas (F21-28).
    /// </summary>
    public static EsquemaImportacao Clientes { get; } = new(
        "modelo-clientes.csv",
        [
            Nome, RazaoSocial, Documento, InscricaoEstadual, Email, Telefone, Cep, Logradouro, Numero, Complemento, Bairro, Cidade,
            Uf, Observacoes, Responsavel, Etiquetas,
        ],
        [Exemplo, .. DasRecusadas],
        [[Nome]]);

    public static EsquemaImportacao Contatos { get; } = new(
        "modelo-contatos.csv",
        [DocumentoDoCliente, Cliente, NomeDoContato, Email, Telefone, Cargo],
        DasRecusadas,
        [[DocumentoDoCliente, Cliente], [NomeDoContato], [Email]]);
}
