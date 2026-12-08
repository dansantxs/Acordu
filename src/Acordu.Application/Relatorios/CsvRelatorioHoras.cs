using System.Globalization;
using Acordu.Domain.Enums;

namespace Acordu.Application.Relatorios;

/// <summary>
/// Exportação CSV do relatório de horas (contrato §11g; design do F16, D4 e D5), gerada do mesmo
/// <see cref="RelatorioHorasDto"/> da tela: as mesmas linhas, na mesma ordem, e a linha "Total" no fim. Colunas:
/// <list type="bullet">
/// <item>o grupo: <c>Pessoa</c>; <c>Cliente</c>; ou <c>Cliente</c>, <c>Contrato</c> (o tipo) e <c>Início da vigência</c>;</item>
/// <item>cada tempo em minutos inteiros e em <c>hh:mm</c>: total, faturável e não faturável;</item>
/// <item>só quando a resposta traz a comparação (agrupamento por contrato com <c>contrato.ver</c>): <c>Comparação</c>
/// ("Mês 10/2026" ou "Até 06/10/2026"), contratado, consumido e saldo (minutos e <c>hh:mm</c>), <c>Percentual</c> e
/// <c>Passou</c> (<c>Sim</c>/<c>Não</c>). Sem <c>contrato.ver</c>, essas colunas não existem.</item>
/// </list>
/// Contrato com uma comparação a traz na própria linha; com mais de uma (MENSAL_FIXO em vários meses), a linha traz
/// só o <c>Passou</c> e cada mês vem numa sublinha logo abaixo, com o grupo repetido e as colunas de horas vazias, para a
/// soma da coluna de minutos na planilha continuar dando o total (D4).
/// </summary>
public static class CsvRelatorioHoras
{
    public const string RotuloSemContrato = "Sem contrato";

    public const string RotuloTotal = "Total";

    private const int ColunasDeHoras = 6;

    private const int ColunasDaComparacao = 9;

    private const string FormatoData = "dd/MM/yyyy";

    /// <summary>Nome do arquivo: <c>horas-{de}-a-{ate}.csv</c>, sem o nome do fornecedor (ADR 0017).</summary>
    public static string NomeDoArquivo(RelatorioHorasDto relatorio)
    {
        ArgumentNullException.ThrowIfNull(relatorio);
        return string.Create(CultureInfo.InvariantCulture, $"horas-{relatorio.De:yyyy-MM-dd}-a-{relatorio.Ate:yyyy-MM-dd}.csv");
    }

    /// <summary>O arquivo em UTF-8 com BOM.</summary>
    public static byte[] Gerar(RelatorioHorasDto relatorio) => Escrever(relatorio).ParaBytes();

    /// <summary>O mesmo conteúdo de <see cref="Gerar"/>, montado no escritor (os testes leem o texto).</summary>
    public static EscritorCsv Escrever(RelatorioHorasDto relatorio)
    {
        ArgumentNullException.ThrowIfNull(relatorio);
        var csv = new EscritorCsv();
        var comparacao = relatorio.ComparacaoVisivel;
        Cabecalho(csv, relatorio.Agrupamento, comparacao);

        foreach (var linha in relatorio.Linhas)
        {
            Grupo(csv, relatorio.Agrupamento, linha);
            Horas(csv, linha.TotalMinutos, linha.FaturavelMinutos, linha.NaoFaturavelMinutos);
            var sublinhas = Array.Empty<ComparacaoContratoDto>();
            if (comparacao)
            {
                if (linha.Comparacoes is [var unica])
                {
                    Comparacao(csv, unica);
                }
                else
                {
                    csv.Vazios(ColunasDaComparacao - 1).Valor(SimNao(linha.Passou));
                    sublinhas = linha.Comparacoes is { Count: > 1 } varias ? [.. varias] : [];
                }
            }

            csv.FimDaLinha();
            foreach (var mes in sublinhas)
            {
                Grupo(csv, relatorio.Agrupamento, linha);
                csv.Vazios(ColunasDeHoras);
                Comparacao(csv, mes);
                csv.FimDaLinha();
            }
        }

        csv.Valor(RotuloTotal).Vazios(ColunasDoGrupo(relatorio.Agrupamento) - 1);
        Horas(csv, relatorio.Total.TotalMinutos, relatorio.Total.FaturavelMinutos, relatorio.Total.NaoFaturavelMinutos);
        if (comparacao)
            csv.Vazios(ColunasDaComparacao);
        csv.FimDaLinha();
        return csv;
    }

