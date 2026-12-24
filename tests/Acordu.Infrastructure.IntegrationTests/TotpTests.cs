using System.Text;
using Acordu.Infrastructure.Seguranca;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// Spec do F20, F20-43 e F20-51 (F20e; design D7, ADR 0021, item 1): o TOTP próprio, conferido com os vetores do apêndice B
/// do RFC 6238 (SHA-1, os 6 últimos dígitos) e do apêndice D do RFC 4226, a janela de um passo de cada lado e o passo já
/// aceito. Sem banco.
/// </summary>
public sealed class TotpTests
{
    private static readonly byte[] SegredoDoRfc = Encoding.ASCII.GetBytes("12345678901234567890");

    [Theory] // RFC 4226, apêndice D: HOTP com o contador 0 a 9
    [InlineData(0, "755224")]
    [InlineData(1, "287082")]
    [InlineData(2, "359152")]
    [InlineData(3, "969429")]
    [InlineData(4, "338314")]
    [InlineData(5, "254676")]
    [InlineData(6, "287922")]
    [InlineData(7, "162583")]
    [InlineData(8, "399871")]
    [InlineData(9, "520489")]
    public void Codigo_VetoresDoRfc4226_IgualAoEsperado(long contador, string esperado)
    {
        Totp.Codigo(SegredoDoRfc, contador).Should().Be(esperado);
    }

    [Theory] // RFC 6238, apêndice B (SHA-1): os 8 dígitos do RFC, aqui com os 6 últimos
    [InlineData(59L, "287082")]
    [InlineData(1111111109L, "081804")]
    [InlineData(1111111111L, "050471")]
    [InlineData(1234567890L, "005924")]
    [InlineData(2000000000L, "279037")]
    [InlineData(20000000000L, "353130")]
    public void Codigo_VetoresDoRfc6238_IgualAoEsperado(long segundosUnix, string esperado)
    {
        var instante = DateTimeOffset.FromUnixTimeSeconds(segundosUnix);

        Totp.Codigo(SegredoDoRfc, Totp.Passo(instante)).Should().Be(esperado);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public void Conferir_PassoAtualOuVizinho_DevolveOPasso(int deslocamento)
    {
        var agora = DateTimeOffset.FromUnixTimeSeconds(1234567890);
        var passo = Totp.Passo(agora) + deslocamento;

        Totp.Conferir(SegredoDoRfc, Totp.Codigo(SegredoDoRfc, passo), agora, null).Should().Be(passo);
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(2)]
    public void Conferir_ForaDaJanela_Nulo(int deslocamento)
    {
        var agora = DateTimeOffset.FromUnixTimeSeconds(1234567890);

        Totp.Conferir(SegredoDoRfc, Totp.Codigo(SegredoDoRfc, Totp.Passo(agora) + deslocamento), agora, null).Should().BeNull();
    }

    [Fact] // F20-51: o código do passo já aceito não entra de novo
    public void Conferir_PassoJaAceito_Nulo()
    {
        var agora = DateTimeOffset.FromUnixTimeSeconds(1234567890);
        var passo = Totp.Passo(agora);

        Totp.Conferir(SegredoDoRfc, Totp.Codigo(SegredoDoRfc, passo), agora, passo).Should().BeNull();
        Totp.Conferir(SegredoDoRfc, Totp.Codigo(SegredoDoRfc, passo + 1), agora, passo).Should().Be(passo + 1, "um passo maior entra");
    }

    [Fact] // RFC 4648: o base32 da chave em texto e no QR
    public void Base32_SegredoDoRfc_TextoConhecidoEVolta()
    {
        Totp.Base32(SegredoDoRfc).Should().Be("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ");
        Totp.DeBase32("gezd gnbv gy3t qojq gezd gnbv gy3t qojq").Should().Equal(SegredoDoRfc);
        var novo = Totp.NovoSegredo();
        novo.Should().HaveCount(Totp.TamanhoSegredo);
        Totp.DeBase32(Totp.Base32(novo)).Should().Equal(novo);
    }

    [Fact] // D8: a URI do QR com o emissor do produto e o e-mail
    public void Uri_ChaveEEmail_EmissorAcorduEOsParametrosDoAplicativo()
    {
        Totp.Uri("GEZDGNBV", "ana+teste@exemplo.com").Should().Be(
            "otpauth://totp/Acordu:ana%2Bteste%40exemplo.com?secret=GEZDGNBV&issuer=Acordu&algorithm=SHA1&digits=6&period=30");
    }
}
