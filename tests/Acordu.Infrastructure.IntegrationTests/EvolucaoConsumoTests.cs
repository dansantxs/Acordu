using Acordu.Application.Abstractions;
using Acordu.Application.Common;
using Acordu.Application.Contratos;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Persistence.Consultas;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// Evolução do consumo (read side §3.6; design do F19, D6; F19l) com o banco de verdade: cada mês igual ao
/// <see cref="ConsultasContrato.ConsumoAsync"/> daquele mês, a vigência cortando a janela (F19-76) e o isolamento por
/// tenant e por cliente (F19-80). Hoje é 06/10/2026 (<see cref="Dados.Hoje"/>).
/// </summary>
[Collection(ColecaoBanco.Nome)]
public sealed class EvolucaoConsumoTests(BancoFixture banco)
{
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly Guid _cliente = Guid.NewGuid();

    private async Task<Contrato> ContratoAsync(
        TipoContrato tipo, Duracao? franquia, DateOnly inicio, DateOnly? fim, params (DateOnly Data, int Minutos, bool Faturavel)[] apontamentos)
    {
        var contrato = Contrato.Criar(Guid.NewGuid(), _tenant, _cliente, tipo, new Periodo(inicio, fim), franquia, Dados.Politica());
        var tarefa = Dados.Tarefa(_tenant, _cliente);
        await using var db = banco.DaEquipe(_tenant);
        db.AddRange(contrato, tarefa);
        foreach (var (data, minutos, faturavel) in apontamentos)
        {
            db.Add(Apontamento.Registrar(
                Guid.NewGuid(), _tenant, tarefa.Id, _cliente, Guid.NewGuid(), contrato.Id, data,
                Duracao.FromMinutos(minutos), "Trabalho", null, faturavel, null, tarefaVisivelCliente: true, []));
        }

        await db.SaveChangesAsync();
        return contrato;
    }

    private async Task AjustarAsync(Contrato contrato, int minutos, DateOnly data)
    {
        await using var db = banco.DaEquipe(_tenant);
        db.Add(AjusteSaldo.Registrar(Guid.NewGuid(), contrato, new DuracaoAssinada(minutos), "Recarga", data, Guid.NewGuid()));
        await db.SaveChangesAsync();
    }

    private static LeituraEvolucaoConsumo Leitura(AcorduDbContext db, Quem quem, Guid tenant) =>
        new(new ComContratoVer(quem), new ConsultasContrato(db, new ConsultaSql(db, quem)),
            new RelogioDoTenant(new Calendarios(tenant), new Relogio()));

    private async Task<EvolucaoConsumoDto> EvolucaoAsync(Guid contrato, string ate)
    {
        await using var db = banco.DaEquipe(_tenant);
        return await Leitura(db, Quem.Equipe(_tenant), _tenant).ObterAsync(contrato, ate);
    }

    private async Task<ConsumoContratoDto> ConsumoAsync(Guid contrato, MesReferencia mes)
    {
        await using var db = banco.DaEquipe(_tenant);
        return (await new ConsultasContrato(db, new ConsultaSql(db, Quem.Equipe(_tenant))).ConsumoAsync(contrato, mes, Dados.Hoje))!;
    }

    private async Task DeveSerIgualAoConsumoDeCadaMesAsync(EvolucaoConsumoDto evolucao, Guid contrato)
    {
        foreach (var mes in evolucao.Meses)
            mes.Should().Be(await ConsumoAsync(contrato, mes.Periodo), "o mês {0} é o mesmo do consumo daquele mês", mes.Periodo);
    }

