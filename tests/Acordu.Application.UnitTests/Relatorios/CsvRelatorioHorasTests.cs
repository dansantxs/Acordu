using System.Text;
using Acordu.Application.Common;
using Acordu.Application.Relatorios;
using Acordu.Domain.Enums;

namespace Acordu.Application.UnitTests.Relatorios;

/// <summary>
/// Exportação CSV do relatório de horas (contrato §11g; design do F16, D4 e D5): as linhas e o total da tela, colunas por
/// agrupamento, comparação só com <c>contrato.ver</c>, sublinhas dos meses e nome do arquivo.
/// </summary>
public sealed class CsvRelatorioHorasTests
{
    private static readonly DateOnly De = new(2026, 10, 1);
    private static readonly DateOnly Ate = new(2026, 10, 31);
    private static readonly Guid Padaria = Guid.NewGuid();

    private static LinhaRelatorioHorasDto Linha(
        Referencia? pessoa, Referencia? cliente, int faturavel, int naoFaturavel, ContratoDaLinhaDto? contrato = null,
        bool? passou = null, IReadOnlyList<ComparacaoContratoDto>? comparacoes = null) =>
        new(pessoa, cliente, contrato, faturavel + naoFaturavel, faturavel, naoFaturavel, passou, comparacoes);

    private static RelatorioHorasDto Relatorio(AgrupamentoHoras agrupamento, bool comparacao, params LinhaRelatorioHorasDto[] linhas) =>
        new(De, Ate, agrupamento,
            new TotaisHorasDto(linhas.Sum(l => l.TotalMinutos), linhas.Sum(l => l.FaturavelMinutos), linhas.Sum(l => l.NaoFaturavelMinutos)),
            comparacao, linhas);

    private static string[] Linhas(RelatorioHorasDto relatorio) =>
        CsvRelatorioHoras.Escrever(relatorio).ToString().Split("\r\n")[..^1];

    private static ComparacaoContratoDto Mes(string mes, int contratado, int consumido) =>
        new(ReferenciaComparacao.Mes, mes, null, contratado, consumido, contratado - consumido,
            contratado > 0 ? consumido * 100 / contratado : null, consumido > contratado);

    [Fact] // F16-43, F16-46, F16-47
    public void Escrever_PorPessoa_MesmasLinhasNaMesmaOrdemETotalNoFim()
    {
        var relatorio = Relatorio(
            AgrupamentoHoras.Pessoa, false,
            Linha(new Referencia(Guid.NewGuid(), "Ana Lima"), null, 9000, 150),
            Linha(new Referencia(Guid.NewGuid(), "Bruno Conceição"), null, 60, 0));

        Linhas(relatorio).Should().Equal(
            "Pessoa;Total (min);Total (hh:mm);Faturável (min);Faturável (hh:mm);Não faturável (min);Não faturável (hh:mm)",
            "Ana Lima;9150;152:30;9000;150:00;150;02:30",
            "Bruno Conceição;60;01:00;60;01:00;0;00:00",
            "Total;9210;153:30;9060;151:00;150;02:30");
    }

    [Fact] // F16-43, F16-15: a linha sem cliente sai com o rótulo
    public void Escrever_PorCliente_SemClienteComORotulo()
    {
        var relatorio = Relatorio(
            AgrupamentoHoras.Cliente, false,
            Linha(null, new Referencia(Padaria, "Padaria Bom Grão"), 100, 20),
            Linha(null, null, 30, 0));

        Linhas(relatorio).Should().Equal(
            "Cliente;Total (min);Total (hh:mm);Faturável (min);Faturável (hh:mm);Não faturável (min);Não faturável (hh:mm)",
            "Padaria Bom Grão;120;02:00;100;01:40;20;00:20",
            "Sem cliente;30;00:30;30;00:30;0;00:00",
            "Total;150;02:30;130;02:10;20;00:20");
    }

