using Acordu.Application.Relatorios;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Persistence.Consultas;
using Acordu.Infrastructure.Seguranca;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// Relatório de horas por contrato no Postgres (read side §6b; F16d): o contrato congelado no apontamento, as linhas "Sem
/// contrato" e "Sem cliente", a ordem e as somas agrupadas da comparação (design do F16, D2 a D4), com isolamento.
/// </summary>
[Collection(ColecaoBanco.Nome)]
public sealed class ConsultasRelatorioHorasContratoTests(BancoFixture banco)
{
    private static readonly DateOnly De = new(2026, 10, 10);
    private static readonly DateOnly Ate = new(2026, 10, 20);

    private readonly Guid _tenant = Guid.NewGuid();
    private readonly Guid _pessoa = Guid.NewGuid();

    private static ConsultasRelatorioHoras Consultas(AcorduDbContext db, Quem quem) => new(new ConsultaSql(db, quem));

    private async Task<IReadOnlyList<SomaHorasGrupo>> SomarAsync(
        Guid? tenant = null, DateOnly? de = null, DateOnly? ate = null, FiltroRelatorioHoras? filtro = null)
    {
        var alvo = tenant ?? _tenant;
        await using var db = banco.DaEquipe(alvo);
        return await Consultas(db, Quem.Equipe(alvo)).SomarAsync(AgrupamentoHoras.Contrato, de ?? De, ate ?? Ate, filtro);
    }

    private async Task<SomasComparacao> CompararAsync(
        Guid[] mensais, Guid[] bancos, MesReferencia primeiro, MesReferencia ultimo, DateOnly corte, Guid? tenant = null)
    {
        var alvo = tenant ?? _tenant;
        await using var db = banco.DaEquipe(alvo);
        return await Consultas(db, Quem.Equipe(alvo)).SomarComparacaoAsync(mensais, bancos, primeiro, ultimo, corte);
    }

    private async Task<Cliente> ClienteAsync(string nome, Guid? tenant = null)
    {
        var cliente = Dados.Cliente(tenant ?? _tenant, nome);
        await using var db = banco.DaEquipe(tenant ?? _tenant);
        db.Add(cliente);
        await db.SaveChangesAsync();
        return cliente;
    }

    private async Task<Contrato> ContratoAsync(
        Guid cliente, TipoContrato tipo, DateOnly inicio, int? franquia, Guid? tenant = null, Action<Contrato>? depois = null)
    {
        var contrato = Contrato.Criar(
            Guid.NewGuid(), tenant ?? _tenant, cliente, tipo, new Periodo(inicio), franquia is { } f ? Duracao.FromMinutos(f) : null,
            Dados.Politica());
        depois?.Invoke(contrato);
        await using var db = banco.DaEquipe(tenant ?? _tenant);
        db.Add(contrato);
        await db.SaveChangesAsync();
        return contrato;
    }

    private async Task AjustarAsync(Contrato contrato, int minutos, DateOnly data)
    {
        await using var db = banco.DaEquipe(contrato.TenantId);
        db.Add(AjusteSaldo.Registrar(Guid.NewGuid(), contrato, new DuracaoAssinada(minutos), "Recarga", data, _pessoa));
        await db.SaveChangesAsync();
    }

    private Task ApontarAsync(Guid? cliente, Guid? contrato, params (DateOnly Data, int Minutos, bool Faturavel)[] apontamentos) =>
        ApontarNoTenantAsync(_tenant, cliente, contrato, apontamentos);

    private async Task ApontarNoTenantAsync(
        Guid tenant, Guid? cliente, Guid? contrato, params (DateOnly Data, int Minutos, bool Faturavel)[] apontamentos)
    {
        var tarefa = Dados.Tarefa(tenant, cliente);
        await using var db = banco.DaEquipe(tenant);
        db.Add(tarefa);
        foreach (var (data, minutos, faturavel) in apontamentos)
        {
            db.Add(Apontamento.Registrar(
                Guid.NewGuid(), tenant, tarefa.Id, cliente, _pessoa, contrato, data, Duracao.FromMinutos(minutos), "Trabalho", null,
                faturavel, null, tarefaVisivelCliente: true, []));
        }

        await db.SaveChangesAsync();
    }