    [Fact] // D6: banco de horas com recargas, apontamentos antes da janela e depois de hoje → cada mês igual ao consumo dele
    public async Task ObterAsync_BancoDeHoras_CadaMesIgualAoConsumoDaqueleMes()
    {
        var contrato = await ContratoAsync(
            TipoContrato.BancoHoras,
            Duracao.FromHoras(40),
            new DateOnly(2025, 6, 1),
            null,
            (new DateOnly(2025, 7, 10), 600, true), // antes da janela: entra no acumulado
            (new DateOnly(2025, 12, 3), 300, true),
            (new DateOnly(2026, 3, 15), 120, false),
            (new DateOnly(2026, 9, 30), 900, true),
            (new DateOnly(2026, 10, 2), 200, true),
            (new DateOnly(2026, 10, 20), 100, true)); // depois de hoje: no mês, fora do acumulado
        await AjustarAsync(contrato, 600, new DateOnly(2025, 8, 1));
        await AjustarAsync(contrato, 300, new DateOnly(2026, 10, 5));
        await AjustarAsync(contrato, -60, new DateOnly(2026, 10, 25));

        var evolucao = await EvolucaoAsync(contrato.Id, "2026-11");

        evolucao.Meses.Select(m => m.Periodo.ToString()).Should().HaveCount(12).And.StartWith("2025-12").And.EndWith("2026-11");
        await DeveSerIgualAoConsumoDeCadaMesAsync(evolucao, contrato.Id);
        var outubro = evolucao.Meses.Single(m => m.Periodo == new MesReferencia(2026, 10));
        outubro.ConsumidoMinutos.Should().Be(300);
        outubro.ConsumidoAcumuladoMinutos.Should().Be(2000);
        outubro.AjustesMinutos.Should().Be(900);
    }

    [Fact] // D6: mensal fixo com ajuste no mês e mês fechado; avulso só com o consumido
    public async Task ObterAsync_MensalFixoEAvulso_CadaMesIgualAoConsumoDaqueleMes()
    {
        var mensal = await ContratoAsync(
            TipoContrato.MensalFixo, Duracao.FromHoras(10), new DateOnly(2026, 1, 1), null,
            (new DateOnly(2026, 8, 5), 700, true), (new DateOnly(2026, 8, 6), 45, false), (new DateOnly(2026, 10, 1), 120, true));
        var avulso = await ContratoAsync(
            TipoContrato.Avulso, null, new DateOnly(2026, 1, 1), null, (new DateOnly(2026, 9, 9), 90, true));
        await using (var db = banco.DaEquipe(_tenant))
        {
            var doBanco = await db.Contratos.FindAsync(mensal.Id);
            doBanco!.FecharPeriodo(new MesReferencia(2026, 8), Dados.Hoje);
            await db.SaveChangesAsync();
        }

        var evolucaoMensal = await EvolucaoAsync(mensal.Id, "2026-10");
        var evolucaoAvulso = await EvolucaoAsync(avulso.Id, "2026-10");

        evolucaoMensal.Meses.Should().HaveCount(10, "de janeiro, o início, a outubro");
        await DeveSerIgualAoConsumoDeCadaMesAsync(evolucaoMensal, mensal.Id);
        await DeveSerIgualAoConsumoDeCadaMesAsync(evolucaoAvulso, avulso.Id);
        evolucaoMensal.Meses.Single(m => m.Periodo == new MesReferencia(2026, 8)).PeriodoFechado.Should().BeTrue();
        evolucaoAvulso.Meses.Should().AllSatisfy(m => m.SaldoMinutos.Should().BeNull());
    }

    [Fact] // F19-76: contrato encerrado e com menos de 12 meses → só os meses da vigência, nem antes do início nem depois do fim
    public async Task ObterAsync_ContratoCurtoEEncerrado_SoOsMesesDaVigencia()
    {
        var contrato = await ContratoAsync(
            TipoContrato.MensalFixo, Duracao.FromHoras(10), new DateOnly(2026, 3, 20), new DateOnly(2026, 7, 10),
            (new DateOnly(2026, 3, 25), 60, true), (new DateOnly(2026, 7, 10), 30, true));

        var evolucao = await EvolucaoAsync(contrato.Id, "2026-10");

        evolucao.Meses.Select(m => m.Periodo.ToString()).Should().Equal("2026-03", "2026-04", "2026-05", "2026-06", "2026-07");
        await DeveSerIgualAoConsumoDeCadaMesAsync(evolucao, contrato.Id);
    }

