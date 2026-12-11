using Acordu.Application.Entregas;
using Acordu.Domain.Enums;

namespace Acordu.Application.UnitTests.Entregas;

/// <summary>
/// Spec do F17, F17c (design D5; contrato §7): o campo <c>entregas</c> do envio da resposta, lido e conferido antes de
/// qualquer arquivo subir, com o erro sempre em <c>errors.entregas</c>.
/// </summary>
public sealed class EntregasNoEnvioTests
{
    [Fact]
    public void Ler_SemCampo_ListaVazia()
    {
        EntregasNoEnvio.Ler(null).Should().BeEmpty();
        EntregasNoEnvio.Ler([]).Should().BeEmpty();
    }

    [Fact]
    public void Ler_Posicoes_NaOrdemDoFormulario()
    {
        EntregasNoEnvio.Ler(["1", "0", "4"]).Should().Equal(1, 0, 4);
    }

    [Theory] // F17-09: valor que não é inteiro
    [InlineData("x")]
    [InlineData("1.0")]
    [InlineData("1,0")]
    [InlineData("-1")]
    [InlineData("+1")]
    [InlineData(" 1")]
    [InlineData("1 ")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("99999999999")]
    public void Ler_ValorQueNaoEInteiro_ErroNoCampoEntregas(string? valor)
    {
        var ler = () => EntregasNoEnvio.Ler(["0", valor]);

        ler.Should().Throw<ArgumentException>().Which.ParamName.Should().Be("entregas");
    }

    [Fact] // F17-01
    public void Validar_RespostaExternaComPosicoesDosArquivos_Aceita()
    {
        var validar = () => EntregasNoEnvio.Validar([1, 0], Visibilidade.Externa, arquivos: 2);

        validar.Should().NotThrow();
    }

    [Fact]
    public void Validar_SemEntregas_AceitaEmQualquerVisibilidade()
    {
        EntregasNoEnvio.Validar(null, Visibilidade.Interna, arquivos: 0);
        EntregasNoEnvio.Validar([], Visibilidade.Interna, arquivos: 2);
    }

    [Fact] // F17-08
    public void Validar_NotaInterna_ErroNoCampoEntregas()
    {
        var validar = () => EntregasNoEnvio.Validar([0], Visibilidade.Interna, arquivos: 1);

        validar.Should().Throw<ArgumentException>()
            .Where(e => e.ParamName == "entregas" && e.Message.StartsWith("Só a resposta ao cliente", StringComparison.Ordinal));
    }

    [Theory] // F17-09: repetida ou fora das posições enviadas
    [InlineData(new[] { 0, 0 }, 2)]
    [InlineData(new[] { 2 }, 2)]
    [InlineData(new[] { 0 }, 0)]
    [InlineData(new[] { -1 }, 2)]
    public void Validar_RepetidaOuForaDasPosicoes_ErroNoCampoEntregas(int[] posicoes, int arquivos)
    {
        var validar = () => EntregasNoEnvio.Validar(posicoes, Visibilidade.Externa, arquivos);

        validar.Should().Throw<ArgumentException>().Which.ParamName.Should().Be("entregas");
    }
}