    private static void Cabecalho(EscritorCsv csv, AgrupamentoHoras agrupamento, bool comparacao)
    {
        switch (agrupamento)
        {
            case AgrupamentoHoras.Pessoa:
                csv.Valor("Pessoa");
                break;
            case AgrupamentoHoras.Cliente:
                csv.Valor("Cliente");
                break;
            default:
                csv.Valor("Cliente").Valor("Contrato").Valor("Início da vigência");
                break;
        }

        csv.Valor("Total (min)").Valor("Total (hh:mm)")
            .Valor("Faturável (min)").Valor("Faturável (hh:mm)")
            .Valor("Não faturável (min)").Valor("Não faturável (hh:mm)");
        if (comparacao)
        {
            csv.Valor("Comparação")
                .Valor("Contratado (min)").Valor("Contratado (hh:mm)")
                .Valor("Consumido (min)").Valor("Consumido (hh:mm)")
                .Valor("Saldo (min)").Valor("Saldo (hh:mm)")
                .Valor("Percentual").Valor("Passou");
        }

        csv.FimDaLinha();
    }

    private static int ColunasDoGrupo(AgrupamentoHoras agrupamento) => agrupamento == AgrupamentoHoras.Contrato ? 3 : 1;

    private static void Grupo(EscritorCsv csv, AgrupamentoHoras agrupamento, LinhaRelatorioHorasDto linha)
    {
        switch (agrupamento)
        {
            case AgrupamentoHoras.Pessoa:
                csv.Texto(linha.Pessoa?.Nome);
                break;
            case AgrupamentoHoras.Cliente:
                Cliente(csv, linha);
                break;
            default:
                Cliente(csv, linha);
                if (linha.Contrato is { } contrato)
                    csv.Valor(Tipo(contrato.Tipo)).Valor(contrato.Inicio.ToString(FormatoData, CultureInfo.InvariantCulture));
                else
                    csv.Valor(linha.Cliente is null ? null : RotuloSemContrato).Vazios(1);
                break;
        }
    }

    private static void Cliente(EscritorCsv csv, LinhaRelatorioHorasDto linha)
    {
        if (linha.Cliente is { } cliente)
            csv.Texto(cliente.Nome);
        else
            csv.Valor(LeituraRelatorioHoras.RotuloSemCliente);
    }

    private static void Horas(EscritorCsv csv, int total, int faturavel, int naoFaturavel) =>
        Tempo(Tempo(Tempo(csv, total), faturavel), naoFaturavel);

    private static EscritorCsv Tempo(EscritorCsv csv, int minutos) =>
        csv.Numero(minutos).Valor(EscritorCsv.HorasEMinutos(minutos));

    private static void Comparacao(EscritorCsv csv, ComparacaoContratoDto comparacao)
    {
        csv.Valor(Referencia(comparacao));
        Tempo(csv, comparacao.ContratadoMinutos);
        Tempo(csv, comparacao.ConsumidoMinutos);
        Tempo(csv, comparacao.SaldoMinutos);
        csv.Numero(comparacao.Percentual).Valor(SimNao(comparacao.Passou));
    }

    /// <summary>"Mês 10/2026" (MENSAL_FIXO, o mês inteiro) ou "Até 06/10/2026" (BANCO_HORAS, o acumulado até o corte).</summary>
    private static string Referencia(ComparacaoContratoDto comparacao)
    {
        if (comparacao.Referencia == ReferenciaComparacao.Acumulado && comparacao.Ate is { } ate)
            return "Até " + ate.ToString(FormatoData, CultureInfo.InvariantCulture);
        var mes = comparacao.Mes ?? string.Empty;
        return mes.Length == 7 ? $"Mês {mes[5..]}/{mes[..4]}" : "Mês " + mes;
    }

    private static string? SimNao(bool? valor) => valor switch
    {
        true => "Sim",
        false => "Não",
        null => null,
    };

    private static string Tipo(TipoContrato tipo) => tipo switch
    {
        TipoContrato.MensalFixo => "Mensal fixo",
        TipoContrato.BancoHoras => "Banco de horas",
        _ => "Avulso",
    };
}
