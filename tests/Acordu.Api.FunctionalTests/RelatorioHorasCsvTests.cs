using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Application.Empresas;
using Acordu.Domain.Acesso;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Contrato §11g (F16e): <c>GET /relatorios/horas.csv</c>, com os mesmos parâmetros, permissões e erros da rota JSON e o
/// arquivo gerado do mesmo DTO (design do F16, D5); e o contato do portal, a sessão de link e a empresa só leitura nas
/// duas rotas. O relógio dos testes está em 06/10/2026.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed partial class RelatorioHorasCsvTests(ApiFixture api)
{
    private const string Rota = "/api/v1/relatorios/horas";
    private const string RotaCsv = "/api/v1/relatorios/horas.csv";
    private const string CabecalhoDasHoras =
        "Total (min);Total (hh:mm);Faturável (min);Faturável (hh:mm);Não faturável (min);Não faturável (hh:mm)";

    private static readonly string[] Varejo = ["Varejo"];
    private static readonly string[] ColunasDoContrato = ["Cliente", "Contrato", "Início da vigência"];

    private static async Task ApontarAsync(Equipe equipe, Guid tarefa, string data, int minutos, bool faturavel = true, string? token = null) =>
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/apontamentos", new
        {
            tarefaId = tarefa, data, duracaoMinutos = minutos, descricao = "Trabalho", faturavel,
        }, token);

    private static async Task<Guid> TarefaDoClienteAsync(Equipe equipe, Guid cliente) =>
        await Cenarios.TarefaAsync(equipe, await Cenarios.SolicitacaoAsync(equipe, cliente));

    private static async Task<Guid> ContratoAsync(Equipe equipe, Guid cliente, string tipo, int? franquia, string inicio = "2026-09-01") =>
        Cenarios.Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/contratos", new
        {
            clienteId = cliente, tipo, inicio, franquiaMinutos = franquia, sla = Cenarios.Sla(),
        }));

    private static async Task<Guid> TarefaDoContratoAsync(Equipe equipe, Guid cliente, Guid contrato) =>
        await Cenarios.TarefaAsync(equipe, Cenarios.Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/solicitacoes", new
        {
            clienteId = cliente, contratoId = contrato, titulo = "Ajustar banner da campanha", prioridade = "MEDIA",
        })));

    private static async Task<Arquivo> BaixarAsync(Equipe equipe, string consulta = "", string? token = null)
    {
        using var resposta = await equipe.GetAsync(RotaCsv + consulta, token);
        var bytes = await resposta.Content.ReadAsByteArrayAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, "corpo: {0}", Encoding.UTF8.GetString(bytes));
        return new Arquivo(resposta.Content.Headers.ContentType, resposta.Content.Headers.ContentDisposition, resposta.Headers.CacheControl, bytes);
    }

    /// <summary>Linhas do arquivo, sem o BOM e sem a quebra final (os nomes destes testes não têm quebra de linha).</summary>
    private static string[][] Celulas(Arquivo arquivo) =>
        [.. arquivo.Texto.Split("\r\n")[..^1].Select(l => l.Split(';'))];

    private static async Task<string> PapelSoComAsync(Equipe equipe, string nome, params string[] permissoes)
    {
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/papeis", new { nome, permissoes });
        return await equipe.ComPapelAsync(nome);
    }

    [Fact] // F16-43, F16-29, F16-31: as linhas, a ordem e o total da tela, com os filtros
    public async Task Exportar_ComFiltro_MesmasLinhasMesmaOrdemEMesmoTotalDaTela()
    {
        var equipe = await Equipe.CriarAsync(api);
        var nomes = new[] { "Padaria Bom Grão", "Contábil Silva", "Mercado Bom", "Loja Sem Etiqueta" };
        var minutos = new[] { 90, 300, 90, 500 };
        for (var i = 0; i < nomes.Length; i++)
        {
            var cliente = Cenarios.Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", new
            {
                nome = nomes[i], etiquetas = i < 3 ? Varejo : [],
            }));
            var tarefa = await TarefaDoClienteAsync(equipe, cliente);
            await ApontarAsync(equipe, tarefa, "2026-10-02", minutos[i]);
            await ApontarAsync(equipe, tarefa, "2026-10-03", 15, faturavel: false);
        }

        await ApontarAsync(equipe, await Cenarios.TarefaAsync(equipe), "2026-10-02", 60);
        const string consulta = "?de=2026-10-01&ate=2026-10-31&agrupamento=CLIENTE&etiqueta=Varejo";

        var tela = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota + consulta);
        var arquivo = Celulas(await BaixarAsync(equipe, consulta));

        var linhasDaTela = tela.GetProperty("linhas").EnumerateArray()
            .Select(l => new[]
            {
                l.GetProperty("cliente").GetProperty("nome").GetString()!,
                $"{l.GetProperty("totalMinutos").GetInt32()}",
                $"{l.GetProperty("faturavelMinutos").GetInt32()}",
                $"{l.GetProperty("naoFaturavelMinutos").GetInt32()}",
            })
            .ToList();
        linhasDaTela.Select(l => l[0]).Should().Equal("Contábil Silva", "Mercado Bom", "Padaria Bom Grão");
        arquivo[1..^1].Select(c => new[] { c[0], c[1], c[3], c[5] }).Should().BeEquivalentTo(linhasDaTela, o => o.WithStrictOrdering());
        var total = tela.GetProperty("total");
        arquivo[^1].Should().Equal(
            "Total", $"{total.GetProperty("totalMinutos").GetInt32()}", "08:45", $"{total.GetProperty("faturavelMinutos").GetInt32()}",
            "08:00", $"{total.GetProperty("naoFaturavelMinutos").GetInt32()}", "00:45");
    }

    [Fact] // F16-44, D4: a comparação e o "passou" de cada contrato, com os valores da tela; os meses em sublinhas sem horas
    public async Task Exportar_PorContrato_ComparacaoEPassouIguaisAosDaTela()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        var mensal = await ContratoAsync(equipe, padaria, "MENSAL_FIXO", 600, "2026-01-01");
        var banco = await ContratoAsync(equipe, padaria, "BANCO_HORAS", 300);
        var doMensal = await TarefaDoContratoAsync(equipe, padaria, mensal);
        await ApontarAsync(equipe, doMensal, "2026-09-10", 700);
        await ApontarAsync(equipe, doMensal, "2026-10-02", 200);
        await ApontarAsync(equipe, doMensal, "2026-10-02", 30, faturavel: false);
        await ApontarAsync(equipe, await TarefaDoContratoAsync(equipe, padaria, banco), "2026-09-15", 360);
        const string consulta = "?de=2026-09-01&ate=2026-10-31&agrupamento=CONTRATO";

        var tela = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota + consulta);
        var arquivo = Celulas(await BaixarAsync(equipe, consulta));

        arquivo[0][9..].Should().Equal(
            "Comparação", "Contratado (min)", "Contratado (hh:mm)", "Consumido (min)", "Consumido (hh:mm)", "Saldo (min)",
            "Saldo (hh:mm)", "Percentual", "Passou");
        var linhaMensal = tela.GetProperty("linhas")[0];
        var meses = linhaMensal.GetProperty("comparacoes").EnumerateArray().ToList();
        meses.Should().HaveCount(2);
        arquivo[1].Should().Equal(
            "Padaria Bom Grão", "Mensal fixo", "01/01/2026", "930", "15:30", "900", "15:00", "30", "00:30", "", "", "", "", "", "", "", "", "Sim");
        for (var i = 0; i < meses.Count; i++)
        {
            var mes = meses[i];
            var sublinha = arquivo[2 + i];
            sublinha[..9].Should().Equal("Padaria Bom Grão", "Mensal fixo", "01/01/2026", "", "", "", "", "", "");
            sublinha[9].Should().Be(i == 0 ? "Mês 09/2026" : "Mês 10/2026");
            sublinha[10].Should().Be($"{mes.GetProperty("contratadoMinutos").GetInt32()}");
            sublinha[12].Should().Be($"{mes.GetProperty("consumidoMinutos").GetInt32()}");
            sublinha[14].Should().Be($"{mes.GetProperty("saldoMinutos").GetInt32()}");
            sublinha[16].Should().Be($"{mes.GetProperty("percentual").GetInt32()}");
            sublinha[17].Should().Be(mes.GetProperty("passou").GetBoolean() ? "Sim" : "Não");
        }

        arquivo[2][14..16].Should().Equal("-100", "-01:40");
        var acumulado = tela.GetProperty("linhas")[1].GetProperty("comparacoes")[0];
        arquivo[4].Should().Equal(
            "Padaria Bom Grão", "Banco de horas", "01/09/2026", "360", "06:00", "360", "06:00", "0", "00:00", "Até 06/10/2026",
            $"{acumulado.GetProperty("contratadoMinutos").GetInt32()}", "05:00", "360", "06:00", "-60", "-01:00", "120", "Sim");
        arquivo[5].Should().Equal("Total", "", "", "1290", "21:30", "1260", "21:00", "30", "00:30", "", "", "", "", "", "", "", "", "");
        arquivo.Skip(1).SkipLast(1).Where(c => c[3].Length > 0).Sum(c => int.Parse(c[3], System.Globalization.CultureInfo.InvariantCulture))
            .Should().Be(1290, "somar a coluna de minutos dá o total: as sublinhas dos meses não têm horas");
    }

    [Fact] // F16-45, F16-28
    public async Task Exportar_PorContratoSemContratoVer_SemContratadoSaldoPercentualNemPassou()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        var mensal = await ContratoAsync(equipe, padaria, "MENSAL_FIXO", 60);
        await ApontarAsync(equipe, await TarefaDoContratoAsync(equipe, padaria, mensal), "2026-10-02", 200);
        var semContratoVer = await PapelSoComAsync(equipe, "Horas", Permissoes.ApontamentoVer);

        var arquivo = await BaixarAsync(equipe, "?agrupamento=CONTRATO", semContratoVer);

        Celulas(arquivo).Should().AllSatisfy(c => c.Should().HaveCount(9));
        Celulas(arquivo)[0].Should().Equal(ColunasDoContrato.Concat(CabecalhoDasHoras.Split(';')));
        Celulas(arquivo)[1].Should().Equal("Padaria Bom Grão", "Mensal fixo", "01/09/2026", "200", "03:20", "200", "03:20", "0", "00:00");
        arquivo.Texto.Should().NotContainAny("Contratado", "Saldo", "Percentual", "Passou", "Sim", "Não;", "-140");
    }

    [Fact] // F16-46, F16-47, F16-50: BOM, ";", cabeçalho em português, minutos e hh:mm, nome e cabeçalhos da resposta
    public async Task Exportar_Outubro_ArquivoUtf8ComBomNomeDoPeriodoESemCache()
    {
        var equipe = await Equipe.CriarAsync(api);
        var conceicao = await Cenarios.ClienteAsync(equipe, "Açougue São João & Conceição");
        var tarefa = await TarefaDoClienteAsync(equipe, conceicao);
        for (var dia = 1; dia <= 7; dia++)
            await ApontarAsync(equipe, tarefa, $"2026-10-0{dia}", 1290);
        await ApontarAsync(equipe, tarefa, "2026-10-08", 45, faturavel: false);

        var arquivo = await BaixarAsync(equipe, "?de=2026-10-01&ate=2026-10-31&agrupamento=CLIENTE");

        arquivo.Bytes.Take(3).Should().Equal(0xEF, 0xBB, 0xBF);
        arquivo.Tipo!.MediaType.Should().Be("text/csv");
        arquivo.Tipo.CharSet.Should().Be("utf-8");
        arquivo.Disposicao!.DispositionType.Should().Be("attachment");
        arquivo.Disposicao.FileName!.Trim('"').Should().Be("horas-2026-10-01-a-2026-10-31.csv");
        arquivo.Cache!.NoStore.Should().BeTrue();
        arquivo.Texto.Should().Be(
            $"Cliente;{CabecalhoDasHoras}\r\n"
            + "Açougue São João & Conceição;9075;151:15;9030;150:30;45;00:45\r\n"
            + "Total;9075;151:15;9030;150:30;45;00:45\r\n");
        arquivo.Texto.Should().NotContain(OpcoesFornecedor.NomePadrao, "o conteúdo não traz o nome do fornecedor (ADR 0017)");
        arquivo.Disposicao.ToString().Should().NotContain(OpcoesFornecedor.NomePadrao);
    }

    [Fact] // F16-48, F16-49: nomes com fórmula, separador, aspas e quebra de linha
    public async Task Exportar_NomesComFormulaSeparadorAspasEQuebra_TextoNeutralizadoECitadoSemDeslocarColunas()
    {
        var equipe = await Equipe.CriarAsync(api);
        var formula = await Cenarios.ClienteAsync(equipe, "=SOMA(1+1)");
        var aspas = await Cenarios.ClienteAsync(equipe, "Silva; \"Souza\" Ltda");
        var quebra = await Cenarios.ClienteAsync(equipe, "Loja Lua");
        await ApontarAsync(equipe, await TarefaDoClienteAsync(equipe, formula), "2026-10-02", 300);
        await ApontarAsync(equipe, await TarefaDoClienteAsync(equipe, aspas), "2026-10-02", 200);
        await ApontarAsync(equipe, await TarefaDoClienteAsync(equipe, quebra), "2026-10-02", 100);
        var membro = await equipe.ComPapelAsync("Membro");
        await ApontarAsync(equipe, await Cenarios.TarefaAsync(equipe), "2026-10-02", 50, token: membro);
        var pessoa = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu", token: membro)).GetProperty("usuarioId").GetGuid();
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            // O nome com quebra de linha e o da pessoa com "@" não passam pelas telas; vão direto no banco.
            await db.Database.ExecuteSqlAsync($"UPDATE clientes SET nome = {"Loja\nLua"} WHERE id = {quebra}");
            await db.Database.ExecuteSqlAsync($"UPDATE usuarios SET nome = {"@Ana"} WHERE id = {pessoa}");
        }

        var porCliente = (await BaixarAsync(equipe, "?agrupamento=CLIENTE")).Texto;
        var porPessoa = (await BaixarAsync(equipe)).Texto;

        porCliente.Should().Be(
            $"Cliente;{CabecalhoDasHoras}\r\n"
            + "'=SOMA(1+1);300;05:00;300;05:00;0;00:00\r\n"
            + "\"Silva; \"\"Souza\"\" Ltda\";200;03:20;200;03:20;0;00:00\r\n"
            + "\"Loja\nLua\";100;01:40;100;01:40;0;00:00\r\n"
            + "Sem cliente;50;00:50;50;00:50;0;00:00\r\n"
            + "Total;650;10:50;650;10:50;0;00:00\r\n");
        porPessoa.Should().Contain("\r\n'@Ana;50;00:50;");
    }

    [Theory] // F16-51: o mesmo 400 da tela, com errors no campo, e nenhum arquivo
    [InlineData("?de=2025-10-01&ate=2026-10-02", "ate")]
    [InlineData("?de=2026-10-10&ate=2026-10-09", "ate")]
    [InlineData("?de=2026-02-30&ate=2026-03-31", "de")]
    [InlineData("?ate=texto", "ate")]
    [InlineData("?agrupamento=PROJETO", "agrupamento")]
    [InlineData("?clienteId=abc", "clienteId")]
    public async Task Exportar_ParametroInvalido_400ComErroNoCampoSemArquivo(string consulta, string campo)
    {
        var equipe = await Equipe.CriarAsync(api);

        using var resposta = await equipe.GetAsync(RotaCsv + consulta);
        var tela = await equipe.EsperarAsync(HttpStatusCode.BadRequest, HttpMethod.Get, Rota + consulta);

        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        resposta.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        resposta.Content.Headers.ContentDisposition.Should().BeNull();
        var erro = await Equipe.JsonAsync(resposta);
        erro.GetProperty("type").GetString().Should().EndWith("/validacao");
        erro.GetProperty("errors").EnumerateObject().Select(p => p.Name).Should().Equal(campo);
        erro.GetProperty("errors").GetRawText().Should().Be(tela.GetProperty("errors").GetRawText());
    }

    [Fact] // F16-36
    public async Task Exportar_SemApontamentoVer_403SemArquivo()
    {
        var equipe = await Equipe.CriarAsync(api);
        var atendimento = await PapelSoComAsync(equipe, "Atendimento", Permissoes.DashboardVer, Permissoes.ContratoVer, Permissoes.ClienteVer);

        using var resposta = await equipe.GetAsync(RotaCsv + "?agrupamento=PROJETO", atendimento);

        resposta.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        resposta.Content.Headers.ContentDisposition.Should().BeNull();
        (await Equipe.JsonAsync(resposta)).GetProperty("type").GetString().Should().EndWith("/sem-permissao");
    }

    [Fact] // isolamento: cliente de outra empresa dá o 404 da tela, e nada de outra empresa entra no arquivo
    public async Task Exportar_ClienteDeOutraEmpresa_404ENadaDeOutraEmpresaNoArquivo()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        var dali = await Cenarios.ClienteAsync(outra, "Cliente da Outra");
        await ApontarAsync(outra, await TarefaDoClienteAsync(outra, dali), "2026-10-02", 600);
        await ApontarAsync(equipe, await TarefaDoClienteAsync(equipe, await Cenarios.ClienteAsync(equipe)), "2026-10-02", 60);

        using var naoEncontrado = await equipe.GetAsync($"{RotaCsv}?clienteId={dali}");
        var arquivo = await BaixarAsync(equipe, "?agrupamento=CLIENTE");

        naoEncontrado.StatusCode.Should().Be(HttpStatusCode.NotFound);
        naoEncontrado.Content.Headers.ContentDisposition.Should().BeNull();
        arquivo.Texto.Should().NotContain("Cliente da Outra").And.Contain("\r\nTotal;60;01:00;");
    }

    [Fact] // F16-39
    public async Task RelatorioEExportacao_ContatoDoPortal_403()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        await ApontarAsync(equipe, await TarefaDoClienteAsync(equipe, cliente), "2026-10-02", 60);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente);

        await NegadasAsync(equipe, contato.Token);
    }

    [Fact] // F16-40
    public async Task RelatorioEExportacao_SessaoDeLink_403()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var solicitacao = await Cenarios.SolicitacaoAsync(equipe, cliente);
        await ApontarAsync(equipe, await Cenarios.TarefaAsync(equipe, solicitacao), "2026-10-02", 60);
        var contato = Cenarios.Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos", new
        {
            nome = "Carlos Prado", email = $"contato-{Guid.NewGuid():N}@bomgrao.com.br",
        }));
        var link = (await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/acessos-portal", new { contatoId = contato }))
            .GetProperty("link").GetString()!;
        using var http = api.NovoHttp();
        using var troca = await http.PostAsJsonAsync(
            new Uri("/api/v1/auth/portal/link", UriKind.Relative), new { token = TokenDoLink().Match(link).Groups[1].Value });
        troca.StatusCode.Should().Be(HttpStatusCode.OK);
        var sessao = (await Equipe.JsonAsync(troca)).GetProperty("accessToken").GetString()!;

        await NegadasAsync(equipe, sessao);
    }

    [Theory] // F16-42
    [InlineData("VENCIDA")]
    [InlineData("CANCELADA")]
    public async Task RelatorioEExportacao_EmpresaSoLeitura_RespondemNormalmente(string situacao)
    {
        var equipe = await Equipe.CriarAsync(api);
        var leitor = await equipe.ComPapelAsync("Leitor");
        await ApontarAsync(equipe, await TarefaDoClienteAsync(equipe, await Cenarios.ClienteAsync(equipe)), "2026-10-02", 75);
        var antes = await BaixarAsync(equipe, "?agrupamento=CLIENTE");
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            var desde = api.Relogio.Agora.ToUniversalTime();
            await db.Database.ExecuteSqlAsync(
                $"UPDATE tenants SET situacao = {situacao}, somente_leitura_desde = {desde} WHERE id = {equipe.TenantId}");
        }

        var tela = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?agrupamento=CLIENTE", token: leitor);
        var arquivo = await BaixarAsync(equipe, "?agrupamento=CLIENTE", leitor);

        tela.GetProperty("total").GetProperty("totalMinutos").GetInt32().Should().Be(75);
        arquivo.Texto.Should().Be(antes.Texto);
    }

    /// <summary>As duas rotas recusam com 403 (rota interna, contrato §1) e não entregam arquivo.</summary>
    private static async Task NegadasAsync(Equipe equipe, string token)
    {
        foreach (var rota in new[] { Rota, RotaCsv, $"{Rota}?agrupamento=CLIENTE", $"{RotaCsv}?agrupamento=CONTRATO" })
        {
            using var resposta = await equipe.GetAsync(rota, token);
            var corpo = await resposta.Content.ReadAsStringAsync();
            resposta.StatusCode.Should().Be(HttpStatusCode.Forbidden, "rota {0}", rota);
            resposta.Content.Headers.ContentDisposition.Should().BeNull();
            corpo.Should().NotContain("totalMinutos").And.NotContain("Total (min)");
        }
    }

    [GeneratedRegex(@"/portal/l/([A-Za-z0-9_-]{43})$")]
    private static partial Regex TokenDoLink();

    private sealed record Arquivo(
        System.Net.Http.Headers.MediaTypeHeaderValue? Tipo,
        System.Net.Http.Headers.ContentDispositionHeaderValue? Disposicao,
        System.Net.Http.Headers.CacheControlHeaderValue? Cache,
        byte[] Bytes)
    {
        public string Texto => Encoding.UTF8.GetString(Bytes, 3, Bytes.Length - 3);
    }
}
