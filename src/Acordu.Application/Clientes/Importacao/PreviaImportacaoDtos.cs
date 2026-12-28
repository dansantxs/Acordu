namespace Acordu.Application.Clientes.Importacao;

/// <summary>O que aconteceria com cada linha do arquivo, sem gravar nada (contrato §4.4).</summary>
/// <param name="LinhasDoArquivo">Linhas de dado, sem as em branco.</param>
/// <param name="ColunasIgnoradas">Títulos do arquivo que a importação não conhece, como vieram.</param>
public sealed record PreviaImportacaoDto(
    int LinhasDoArquivo, int Novas, int ComErro, IReadOnlyList<string> ColunasIgnoradas, IReadOnlyList<LinhaDaPreviaDto> Linhas);

/// <param name="Numero">O da linha na planilha; o cabeçalho é a linha 1.</param>
public sealed record LinhaDaPreviaDto(int Numero, string? Nome, SituacaoDaLinha Situacao, IReadOnlyList<ErroDaLinhaDto> Erros);

/// <param name="Coluna">Título da coluna no modelo; nulo quando o erro é da linha inteira.</param>
public sealed record ErroDaLinhaDto(string? Coluna, string Mensagem);

public enum SituacaoDaLinha
{
    Nova,
    ComErro,
}
