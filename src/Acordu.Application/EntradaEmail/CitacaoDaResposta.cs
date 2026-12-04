using System.Text;
using System.Text.RegularExpressions;
using Acordu.Application.Notificacoes.Canais;

namespace Acordu.Application.EntradaEmail;

/// <summary>
/// O texto novo da resposta a um aviso (design do F15, D13; F15-35, F15-36, F15-46; pergunta 7), em função pura: sai a
/// citação do e-mail anterior e fica a assinatura. O corte é na primeira linha, de cima para baixo, que casar com uma
/// destas regras:
/// <list type="bullet">
/// <item>a linha marcadora dos avisos (<see cref="CanalEmail.LinhaMarcadora"/>, F15-57), procurada sem diferenciar
/// espaços, maiúsculas e travessão/hífen, mesmo citada com <c>&gt;</c> (F15-46);</item>
/// <item>a linha de atribuição "Em … escreveu:" ou "On … wrote:", com ao menos um algarismo (a data), inteira numa linha
/// ou quebrada em duas;</item>
/// <item>o separador "-----Mensagem original-----" ou "-----Original Message-----";</item>
/// <item>o bloco de cabeçalho "De:"/"From:" seguido, em até quatro linhas, de "Enviado:"/"Sent:".</item>
/// </list>
/// Depois do corte, saem as linhas começadas por <c>&gt;</c> que sobram no fim (e as vazias entre elas) e a linha só de
/// sublinhados ou hífens (cinco ou mais) que o Outlook põe antes do cabeçalho; o "--" da assinatura fica. O texto original
/// não é guardado (spec §3). Nada daqui vai ao log (convenções §5).
/// </summary>
public static partial class CitacaoDaResposta
{
    /// <summary>Quantas linhas, depois do "De:"/"From:", o "Enviado:"/"Sent:" pode estar.</summary>
    private const int LinhasDoCabecalho = 4;

    private static readonly string Marcadora = Normalizar(CanalEmail.LinhaMarcadora);

    /// <summary>
    /// O texto acima da citação, sem as quebras do fim; nulo sem texto. Sem citação reconhecida, o texto inteiro (a
    /// assinatura fica: não há marca confiável dela).
    /// </summary>
    public static string? TextoNovo(string? texto)
    {
        if (texto is null)
            return null;
        var linhas = texto.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var fim = SemCitadasNoFim(linhas, PrimeiraCitacao(linhas) ?? linhas.Length);
        return string.Join('\n', linhas, 0, fim).TrimEnd();
    }

    /// <summary>A linha marcadora, mesmo citada (<c>&gt; — Escreva …</c>) ou com hífens no lugar dos travessões.</summary>
    public static bool EhMarcadora(string linha)
    {
        ArgumentNullException.ThrowIfNull(linha);
        return Normalizar(SemMarcasDeCitacao(linha)) == Marcadora;
    }

    private static int? PrimeiraCitacao(string[] linhas)
    {
        for (var i = 0; i < linhas.Length; i++)
        {
            var linha = linhas[i];
            if (EhMarcadora(linha) || Separador().IsMatch(linha) || Atribuicao().IsMatch(linha))
                return i;
            if (InicioDeAtribuicao().IsMatch(linha) && i + 1 < linhas.Length && FimDeAtribuicao().IsMatch(linhas[i + 1]))
                return i;
            if (CabecalhoDe().IsMatch(linha) && TemEnviadoAbaixo(linhas, i))
                return i;
        }

        return null;
    }

    private static bool TemEnviadoAbaixo(string[] linhas, int de)
    {
        for (var j = de + 1; j < linhas.Length && j <= de + LinhasDoCabecalho; j++)
        {
            if (CabecalhoEnviado().IsMatch(linhas[j]))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Recua o fim sobre as linhas citadas (<c>&gt;</c>), as de separação e as vazias do fim; sem elas, nada muda além das
    /// vazias.
    /// </summary>
    private static int SemCitadasNoFim(string[] linhas, int fim)
    {
        var corte = fim;
        while (corte > 0 && (string.IsNullOrWhiteSpace(linhas[corte - 1])
            || linhas[corte - 1].TrimStart().StartsWith('>')
            || LinhaDeSeparacao().IsMatch(linhas[corte - 1])))
        {
            corte--;
        }

        return corte;
    }

    private static string SemMarcasDeCitacao(string linha) => linha.TrimStart().TrimStart('>', ' ', '\t');

    /// <summary>Sem espaços nem traços (travessão, meia-risca, hífen), em minúsculas.</summary>
    private static string Normalizar(string linha)
    {
        var texto = new StringBuilder(linha.Length);
        foreach (var c in linha)
        {
            if (!char.IsWhiteSpace(c) && char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.DashPunctuation)
                texto.Append(char.ToLowerInvariant(c));
        }

        return texto.ToString();
    }

    [GeneratedRegex(@"^\s*(?:em|on)\s.*\d.*\b(?:escreveu|wrote)\s*:\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Atribuicao();

    [GeneratedRegex(@"^\s*(?:em|on)\s.*\d", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex InicioDeAtribuicao();

    [GeneratedRegex(@"\b(?:escreveu|wrote)\s*:\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FimDeAtribuicao();

    [GeneratedRegex(@"^\s*-{2,}\s*(?:mensagem\s+original|original\s+message)\s*-{2,}\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Separador();

    [GeneratedRegex(@"^\s*(?:_{5,}|-{5,})\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex LinhaDeSeparacao();

    [GeneratedRegex(@"^\s*\*?(?:de|from)\s*:\s*\*?\s*\S", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CabecalhoDe();

    [GeneratedRegex(@"^\s*\*?(?:enviad[oa](?:\s+em)?|sent)\s*:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CabecalhoEnviado();
}