    [Fact] // F16-44, F16-46, D4: uma comparação na linha; várias em sublinhas sem horas; banco de horas acumulado
    public void Escrever_PorContratoComContratoVer_ComparacaoNaLinhaOuNasSublinhasDosMeses()
    {
        var cliente = new Referencia(Padaria, "Padaria Bom Grão");
        var mensal = new ContratoDaLinhaDto(Guid.NewGuid(), TipoContrato.MensalFixo, new DateOnly(2026, 1, 1));
        var banco = new ContratoDaLinhaDto(Guid.NewGuid(), TipoContrato.BancoHoras, new DateOnly(2026, 9, 1));
        var avulso = new ContratoDaLinhaDto(Guid.NewGuid(), TipoContrato.Avulso, new DateOnly(2026, 3, 15));
        var relatorio = Relatorio(
            AgrupamentoHoras.Contrato, true,
            Linha(null, cliente, 1035, 180, mensal, true, [Mes("2026-09", 1200, 1260), Mes("2026-10", 1200, 600)]),
            Linha(null, cliente, 600, 0, banco, false,
                [new ComparacaoContratoDto(ReferenciaComparacao.Acumulado, null, new DateOnly(2026, 10, 6), 1800, 900, 900, 50, false)]),
            Linha(null, cliente, 90, 0, avulso),
            Linha(null, cliente, 45, 0),
            Linha(null, null, 30, 0));

        Linhas(relatorio).Should().Equal(
            "Cliente;Contrato;Início da vigência;Total (min);Total (hh:mm);Faturável (min);Faturável (hh:mm);Não faturável (min);Não faturável (hh:mm);"
                + "Comparação;Contratado (min);Contratado (hh:mm);Consumido (min);Consumido (hh:mm);Saldo (min);Saldo (hh:mm);Percentual;Passou",
            "Padaria Bom Grão;Mensal fixo;01/01/2026;1215;20:15;1035;17:15;180;03:00;;;;;;;;;Sim",
            "Padaria Bom Grão;Mensal fixo;01/01/2026;;;;;;;Mês 09/2026;1200;20:00;1260;21:00;-60;-01:00;105;Sim",
            "Padaria Bom Grão;Mensal fixo;01/01/2026;;;;;;;Mês 10/2026;1200;20:00;600;10:00;600;10:00;50;Não",
            "Padaria Bom Grão;Banco de horas;01/09/2026;600;10:00;600;10:00;0;00:00;Até 06/10/2026;1800;30:00;900;15:00;900;15:00;50;Não",
            "Padaria Bom Grão;Avulso;15/03/2026;90;01:30;90;01:30;0;00:00;;;;;;;;;",
            "Padaria Bom Grão;Sem contrato;;45;00:45;45;00:45;0;00:00;;;;;;;;;",
            "Sem cliente;;;30;00:30;30;00:30;0;00:00;;;;;;;;;",
            "Total;;;1980;33:00;1800;30:00;180;03:00;;;;;;;;;");
    }

    [Fact] // F16-44: MENSAL_FIXO com franquia num mês só, na própria linha; sem mês na vigência, só o "Não"
    public void Escrever_MensalNumMesOuSemMesNaVigencia_UmaLinhaSo()
    {
        var cliente = new Referencia(Padaria, "Padaria Bom Grão");
        var contrato = new ContratoDaLinhaDto(Guid.NewGuid(), TipoContrato.MensalFixo, new DateOnly(2026, 1, 1));
        var relatorio = Relatorio(
            AgrupamentoHoras.Contrato, true,
            Linha(null, cliente, 700, 0, contrato, true, [Mes("2026-10", 600, 700)]),
            Linha(null, cliente, 60, 0, contrato with { Id = Guid.NewGuid() }, false, []));

        Linhas(relatorio)[1..3].Should().Equal(
            "Padaria Bom Grão;Mensal fixo;01/01/2026;700;11:40;700;11:40;0;00:00;Mês 10/2026;600;10:00;700;11:40;-100;-01:40;116;Sim",
            "Padaria Bom Grão;Mensal fixo;01/01/2026;60;01:00;60;01:00;0;00:00;;;;;;;;;Não");
    }

