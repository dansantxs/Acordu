using System.Net;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Domain.Acesso;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Contrato §11g (F16d): <c>GET /relatorios/horas?agrupamento=CONTRATO</c>, com o contrato congelado no apontamento, as
/// linhas "Sem contrato" e "Sem cliente" e a comparação com o contratado, conferida contra o
/// <c>GET /contratos/{id}/consumo</c>. O relógio dos testes está em 06/10/2026: setembro é um mês fechado e outubro o corrente.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class RelatorioHorasContratoTests(ApiFixture api)
{
    private const string Rota = "/api/v1/relatorios/horas";

    private static async Task<Guid> ContratoAsync(Equipe equipe, Guid cliente, string tipo, int? franquia, string inicio = "2026-09-01") =>
        Cenarios.Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/contratos", new
        {
            clienteId = cliente, tipo, inicio, franquiaMinutos = franquia, sla = Cenarios.Sla(),
        }));

    /// <summary>Tarefa de uma solicitação presa ao contrato (o apontamento congela o contrato da solicitação, ADR 0004).</summary>
    private static async Task<Guid> TarefaDoContratoAsync(Equipe equipe, Guid cliente, Guid? contrato) =>
        await Cenarios.TarefaAsync(equipe, Cenarios.Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/solicitacoes", new
        {
            clienteId = cliente, contratoId = contrato, titulo = "Ajustar banner da campanha", prioridade = "MEDIA",
        })));

    private static async Task ApontarAsync(Equipe equipe, Guid tarefa, string data, int minutos, bool faturavel = true) =>
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/apontamentos", new
        {
            tarefaId = tarefa, data, duracaoMinutos = minutos, descricao = "Trabalho", faturavel,
        });

    private static async Task<JsonElement> RelatorioAsync(Equipe equipe, string de, string ate, string? token = null) =>
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?agrupamento=CONTRATO&de={de}&ate={ate}", token: token);

    private static JsonElement LinhaDo(JsonElement relatorio, Guid contrato) =>
        relatorio.GetProperty("linhas").EnumerateArray().Single(l =>
            l.GetProperty("contrato").ValueKind != JsonValueKind.Null && l.GetProperty("contrato").GetProperty("id").GetGuid() == contrato);

    private static (int Contratado, int Consumido, int Saldo, int? Percentual) Numeros(JsonElement comparacao) => (
        comparacao.GetProperty("contratadoMinutos").GetInt32(),
        comparacao.GetProperty("consumidoMinutos").GetInt32(),
        comparacao.GetProperty("saldoMinutos").GetInt32(),
        comparacao.GetProperty("percentual").ValueKind == JsonValueKind.Null ? null : comparacao.GetProperty("percentual").GetInt32());

    /// <summary>Os mesmos números lidos do consumo do contrato daquele mês (read side §3).</summary>
    private static async Task<(int Contratado, int Consumido, int Saldo, int? Percentual)> ConsumoAsync(Equipe equipe, Guid contrato, string periodo)
    {
        var consumo = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/contratos/{contrato}/consumo?periodo={periodo}");
        var acumulado = consumo.GetProperty("consumidoAcumuladoMinutos");
        return (
            consumo.GetProperty("franquiaMinutos").GetInt32() + consumo.GetProperty("ajustesMinutos").GetInt32(),
            acumulado.ValueKind == JsonValueKind.Null ? consumo.GetProperty("consumidoMinutos").GetInt32() : acumulado.GetInt32(),
            consumo.GetProperty("saldoMinutos").GetInt32(),
            consumo.GetProperty("percentual").ValueKind == JsonValueKind.Null ? null : consumo.GetProperty("percentual").GetInt32());
    }

    private static (int Total, int Faturavel, int NaoFaturavel) Totais(JsonElement elemento) => (
        elemento.GetProperty("totalMinutos").GetInt32(),
        elemento.GetProperty("faturavelMinutos").GetInt32(),
        elemento.GetProperty("naoFaturavelMinutos").GetInt32());

    [Fact] // F16-16, F16-17
    public async Task Relatorio_PorContrato_UmaLinhaPorContratoESemContratoDoClienteESemCliente()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        var mensal = await ContratoAsync(equipe, padaria, "MENSAL_FIXO", 1200, "2026-01-01");
        var bancoDeHoras = await ContratoAsync(equipe, padaria, "BANCO_HORAS", 1200);
        await ApontarAsync(equipe, await TarefaDoContratoAsync(equipe, padaria, mensal), "2026-10-02", 300);
        await ApontarAsync(equipe, await TarefaDoContratoAsync(equipe, padaria, bancoDeHoras), "2026-10-02", 200);
        // Com dois contratos vigentes, a solicitação sem contrato informado fica sem contrato: apontamento avulso (RF-APT-03).
        await ApontarAsync(equipe, await TarefaDoContratoAsync(equipe, padaria, null), "2026-10-03", 90);
        await ApontarAsync(equipe, await Cenarios.TarefaAsync(equipe), "2026-10-03", 30);

        var relatorio = await RelatorioAsync(equipe, "2026-10-01", "2026-10-31");

        relatorio.GetProperty("agrupamento").GetString().Should().Be("CONTRATO");
        relatorio.GetProperty("comparacaoVisivel").GetBoolean().Should().BeTrue();
        var linhas = relatorio.GetProperty("linhas").EnumerateArray().ToList();
        linhas.Should().HaveCount(4);
        linhas[0].GetProperty("cliente").GetProperty("nome").GetString().Should().Be("Padaria Bom Grão");
        linhas[0].GetProperty("contrato").GetProperty("id").GetGuid().Should().Be(mensal);
        linhas[0].GetProperty("contrato").GetProperty("tipo").GetString().Should().Be("MENSAL_FIXO");
        linhas[0].GetProperty("contrato").GetProperty("inicio").GetString().Should().Be("2026-01-01");
        linhas[1].GetProperty("contrato").GetProperty("id").GetGuid().Should().Be(bancoDeHoras);
        linhas[1].GetProperty("contrato").GetProperty("tipo").GetString().Should().Be("BANCO_HORAS");
        linhas[2].GetProperty("cliente").GetProperty("id").GetGuid().Should().Be(padaria);
        linhas[2].GetProperty("contrato").ValueKind.Should().Be(JsonValueKind.Null, "é a linha \"Sem contrato\" da Padaria");
        Totais(linhas[2]).Should().Be((90, 90, 0));
        linhas[3].GetProperty("cliente").ValueKind.Should().Be(JsonValueKind.Null, "é a linha \"Sem cliente\"");
        linhas[3].GetProperty("contrato").ValueKind.Should().Be(JsonValueKind.Null);
        linhas.Should().AllSatisfy(l => l.GetProperty("pessoa").ValueKind.Should().Be(JsonValueKind.Null));
        Totais(relatorio.GetProperty("total")).Should().Be((620, 620, 0));
    }

    [Fact] // F16-18
    public async Task Relatorio_ContratoHojeSuspensoOuEncerrado_HorasNaLinhaDoContratoCongelado()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        var contabil = await Cenarios.ClienteAsync(equipe, "Contábil Silva");
        var suspenso = await ContratoAsync(equipe, padaria, "MENSAL_FIXO", 600);
        var encerrado = await ContratoAsync(equipe, contabil, "BANCO_HORAS", 600);
        await ApontarAsync(equipe, await TarefaDoContratoAsync(equipe, padaria, suspenso), "2026-10-02", 700);
        await ApontarAsync(equipe, await TarefaDoContratoAsync(equipe, contabil, encerrado), "2026-10-02", 100);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/contratos/{suspenso}/suspensao");
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/contratos/{encerrado}/encerramento", new { data = "2026-10-31" });

        var relatorio = await RelatorioAsync(equipe, "2026-10-01", "2026-10-31");

        Totais(LinhaDo(relatorio, suspenso)).Total.Should().Be(700);
        Totais(LinhaDo(relatorio, encerrado)).Total.Should().Be(100);
        LinhaDo(relatorio, suspenso).GetProperty("passou").GetBoolean().Should().BeTrue("a comparação vale também para o contrato suspenso");
        relatorio.GetProperty("linhas").GetArrayLength().Should().Be(2);
    }

    [Theory] // F16-19, F16-20, F16-27: um mês fechado e o mês corrente, iguais ao consumo do contrato
    [InlineData("2026-09-01", "2026-09-30", "2026-09")]
    [InlineData("2026-10-01", "2026-10-31", "2026-10")]
    public async Task Relatorio_MensalFixoNumMes_ComparacaoIgualAoConsumoDoContrato(string de, string ate, string mes)
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        var mensal = await ContratoAsync(equipe, padaria, "MENSAL_FIXO", 600);
        var tarefa = await TarefaDoContratoAsync(equipe, padaria, mensal);
        await ApontarAsync(equipe, tarefa, $"{mes}-01", 400);
        await ApontarAsync(equipe, tarefa, $"{mes}-05", 300);
        await ApontarAsync(equipe, tarefa, $"{mes}-05", 45, faturavel: false);

        var linha = LinhaDo(await RelatorioAsync(equipe, de, ate), mensal);

        Totais(linha).Should().Be((745, 700, 45), "o não faturável conta nas horas da linha");
        var comparacao = linha.GetProperty("comparacoes").EnumerateArray().Should().ContainSingle().Subject;
        comparacao.GetProperty("referencia").GetString().Should().Be("MES");
        comparacao.GetProperty("mes").GetString().Should().Be(mes);
        comparacao.GetProperty("ate").ValueKind.Should().Be(JsonValueKind.Null);
        Numeros(comparacao).Should().Be(await ConsumoAsync(equipe, mensal, mes));
        Numeros(comparacao).Should().Be((600, 700, -100, 116), "o não faturável fica fora do consumido (RF-CTR-05)");
        comparacao.GetProperty("passou").GetBoolean().Should().BeTrue();
        linha.GetProperty("passou").GetBoolean().Should().BeTrue();
    }

    [Fact] // F16-21: um mês por mês civil que o período toca e que cai na vigência; passou se algum passou
    public async Task Relatorio_MensalFixoEmTresMeses_ComparacaoDeCadaMesDaVigencia()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        var mensal = await ContratoAsync(equipe, padaria, "MENSAL_FIXO", 600);
        var tarefa = await TarefaDoContratoAsync(equipe, padaria, mensal);
        await ApontarAsync(equipe, tarefa, "2026-09-10", 700);
        await ApontarAsync(equipe, tarefa, "2026-10-02", 300);

        var linha = LinhaDo(await RelatorioAsync(equipe, "2026-08-01", "2026-10-31"), mensal);

        var comparacoes = linha.GetProperty("comparacoes").EnumerateArray().ToList();
        comparacoes.Select(c => c.GetProperty("mes").GetString()).Should().Equal(["2026-09", "2026-10"], "agosto é antes da vigência");
        comparacoes.Select(c => c.GetProperty("passou").GetBoolean()).Should().Equal(true, false);
        Numeros(comparacoes[0]).Should().Be(await ConsumoAsync(equipe, mensal, "2026-09"));
        Numeros(comparacoes[1]).Should().Be(await ConsumoAsync(equipe, mensal, "2026-10"));
        linha.GetProperty("passou").GetBoolean().Should().BeTrue("setembro passou");
    }

    [Fact] // F16-22
    public async Task Relatorio_MensalFixoDe10A20DeOutubro_HorasDoPeriodoEComparacaoDoMesInteiro()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        var mensal = await ContratoAsync(equipe, padaria, "MENSAL_FIXO", 600);
        var tarefa = await TarefaDoContratoAsync(equipe, padaria, mensal);
        await ApontarAsync(equipe, tarefa, "2026-10-02", 300);
        await ApontarAsync(equipe, tarefa, "2026-10-15", 100);

        var linha = LinhaDo(await RelatorioAsync(equipe, "2026-10-10", "2026-10-20"), mensal);

        Totais(linha).Total.Should().Be(100);
        var comparacao = linha.GetProperty("comparacoes").EnumerateArray().Should().ContainSingle().Subject;
        comparacao.GetProperty("mes").GetString().Should().Be("2026-10");
        Numeros(comparacao).Should().Be(await ConsumoAsync(equipe, mensal, "2026-10"));
        Numeros(comparacao).Consumido.Should().Be(400, "a comparação é de outubro inteiro");
    }

    [Theory] // F16-23, F16-24: com o ate no último dia do mês, igual ao consumo do contrato (um mês fechado e o corrente)
    [InlineData("2026-09-01", "2026-09-30", "2026-09", "2026-09-30")]
    [InlineData("2026-10-01", "2026-10-31", "2026-10", "2026-10-06")]
    public async Task Relatorio_BancoDeHorasComRecarga_AcumuladoIgualAoConsumoDoContrato(string de, string ate, string mes, string corte)
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        var bancoDeHoras = await ContratoAsync(equipe, padaria, "BANCO_HORAS", 1200);
        var tarefa = await TarefaDoContratoAsync(equipe, padaria, bancoDeHoras);
        await ApontarAsync(equipe, tarefa, "2026-09-05", 500);
        await ApontarAsync(equipe, tarefa, "2026-09-20", 30, faturavel: false);
        await ApontarAsync(equipe, tarefa, "2026-10-02", 300);
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/contratos/{bancoDeHoras}/ajustes", new
        {
            quantidadeMinutos = 600, motivo = "Recarga", data = $"{mes}-03",
        });

        var linha = LinhaDo(await RelatorioAsync(equipe, de, ate), bancoDeHoras);

        var comparacao = linha.GetProperty("comparacoes").EnumerateArray().Should().ContainSingle().Subject;
        comparacao.GetProperty("referencia").GetString().Should().Be("ACUMULADO");
        comparacao.GetProperty("mes").ValueKind.Should().Be(JsonValueKind.Null);
        comparacao.GetProperty("ate").GetString().Should().Be(corte, "o corte é o menor entre o ate e hoje");
        Numeros(comparacao).Should().Be(await ConsumoAsync(equipe, bancoDeHoras, mes));
        Numeros(comparacao).Contratado.Should().Be(1800, "a recarga entra no contratado");
        linha.GetProperty("passou").GetBoolean().Should().BeFalse();
    }

    [Fact] // F16-23 (D3): ate no meio do mês corta o saldo nele
    public async Task Relatorio_BancoDeHorasAteNoMeioDoMes_SaldoAteOAte()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        var bancoDeHoras = await ContratoAsync(equipe, padaria, "BANCO_HORAS", 1200);
        var tarefa = await TarefaDoContratoAsync(equipe, padaria, bancoDeHoras);
        await ApontarAsync(equipe, tarefa, "2026-09-05", 500);
        await ApontarAsync(equipe, tarefa, "2026-09-20", 400);

        var comparacao = LinhaDo(await RelatorioAsync(equipe, "2026-09-01", "2026-09-15"), bancoDeHoras)
            .GetProperty("comparacoes").EnumerateArray().Single();

        comparacao.GetProperty("ate").GetString().Should().Be("2026-09-15");
        Numeros(comparacao).Should().Be((1200, 500, 700, 41));
    }

    [Fact] // F16-25
    public async Task Relatorio_BancoDeHorasNegativo_Passou()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        var bancoDeHoras = await ContratoAsync(equipe, padaria, "BANCO_HORAS", 600);
        var tarefa = await TarefaDoContratoAsync(equipe, padaria, bancoDeHoras);
        await ApontarAsync(equipe, tarefa, "2026-09-05", 500);
        await ApontarAsync(equipe, tarefa, "2026-10-02", 200);

        var linha = LinhaDo(await RelatorioAsync(equipe, "2026-10-01", "2026-10-31"), bancoDeHoras);

        linha.GetProperty("passou").GetBoolean().Should().BeTrue();
        var comparacao = linha.GetProperty("comparacoes").EnumerateArray().Single();
        comparacao.GetProperty("saldoMinutos").GetInt32().Should().Be(-100);
        comparacao.GetProperty("passou").GetBoolean().Should().BeTrue();
    }

    [Fact] // F16-26
    public async Task Relatorio_AvulsoEMensalSemFranquia_SoAsHorasSemComparacao()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        var contabil = await Cenarios.ClienteAsync(equipe, "Contábil Silva");
        var avulso = await ContratoAsync(equipe, padaria, "AVULSO", null);
        var semFranquia = await ContratoAsync(equipe, contabil, "MENSAL_FIXO", null);
        await ApontarAsync(equipe, await TarefaDoContratoAsync(equipe, padaria, avulso), "2026-10-02", 1400);
        await ApontarAsync(equipe, await TarefaDoContratoAsync(equipe, contabil, semFranquia), "2026-10-02", 1400);

        var relatorio = await RelatorioAsync(equipe, "2026-10-01", "2026-10-31");

        relatorio.GetProperty("comparacaoVisivel").GetBoolean().Should().BeTrue();
        foreach (var linha in new[] { LinhaDo(relatorio, avulso), LinhaDo(relatorio, semFranquia) })
        {
            Totais(linha).Total.Should().Be(1400);
            linha.GetProperty("comparacoes").ValueKind.Should().Be(JsonValueKind.Null);
            linha.GetProperty("passou").ValueKind.Should().Be(JsonValueKind.Null, "sem contratado, nunca passou");
        }
    }

    [Fact] // F16-28
    public async Task Relatorio_SemContratoVer_HorasSemComparacao()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        var bancoDeHoras = await ContratoAsync(equipe, padaria, "BANCO_HORAS", 600);
        await ApontarAsync(equipe, await TarefaDoContratoAsync(equipe, padaria, bancoDeHoras), "2026-10-02", 700);
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/papeis", new
        {
            nome = "Horas", permissoes = new[] { Permissoes.ApontamentoVer },
        });
        var horas = await equipe.ComPapelAsync("Horas");

        var relatorio = await RelatorioAsync(equipe, "2026-10-01", "2026-10-31", horas);

        relatorio.GetProperty("comparacaoVisivel").GetBoolean().Should().BeFalse();
        var linha = LinhaDo(relatorio, bancoDeHoras);
        Totais(linha).Should().Be((700, 700, 0));
        linha.GetProperty("comparacoes").ValueKind.Should().Be(JsonValueKind.Null);
        linha.GetProperty("passou").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact] // read side §11: contrato sem apontamento no período fica fora, mesmo com o banco negativo (spec §3)
    public async Task Relatorio_ContratoSemApontamentoNoPeriodo_ForaMesmoNegativo()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        var bancoDeHoras = await ContratoAsync(equipe, padaria, "BANCO_HORAS", 60);
        await ApontarAsync(equipe, await TarefaDoContratoAsync(equipe, padaria, bancoDeHoras), "2026-09-05", 500);

        var relatorio = await RelatorioAsync(equipe, "2026-10-01", "2026-10-31");

        relatorio.GetProperty("linhas").GetArrayLength().Should().Be(0);
    }

    [Fact] // read side §11: período de 13 meses (366 dias) com 13 comparações, as de antes da vigência fora
    public async Task Relatorio_PeriodoDe13Meses_UmaComparacaoPorMesDaVigencia()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        var mensal = await ContratoAsync(equipe, padaria, "MENSAL_FIXO", 600, "2025-10-01");
        await ApontarAsync(equipe, await TarefaDoContratoAsync(equipe, padaria, mensal), "2026-09-02", 60);

        var linha = LinhaDo(await RelatorioAsync(equipe, "2025-09-30", "2026-09-30"), mensal);

        linha.GetProperty("comparacoes").EnumerateArray().Select(c => c.GetProperty("mes").GetString()).Should().Equal(
            "2025-10", "2025-11", "2025-12", "2026-01", "2026-02", "2026-03", "2026-04", "2026-05", "2026-06", "2026-07", "2026-08", "2026-09");
    }

    [Fact] // F16-29, F16-30, F16-31 combinados com o agrupamento por contrato; a comparação segue o contrato inteiro
    public async Task Relatorio_PorContratoComFiltroDeClienteEEtiqueta_SoOsContratosDoFiltroComComparacaoDoContrato()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = Cenarios.Id(await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", new { nome = "Padaria Bom Grão", etiquetas = (string[])["Varejo"] }));
        var contabil = await Cenarios.ClienteAsync(equipe, "Contábil Silva");
        var daPadaria = await ContratoAsync(equipe, padaria, "MENSAL_FIXO", 600);
        var doContabil = await ContratoAsync(equipe, contabil, "MENSAL_FIXO", 600);
        await ContratoAsync(equipe, padaria, "AVULSO", null); // com dois vigentes, a solicitação sem contrato fica avulsa
        var tarefa = await TarefaDoContratoAsync(equipe, padaria, daPadaria);
        await ApontarAsync(equipe, tarefa, "2026-10-02", 300);
        await ApontarAsync(equipe, tarefa, "2026-10-15", 100);
        await ApontarAsync(equipe, await TarefaDoContratoAsync(equipe, contabil, doContabil), "2026-10-15", 900);
        await ApontarAsync(equipe, await TarefaDoContratoAsync(equipe, padaria, null), "2026-10-15", 20);
        await ApontarAsync(equipe, await Cenarios.TarefaAsync(equipe), "2026-10-15", 10);
        const string periodo = "de=2026-10-10&ate=2026-10-20";

        var porCliente = await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?agrupamento=CONTRATO&{periodo}&clienteId={padaria}");
        var porEtiqueta = await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?agrupamento=CONTRATO&{periodo}&etiqueta=Varejo");

        foreach (var relatorio in new[] { porCliente, porEtiqueta })
        {
            relatorio.GetProperty("linhas").GetArrayLength().Should().Be(2, "o contrato da Padaria e o \"Sem contrato\" dela; sem \"Sem cliente\"");
            var linha = LinhaDo(relatorio, daPadaria);
            Totais(linha).Total.Should().Be(100, "só as horas do período");
            Numeros(linha.GetProperty("comparacoes").EnumerateArray().Single()).Should().Be(await ConsumoAsync(equipe, daPadaria, "2026-10"));
            Totais(relatorio.GetProperty("total")).Total.Should().Be(120);
        }
    }

    [Fact] // F16-38 (RNF-SEG-01): a comparação nunca soma apontamentos ou ajustes de outra empresa
    public async Task Relatorio_PorContrato_OutraEmpresaNaoEntraNasLinhasNemNaComparacao()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        var bancoDeHoras = await ContratoAsync(equipe, padaria, "BANCO_HORAS", 600);
        await ApontarAsync(equipe, await TarefaDoContratoAsync(equipe, padaria, bancoDeHoras), "2026-10-02", 100);
        var deles = await Cenarios.ClienteAsync(outra);
        var contratoDeles = await ContratoAsync(outra, deles, "BANCO_HORAS", 600);
        await ApontarAsync(outra, await TarefaDoContratoAsync(outra, deles, contratoDeles), "2026-10-02", 1000);
        await outra.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/contratos/{contratoDeles}/ajustes", new
        {
            quantidadeMinutos = 9000, motivo = "Recarga", data = "2026-10-03",
        });

        var relatorio = await RelatorioAsync(equipe, "2026-10-01", "2026-10-31");

        var linha = relatorio.GetProperty("linhas").EnumerateArray().Should().ContainSingle().Subject;
        linha.GetProperty("contrato").GetProperty("id").GetGuid().Should().Be(bancoDeHoras);
        Numeros(linha.GetProperty("comparacoes").EnumerateArray().Single()).Should().Be((600, 100, 500, 16));
        Totais(relatorio.GetProperty("total")).Total.Should().Be(100);
    }
}
