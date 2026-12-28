namespace Acordu.Application.Clientes.Importacao;

/// <summary>O arquivo enviado, lido e aceito, antes da conferência das linhas.</summary>
/// <param name="Linhas">As linhas de dado, sem as em branco.</param>
public sealed record ArquivoImportado(IReadOnlyList<string> ColunasIgnoradas, IReadOnlyList<LinhaImportada> Linhas);
