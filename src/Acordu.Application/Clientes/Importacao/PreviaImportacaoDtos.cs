namespace Acordu.Application.Clientes.Importacao;

/// <summary>O que aconteceria com cada linha do arquivo, sem gravar nada (contrato §4.4).</summary>
/// <param name="LinhasDoArquivo">Linhas de dado, sem as em branco.</param>
/// <param name="ColunasIgnoradas">Títulos do arquivo que a importação não conhece, como vieram.</param>
/// <param name="ArquivoRecusadas">O CSV das linhas com erro (F21-44), em base64 no JSON; nulo sem nenhuma.</param>
public sealed record PreviaImportacaoDto(
    int LinhasDoArquivo,
    int Novas,
    int JaExistem,
    int ComErro,
    IReadOnlyList<string> ColunasIgnoradas,
    IReadOnlyList<LinhaDaPreviaDto> Linhas,
    byte[]? ArquivoRecusadas);

/// <summary>Como a <see cref="PreviaImportacaoDto"/>, para o arquivo de contatos (contrato §4.4).</summary>
public sealed record PreviaImportacaoContatosDto(
    int LinhasDoArquivo,
    int Novas,
    int JaExistem,
    int ComErro,
    IReadOnlyList<string> ColunasIgnoradas,
    IReadOnlyList<LinhaDaPreviaDeContatosDto> Linhas,
    byte[]? ArquivoRecusadas);

/// <summary>O que a confirmação fez com cada linha do arquivo (contrato §4.4).</summary>
/// <param name="Puladas">Linhas de quem já existe.</param>
/// <param name="Recusadas">Linhas com erro.</param>
/// <param name="ArquivoRecusadas">Como na prévia.</param>
public sealed record ResultadoImportacaoDto(
    int Gravadas,
    int Puladas,
    int Recusadas,
    IReadOnlyList<LinhaDaPreviaDto> Linhas,
    byte[]? ArquivoRecusadas);

/// <summary>Como o <see cref="ResultadoImportacaoDto"/>, para o arquivo de contatos (contrato §4.4).</summary>
public sealed record ResultadoImportacaoContatosDto(
    int Gravadas,
    int Puladas,
    int Recusadas,
    IReadOnlyList<LinhaDaPreviaDeContatosDto> Linhas,
    byte[]? ArquivoRecusadas);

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

/// <param name="Nome">O do contato, como veio na linha.</param>
/// <param name="Cliente">
/// O nome do cliente cadastrado a que a linha se liga, e não o que veio nela (F21-29); nulo se ela não identifica um só ou tem
/// campos a mais.
/// </param>
/// <param name="Motivo">Por que a linha será pulada; só na <see cref="SituacaoDaLinha.JaExiste"/>.</param>
/// <param name="Erros">Só na <see cref="SituacaoDaLinha.ComErro"/>, todos de uma vez.</param>
public sealed record LinhaDaPreviaDeContatosDto(
    int Numero,
    string? Nome,
    string? Cliente,
    SituacaoDaLinha Situacao,
    string? Motivo,
    IReadOnlyList<ErroDaLinhaDto> Erros);

/// <param name="Coluna">Título da coluna no modelo; nulo quando o erro é da linha inteira.</param>
public sealed record ErroDaLinhaDto(string? Coluna, string Mensagem);

/// <summary>O cliente da própria empresa com que a linha coincide.</summary>
public sealed record ClienteExistenteDto(Guid Id, string Nome, bool Ativo);

public enum SituacaoDaLinha
{
    /// <summary>Só na prévia: a linha seria gravada.</summary>
    Nova,

    /// <summary>Só na confirmação: a linha foi gravada.</summary>
    Gravada,
    JaExiste,
    ComErro,
}
