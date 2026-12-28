namespace Acordu.Application.Clientes.Importacao;

/// <summary>
/// As colunas dos dois arquivos da importação (spec do F21 §2; design do F21, §1.4), fonte única do modelo e da leitura. As
/// que também saem na exportação de Clientes têm o cabeçalho dela (<see cref="CsvClientes"/>).
/// </summary>
public static class ColunasImportacao
{
    public const string Nome = "Nome";

    /// <summary>As duas colunas que o CSV das linhas recusadas acrescenta: aceitas no reenvio e ignoradas sem aviso (F21-45).</summary>
    private static readonly string[] DasRecusadas = ["Linha", "Erros"];

    /// <summary>
    /// "Exemplo" vem da exportação: é conhecida, para não sair entre as ignoradas, mas não está no modelo (F21-77). "Inativo"
    /// fica de fora de propósito e sai entre as ignoradas (F21-28).
    /// </summary>
    public static EsquemaImportacao Clientes { get; } = new(
        "modelo-clientes.csv",
        [
            Nome, "Razão social", "Documento", "Inscrição estadual", "E-mail", "Telefone", "CEP", "Logradouro", "Número",
            "Complemento", "Bairro", "Cidade", "UF", "Observações", "Responsável", "Etiquetas",
        ],
        ["Exemplo", .. DasRecusadas],
        [[Nome]]);

    public static EsquemaImportacao Contatos { get; } = new(
        "modelo-contatos.csv",
        ["Documento do cliente", "Cliente", "Nome do contato", "E-mail", "Telefone", "Cargo"],
        DasRecusadas,
        [["Documento do cliente", "Cliente"], ["Nome do contato"], ["E-mail"]]);
}
