using System.Net;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Domain.Acesso;
using Acordu.Domain.Entities;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Contrato §5 (F19l; design do F19, D6): <c>GET /contratos/{id}/evolucao?ate=yyyy-MM</c>, os meses de
/// <c>[ate − 11, ate]</c> na vigência (F19-76), cada um igual ao <c>GET /contratos/{id}/consumo</c> daquele mês (rota
/// com rota), o <c>404</c> do contrato (F19-80), o <c>400</c> em <c>errors.ate</c> (F19-104), a permissão e o portal.
/// O relógio dos testes está em 06/10/2026: outubro é o mês corrente.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class EvolucaoConsumoContratoTests(ApiFixture api)
{
    private static string Rota(Guid contrato, string? ate = null) =>
        $"/api/v1/contratos/{contrato}/evolucao" + (ate is null ? string.Empty : $"?ate={Uri.EscapeDataString(ate)}");

    private static async Task<Guid> ContratoAsync(Equipe equipe, Guid cliente, string tipo, int? franquia, string inicio) =>
        Cenarios.Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/contratos", new
        {
            clienteId = cliente, tipo, inicio, franquiaMinutos = franquia, sla = Cenarios.Sla(),
        }));

    private static async Task<Guid> TarefaDoContratoAsync(Equipe equipe, Guid cliente, Guid contrato) =>
        await Cenarios.TarefaAsync(equipe, Cenarios.Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/solicitacoes", new
        {
            clienteId = cliente, contratoId = contrato, titulo = "Ajustar banner da campanha", prioridade = "MEDIA",
        })));

    private static async Task ApontarAsync(Equipe equipe, Guid tarefa, string data, int minutos, bool faturavel = true) =>
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/apontamentos", new
        {
            tarefaId = tarefa, data, duracaoMinutos = minutos, descricao = "Trabalho", faturavel,
        });

    private static List<string> Periodos(JsonElement evolucao) =>
        [.. evolucao.GetProperty("meses").EnumerateArray().Select(m => m.GetProperty("periodo").GetString()!)];

    /// <summary>Cada mês da evolução é, campo a campo, o <c>GET /contratos/{id}/consumo</c> daquele mês.</summary>
    private static async Task DeveSerIgualAoConsumoDeCadaMesAsync(Equipe equipe, Guid contrato, JsonElement evolucao)
    {
        foreach (var mes in evolucao.GetProperty("meses").EnumerateArray())
        {
            var periodo = mes.GetProperty("periodo").GetString();
            var consumo = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/contratos/{contrato}/consumo?periodo={periodo}");
            mes.GetRawText().Should().Be(consumo.GetRawText(), "o mês {0} da evolução é o consumo daquele mês", periodo);
        }
    }

    [Fact] // F19-76: menos de 12 meses de vigência → só desde o mês do início, até o mês corrente (padrão)
    public async Task Evolucao_ContratoComMenosDeDozeMeses_SoOsMesesDaVigenciaIguaisAoConsumo()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        var mensal = await ContratoAsync(equipe, padaria, "MENSAL_FIXO", 600, "2026-05-15");
        var tarefa = await TarefaDoContratoAsync(equipe, padaria, mensal);
        await ApontarAsync(equipe, tarefa, "2026-05-20", 700);
        await ApontarAsync(equipe, tarefa, "2026-09-02", 200);
        await ApontarAsync(equipe, tarefa, "2026-09-03", 45, faturavel: false);
        await ApontarAsync(equipe, tarefa, "2026-10-01", 120);

        var evolucao = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota(mensal));

        evolucao.GetProperty("contratoId").GetGuid().Should().Be(mensal);
        evolucao.GetProperty("tipo").GetString().Should().Be("MENSAL_FIXO");
        evolucao.GetProperty("ate").GetString().Should().Be("2026-10", "sem ate, o mês corrente no fuso da empresa");
        Periodos(evolucao).Should().Equal("2026-05", "2026-06", "2026-07", "2026-08", "2026-09", "2026-10");
        await DeveSerIgualAoConsumoDeCadaMesAsync(equipe, mensal, evolucao);
        evolucao.GetProperty("meses")[0].GetProperty("saldoMinutos").GetInt32().Should().Be(-100, "maio passou da franquia");
    }

    [Fact] // F19-76: contrato encerrado → nenhum mês depois do fim, mesmo pedindo um mês depois dele
    public async Task Evolucao_ContratoEncerrado_NenhumMesDepoisDoFim()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        var banco = await ContratoAsync(equipe, padaria, "BANCO_HORAS", 1200, "2026-02-01");
        var tarefa = await TarefaDoContratoAsync(equipe, padaria, banco);
        await ApontarAsync(equipe, tarefa, "2026-03-10", 500);
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/contratos/{banco}/ajustes", new
        {
            quantidadeMinutos = 300, motivo = "Recarga", data = "2026-04-01",
        });
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/contratos/{banco}/encerramento", new { data = "2026-10-06" });

        var evolucao = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota(banco, "2027-03"));

        Periodos(evolucao).Should().Equal(["2026-04", "2026-05", "2026-06", "2026-07", "2026-08", "2026-09", "2026-10"],
            "a janela de abril de 2026 a março de 2027 só tem de abril a outubro na vigência");
        await DeveSerIgualAoConsumoDeCadaMesAsync(equipe, banco, evolucao);
        evolucao.GetProperty("meses")[0].GetProperty("saldoMinutos").GetInt32().Should().Be(1000, "1200 + 300 − 500, acumulado desde março");
    }

    [Fact] // F19-76: contrato com mais de 12 meses → os 12 até o pedido
    public async Task Evolucao_VigenciaLonga_DozeMesesAteOPedido()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        var avulso = await ContratoAsync(equipe, padaria, "AVULSO", null, "2024-01-01");

        var evolucao = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota(avulso, "2026-09"));

        Periodos(evolucao).Should().HaveCount(12).And.StartWith("2025-10").And.EndWith("2026-09");
        await DeveSerIgualAoConsumoDeCadaMesAsync(equipe, avulso, evolucao);
    }

    [Fact] // F19-80: contrato de outra empresa ou que não existe → o 404 de hoje, sem número dele
    public async Task Evolucao_ContratoDeOutraEmpresaOuInexistente_404SemNumeros()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        var mensal = await ContratoAsync(equipe, padaria, "MENSAL_FIXO", 600, "2026-01-01");
        await ApontarAsync(equipe, await TarefaDoContratoAsync(equipe, padaria, mensal), "2026-10-02", 437);

        foreach (var (quem, rota) in new[]
        {
            (outra, Rota(mensal)), (outra, Rota(mensal, "2026-10")), (equipe, Rota(Guid.NewGuid())), (equipe, Rota(Guid.NewGuid(), "2026-10")),
        })
        {
            var problema = await quem.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Get, rota);

            problema.GetProperty("type").GetString().Should().EndWith("/nao-encontrado");
            problema.TryGetProperty("meses", out _).Should().BeFalse();
            // o traceId é hexadecimal aleatório e pode conter "437" por acaso: confere o corpo sem ele
            var corpo = string.Concat(problema.EnumerateObject().Where(c => c.Name != "traceId").Select(c => c.Value.ToString()));
            corpo.Should().NotContain("437").And.NotContain("Padaria").And.NotContain("consumido");
        }

        await outra.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Get, $"/api/v1/contratos/{mensal}/consumo");
    }

    [Theory] // F19-104: mês inválido → 400 em errors.ate, sem número
    [InlineData("2026-13")]
    [InlineData("13/2026")]
    [InlineData("abc")]
    [InlineData("2026-1")]
    [InlineData("2026-10-01")]
    public async Task Evolucao_AteInvalido_400EmErrorsAteSemNumeros(string ate)
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        var mensal = await ContratoAsync(equipe, padaria, "MENSAL_FIXO", 600, "2026-01-01");

        var problema = await equipe.EsperarAsync(HttpStatusCode.BadRequest, HttpMethod.Get, Rota(mensal, ate));

        problema.GetProperty("type").GetString().Should().EndWith("/validacao");
        problema.GetProperty("errors").EnumerateObject().Select(c => c.Name).Should().Equal("ate");
        problema.TryGetProperty("meses", out _).Should().BeFalse();
    }

    [Fact] // F19-76: janela toda fora da vigência (antes do início ou depois do fim) → 200 com meses vazio
    public async Task Evolucao_JanelaForaDaVigencia_200ComMesesVazio()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        var encerrado = await ContratoAsync(equipe, padaria, "AVULSO", null, "2026-03-01");
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/contratos/{encerrado}/encerramento", new { data = "2026-05-10" });
        var aberto = await ContratoAsync(equipe, padaria, "AVULSO", null, "2026-08-01");

        var depoisDoFim = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota(encerrado, "2028-05"));
        var antesDoInicio = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota(aberto, "2026-01"));

        depoisDoFim.GetProperty("meses").GetArrayLength().Should().Be(0);
        antesDoInicio.GetProperty("meses").GetArrayLength().Should().Be(0);
    }

    [Fact] // D6: mês pedido no futuro (depois de hoje) → cada mês igual ao consumo dele, com o corte em hoje
    public async Task Evolucao_AteNoFuturo_CadaMesIgualAoConsumoComCorteEmHoje()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        var banco = await ContratoAsync(equipe, padaria, "BANCO_HORAS", 1200, "2026-06-01");
        var tarefa = await TarefaDoContratoAsync(equipe, padaria, banco);
        await ApontarAsync(equipe, tarefa, "2026-09-10", 400);
        await ApontarAsync(equipe, tarefa, "2026-10-02", 100);
        await ApontarAsync(equipe, tarefa, "2026-11-20", 250);

        var evolucao = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota(banco, "2026-12"));

        evolucao.GetProperty("ate").GetString().Should().Be("2026-12");
        Periodos(evolucao).Should().Equal("2026-06", "2026-07", "2026-08", "2026-09", "2026-10", "2026-11", "2026-12");
        await DeveSerIgualAoConsumoDeCadaMesAsync(equipe, banco, evolucao);
    }

    [Fact] // ordem das recusas: 400 em errors.ate antes do 404 (contrato inexistente ou de outra empresa)
    public async Task Evolucao_AteInvalidoEContratoInexistente_400AntesDe404()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        var mensal = await ContratoAsync(equipe, padaria, "MENSAL_FIXO", 600, "2026-01-01");

        foreach (var (quem, contrato) in new[] { (equipe, Guid.NewGuid()), (outra, mensal) })
        {
            var problema = await quem.EsperarAsync(HttpStatusCode.BadRequest, HttpMethod.Get, Rota(contrato, "2026-13"));

            problema.GetProperty("errors").EnumerateObject().Select(c => c.Name).Should().Equal("ate");
        }
    }

    [Theory] // extremos do calendário: nunca 500
    [InlineData("0000-01", HttpStatusCode.BadRequest)]
    [InlineData("0000-12", HttpStatusCode.BadRequest)]
    [InlineData("10000-01", HttpStatusCode.BadRequest)]
    [InlineData("2026-00", HttpStatusCode.BadRequest)]
    [InlineData("0001-01", HttpStatusCode.OK)]
    [InlineData("0001-11", HttpStatusCode.OK)]
    [InlineData("9999-12", HttpStatusCode.OK)]
    public async Task Evolucao_AteNosExtremosDoCalendario_SemErro500(string ate, HttpStatusCode esperado)
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        var mensal = await ContratoAsync(equipe, padaria, "MENSAL_FIXO", 600, "2026-01-01");

        var resposta = await equipe.EsperarAsync(esperado, HttpMethod.Get, Rota(mensal, ate));

        if (esperado == HttpStatusCode.OK)
            resposta.GetProperty("meses").GetArrayLength().Should().Be(ate == "9999-12" ? 12 : 0, "só os meses na vigência (contrato aberto desde 2026)");
        else
            resposta.GetProperty("errors").EnumerateObject().Select(c => c.Name).Should().Equal("ate");
    }

    [Fact] // casos obrigatórios: sem contrato.ver → 403 antes de validar o mês e de procurar o contrato
    public async Task Evolucao_SemContratoVer_403AntesDeQualquerConferencia()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        var mensal = await ContratoAsync(equipe, padaria, "MENSAL_FIXO", 600, "2026-01-01");
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/papeis", new
        {
            nome = "Atendimento", permissoes = new[] { Permissoes.ClienteVer, Permissoes.SolicitacaoVer, Permissoes.ApontamentoVer },
        });
        var semContratoVer = await equipe.ComPapelAsync("Atendimento");

        foreach (var rota in new[] { Rota(mensal), Rota(mensal, "abc"), Rota(Guid.NewGuid()) })
        {
            var problema = await equipe.EsperarAsync(HttpStatusCode.Forbidden, HttpMethod.Get, rota, token: semContratoVer);

            problema.GetProperty("type").GetString().Should().EndWith("/sem-permissao");
        }

        var leitor = await equipe.ComPapelAsync(Papel.NomeLeitor);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota(mensal), token: leitor);
    }

    [Fact] // ADR 0002: o contato do portal, mesmo do cliente do contrato, não alcança a rota interna (403, nada lido)
    public async Task Evolucao_ContatoDoPortal_403()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        var mensal = await ContratoAsync(equipe, padaria, "MENSAL_FIXO", 600, "2026-01-01");
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, padaria);

        var problema = await equipe.EsperarAsync(HttpStatusCode.Forbidden, HttpMethod.Get, Rota(mensal), token: contato.Token);

        problema.TryGetProperty("meses", out _).Should().BeFalse();
    }
}
