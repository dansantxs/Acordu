using Acordu.Application.Clientes;
using Acordu.Application.Common;
using Acordu.Application.Common.Csv;

namespace Acordu.Application.UnitTests.Clientes;

/// <summary>Colunas da lista de clientes no CSV (design do F19, §1.2): cabeçalhos, marcas em Sim/Não, documento e etiquetas.</summary>
public sealed class CsvClientesTests
{
    private static readonly ContextoCsv Contexto = new(TimeZoneInfo.Utc);

    private static ClienteResumoDto Linha(bool ativo = true, bool exemplo = false, string[]? etiquetas = null) =>
        new(Guid.NewGuid(), "Padaria Bom Grão", "11222333000181", ativo, "Bom Grão Panificadora Ltda",
            new Referencia(Guid.NewGuid(), "Ana Lima"), etiquetas ?? ["Varejo", "Centro"], exemplo);

    [Fact] // F19-28 (catálogo)
    public void Catalogo_TodasAsColunas_CabecalhosDoDesignSemRepetir()
    {
        CsvClientes.Catalogo.Ids.Should().Equal("nome", "documento", "responsavel", "etiquetas");
        CsvClientes.Catalogo.Fixa.Should().Be("nome");
        var cabecalhos = CsvClientes.Catalogo.Colunas.SelectMany(c => c.Cabecalhos).ToList();
        cabecalhos.Should().Equal("Nome", "Razão social", "Inativo", "Exemplo", "Documento", "Responsável", "Etiquetas");
        cabecalhos.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Escrever_ClienteInativoDeExemplo_MarcasEmSimNaoDocumentoFormatadoEEtiquetas() =>
        CsvClientes.Catalogo.Escrever(CsvClientes.Catalogo.Colunas, [Linha(ativo: false, exemplo: true)], Contexto).ToString()
            .Should().EndWith("\r\nPadaria Bom Grão;Bom Grão Panificadora Ltda;Sim;Sim;11.222.333/0001-81;Ana Lima;Varejo, Centro\r\n");

    [Fact] // F19-30: etiqueta que começa por fórmula
    public void Escrever_EtiquetaComFormula_ApostrofoNaFrente() =>
        CsvClientes.Catalogo.Escrever(CsvClientes.Catalogo.Escolher(["etiquetas"]), [Linha(etiquetas: ["+Varejo"])], Contexto)
            .ToString().Should().EndWith("\r\nPadaria Bom Grão;Bom Grão Panificadora Ltda;Não;Não;'+Varejo\r\n");
}