    [Fact] // F16-16, F16-17
    public async Task SomarAsync_PorContrato_UmaLinhaPorContratoESemContratoDoClienteESemCliente()
    {
        var padaria = await ClienteAsync("Padaria Bom Grão");
        var mensal = await ContratoAsync(padaria.Id, TipoContrato.MensalFixo, new DateOnly(2026, 1, 1), 1200);
        var bancoDeHoras = await ContratoAsync(padaria.Id, TipoContrato.BancoHoras, new DateOnly(2026, 9, 1), 600);
        await ApontarAsync(padaria.Id, mensal.Id, (De, 300, true), (Ate, 45, false));
        await ApontarAsync(padaria.Id, bancoDeHoras.Id, (De, 120, true));
        await ApontarAsync(padaria.Id, null, (De, 90, true));
        await ApontarAsync(null, null, (De, 30, true));

        var somas = await SomarAsync();

        somas.Should().Equal(
            new SomaHorasGrupo(padaria.Id, "Padaria Bom Grão", 300, 45,
                new ContratoDaSoma(mensal.Id, TipoContrato.MensalFixo, new DateOnly(2026, 1, 1), null, 1200)),
            new SomaHorasGrupo(padaria.Id, "Padaria Bom Grão", 120, 0,
                new ContratoDaSoma(bancoDeHoras.Id, TipoContrato.BancoHoras, new DateOnly(2026, 9, 1), null, 600)),
            new SomaHorasGrupo(padaria.Id, "Padaria Bom Grão", 90, 0),
            new SomaHorasGrupo(null, null, 30, 0));
    }

    [Fact] // F16-16: empate no total e no cliente, do início da vigência mais recente ao mais antigo, "Sem contrato" depois
    public async Task SomarAsync_EmpateNoTotalDoMesmoCliente_InicioMaisRecentePrimeiroESemContratoDepois()
    {
        var padaria = await ClienteAsync("Padaria Bom Grão");
        var antigo = await ContratoAsync(padaria.Id, TipoContrato.MensalFixo, new DateOnly(2026, 1, 1), 1200);
        var recente = await ContratoAsync(padaria.Id, TipoContrato.BancoHoras, new DateOnly(2026, 9, 1), 600);
        var contabil = await ClienteAsync("Contábil Silva");
        await ApontarAsync(padaria.Id, null, (De, 60, true));
        await ApontarAsync(padaria.Id, antigo.Id, (De, 60, true));
        await ApontarAsync(padaria.Id, recente.Id, (De, 60, true));
        await ApontarAsync(contabil.Id, null, (De, 60, true));
        await ApontarAsync(null, null, (De, 60, true));

        var somas = await SomarAsync();

        somas.Select(s => (s.Nome, s.Contrato?.Id)).Should().Equal(
            ("Contábil Silva", null),
            ("Padaria Bom Grão", recente.Id),
            ("Padaria Bom Grão", antigo.Id),
            ("Padaria Bom Grão", null),
            (null, null));
    }

    [Fact] // F16-18
    public async Task SomarAsync_ContratoHojeSuspensoOuEncerrado_ContaNoContratoCongelado()
    {
        var padaria = await ClienteAsync("Padaria Bom Grão");
        var suspenso = await ContratoAsync(padaria.Id, TipoContrato.MensalFixo, new DateOnly(2026, 1, 1), 1200, depois: c => c.Suspender());
        var encerrado = await ContratoAsync(
            padaria.Id, TipoContrato.BancoHoras, new DateOnly(2026, 1, 1), 600, depois: c => c.Encerrar(new DateOnly(2026, 10, 15)));
        await ApontarAsync(padaria.Id, suspenso.Id, (De, 200, true));
        await ApontarAsync(padaria.Id, encerrado.Id, (De, 100, true));

        var somas = await SomarAsync();

        somas.Select(s => (s.Contrato!.Id, s.FaturavelMinutos)).Should().Equal((suspenso.Id, 200), (encerrado.Id, 100));
        somas[1].Contrato!.Fim.Should().Be(new DateOnly(2026, 10, 15), "a vigência de hoje decide os meses da comparação");
    }

