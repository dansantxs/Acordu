using Acordu.Application.Recorrencias;

namespace Acordu.Application.UnitTests.Recorrencias;

/// <summary>F18, pergunta 2: o do cliente, senão o da recorrência, senão nenhum; sempre alguém da equipe.</summary>
public sealed class ResponsavelDaOcorrenciaTests
{
    private static readonly Guid DoCliente = Guid.NewGuid();
    private static readonly Guid DaRecorrencia = Guid.NewGuid();

    private static Func<Guid, bool> Equipe(params Guid[] membros) => membros.Contains;

    [Fact] // F18-34
    public void Escolher_ClienteComResponsavelDaEquipe_ODoCliente() =>
        ResponsavelDaOcorrencia.Escolher(DoCliente, DaRecorrencia, Equipe(DoCliente, DaRecorrencia)).Should().Be(DoCliente);

    [Fact] // F18-35
    public void Escolher_ClienteSemResponsavel_ODaRecorrencia() =>
        ResponsavelDaOcorrencia.Escolher(null, DaRecorrencia, Equipe(DaRecorrencia)).Should().Be(DaRecorrencia);

    [Fact] // F18-35
    public void Escolher_ResponsavelDoClienteForaDaEquipe_ODaRecorrencia() =>
        ResponsavelDaOcorrencia.Escolher(DoCliente, DaRecorrencia, Equipe(DaRecorrencia)).Should().Be(DaRecorrencia);

    [Fact] // F18-35
    public void Escolher_RecorrenciaSemResponsavel_Nenhum() =>
        ResponsavelDaOcorrencia.Escolher(null, null, Equipe()).Should().BeNull();

    [Fact] // F18-35
    public void Escolher_OsDoisForaDaEquipe_Nenhum() =>
        ResponsavelDaOcorrencia.Escolher(DoCliente, DaRecorrencia, Equipe()).Should().BeNull();
}
