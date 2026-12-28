using System.Text;
using System.Text.Unicode;
using Acordu.Application.Anexos;

namespace Acordu.Application.Common.Csv;

/// <summary>
/// Os bytes de um CSV recebido como texto (design do F21, D5 e §1.4): UTF-8 com ou sem BOM; se não for UTF-8 válido,
/// Windows-1252, em que o Excel em português costuma salvar. Quem decide se é CSV é o conteúdo, nunca o nome do arquivo.
/// </summary>
public static class DecodificadorCsv
{
    // Direto do provedor, sem Encoding.RegisterProvider: o registro valeria para o processo inteiro.
    private static readonly Encoding Windows1252 =
        CodePagesEncodingProvider.Instance.GetEncoding(1252)
        ?? throw new InvalidOperationException("O runtime não traz a codificação Windows-1252.");

    /// <summary>O texto sem o BOM, ou nulo se o conteúdo não é texto (planilha, imagem, PDF, UTF-16, binário).</summary>
    public static string? Ler(ReadOnlySpan<byte> conteudo)
    {
        if (TemAssinatura(conteudo))
            return null;
        if (conteudo.StartsWith(Encoding.UTF8.Preamble))
            conteudo = conteudo[Encoding.UTF8.Preamble.Length..];
        var texto = (Utf8.IsValid(conteudo) ? Encoding.UTF8 : Windows1252).GetString(conteudo);
        return texto.Any(NaoEDeTexto) ? null : texto;
    }

    /// <summary>
    /// Controle fora de tabulação e quebra de linha, ou U+FFFE: a marca de ordem do UTF-16 invertida, que não é caractere e é
    /// o único valor que chega até aqui e faz o <see cref="string.Normalize()"/> da <see cref="ChaveDeNome"/> lançar.
    /// </summary>
    private static bool NaoEDeTexto(char c) => c == '\uFFFE' || (char.IsControl(c) && c is not ('\t' or '\r' or '\n'));

    /// <summary>Formato binário conhecido. O nome fixo só tira a extensão da conta; o OLE cai na regra dos controles.</summary>
    private static bool TemAssinatura(ReadOnlySpan<byte> conteudo)
    {
        var inicio = conteudo[..Math.Min(conteudo.Length, TiposDeArquivo.BytesParaDetectar)];
        return TiposDeArquivo.Detectar(inicio, "arquivo.csv", conteudo.Length) is not (null or TiposDeArquivo.Csv);
    }
}
