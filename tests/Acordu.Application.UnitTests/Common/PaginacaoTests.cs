using Acordu.Application.Common;

namespace Acordu.Application.UnitTests.Common;

/// <summary>Paginação das listas (contrato §1) e a leitura da exportação (design do F19, D4), que passa do teto de 200 sem contar.</summary>
public sealed class PaginacaoTests
{
    [Theory]
    [InlineData(null, null, 1, 50)]
    [InlineData(0, -1, 1, 50)]
    [InlineData(3, 500, 3, 200)]
    public void Construir_ValoresDaRota_Normalizados(int? pagina, int? tamanho, int esperadaPagina, int esperadoTamanho)
    {
        var paginacao = new Paginacao(pagina, tamanho);

        paginacao.Pagina.Should().Be(esperadaPagina);
        paginacao.TamanhoPagina.Should().Be(esperadoTamanho);
        paginacao.SemTotal.Should().BeFalse();
    }

    [Fact]
    public void Exportacao_DezMilEUma_PrimeiraPaginaSemTetoESemTotal()
    {
        var paginacao = Paginacao.Exportacao(10_001);

        paginacao.Pagina.Should().Be(1);
        paginacao.Pular.Should().Be(0);
        paginacao.TamanhoPagina.Should().Be(10_001);
        paginacao.SemTotal.Should().BeTrue();
    }
}