    [Fact] // F19-80: contrato de outra empresa → não encontrado, sem somar nada
    public async Task ObterAsync_ContratoDeOutroTenant_NaoEncontrado()
    {
        var contrato = await ContratoAsync(
            TipoContrato.BancoHoras, Duracao.FromHoras(20), new DateOnly(2026, 1, 1), null, (new DateOnly(2026, 9, 1), 60, true));
        var outroTenant = Guid.NewGuid();

        await using var db = banco.DaEquipe(outroTenant);
        var acao = () => Leitura(db, Quem.Equipe(outroTenant), outroTenant).ObterAsync(contrato.Id, "2026-10");

        await acao.Should().ThrowAsync<NaoEncontradoException>();
        (await new ConsultasContrato(db, new ConsultaSql(db, Quem.Equipe(outroTenant))).SomasEvolucaoAsync(
            contrato.Id, new MesReferencia(2026, 10), Dados.Hoje)).Should().BeNull();
    }

    [Fact] // ADR 0002: no contexto de um contato de outro cliente, a consulta não vê o contrato
    public async Task SomasEvolucaoAsync_ContatoDeOutroCliente_Nulo()
    {
        var contrato = await ContratoAsync(
            TipoContrato.BancoHoras, Duracao.FromHoras(20), new DateOnly(2026, 1, 1), null, (new DateOnly(2026, 9, 1), 60, true));
        var outroCliente = Guid.NewGuid();

        await using var db = banco.DoCliente(_tenant, outroCliente);
        var somas = await new ConsultasContrato(db, new ConsultaSql(db, Quem.DoCliente(_tenant, outroCliente)))
            .SomasEvolucaoAsync(contrato.Id, new MesReferencia(2026, 10), Dados.Hoje);

        somas.Should().BeNull();
    }

    [Fact] // D6: as somas agrupadas por mês só até o último mês pedido, e só do contrato
    public async Task SomasEvolucaoAsync_ApontamentosDepoisDoUltimoMesEDeOutroContrato_Fora()
    {
        var contrato = await ContratoAsync(
            TipoContrato.MensalFixo, Duracao.FromHoras(10), new DateOnly(2026, 1, 1), null,
            (new DateOnly(2026, 8, 1), 60, true), (new DateOnly(2026, 8, 31), 30, false), (new DateOnly(2026, 10, 1), 500, true));
        await ContratoAsync(TipoContrato.Avulso, null, new DateOnly(2026, 1, 1), null, (new DateOnly(2026, 8, 2), 999, true));

        await using var db = banco.DaEquipe(_tenant);
        var somas = await new ConsultasContrato(db, new ConsultaSql(db, Quem.Equipe(_tenant)))
            .SomasEvolucaoAsync(contrato.Id, new MesReferencia(2026, 9), Dados.Hoje);

        somas!.Meses.Should().ContainSingle().Which.Should().Be(new SomasDoMes(new MesReferencia(2026, 8), 60, 30, 60, 0, 0));
        somas.Tipo.Should().Be(TipoContrato.MensalFixo);
        somas.FranquiaMinutos.Should().Be(600);
        somas.Inicio.Should().Be(new DateOnly(2026, 1, 1));
        somas.Fim.Should().BeNull();
    }

    /// <summary>O contexto do teste com <c>contrato.ver</c>, que a leitura exige.</summary>
    private sealed class ComContratoVer(Quem quem) : ITenantContext
    {
        public Guid? TenantId => quem.TenantId;

        public bool EhCliente => quem.EhCliente;

        public Guid? ClienteId => quem.ClienteId;

        public Guid? UsuarioId => null;

        public string? Papel => "Dono";

        public IReadOnlySet<string> Permissoes { get; } = new HashSet<string> { Domain.Acesso.Permissoes.ContratoVer };

        public EscopoPortal? EscopoPortal => null;

        public Guid? AcessoPortalId => null;

        public Guid? SolicitacaoPermitida => null;
    }

    private sealed class Calendarios(Guid tenant) : ICalendarios
    {
        public Task<CalendarioUtil> DoTenantAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CalendarioUtil.Padrao(tenant));

        public Task<CalendarioUtil> ParaEdicaoAsync(CancellationToken cancellationToken = default) => DoTenantAsync(cancellationToken);
    }

    private sealed class Relogio : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Dados.Agora;
    }
}
