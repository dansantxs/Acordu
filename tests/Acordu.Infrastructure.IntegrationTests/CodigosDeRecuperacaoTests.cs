using Acordu.Infrastructure.Seguranca;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// Spec do F20, F20-43, F20-53 e F20-59 (F20e; design D9, ADR 0021, item 3): os códigos de recuperação (10, de 12 símbolos
/// sem caracteres ambíguos, só o hash do normalizado) e a leitura do campo do código. Sem banco.
/// </summary>
public sealed class CodigosDeRecuperacaoTests
{
    [Fact] // F20-43
    public void Gerar_Conta_DezCodigosDiferentesComOHashDoNormalizado()
    {
        var conta = Guid.NewGuid();

        var (registros, codigos) = CodigoRecuperacao.Gerar(conta, DateTimeOffset.UnixEpoch);

        codigos.Should().HaveCount(10).And.OnlyHaveUniqueItems()
            .And.OnlyContain(c => System.Text.RegularExpressions.Regex.IsMatch(c, "^[0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{4}$"));
        registros.Select(r => r.Hash).Should().Equal(codigos.Select(CodigosDeRecuperacao.Hash));
        registros.Should().OnlyContain(r => r.UsuarioId == conta && r.UsadoEm == null);
        registros.Select(r => r.Hash).Should().NotContain(codigos, "só o hash fica");
    }

    [Theory] // D9: maiúsculas, sem espaços nem hífens
    [InlineData("abcd-efgh-jkmn", "ABCDEFGHJKMN")]
    [InlineData(" ABCD EFGH JKMN ", "ABCDEFGHJKMN")]
    [InlineData("123 456", "123456")]
    [InlineData(null, "")]
    public void Normalizar_Digitado_SemEspacosNemHifensEmMaiusculas(string? digitado, string esperado)
    {
        CodigosDeRecuperacao.Normalizar(digitado).Should().Be(esperado);
    }

    [Fact]
    public void Hash_MesmoCodigoEscritoDeJeitosDiferentes_Igual()
    {
        CodigosDeRecuperacao.Hash("abcd-efgh-jkmn").Should().Be(CodigosDeRecuperacao.Hash("ABCDEFGHJKMN"));
    }

    [Theory] // D9 e F20-59: 6 dígitos → aplicativo; 12 símbolos do alfabeto → recuperação; vazio; o resto fora do formato
    [InlineData("123456", TipoDoCodigo.Aplicativo)]
    [InlineData("123 456", TipoDoCodigo.Aplicativo)]
    [InlineData("ABCD-EFGH-JKMN", TipoDoCodigo.Recuperacao)]
    [InlineData("0123456789ab", TipoDoCodigo.Recuperacao)]
    [InlineData("", TipoDoCodigo.Vazio)]
    [InlineData("   ", TipoDoCodigo.Vazio)]
    [InlineData(null, TipoDoCodigo.Vazio)]
    [InlineData("12a456", TipoDoCodigo.ForaDoFormato)]
    [InlineData("12345", TipoDoCodigo.ForaDoFormato)]
    [InlineData("1234567", TipoDoCodigo.ForaDoFormato)]
    [InlineData("ABCD-EFGH-IJKL", TipoDoCodigo.ForaDoFormato)]
    [InlineData("ABCD-EFGH-JKMNP", TipoDoCodigo.ForaDoFormato)]
    public void Classificar_Digitado_TipoDoCodigo(string? digitado, TipoDoCodigo esperado)
    {
        CodigosDeRecuperacao.Classificar(digitado).Should().Be(esperado);
    }
}
