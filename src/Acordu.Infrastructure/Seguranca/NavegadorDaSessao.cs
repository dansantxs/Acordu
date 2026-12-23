using System.Text.RegularExpressions;

namespace Acordu.Infrastructure.Seguranca;

/// <summary>
/// Navegador e sistema da sessão, tirados do <c>User-Agent</c> por uma tabela própria de padrões, em ordem (ADR 0020, item
/// 3; design do F20, D3): o primeiro que casa vale. Só o nome e a versão principal do navegador e o nome do sistema, com a
/// versão principal só no Android e no iOS (Windows e macOS mandam versões congeladas). O texto do <c>User-Agent</c> nunca
/// é guardado nem logado; o que não casa vira "Navegador desconhecido", com o sistema vazio.
/// </summary>
public static partial class NavegadorDaSessao
{
    public const string Desconhecido = "Navegador desconhecido";

    /// <summary>Máximo do <c>User-Agent</c> analisado: o resto é ignorado (o cabeçalho vem de quem chama).</summary>
    private const int TamanhoAnalisado = 512;

    /// <summary>Em ordem: Edge, Opera e Samsung Internet antes do Chrome (todos levam <c>Chrome/</c>), e o Chrome antes do Safari.</summary>
    private static readonly (string Nome, Regex Padrao)[] Navegadores =
    [
        ("Edge", EdgeRegex()),
        ("Opera", OperaRegex()),
        ("Samsung Internet", SamsungRegex()),
        ("Firefox", FirefoxRegex()),
        ("Chrome", ChromeRegex()),
        ("Safari", SafariRegex()),
    ];

    /// <summary>Navegador e sistema, cada um com no máximo <see cref="SessaoConta.TamanhoTexto"/> caracteres.</summary>
    public static (string Navegador, string Sistema) Analisar(string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent))
            return (Desconhecido, string.Empty);
        var texto = userAgent.Length > TamanhoAnalisado ? userAgent[..TamanhoAnalisado] : userAgent;

        var navegador = Desconhecido;
        foreach (var (nome, padrao) in Navegadores)
        {
            var achado = padrao.Match(texto);
            if (achado.Success)
            {
                navegador = $"{nome} {achado.Groups["versao"].Value}";
                break;
            }
        }

        return (navegador, navegador == Desconhecido ? string.Empty : Sistema(texto));
    }

    /// <summary>iPad e iPhone antes do macOS (levam "like Mac OS X"); Android e ChromeOS antes do Linux.</summary>
    private static string Sistema(string texto)
    {
        if (IPadRegex().Match(texto) is { Success: true } ipad)
            return "iPadOS " + ipad.Groups["versao"].Value;
        if (IPhoneRegex().Match(texto) is { Success: true } iphone)
            return "iOS " + iphone.Groups["versao"].Value;
        if (AndroidRegex().Match(texto) is { Success: true } android)
            return "Android " + android.Groups["versao"].Value;
        if (texto.Contains("Windows", StringComparison.Ordinal))
            return "Windows";
        if (texto.Contains("Macintosh", StringComparison.Ordinal) || texto.Contains("Mac OS X", StringComparison.Ordinal))
            return "macOS";
        if (texto.Contains("CrOS", StringComparison.Ordinal))
            return "ChromeOS";
        return texto.Contains("Linux", StringComparison.Ordinal) ? "Linux" : string.Empty;
    }

    [GeneratedRegex(@"\b(?:Edg|EdgA|EdgiOS)/(?<versao>\d{1,4})", RegexOptions.CultureInvariant, 100)]
    private static partial Regex EdgeRegex();

    [GeneratedRegex(@"\b(?:OPR|OPT)/(?<versao>\d{1,4})", RegexOptions.CultureInvariant, 100)]
    private static partial Regex OperaRegex();

    [GeneratedRegex(@"\bSamsungBrowser/(?<versao>\d{1,4})", RegexOptions.CultureInvariant, 100)]
    private static partial Regex SamsungRegex();

    [GeneratedRegex(@"\b(?:Firefox|FxiOS)/(?<versao>\d{1,4})", RegexOptions.CultureInvariant, 100)]
    private static partial Regex FirefoxRegex();

    [GeneratedRegex(@"\b(?:Chrome|CriOS)/(?<versao>\d{1,4})", RegexOptions.CultureInvariant, 100)]
    private static partial Regex ChromeRegex();

    [GeneratedRegex(@"\bVersion/(?<versao>\d{1,4})(?:\.\d+)*(?: Mobile/\w+)? Safari/", RegexOptions.CultureInvariant, 100)]
    private static partial Regex SafariRegex();

    [GeneratedRegex(@"\biPad\b.*?\bOS (?<versao>\d{1,3})_", RegexOptions.CultureInvariant, 100)]
    private static partial Regex IPadRegex();

    [GeneratedRegex(@"\b(?:iPhone|iPod)\b.*?\bOS (?<versao>\d{1,3})_", RegexOptions.CultureInvariant, 100)]
    private static partial Regex IPhoneRegex();

    [GeneratedRegex(@"\bAndroid (?<versao>\d{1,3})", RegexOptions.CultureInvariant, 100)]
    private static partial Regex AndroidRegex();
}
