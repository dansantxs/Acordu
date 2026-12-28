namespace Acordu.Application.Clientes.Importacao;

/// <summary>O arquivo enviado, lido e aceito, antes da conferência das linhas.</summary>
/// <param name="Colunas">As colunas conhecidas que o arquivo traz, pelo título do esquema.</param>
/// <param name="Linhas">As linhas de dado, sem as em branco.</param>
public sealed record ArquivoImportado(
    IReadOnlyCollection<string> Colunas, IReadOnlyList<string> ColunasIgnoradas, IReadOnlyList<LinhaImportada> Linhas);
