using Acordu.Application.Common.Csv;
using Acordu.Application.Contratos;
using Acordu.Domain.Enums;

namespace Acordu.Application.UnitTests.Contratos;

/// <summary>Colunas da lista de contratos no CSV (design do F19, §1.2): vigência em datas, franquia em minutos e hh:mm (F19-31).</summary>
public sealed class CsvContratosTests
{
    private static readonly ContextoCsv Contexto = new(TimeZoneInfo.Utc);

    private static string Linha(TipoContrato tipo, int? franquia, DateOnly? fim) =>
        CsvContratos.Catalogo.Escrever(
                CsvContratos.Catalogo.Colunas,
                [new ContratoResumoDto(Guid.NewGuid(), Guid.NewGuid(), "Padaria Bom Grão", tipo, new DateOnly(2026, 9, 1), fim, franquia, StatusContrato.Suspenso)],
                Contexto)
            .ToString().Split("\r\n")[1];

    [Fact] // F19-28 (catálogo)
    public void Catalogo_TodasAsColunas_CabecalhosDoDesignSemRepetir()
    {
        CsvContratos.Catalogo.Ids.Should().Equal("cliente", "tipo", "vigencia", "horas", "situacao");
        CsvContratos.Catalogo.Fixa.Should().Be("cliente");
        var cabecalhos = CsvContratos.Catalogo.Colunas.SelectMany(c => c.Cabecalhos).ToList();
        cabecalhos.Should().Equal(
            "Cliente", "Tipo", "Início da vigência", "Fim da vigência", "Horas (min)", "Horas (hh:mm)", "Horas por mês", "Situação");
        cabecalhos.Should().OnlyHaveUniqueItems();
    }

    [Theory] // F19-31
    [InlineData(TipoContrato.MensalFixo, 600, "Padaria Bom Grão;Mensal fixo;01/09/2026;31/12/2026;600;10:00;Sim;Suspenso")]
    [InlineData(TipoContrato.BancoHoras, 1290, "Padaria Bom Grão;Banco de horas;01/09/2026;31/12/2026;1290;21:30;Não;Suspenso")]
    [InlineData(TipoContrato.Avulso, null, "Padaria Bom Grão;Avulso;01/09/2026;31/12/2026;;;;Suspenso")]
    public void Escrever_CadaTipo_FranquiaEmMinutosEHorasERotulos(TipoContrato tipo, int? franquia, string esperado) =>
        Linha(tipo, franquia, new DateOnly(2026, 12, 31)).Should().Be(esperado);

    [Fact]
    public void Escrever_SemFim_FimDaVigenciaVazio() =>
        Linha(TipoContrato.BancoHoras, 60, null).Should().Be("Padaria Bom Grão;Banco de horas;01/09/2026;;60;01:00;Não;Suspenso");
}
