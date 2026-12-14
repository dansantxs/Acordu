using Acordu.Application.Contratos;
using Acordu.Application.Recorrencias;
using Acordu.Domain.Enums;

namespace Acordu.Application.UnitTests.Recorrencias;

/// <summary>
/// F18, pergunta 1 (design D4): entre os contratos do tipo vigentes na data, nenhum é avulso; o ATIVO antes do ENCERRADO, e
/// o de início mais recente; SUSPENSO nunca.
/// </summary>
public sealed class ContratoDaOcorrenciaTests
{
    private static ContratoDoTipo Contrato(StatusContrato status, int ano, int mes, int dia) =>
        new(Guid.NewGuid(), status, new DateOnly(ano, mes, dia));

    [Fact] // F18-47
    public void Escolher_UmAtivoVigente_EsseContrato()
    {
        var mensal = Contrato(StatusContrato.Ativo, 2030, 1, 1);

        ContratoDaOcorrencia.Escolher([mensal]).Should().Be(mensal.Id);
    }

    [Fact] // F18-48
    public void Escolher_NenhumDoTipoVigente_Avulso() =>
        ContratoDaOcorrencia.Escolher([]).Should().BeNull();

    [Fact] // F18-48
    public void Escolher_SoSuspenso_Avulso() =>
        ContratoDaOcorrencia.Escolher([Contrato(StatusContrato.Suspenso, 2030, 1, 1)]).Should().BeNull();

    [Fact] // F18-50
    public void Escolher_EncerradoEAtivoNaMesmaData_OAtivo()
    {
        var novo = Contrato(StatusContrato.Ativo, 2030, 12, 1);
        var antigo = Contrato(StatusContrato.Encerrado, 2030, 1, 1);

        ContratoDaOcorrencia.Escolher([antigo, novo]).Should().Be(novo.Id);
    }

    [Fact] // F18-50
    public void Escolher_AtivoComInicioAntesDoEncerrado_AindaOAtivo()
    {
        var ativo = Contrato(StatusContrato.Ativo, 2030, 1, 1);
        var encerrado = Contrato(StatusContrato.Encerrado, 2030, 6, 1);

        ContratoDaOcorrencia.Escolher([encerrado, ativo]).Should().Be(ativo.Id);
    }

    [Fact] // F18-50
    public void Escolher_DoisEncerrados_ODeInicioMaisRecente()
    {
        var velho = Contrato(StatusContrato.Encerrado, 2030, 1, 1);
        var recente = Contrato(StatusContrato.Encerrado, 2030, 11, 1);

        ContratoDaOcorrencia.Escolher([velho, recente]).Should().Be(recente.Id);
    }

    [Fact] // F18-48
    public void Escolher_SuspensoEEncerrado_OEncerrado()
    {
        var encerrado = Contrato(StatusContrato.Encerrado, 2030, 1, 1);

        ContratoDaOcorrencia.Escolher([Contrato(StatusContrato.Suspenso, 2030, 6, 1), encerrado]).Should().Be(encerrado.Id);
    }
}