    [Fact] // F16-04 (por contrato, com filtro): a soma das linhas é a soma direta dos apontamentos que passam no filtro
    public async Task SomarAsync_PorContratoComFiltroDeCliente_SomaDasLinhasIgualASomaDireta()
    {
        var padaria = await ClienteAsync("Padaria Bom Grão");
        var contabil = await ClienteAsync("Contábil Silva");
        var mensal = await ContratoAsync(padaria.Id, TipoContrato.MensalFixo, new DateOnly(2026, 1, 1), 1200);
        var outro = await ContratoAsync(contabil.Id, TipoContrato.MensalFixo, new DateOnly(2026, 1, 1), 1200);
        await ApontarAsync(padaria.Id, mensal.Id, (De, 300, true), (Ate, 45, false), (Ate.AddDays(1), 999, true));
        await ApontarAsync(padaria.Id, null, (De, 15, true));
        await ApontarAsync(contabil.Id, outro.Id, (De, 500, true));
        await ApontarAsync(null, null, (De, 70, true));

        var semFiltro = await SomarAsync();
        var daPadaria = await SomarAsync(filtro: new FiltroRelatorioHoras(padaria.Id, null, null));

        semFiltro.Sum(s => s.FaturavelMinutos + s.NaoFaturavelMinutos).Should().Be(300 + 45 + 15 + 500 + 70);
        daPadaria.Sum(s => s.FaturavelMinutos + s.NaoFaturavelMinutos).Should().Be(360);
        daPadaria.Select(s => s.Contrato?.Id).Should().Equal(mensal.Id, null);
    }

    [Fact] // F16-38: contrato e apontamentos de outra empresa não entram, nem no agrupamento nem nas somas da comparação
    public async Task SomarAsyncESomarComparacaoAsync_OutraEmpresa_NaoSomamNada()
    {
        var outra = Guid.NewGuid();
        var dali = await ClienteAsync("Padaria Bom Grão", outra);
        var contratoDali = await ContratoAsync(dali.Id, TipoContrato.BancoHoras, new DateOnly(2026, 1, 1), 600, outra);
        await ApontarNoTenantAsync(outra, dali.Id, contratoDali.Id, (De, 700, true));
        var daqui = await ClienteAsync("Padaria Bom Grão");
        var contratoDaqui = await ContratoAsync(daqui.Id, TipoContrato.BancoHoras, new DateOnly(2026, 1, 1), 600);
        await ApontarAsync(daqui.Id, contratoDaqui.Id, (De, 60, true));

        var somas = await SomarAsync();
        var comparacao = await CompararAsync(
            [], [contratoDali.Id, contratoDaqui.Id], new MesReferencia(2026, 10), new MesReferencia(2026, 10), Ate);

        somas.Should().ContainSingle().Which.Contrato!.Id.Should().Be(contratoDaqui.Id);
        comparacao.Acumulados.Should().Equal(
            new SomaConsumoAcumulado(contratoDali.Id, 0, 0), new SomaConsumoAcumulado(contratoDaqui.Id, 60, 0));
    }

