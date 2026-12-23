using Acordu.Infrastructure.Seguranca;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// Spec do F20, F20-25 e F20-26 (F20a; design D3, ADR 0020, item 3): o navegador e o sistema da sessão, tirados do
/// <c>User-Agent</c> pela tabela própria de padrões. Sem banco.
/// </summary>
public sealed class NavegadorDaSessaoTests
{
    public static TheoryData<string, string, string> Conhecidos => new()
    {
        {
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36",
            "Chrome 131", "Windows"
        },
        {
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36 Edg/131.0.2903.86",
            "Edge 131", "Windows"
        },
        {
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36 OPR/115.0.0.0",
            "Opera 115", "Windows"
        },
        {
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:133.0) Gecko/20100101 Firefox/133.0",
            "Firefox 133", "Windows"
        },
        {
            "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.1 Safari/605.1.15",
            "Safari 18", "macOS"
        },
        {
            "Mozilla/5.0 (Macintosh; Intel Mac OS X 10.15; rv:133.0) Gecko/20100101 Firefox/133.0",
            "Firefox 133", "macOS"
        },
        {
            "Mozilla/5.0 (iPhone; CPU iPhone OS 17_4 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.4 Mobile/15E148 Safari/604.1",
            "Safari 17", "iOS 17"
        },
        {
            "Mozilla/5.0 (iPhone; CPU iPhone OS 18_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) CriOS/131.0.6778.73 Mobile/15E148 Safari/604.1",
            "Chrome 131", "iOS 18"
        },
        {
            "Mozilla/5.0 (iPhone; CPU iPhone OS 18_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) FxiOS/133.0 Mobile/15E148 Safari/605.1.15",
            "Firefox 133", "iOS 18"
        },
        {
            "Mozilla/5.0 (iPad; CPU OS 16_7 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/16.6 Mobile/15E148 Safari/604.1",
            "Safari 16", "iPadOS 16"
        },
        {
            "Mozilla/5.0 (Linux; Android 14; SM-S918B) AppleWebKit/537.36 (KHTML, like Gecko) SamsungBrowser/26.0 Chrome/122.0.0.0 Mobile Safari/537.36",
            "Samsung Internet 26", "Android 14"
        },
        {
            "Mozilla/5.0 (Linux; Android 13; Pixel 7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36",
            "Chrome 131", "Android 13"
        },
        {
            "Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36 EdgA/131.0.0.0",
            "Edge 131", "Android 14"
        },
        {
            "Mozilla/5.0 (X11; CrOS x86_64 14541.0.0) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36",
            "Chrome 131", "ChromeOS"
        },
        {
            "Mozilla/5.0 (X11; Linux x86_64; rv:133.0) Gecko/20100101 Firefox/133.0",
            "Firefox 133", "Linux"
        },
        {
            "Mozilla/5.0 (X11; Ubuntu; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36",
            "Chrome 131", "Linux"
        },
    };

    [Theory]
    [MemberData(nameof(Conhecidos))]
    public void Analisar_UserAgentConhecido_NomeEVersaoPrincipalESistema(string userAgent, string navegador, string sistema) =>
        NavegadorDaSessao.Analisar(userAgent).Should().Be((navegador, sistema));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("curl/8.5.0")]
    [InlineData("Mozilla/5.0 (compatible; Googlebot/2.1; +http://www.google.com/bot.html)")]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64)")]
    public void Analisar_UserAgentDesconhecidoOuAusente_NavegadorDesconhecidoESistemaVazio(string? userAgent) =>
        NavegadorDaSessao.Analisar(userAgent).Should().Be((NavegadorDaSessao.Desconhecido, string.Empty));

    [Fact]
    public void Analisar_UserAgentEnorme_CadaCampoCabeNaColuna()
    {
        var enorme = "Mozilla/5.0 (Windows NT 10.0) " + new string('x', 10_000) + " Firefox/133.0";

        var (navegador, sistema) = NavegadorDaSessao.Analisar(enorme);

        navegador.Length.Should().BeLessThanOrEqualTo(SessaoConta.TamanhoTexto);
        sistema.Length.Should().BeLessThanOrEqualTo(SessaoConta.TamanhoTexto);
        navegador.Should().Be(NavegadorDaSessao.Desconhecido, "só o começo do cabeçalho é analisado");
    }

    [Fact]
    public void Analisar_VersaoDoNavegador_SoAPrincipalSemOTextoDoCabecalho()
    {
        var (navegador, sistema) = NavegadorDaSessao.Analisar(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.6778.86 Safari/537.36");

        navegador.Should().Be("Chrome 131");
        sistema.Should().Be("Windows", "a versão do Windows no cabeçalho vem congelada e não é mostrada");
    }
}
