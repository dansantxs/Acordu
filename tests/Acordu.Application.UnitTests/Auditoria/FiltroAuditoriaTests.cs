using Acordu.Application.Auditoria;

namespace Acordu.Application.UnitTests.Auditoria;

/// <summary>Período do filtro da trilha (F19-64): o fim antes do início é recusado em <c>errors.ate</c>, antes de ler.</summary>
public sealed class FiltroAuditoriaTests
{
    [Fact] // F19-64
    public void Validar_AteAntesDeDe_ErroEmAteComOTextoDasOutrasRotas()
    {
        var acao = () => new FiltroAuditoria(new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 1), null, null, null).Validar();

        acao.Should().Throw<ArgumentException>()
            .Where(e => e.ParamName == "ate")
            .WithMessage("O fim do período não pode ser anterior ao início.*");
    }

    [Theory]
    [InlineData("2026-12-01", "2026-12-01")]
    [InlineData("2026-12-01", "2026-12-10")]
    [InlineData(null, "2026-12-10")]
    [InlineData("2026-12-10", null)]
    [InlineData(null, null)]
    public void Validar_PeriodoValidoOuAberto_Aceita(string? de, string? ate)
    {
        var acao = () => new FiltroAuditoria(
            de is null ? null : DateOnly.Parse(de, System.Globalization.CultureInfo.InvariantCulture),
            ate is null ? null : DateOnly.Parse(ate, System.Globalization.CultureInfo.InvariantCulture),
            null, null, null).Validar();

        acao.Should().NotThrow();
    }
}