    [Fact] // F16-19, F16-21, F16-27: MENSAL_FIXO por mês civil inteiro, só faturáveis
    public async Task SomarComparacaoAsync_MensalFixo_FaturaveisDeCadaMesInteiroSemOsNaoFaturaveis()
    {
        var padaria = await ClienteAsync("Padaria Bom Grão");
        var mensal = await ContratoAsync(padaria.Id, TipoContrato.MensalFixo, new DateOnly(2026, 1, 1), 1200);
        await ApontarAsync(
            padaria.Id, mensal.Id,
            (new DateOnly(2026, 8, 31), 1, true), (new DateOnly(2026, 9, 1), 100, true), (new DateOnly(2026, 9, 30), 200, true),
            (new DateOnly(2026, 10, 1), 400, true), (new DateOnly(2026, 10, 31), 800, true), (new DateOnly(2026, 10, 15), 77, false),
            (new DateOnly(2026, 11, 1), 2, true));

        var comparacao = await CompararAsync([mensal.Id], [], new MesReferencia(2026, 9), new MesReferencia(2026, 10), Ate);

        comparacao.Meses.OrderBy(m => m.Mes).Should().Equal(
            new SomaConsumoMes(mensal.Id, new MesReferencia(2026, 9), 300, 0),
            new SomaConsumoMes(mensal.Id, new MesReferencia(2026, 10), 1200, 0));
        comparacao.Acumulados.Should().BeEmpty();
    }

    [Fact] // F16-23, F16-24, F16-27 (D3): BANCO_HORAS acumulado desde o início até o corte, com as recargas até o corte
    public async Task SomarComparacaoAsync_BancoDeHoras_AcumuladoAteOCorteComAjustes()
    {
        var padaria = await ClienteAsync("Padaria Bom Grão");
        var bancoDeHoras = await ContratoAsync(padaria.Id, TipoContrato.BancoHoras, new DateOnly(2026, 1, 1), 1200);
        await ApontarAsync(
            padaria.Id, bancoDeHoras.Id,
            (new DateOnly(2026, 2, 10), 500, true), (Ate, 300, true), (Ate, 50, false), (Ate.AddDays(1), 1000, true));
        await AjustarAsync(bancoDeHoras, 600, new DateOnly(2026, 10, 12));
        await AjustarAsync(bancoDeHoras, -60, new DateOnly(2026, 3, 1));
        await AjustarAsync(bancoDeHoras, 999, Ate.AddDays(1));

        var comparacao = await CompararAsync([], [bancoDeHoras.Id], new MesReferencia(2026, 10), new MesReferencia(2026, 10), Ate);

        comparacao.Acumulados.Should().Equal(new SomaConsumoAcumulado(bancoDeHoras.Id, 800, 540));
        comparacao.Meses.Should().BeEmpty();
    }

    [Fact] // sem contrato para comparar, nada é consultado
    public async Task SomarComparacaoAsync_SemContratos_Vazio()
    {
        var comparacao = await CompararAsync([], [], new MesReferencia(2026, 10), new MesReferencia(2026, 10), Ate);

        comparacao.Should().Be(SomasComparacao.Nenhuma);
    }

    [Fact] // F16-38 (defesa): no contexto de contato, as somas da comparação ficam no cliente dele
    public async Task SomarComparacaoAsync_ContextoDeContato_SoOClienteDoContato()
    {
        var dele = await ClienteAsync("Padaria Bom Grão");
        var outro = await ClienteAsync("Contábil Silva");
        var doContato = await ContratoAsync(dele.Id, TipoContrato.BancoHoras, new DateOnly(2026, 1, 1), 600);
        var doOutro = await ContratoAsync(outro.Id, TipoContrato.BancoHoras, new DateOnly(2026, 1, 1), 600);
        await ApontarAsync(dele.Id, doContato.Id, (De, 60, true));
        await ApontarAsync(outro.Id, doOutro.Id, (De, 600, true));

        await using var db = banco.DoCliente(_tenant, dele.Id);
        var comparacao = await Consultas(db, Quem.DoCliente(_tenant, dele.Id)).SomarComparacaoAsync(
            [], [doContato.Id, doOutro.Id], new MesReferencia(2026, 10), new MesReferencia(2026, 10), Ate);

        comparacao.Acumulados.Should().Equal(new SomaConsumoAcumulado(doContato.Id, 60, 0), new SomaConsumoAcumulado(doOutro.Id, 0, 0));
    }
}
