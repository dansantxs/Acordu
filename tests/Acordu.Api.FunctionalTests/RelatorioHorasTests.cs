using System.Net;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Domain.Acesso;
using Acordu.Domain.Entities;
using Acordu.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Contrato §11g (F16a, F16b): <c>GET /relatorios/horas</c> com período, validação em campo, totais, agrupamento por
/// pessoa e por cliente, filtros, permissão e isolamento. O relógio dos testes está em 06/10/2026.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class RelatorioHorasTests(ApiFixture api)
{
    private const string Rota = "/api/v1/relatorios/horas";

    private static async Task<Guid> ApontarAsync(Equipe equipe, Guid tarefa, string data, int minutos, bool faturavel = true, string? token = null) =>
        Cenarios.Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/apontamentos", new
        {
            tarefaId = tarefa, data, duracaoMinutos = minutos, descricao = "Trabalho", faturavel,
        }, token));

    private static async Task<Guid> UsuarioAsync(Equipe equipe, string? token = null) =>
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu", token: token)).GetProperty("usuarioId").GetGuid();

    private static async Task<Guid> ClienteComAsync(Equipe equipe, string nome, Guid? responsavelId, params string[] etiquetas) =>
        Cenarios.Id(await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", new { nome, responsavelId, etiquetas }));

    private static async Task<Guid> TarefaDoClienteAsync(Equipe equipe, Guid cliente) =>
        await Cenarios.TarefaAsync(equipe, await Cenarios.SolicitacaoAsync(equipe, cliente));

    private static List<Guid?> Clientes(JsonElement relatorio) =>
        [.. relatorio.GetProperty("linhas").EnumerateArray()
            .Select(l => l.GetProperty("cliente").ValueKind == JsonValueKind.Null ? (Guid?)null : l.GetProperty("cliente").GetProperty("id").GetGuid())];

    private static (int Total, int Faturavel, int NaoFaturavel) Totais(JsonElement elemento) => (
        elemento.GetProperty("totalMinutos").GetInt32(),
        elemento.GetProperty("faturavelMinutos").GetInt32(),
        elemento.GetProperty("naoFaturavelMinutos").GetInt32());

    [Fact] // F16-01, F16-03, F16-04
    public async Task Relatorio_SemPeriodo_MesCorrenteComTotaisDasLinhas()
    {
        var equipe = await Equipe.CriarAsync(api);
        var tarefa = await Cenarios.TarefaAsync(equipe);
        await ApontarAsync(equipe, tarefa, "2026-09-30", 400);
        await ApontarAsync(equipe, tarefa, "2026-10-01", 90);
        await ApontarAsync(equipe, tarefa, "2026-10-06", 30, faturavel: false);
        await ApontarAsync(equipe, tarefa, "2026-10-31", 15);
        await ApontarAsync(equipe, tarefa, "2026-11-01", 700);

        var relatorio = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota);

        relatorio.GetProperty("de").GetString().Should().Be("2026-10-01");
        relatorio.GetProperty("ate").GetString().Should().Be("2026-10-31");
        relatorio.GetProperty("agrupamento").GetString().Should().Be("PESSOA");
        var linha = relatorio.GetProperty("linhas").EnumerateArray().Should().ContainSingle().Subject;
        linha.GetProperty("pessoa").GetProperty("nome").GetString().Should().Be("Pessoa da equipe");
        linha.GetProperty("cliente").ValueKind.Should().Be(JsonValueKind.Null);
        Totais(linha).Should().Be((135, 105, 30));
        Totais(relatorio.GetProperty("total")).Should().Be((135, 105, 30));
    }

    [Fact] // F16-02, F16-07
    public async Task Relatorio_PeriodoDe366Dias_EntramAsBordasEFicamForaOsVizinhos()
    {
        var equipe = await Equipe.CriarAsync(api);
        var tarefa = await Cenarios.TarefaAsync(equipe);
        await ApontarAsync(equipe, tarefa, "2025-10-05", 1);
        await ApontarAsync(equipe, tarefa, "2025-10-06", 10);
        await ApontarAsync(equipe, tarefa, "2026-10-06", 100);
        await ApontarAsync(equipe, tarefa, "2026-10-07", 1000);

        var relatorio = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?de=2025-10-06&ate=2026-10-06");

        relatorio.GetProperty("ate").GetString().Should().Be("2026-10-06");
        Totais(relatorio.GetProperty("total")).Should().Be((110, 110, 0));
    }

    [Fact] // F16-05
    public async Task Relatorio_PeriodoSemApontamentos_SemLinhasETotaisZero()
    {
        var equipe = await Equipe.CriarAsync(api);
        await ApontarAsync(equipe, await Cenarios.TarefaAsync(equipe), "2026-10-02", 60);

        var relatorio = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?de=2026-09-01&ate=2026-09-30&agrupamento=CLIENTE");

        relatorio.GetProperty("linhas").GetArrayLength().Should().Be(0);
        Totais(relatorio.GetProperty("total")).Should().Be((0, 0, 0));
    }

    [Fact] // F16-06
    public async Task Relatorio_ApontamentoEditadoOuExcluido_RefleteOEstadoAtual()
    {
        var equipe = await Equipe.CriarAsync(api);
        var tarefa = await Cenarios.TarefaAsync(equipe);
        var movido = await ApontarAsync(equipe, tarefa, "2026-10-02", 60);
        var alterado = await ApontarAsync(equipe, tarefa, "2026-10-03", 30);
        var excluido = await ApontarAsync(equipe, tarefa, "2026-10-04", 45);
        var antes = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota);
        Totais(antes.GetProperty("total")).Total.Should().Be(135);

        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Patch, $"/api/v1/apontamentos/{movido}", new
        {
            data = "2026-09-28", duracaoMinutos = 60, descricao = "Trabalho", faturavel = true, visivelCliente = false,
        });
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Patch, $"/api/v1/apontamentos/{alterado}", new
        {
            data = "2026-10-03", duracaoMinutos = 50, descricao = "Trabalho", faturavel = false, visivelCliente = false,
        });
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/apontamentos/{excluido}");
        var depois = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota);

        Totais(depois.GetProperty("total")).Should().Be((50, 0, 50));
    }

    [Theory] // F16-08 a F16-11
    [InlineData("?de=2025-10-01&ate=2026-10-02", "ate")]
    [InlineData("?de=2025-01-01", "ate")]
    [InlineData("?de=2026-10-10&ate=2026-10-09", "ate")]
    [InlineData("?de=2026-02-30&ate=2026-03-31", "de")]
    [InlineData("?de=texto", "de")]
    [InlineData("?de=2026-10-01&ate=2026-13-01", "ate")]
    [InlineData("?ate=31%2F10%2F2026", "ate")]
    [InlineData("?agrupamento=PROJETO", "agrupamento")]
    [InlineData("?agrupamento=CONTRATO", "agrupamento")] // premissa do F16a: CONTRATO só vale a partir do F16d
    public async Task Relatorio_ParametroInvalido_400ComErroNoCampo(string consulta, string campo)
    {
        var equipe = await Equipe.CriarAsync(api);

        var erro = await equipe.EsperarAsync(HttpStatusCode.BadRequest, HttpMethod.Get, Rota + consulta);

        erro.GetProperty("type").GetString().Should().EndWith("/validacao");
        erro.GetProperty("errors").EnumerateObject().Select(p => p.Name).Should().Equal(campo);
    }

    [Fact] // F16-12
    public async Task Relatorio_PorPessoa_UmaLinhaPorPessoaDoMaiorTotalParaOMenor()
    {
        var equipe = await Equipe.CriarAsync(api);
        var tarefa = await Cenarios.TarefaAsync(equipe);
        var membro = await equipe.ComPapelAsync("Membro");
        var outro = await equipe.ComPapelAsync("Membro");
        await ApontarAsync(equipe, tarefa, "2026-10-02", 60);
        await ApontarAsync(equipe, tarefa, "2026-10-02", 200, token: membro);
        await ApontarAsync(equipe, tarefa, "2026-10-03", 20, faturavel: false, token: outro);
        await ApontarAsync(equipe, tarefa, "2026-10-04", 10, token: outro);

        var relatorio = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?agrupamento=pessoa");

        var pessoas = relatorio.GetProperty("linhas").EnumerateArray()
            .Select(l => (l.GetProperty("pessoa").GetProperty("id").GetGuid(), l.GetProperty("totalMinutos").GetInt32()))
            .ToList();
        pessoas.Should().Equal(
            (await UsuarioAsync(equipe, membro), 200),
            (await UsuarioAsync(equipe), 60),
            (await UsuarioAsync(equipe, outro), 30));
    }

    [Fact] // F16-13
    public async Task Relatorio_PessoaQueSaiuDaEquipe_ApareceComONomeEAsHorasContam()
    {
        var equipe = await Equipe.CriarAsync(api);
        var tarefa = await Cenarios.TarefaAsync(equipe);
        var membro = await equipe.ComPapelAsync("Membro");
        var saiu = await UsuarioAsync(equipe, membro);
        await ApontarAsync(equipe, tarefa, "2026-10-02", 75, token: membro);
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/usuarios/{saiu}");

        var relatorio = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota);

        var linha = relatorio.GetProperty("linhas").EnumerateArray().Should().ContainSingle().Subject;
        linha.GetProperty("pessoa").GetProperty("id").GetGuid().Should().Be(saiu);
        linha.GetProperty("pessoa").GetProperty("nome").GetString().Should().Be("Pessoa da equipe");
        Totais(relatorio.GetProperty("total")).Total.Should().Be(75);
    }

    [Fact] // F16-14, F16-15
    public async Task Relatorio_PorCliente_ClienteInativoComoOsDemaisESemCliente()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        var contabil = await Cenarios.ClienteAsync(equipe, "Contábil Silva");
        var daPadaria = await Cenarios.TarefaAsync(equipe, await Cenarios.SolicitacaoAsync(equipe, padaria));
        var daContabil = await Cenarios.TarefaAsync(equipe, await Cenarios.SolicitacaoAsync(equipe, contabil));
        var avulsa = await Cenarios.TarefaAsync(equipe);
        await ApontarAsync(equipe, daPadaria, "2026-10-02", 60);
        await ApontarAsync(equipe, daContabil, "2026-10-02", 300, faturavel: false);
        await ApontarAsync(equipe, avulsa, "2026-10-03", 90);
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{contabil}");

        var relatorio = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?agrupamento=CLIENTE");

        relatorio.GetProperty("agrupamento").GetString().Should().Be("CLIENTE");
        var linhas = relatorio.GetProperty("linhas").EnumerateArray().ToList();
        linhas.Should().HaveCount(3);
        linhas[0].GetProperty("cliente").GetProperty("nome").GetString().Should().Be("Contábil Silva");
        Totais(linhas[0]).Should().Be((300, 0, 300));
        linhas[1].GetProperty("cliente").ValueKind.Should().Be(JsonValueKind.Null, "a tarefa avulsa vai na linha \"Sem cliente\"");
        Totais(linhas[1]).Should().Be((90, 90, 0));
        linhas[2].GetProperty("cliente").GetProperty("id").GetGuid().Should().Be(padaria);
        linhas.Should().AllSatisfy(l => l.GetProperty("pessoa").ValueKind.Should().Be(JsonValueKind.Null));
        Totais(relatorio.GetProperty("total")).Should().Be((450, 150, 300));
    }

    [Fact] // F16-35
    public async Task Relatorio_SemApontamentoVer_403()
    {
        var equipe = await Equipe.CriarAsync(api);
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/papeis", new
        {
            nome = "Atendimento", permissoes = new[] { Permissoes.DashboardVer, Permissoes.ContratoVer, Permissoes.ClienteVer },
        });
        var atendimento = await equipe.ComPapelAsync("Atendimento");

        var erro = await equipe.EsperarAsync(HttpStatusCode.Forbidden, HttpMethod.Get, $"{Rota}?agrupamento=PROJETO", token: atendimento);

        erro.GetProperty("type").GetString().Should().EndWith("/sem-permissao");
    }

    [Theory] // F16-37
    [InlineData("Membro")]
    [InlineData("Leitor")]
    public async Task Relatorio_PapelPadraoComApontamentoVer_VeAsHorasDeTodaAEquipe(string papel)
    {
        var equipe = await Equipe.CriarAsync(api);
        var tarefa = await Cenarios.TarefaAsync(equipe);
        var colega = await equipe.ComPapelAsync("Membro");
        await ApontarAsync(equipe, tarefa, "2026-10-02", 60);
        await ApontarAsync(equipe, tarefa, "2026-10-02", 40, token: colega);
        var token = await equipe.ComPapelAsync(papel);

        var relatorio = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota, token: token);

        relatorio.GetProperty("linhas").GetArrayLength().Should().Be(2);
        Totais(relatorio.GetProperty("total")).Total.Should().Be(100);
    }

    [Fact] // F16-38
    public async Task Relatorio_PessoaNasDuasEmpresas_CadaEmpresaSoComOQueEDela()
    {
        var a = await Equipe.CriarAsync(api);
        var b = await Equipe.CriarAsync(api);
        var membro = await a.ComPapelAsync("Membro");
        var pessoa = await UsuarioAsync(a, membro);
        var tarefaA = await Cenarios.TarefaAsync(a, await Cenarios.SolicitacaoAsync(a, await Cenarios.ClienteAsync(a)));
        await ApontarAsync(a, tarefaA, "2026-10-02", 60, token: membro);
        var tarefaB = await Cenarios.TarefaAsync(b, await Cenarios.SolicitacaoAsync(b, await Cenarios.ClienteAsync(b)));
        await ApontarAsync(b, tarefaB, "2026-10-02", 500);
        await using (var db = api.DaEquipe(b.TenantId))
        {
            // A mesma pessoa também é da empresa B e apontou lá.
            var membroDeB = (await db.Papeis.ToListAsync()).Single(p => p.Nome == "Membro");
            db.Add(Vinculo.Criar(Guid.NewGuid(), pessoa, membroDeB));
            var tarefa = await db.Tarefas.SingleAsync(t => t.Id == tarefaB);
            db.Add(Apontamento.Registrar(
                Guid.NewGuid(), b.TenantId, tarefaB, tarefa.ClienteId, pessoa, null, new DateOnly(2026, 10, 3), Duracao.FromMinutos(240),
                "Trabalho em B", null, true, null, []));
            await db.SaveChangesAsync();
        }

        foreach (var agrupamento in new[] { "PESSOA", "CLIENTE" })
        {
            var emA = await a.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?agrupamento={agrupamento}");
            var emB = await b.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?agrupamento={agrupamento}");

            Totais(emA.GetProperty("total")).Total.Should().Be(60, "em A nada de B soma ({0})", agrupamento);
            emA.GetProperty("linhas").GetArrayLength().Should().Be(1);
            Totais(emB.GetProperty("total")).Total.Should().Be(740, "em B nada de A soma ({0})", agrupamento);
        }

        var porPessoaEmB = await b.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota);
        porPessoaEmB.GetProperty("linhas").EnumerateArray()
            .Single(l => l.GetProperty("pessoa").GetProperty("id").GetGuid() == pessoa)
            .GetProperty("totalMinutos").GetInt32().Should().Be(240);
    }

    [Fact] // contrato §1: rota interna, o contato do portal recebe 403 (F16-39 completo no F16e, com a exportação)
    public async Task Relatorio_ContatoDoPortal_403()
    {
        var equipe = await Equipe.CriarAsync(api);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, await Cenarios.ClienteAsync(equipe));

        await equipe.EsperarAsync(HttpStatusCode.Forbidden, HttpMethod.Get, Rota, token: contato.Token);
    }

    [Fact] // F16-29
    public async Task Relatorio_FiltroPorCliente_SoOsApontamentosDeleEmQualquerAgrupamento()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await Cenarios.ClienteAsync(equipe);
        var contabil = await Cenarios.ClienteAsync(equipe, "Contábil Silva");
        var membro = await equipe.ComPapelAsync("Membro");
        var daPadaria = await TarefaDoClienteAsync(equipe, padaria);
        await ApontarAsync(equipe, daPadaria, "2026-10-02", 60);
        await ApontarAsync(equipe, daPadaria, "2026-10-03", 20, faturavel: false, token: membro);
        await ApontarAsync(equipe, await TarefaDoClienteAsync(equipe, contabil), "2026-10-02", 300);
        await ApontarAsync(equipe, await Cenarios.TarefaAsync(equipe), "2026-10-02", 90);

        var porPessoa = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?clienteId={padaria}");
        var porCliente = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?agrupamento=CLIENTE&clienteId={padaria}");

        Totais(porPessoa.GetProperty("total")).Should().Be((80, 60, 20));
        porPessoa.GetProperty("linhas").GetArrayLength().Should().Be(2);
        Totais(porCliente.GetProperty("total")).Should().Be((80, 60, 20));
        Clientes(porCliente).Should().Equal(padaria);
    }

    [Fact] // F16-30
    public async Task Relatorio_ClienteDeOutraEmpresaOuInexistente_404IgualSemRevelar()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        var dali = await Cenarios.ClienteAsync(outra);
        await ApontarAsync(outra, await TarefaDoClienteAsync(outra, dali), "2026-10-02", 60);

        var deOutra = await equipe.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Get, $"{Rota}?clienteId={dali}");
        var inexistente = await equipe.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Get, $"{Rota}?clienteId={Guid.NewGuid()}");

        deOutra.GetProperty("type").GetString().Should().EndWith("/nao-encontrado");
        deOutra.GetProperty("detail").GetString().Should().Be(inexistente.GetProperty("detail").GetString());
        deOutra.GetProperty("title").GetString().Should().Be(inexistente.GetProperty("title").GetString());
        (await outra.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?clienteId={dali}"))
            .GetProperty("total").GetProperty("totalMinutos").GetInt32().Should().Be(60, "na própria empresa o filtro vale");
    }

    [Fact] // F16-30: ordem das conferências, permissão → 404 do cliente → 400 dos parâmetros
    public async Task Relatorio_ClienteDeOutraEmpresa_403Antes404Antes400()
    {
        var equipe = await Equipe.CriarAsync(api);
        var dali = await Cenarios.ClienteAsync(await Equipe.CriarAsync(api));
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/papeis", new
        {
            nome = "Atendimento", permissoes = new[] { Permissoes.ClienteVer },
        });
        var atendimento = await equipe.ComPapelAsync("Atendimento");
        var consulta = $"{Rota}?clienteId={dali}&de=texto&agrupamento=PROJETO&responsavelId=x";

        var semPermissao = await equipe.EsperarAsync(HttpStatusCode.Forbidden, HttpMethod.Get, consulta, token: atendimento);
        var naoEncontrado = await equipe.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Get, consulta);

        semPermissao.GetProperty("type").GetString().Should().EndWith("/sem-permissao");
        naoEncontrado.GetProperty("type").GetString().Should().EndWith("/nao-encontrado");
    }

    [Theory] // dado inválido: identificador que não é Guid sai no campo
    [InlineData("?clienteId=abc", "clienteId")]
    [InlineData("?responsavelId=123", "responsavelId")]
    public async Task Relatorio_IdentificadorInvalido_400ComErroNoCampo(string consulta, string campo)
    {
        var equipe = await Equipe.CriarAsync(api);

        var erro = await equipe.EsperarAsync(HttpStatusCode.BadRequest, HttpMethod.Get, Rota + consulta);

        erro.GetProperty("type").GetString().Should().EndWith("/validacao");
        erro.GetProperty("errors").EnumerateObject().Select(p => p.Name).Should().Equal(campo);
    }

    [Fact] // F16-31
    public async Task Relatorio_FiltroPorEtiqueta_GrafiaExataESemOsSemCliente()
    {
        var equipe = await Equipe.CriarAsync(api);
        var loja = await ClienteComAsync(equipe, "Loja Sol", null, "Varejo", "Centro");
        var bazar = await ClienteComAsync(equipe, "Bazar Lua", null, "Varejista");
        var semEtiqueta = await Cenarios.ClienteAsync(equipe);
        await ApontarAsync(equipe, await TarefaDoClienteAsync(equipe, loja), "2026-10-02", 60);
        await ApontarAsync(equipe, await TarefaDoClienteAsync(equipe, bazar), "2026-10-02", 30);
        await ApontarAsync(equipe, await TarefaDoClienteAsync(equipe, semEtiqueta), "2026-10-02", 200);
        await ApontarAsync(equipe, await Cenarios.TarefaAsync(equipe), "2026-10-02", 90);

        var varejo = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?agrupamento=CLIENTE&etiqueta=Varejo");
        var minusculo = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?agrupamento=CLIENTE&etiqueta=varejo");

        Clientes(varejo).Should().Equal(loja);
        Totais(varejo.GetProperty("total")).Total.Should().Be(60);
        minusculo.GetProperty("linhas").GetArrayLength().Should().Be(0, "a etiqueta é comparada pela grafia exata, como na lista de clientes");
    }

    [Fact] // F16-32
    public async Task Relatorio_FiltroPorResponsavelQueSaiuDaEquipe_SoOsClientesDeleESemOsSemCliente()
    {
        var equipe = await Equipe.CriarAsync(api);
        var membro = await equipe.ComPapelAsync("Membro");
        var responsavel = await UsuarioAsync(equipe, membro);
        var dono = await UsuarioAsync(equipe);
        var dele = await ClienteComAsync(equipe, "Loja Sol", responsavel);
        var doDono = await ClienteComAsync(equipe, "Mercado Bom", dono);
        await ApontarAsync(equipe, await TarefaDoClienteAsync(equipe, dele), "2026-10-02", 60);
        await ApontarAsync(equipe, await TarefaDoClienteAsync(equipe, dele), "2026-10-03", 15, faturavel: false);
        await ApontarAsync(equipe, await TarefaDoClienteAsync(equipe, doDono), "2026-10-02", 200, token: membro);
        await ApontarAsync(equipe, await Cenarios.TarefaAsync(equipe), "2026-10-02", 90, token: membro);
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/usuarios/{responsavel}");

        var porCliente = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?agrupamento=CLIENTE&responsavelId={responsavel}");
        var porPessoa = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?responsavelId={responsavel}");

        Clientes(porCliente).Should().Equal(dele);
        Totais(porCliente.GetProperty("total")).Should().Be((75, 60, 15));
        porPessoa.GetProperty("linhas").EnumerateArray().Should().ContainSingle()
            .Which.GetProperty("pessoa").GetProperty("id").GetGuid().Should().Be(dono, "o filtro é pelo responsável do cliente, não por quem apontou");
    }

    [Fact] // F16-33
    public async Task Relatorio_FiltrosCombinados_SoOQuePassaEmTodos()
    {
        var equipe = await Equipe.CriarAsync(api);
        var dono = await UsuarioAsync(equipe);
        var membro = await UsuarioAsync(equipe, await equipe.ComPapelAsync("Membro"));
        var todos = await ClienteComAsync(equipe, "Loja Sol", dono, "Varejo");
        var outraEtiqueta = await ClienteComAsync(equipe, "Mercado Bom", dono, "Atacado");
        var outroResponsavel = await ClienteComAsync(equipe, "Bazar Lua", membro, "Varejo");
        await ApontarAsync(equipe, await TarefaDoClienteAsync(equipe, todos), "2026-10-02", 60);
        await ApontarAsync(equipe, await TarefaDoClienteAsync(equipe, outraEtiqueta), "2026-10-02", 100);
        await ApontarAsync(equipe, await TarefaDoClienteAsync(equipe, outroResponsavel), "2026-10-02", 200);
        await ApontarAsync(equipe, await Cenarios.TarefaAsync(equipe), "2026-10-02", 300);

        var tres = await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?agrupamento=CLIENTE&clienteId={todos}&etiqueta=Varejo&responsavelId={dono}");
        var etiquetaEResponsavel = await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?agrupamento=CLIENTE&etiqueta=Varejo&responsavelId={dono}");
        var clienteDeOutroResponsavel = await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?clienteId={outroResponsavel}&responsavelId={dono}");

        Clientes(tres).Should().Equal(todos);
        Totais(tres.GetProperty("total")).Total.Should().Be(60);
        Clientes(etiquetaEResponsavel).Should().Equal(todos);
        clienteDeOutroResponsavel.GetProperty("linhas").GetArrayLength().Should().Be(0);
        Totais(clienteDeOutroResponsavel.GetProperty("total")).Should().Be((0, 0, 0));
    }

    [Theory] // F16-34: etiqueta ou responsável sem cliente (inclusive pessoa de outra empresa) responde vazio, sem 404
    [InlineData("etiqueta=Ningu%C3%A9m%20tem")]
    [InlineData("responsavelId={0}")]
    [InlineData("responsavelId={1}")]
    public async Task Relatorio_EtiquetaOuResponsavelQueNenhumClienteTem_SemLinhasETotaisZero(string filtro)
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        var deOutraEmpresa = await UsuarioAsync(outra);
        var dali = await ClienteComAsync(outra, "Loja Sol", deOutraEmpresa, "Ninguém tem");
        await ApontarAsync(outra, await TarefaDoClienteAsync(outra, dali), "2026-10-02", 600);
        var loja = await ClienteComAsync(equipe, "Loja Sol", await UsuarioAsync(equipe), "Varejo");
        await ApontarAsync(equipe, await TarefaDoClienteAsync(equipe, loja), "2026-10-02", 60);
        await ApontarAsync(equipe, await Cenarios.TarefaAsync(equipe), "2026-10-02", 30);

        var relatorio = await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?agrupamento=CLIENTE&" + string.Format(
                System.Globalization.CultureInfo.InvariantCulture, filtro, Guid.NewGuid(), deOutraEmpresa));

        relatorio.GetProperty("linhas").GetArrayLength().Should().Be(0);
        Totais(relatorio.GetProperty("total")).Should().Be((0, 0, 0));
    }

    [Fact] // F16-30: o cliente inativo da empresa filtra normalmente
    public async Task Relatorio_FiltroPorClienteInativo_FiltraNormalmente()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        await ApontarAsync(equipe, await TarefaDoClienteAsync(equipe, cliente), "2026-10-02", 45);
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{cliente}");

        var relatorio = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?agrupamento=CLIENTE&clienteId={cliente}");

        Clientes(relatorio).Should().Equal(cliente);
        Totais(relatorio.GetProperty("total")).Total.Should().Be(45);
    }

    [Fact] // ordem das conferências: o clienteId malformado sai no campo dele, antes dos demais parâmetros
    public async Task Relatorio_ClienteIdMalformadoComOutrosParametrosInvalidos_400SoNoCampoDoCliente()
    {
        var equipe = await Equipe.CriarAsync(api);

        var erro = await equipe.EsperarAsync(
            HttpStatusCode.BadRequest, HttpMethod.Get, $"{Rota}?clienteId=abc&de=texto&agrupamento=PROJETO&responsavelId=x");

        erro.GetProperty("errors").EnumerateObject().Select(p => p.Name).Should().Equal("clienteId");
    }

    [Fact] // F16-31: acento e maiúscula contam; os espaços nas pontas da etiqueta pedida são aparados
    public async Task Relatorio_FiltroPorEtiqueta_AcentoContaEEspacoNasPontasEAparado()
    {
        var equipe = await Equipe.CriarAsync(api);
        var condominio = await ClienteComAsync(equipe, "Condomínio Azul", null, "Condomínio");
        var semAcento = await ClienteComAsync(equipe, "Condomínio Verde", null, "Condominio");
        await ApontarAsync(equipe, await TarefaDoClienteAsync(equipe, condominio), "2026-10-02", 60);
        await ApontarAsync(equipe, await TarefaDoClienteAsync(equipe, semAcento), "2026-10-02", 30);

        var exata = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?agrupamento=CLIENTE&etiqueta=%20Condom%C3%ADnio%20");
        var maiuscula = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?agrupamento=CLIENTE&etiqueta=CONDOM%C3%8DNIO");

        Clientes(exata).Should().Equal(condominio);
        maiuscula.GetProperty("linhas").GetArrayLength().Should().Be(0);
    }

    [Fact] // F16-31: etiqueta igual em cliente de outra empresa não entra
    public async Task Relatorio_FiltroPorEtiquetaIgualEmOutraEmpresa_NaoEntra()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        var dali = await ClienteComAsync(outra, "Loja Sol", null, "Varejo");
        await ApontarAsync(outra, await TarefaDoClienteAsync(outra, dali), "2026-10-02", 600);
        var daqui = await ClienteComAsync(equipe, "Loja Sol", null, "Varejo");
        await ApontarAsync(equipe, await TarefaDoClienteAsync(equipe, daqui), "2026-10-02", 60);

        var relatorio = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}?agrupamento=CLIENTE&etiqueta=Varejo");

        Clientes(relatorio).Should().Equal(daqui);
        Totais(relatorio.GetProperty("total")).Total.Should().Be(60);
    }
}