    [Fact] // F16-45: sem contrato.ver, as colunas da comparação não existem
    public void Escrever_PorContratoSemComparacaoVisivel_SemAsColunasDaComparacao()
    {
        var contrato = new ContratoDaLinhaDto(Guid.NewGuid(), TipoContrato.MensalFixo, new DateOnly(2026, 1, 1));
        var relatorio = Relatorio(AgrupamentoHoras.Contrato, false, Linha(null, new Referencia(Padaria, "Padaria Bom Grão"), 700, 0, contrato));

        var linhas = Linhas(relatorio);

        linhas.Should().Equal(
            "Cliente;Contrato;Início da vigência;Total (min);Total (hh:mm);Faturável (min);Faturável (hh:mm);Não faturável (min);Não faturável (hh:mm)",
            "Padaria Bom Grão;Mensal fixo;01/01/2026;700;11:40;700;11:40;0;00:00",
            "Total;;;700;11:40;700;11:40;0;00:00");
        string.Join("\n", linhas).Should().NotContainAny("Comparação", "Contratado", "Saldo", "Percentual", "Passou");
    }

    [Fact] // F16-48, F16-49: nomes neutralizados e citados; as colunas das linhas seguintes não se deslocam
    public void Escrever_NomesComFormulaESeparador_TextoNeutralizadoECitado()
    {
        var relatorio = Relatorio(
            AgrupamentoHoras.Cliente, false,
            Linha(null, new Referencia(Guid.NewGuid(), "=HIPERLINK(\"x\";\"y\")"), 60, 0),
            Linha(null, new Referencia(Guid.NewGuid(), "Silva;\nSouza"), 30, 0),
            Linha(null, new Referencia(Guid.NewGuid(), "@Loja"), 10, 0));

        Linhas(relatorio)[1..].Should().Equal(
            "\"'=HIPERLINK(\"\"x\"\";\"\"y\"\")\";60;01:00;60;01:00;0;00:00",
            "\"Silva;\nSouza\";30;00:30;30;00:30;0;00:00",
            "'@Loja;10;00:10;10;00:10;0;00:00",
            "Total;100;01:40;100;01:40;0;00:00");
    }

    [Fact] // F16-48: pessoa com +, -, tab e \r no início; o apóstrofo só no nome, nunca no número negativo ou no total
    public void Escrever_PorPessoaComNomesDeFormula_ApostrofoSoNoNome()
    {
        var relatorio = Relatorio(
            AgrupamentoHoras.Pessoa, false,
            Linha(new Referencia(Guid.NewGuid(), "+Ana"), null, 60, 0),
            Linha(new Referencia(Guid.NewGuid(), "-Bia"), null, 30, 0),
            Linha(new Referencia(Guid.NewGuid(), "\tCaio"), null, 20, 0),
            Linha(new Referencia(Guid.NewGuid(), "\rDeni"), null, 10, 0));

        Linhas(relatorio)[1..].Should().Equal(
            "'+Ana;60;01:00;60;01:00;0;00:00",
            "'-Bia;30;00:30;30;00:30;0;00:00",
            "'\tCaio;20;00:20;20;00:20;0;00:00",
            "\"'\rDeni\";10;00:10;10;00:10;0;00:00",
            "Total;120;02:00;120;02:00;0;00:00");
    }

    [Fact] // F16-05, F16-58: sem linhas, o arquivo traz o cabeçalho e o total em zero
    public void Escrever_SemLinhas_CabecalhoETotalZero()
    {
        Linhas(Relatorio(AgrupamentoHoras.Pessoa, false)).Should().Equal(
            "Pessoa;Total (min);Total (hh:mm);Faturável (min);Faturável (hh:mm);Não faturável (min);Não faturável (hh:mm)",
            "Total;0;00:00;0;00:00;0;00:00");
    }

    [Fact] // F16-47
    public void Gerar_Relatorio_Utf8ComBom()
    {
        var bytes = CsvRelatorioHoras.Gerar(Relatorio(AgrupamentoHoras.Pessoa, false, Linha(new Referencia(Guid.NewGuid(), "João"), null, 1, 0)));

        bytes.Take(3).Should().Equal(0xEF, 0xBB, 0xBF);
        Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3).Should().Contain("João;1;00:01");
    }

    [Fact] // F16-50
    public void NomeDoArquivo_Periodo_HorasDeAAte()
    {
        CsvRelatorioHoras.NomeDoArquivo(Relatorio(AgrupamentoHoras.Pessoa, false)).Should().Be("horas-2026-10-01-a-2026-10-31.csv");
    }
}
