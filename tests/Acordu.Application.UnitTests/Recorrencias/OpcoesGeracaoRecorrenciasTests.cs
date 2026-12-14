using Acordu.Application.Recorrencias;

namespace Acordu.Application.UnitTests.Recorrencias;

/// <summary>F18c (design D3): os números de produção dos tetos e a recusa de teto que não gera nada.</summary>
public sealed class OpcoesGeracaoRecorrenciasTests
{
    [Fact]
    public void Padrao_NumerosDoDesign_LoteDe100MilPorEmpresaECincoMilNoTick()
    {
        var padrao = OpcoesGeracaoRecorrencias.Padrao;

        (padrao.TarefasPorLote, padrao.TarefasPorEmpresa, padrao.TarefasPorExecucao).Should().Be((100, 1_000, 5_000));
    }

    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(1, 0, 1)]
    [InlineData(1, 1, -1)]
    public void Construtor_TetoZeroOuNegativo_LancaExcecao(int lote, int porEmpresa, int porExecucao)
    {
        var criar = () => new OpcoesGeracaoRecorrencias(lote, porEmpresa, porExecucao);

        criar.Should().Throw<ArgumentOutOfRangeException>();
    }
}
