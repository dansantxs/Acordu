using System.Security.Cryptography;
using Acordu.Infrastructure.Seguranca;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// Spec do F20, F20-42 e F20-43 (F20e; design D6, ADR 0021, item 2): a cifra do segredo do aplicativo com AES-256-GCM, a
/// chave da configuração, a conta como dado associado e a rotação com a chave anterior. Sem banco.
/// </summary>
public sealed class CifraSegundoFatorTests
{
    private static readonly byte[] Chave = RandomNumberGenerator.GetBytes(CifraSegundoFator.TamanhoChave);
    private static readonly byte[] Outra = RandomNumberGenerator.GetBytes(CifraSegundoFator.TamanhoChave);

    [Fact]
    public void Decifrar_CifradoDaMesmaConta_DevolveOSegredoSemRegravar()
    {
        var cifra = new CifraSegundoFator(Chave);
        var conta = Guid.NewGuid();
        var segredo = Totp.NovoSegredo();

        var cifrado = cifra.Cifrar(segredo, conta);

        cifrado.Should().HaveCount(1 + 12 + 16 + segredo.Length);
        cifrado[0].Should().Be(SHA256.HashData(Chave)[0], "o primeiro byte é o id da chave");
        var (decifrado, comAnterior) = cifra.Decifrar(cifrado, conta);
        decifrado.Should().Equal(segredo);
        comAnterior.Should().BeFalse();
        cifra.Cifrar(segredo, conta).Should().NotEqual(cifrado, "um nonce novo a cada cifra");
    }

    [Fact] // a conta é o dado associado: o cifrado de uma conta não abre em outra
    public void Decifrar_CifradoDeOutraConta_Falha()
    {
        var cifra = new CifraSegundoFator(Chave);
        var cifrado = cifra.Cifrar(Totp.NovoSegredo(), Guid.NewGuid());

        var acao = () => cifra.Decifrar(cifrado, Guid.NewGuid());

        acao.Should().Throw<CryptographicException>();
    }

    [Fact] // D6: a anterior decifra e pede a regravação com a atual
    public void Decifrar_CifradoComAAnterior_DevolveOSegredoEPedeRegravar()
    {
        var conta = Guid.NewGuid();
        var segredo = Totp.NovoSegredo();
        var antiga = new CifraSegundoFator(Outra).Cifrar(segredo, conta);

        var (decifrado, comAnterior) = new CifraSegundoFator(Chave, Outra).Decifrar(antiga, conta);
        decifrado.Should().Equal(segredo);
        comAnterior.Should().BeTrue("regravar com a atual");
        var semAnterior = () => new CifraSegundoFator(Chave).Decifrar(antiga, conta);
        semAnterior.Should().Throw<CryptographicException>("sem a anterior, ninguém abre o cifrado antigo");
    }

    [Theory] // design §1.2, "Configuração": valor ausente ou inválido impede a subida
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("isto não é base64", null)]
    [InlineData("MTIzNDU2Nzg5MDEyMzQ1Njc4OTAx", null)]
    [InlineData("cPuimGTCHyUwujcvviFr049e4XkB5PIXx+vlRCEuSqc=", "curta")]
    public void DaConfiguracao_ChaveAusenteOuInvalida_Falha(string? chave, string? anterior)
    {
        var acao = () => CifraSegundoFator.DaConfiguracao(chave, anterior);

        acao.Should().Throw<InvalidOperationException>().WithMessage("*Conta__ChaveSegundoFator*");
    }

    [Fact]
    public void DaConfiguracao_ChaveEAnteriorValidas_Cifra()
    {
        var cifra = CifraSegundoFator.DaConfiguracao(Convert.ToBase64String(Chave), Convert.ToBase64String(Outra));
        var conta = Guid.NewGuid();

        cifra.Decifrar(cifra.Cifrar([1, 2, 3], conta), conta).Segredo.Should().Equal(1, 2, 3);
    }
}
