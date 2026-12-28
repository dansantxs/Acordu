namespace Acordu.Application.Clientes.Importacao;

/// <summary>O que aconteceria com cada linha do arquivo, sem gravar nada (contrato §4.4).</summary>
/// <param name="LinhasDoArquivo">Linhas de dado, sem as em branco.</param>
/// <param name="ColunasIgnoradas">Títulos do arquivo que a importação não conhece, como vieram.</param>
public sealed record PreviaImportacaoDto(
    int LinhasDoArquivo,
    int Novas,
    int JaExistem,
    int ComErro,
    IReadOnlyList<string> ColunasIgnoradas,
    IReadOnlyList<LinhaDaPreviaDto> Linhas);

/// <param name="Numero">O da linha na planilha; o cabeçalho é a linha 1.</param>
/// <param name="Motivo">Por que a linha será pulada; só na <see cref="SituacaoDaLinha.JaExiste"/>.</param>
/// <param name="Erros">Só na <see cref="SituacaoDaLinha.ComErro"/>, todos de uma vez.</param>
/// <param name="ClienteExistente">O cadastrado que coincide; só na <see cref="SituacaoDaLinha.JaExiste"/>.</param>
public sealed record LinhaDaPreviaDto(
    int Numero,
    string? Nome,
    SituacaoDaLinha Situacao,
    string? Motivo,
    IReadOnlyList<ErroDaLinhaDto> Erros,
    ClienteExistenteDto? ClienteExistente);

/// <param name="Coluna">Título da coluna no modelo; nulo quando o erro é da linha inteira.</param>
public sealed record ErroDaLinhaDto(string? Coluna, string Mensagem);

/// <summary>O cliente da própria empresa com que a linha coincide.</summary>
public sealed record ClienteExistenteDto(Guid Id, string Nome, bool Ativo);

public enum SituacaoDaLinha
{
    Nova,
    JaExiste,
    ComErro,
}
