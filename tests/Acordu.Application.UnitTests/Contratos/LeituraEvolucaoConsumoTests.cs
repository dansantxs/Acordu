using Acordu.Application.Abstractions;
using Acordu.Application.Common;
using Acordu.Application.Contratos;
using Acordu.Domain.Acesso;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.UnitTests.Contratos;

/// <summary>
/// Contrato §5 e read side §3.6 (F19l; design do F19, D6): a janela de 12 meses até <c>ate</c> cortada pela vigência,
/// o mês padrão no fuso da empresa, o erro em <c>errors.ate</c>, o <c>404</c>, os acumulados e a conta pelo
/// <see cref="CalculoConsumo"/>, sem banco.
/// </summary>
public sealed class LeituraEvolucaoConsumoTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Contrato = Guid.NewGuid();

    // 06/10/2026 10:00 em Brasília.
    private static readonly DateTimeOffset Agora = new(2026, 10, 6, 13, 0, 0, TimeSpan.Zero);

    private readonly ConsultasFalsas _consultas = new();

    private LeituraEvolucaoConsumo Leitura(DateTimeOffset? agora = null, params string[] permissoes) =>
        new(new Contexto(permissoes.Length == 0 ? [Permissoes.ContratoVer] : permissoes), _consultas,
            new RelogioDoTenant(new Calendarios(), new Relogio(agora ?? Agora)));

    private void DadoOContrato(
        TipoContrato tipo, int? franquia, DateOnly inicio, DateOnly? fim = null, MesReferencia[]? fechados = null, params SomasDoMes[] meses) =>
        _consultas.Somas = new SomasEvolucaoConsumo(tipo, franquia, inicio, fim, fechados ?? [], meses);

    private static SomasDoMes Mes(int ano, int mes, int consumido = 0, int naoFaturavel = 0, int? ateHoje = null, int ajustes = 0, int? ajustesAteHoje = null) =>
        new(new MesReferencia(ano, mes), consumido, naoFaturavel, ateHoje ?? consumido, ajustes, ajustesAteHoje ?? ajustes);

    private static IEnumerable<string> Periodos(EvolucaoConsumoDto evolucao) => evolucao.Meses.Select(m => m.Periodo.ToString());

    private static string[] Janela(int ano, int mes, int quantos) =>
        [.. Enumerable.Range(0, quantos).Select(i => new DateOnly(ano, mes, 1).AddMonths(i)).Select(d => MesReferencia.De(d).ToString())];

    [Fact] // F19-76: contrato com mais de 12 meses de vigência → os 12 meses até o pedido
    public async Task ObterAsync_VigenciaLonga_OsDozeMesesAteOPedidoDoMaisAntigoAoMaisNovo()
    {
        DadoOContrato(TipoContrato.MensalFixo, 600, new DateOnly(2024, 3, 1));

        var evolucao = await Leitura().ObterAsync(Contrato, "2026-09");

        Periodos(evolucao).Should().Equal(Janela(2025, 10, 12));
        evolucao.Ate.Should().Be(new MesReferencia(2026, 9));
        evolucao.ContratoId.Should().Be(Contrato);
        evolucao.Tipo.Should().Be(TipoContrato.MensalFixo);
        _consultas.Pedido.Should().Be((Contrato, new MesReferencia(2026, 9), new DateOnly(2026, 10, 6)));
    }

    [Fact] // F19-76: menos de 12 meses de vigência → só desde o mês do início (o mês parcial conta, read side §3.1)
    public async Task ObterAsync_MenosDeDozeMesesDeVigencia_SoOsMesesDesdeOInicio()
    {
        DadoOContrato(TipoContrato.MensalFixo, 600, new DateOnly(2026, 5, 15));

        var evolucao = await Leitura().ObterAsync(Contrato, "2026-10");

        Periodos(evolucao).Should().Equal(Janela(2026, 5, 6), "nenhum mês antes de maio, o do início");
    }

    [Fact] // F19-76: contrato encerrado → nenhum mês depois do fim da vigência
    public async Task ObterAsync_ContratoEncerrado_NenhumMesDepoisDoFim()
    {
        DadoOContrato(TipoContrato.BancoHoras, 1200, new DateOnly(2026, 2, 1), new DateOnly(2026, 8, 10));

        var evolucao = await Leitura().ObterAsync(Contrato, "2026-12");

        Periodos(evolucao).Should().Equal(Janela(2026, 2, 7), "agosto tem dias na vigência; setembro em diante não");
    }

    [Theory] // F19-76: pedido todo fora da vigência (antes do início ou depois do fim) → lista vazia, sem erro
    [InlineData("2025-01")]
    [InlineData("2027-12")]
    public async Task ObterAsync_JanelaForaDaVigencia_ListaVazia(string ate)
    {
        DadoOContrato(TipoContrato.MensalFixo, 600, new DateOnly(2026, 2, 1), new DateOnly(2026, 11, 30));

        var evolucao = await Leitura().ObterAsync(Contrato, ate);

        evolucao.Meses.Should().BeEmpty();
    }

    [Theory] // D6: sem ate, o mês corrente no fuso da empresa (Brasília), não o do relógio em UTC
    [InlineData("2026-11-01T02:59:59+00:00", "2026-10")]
    [InlineData("2026-11-01T03:00:00+00:00", "2026-11")]
    public async Task ObterAsync_SemAte_MesCorrenteNoFusoDaEmpresa(string agora, string mes)
    {
        DadoOContrato(TipoContrato.Avulso, null, new DateOnly(2020, 1, 1));

        var evolucao = await Leitura(DateTimeOffset.Parse(agora, System.Globalization.CultureInfo.InvariantCulture)).ObterAsync(Contrato, null);

        evolucao.Ate.ToString().Should().Be(mes);
        evolucao.Meses[^1].Periodo.ToString().Should().Be(mes);
        evolucao.Meses.Should().HaveCount(12);
    }

    [Theory] // F19-104: mês inválido → erro no campo ate, sem ler nada
    [InlineData("2026-13")]
    [InlineData("2026-00")]
    [InlineData("13/2026")]
    [InlineData("abc")]
    [InlineData("2026-1")]
    [InlineData("2026-10-01")]
    [InlineData("0000-01")]
    public async Task ObterAsync_AteInvalido_ErroEmAteSemLerNada(string ate)
    {
        DadoOContrato(TipoContrato.MensalFixo, 600, new DateOnly(2026, 1, 1));

        var acao = () => Leitura().ObterAsync(Contrato, ate);

        (await acao.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("ate");
        _consultas.Pedido.Should().BeNull();
    }

    [Fact] // F19-80: contrato que não existe ou não é visível (a consulta devolve nulo) → 404
    public async Task ObterAsync_ContratoNaoVisivel_NaoEncontrado()
    {
        var acao = () => Leitura().ObterAsync(Contrato, "2026-10");

        (await acao.Should().ThrowAsync<NaoEncontradoException>()).Which.Message.Should().Be("Contrato não encontrado.");
    }

    [Fact] // Sem contrato.ver → 403 antes de validar o mês e de ler
    public async Task ObterAsync_SemContratoVer_AcessoNegadoAntesDoMes()
    {
        DadoOContrato(TipoContrato.MensalFixo, 600, new DateOnly(2026, 1, 1));

        var acao = () => Leitura(null, Permissoes.ApontamentoVer).ObterAsync(Contrato, "abc");

        await acao.Should().ThrowAsync<AcessoNegadoException>();
        _consultas.Pedido.Should().BeNull();
    }

    [Fact] // D6: cada mês pela fórmula única, com os ajustes do mês e o mês sem soma zerado
    public async Task ObterAsync_MensalFixo_CadaMesPeloCalculoConsumo()
    {
        DadoOContrato(
            TipoContrato.MensalFixo, 600, new DateOnly(2026, 8, 1), null, [new MesReferencia(2026, 8)],
            Mes(2026, 8, consumido: 700, naoFaturavel: 30), Mes(2026, 10, consumido: 300, ajustes: 120));

        var evolucao = await Leitura().ObterAsync(Contrato, "2026-10");

        var somas = new[]
        {
            new SomasConsumo(700, 30, 700, 0, 0), new SomasConsumo(0, 0, 700, 0, 0), new SomasConsumo(300, 0, 1000, 120, 120),
        };
        evolucao.Meses.Should().Equal(
            CalculoConsumo.Calcular(Contrato, TipoContrato.MensalFixo, new MesReferencia(2026, 8), 600, somas[0]) with { PeriodoFechado = true },
            CalculoConsumo.Calcular(Contrato, TipoContrato.MensalFixo, new MesReferencia(2026, 9), 600, somas[1]),
            CalculoConsumo.Calcular(Contrato, TipoContrato.MensalFixo, new MesReferencia(2026, 10), 600, somas[2]));
        evolucao.Meses.Select(m => m.SaldoMinutos).Should().Equal(-100, 600, 420);
        evolucao.Meses.Select(m => m.PeriodoFechado).Should().Equal(true, false, false);
    }

    [Fact] // D6 e read side §3.2: o acumulado do banco de horas soma desde antes da janela e para em hoje no mês corrente
    public async Task ObterAsync_BancoDeHoras_AcumuladoDesdeAntesDaJanelaECortadoEmHoje()
    {
        DadoOContrato(
            TipoContrato.BancoHoras, 1200, new DateOnly(2025, 1, 1), null, null,
            Mes(2025, 3, consumido: 500, ajustes: 600),
            Mes(2026, 9, consumido: 200, naoFaturavel: 15),
            // Outubro é o mês de hoje (06/10): 50 minutos e o ajuste de 60 são de depois de hoje.
            Mes(2026, 10, consumido: 150, ateHoje: 100, ajustes: 300, ajustesAteHoje: 240));

        var evolucao = await Leitura().ObterAsync(Contrato, "2026-11");

        Periodos(evolucao).Should().Equal(Janela(2025, 12, 12));
        var setembro = evolucao.Meses.Single(m => m.Periodo == new MesReferencia(2026, 9));
        setembro.Should().Be(CalculoConsumo.Calcular(
            Contrato, TipoContrato.BancoHoras, new MesReferencia(2026, 9), 1200, new SomasConsumo(200, 15, 700, 0, 600)));
        var outubro = evolucao.Meses.Single(m => m.Periodo == new MesReferencia(2026, 10));
        outubro.Should().Be(CalculoConsumo.Calcular(
            Contrato, TipoContrato.BancoHoras, new MesReferencia(2026, 10), 1200, new SomasConsumo(150, 0, 800, 300, 840)));
        outubro.SaldoMinutos.Should().Be(1240, "1200 + 840 de ajustes até hoje − 800 consumidos até hoje");
        var novembro = evolucao.Meses[^1];
        novembro.ConsumidoMinutos.Should().Be(0);
        novembro.ConsumidoAcumuladoMinutos.Should().Be(800, "o mês depois de hoje acumula até hoje, como o /consumo");
        evolucao.Meses[0].ConsumidoAcumuladoMinutos.Should().Be(500, "dezembro de 2025 já traz março");
    }

    [Fact] // D6: AVULSO só com o consumido de cada mês, sem saldo nem contratado
    public async Task ObterAsync_Avulso_SoConsumidoSemSaldo()
    {
        DadoOContrato(TipoContrato.Avulso, null, new DateOnly(2026, 9, 1), null, null, Mes(2026, 9, consumido: 90, naoFaturavel: 10));

        var evolucao = await Leitura().ObterAsync(Contrato, "2026-10");

        evolucao.Meses.Select(m => (m.ConsumidoMinutos, m.NaoFaturavelMinutos, m.SaldoMinutos, m.Percentual))
            .Should().Equal((90, 10, (int?)null, (int?)null), (0, 0, null, null));
    }

    [Theory] // Bordas do calendário: o começo do ano 1 e o fim de 9999, sem estourar a data
    [InlineData("0001-05", 5)]
    [InlineData("9999-12", 12)]
    public async Task ObterAsync_MesNasBordasDoCalendario_SemErro(string ate, int meses)
    {
        DadoOContrato(TipoContrato.Avulso, null, DateOnly.MinValue);

        var evolucao = await Leitura().ObterAsync(Contrato, ate);

        evolucao.Meses.Should().HaveCount(meses);
        evolucao.Meses[^1].Periodo.ToString().Should().Be(ate);
    }

    private sealed class ConsultasFalsas : IConsultasContrato
    {
        public SomasEvolucaoConsumo? Somas { get; set; }

        public (Guid Contrato, MesReferencia UltimoMes, DateOnly Hoje)? Pedido { get; private set; }

        public Task<SomasEvolucaoConsumo?> SomasEvolucaoAsync(
            Guid contratoId, MesReferencia ultimoMes, DateOnly hoje, CancellationToken cancellationToken = default)
        {
            Pedido = (contratoId, ultimoMes, hoje);
            return Task.FromResult(Somas);
        }

        public Task<ConsumoContratoDto?> ConsumoAsync(
            Guid contratoId, MesReferencia periodo, DateOnly hoje, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ResultadoPaginado<ContratoResumoDto>> ListarAsync(
            Guid? clienteId, StatusContrato? status, string? ordem, Paginacao paginacao, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ContratoDto?> DetalharAsync(Guid id, DateOnly hoje, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> ExisteAtivoSobrepostoAsync(
            Guid clienteId, TipoContrato tipo, Periodo vigencia, Guid? ignorar, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<Guid>> VigentesDoClienteAsync(Guid clienteId, DateOnly hoje, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<ContratoDoTipo>> DoTipoNaDataAsync(
            Guid clienteId, TipoContrato tipo, DateOnly data, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class Contexto(IEnumerable<string> permissoes) : ITenantContext
    {
        public Guid? TenantId => Tenant;

        public bool EhCliente => false;

        public Guid? ClienteId => null;

        public Guid? UsuarioId => Guid.Empty;

        public string? Papel => "Leitor";

        public IReadOnlySet<string> Permissoes { get; } = permissoes.ToHashSet();

        public EscopoPortal? EscopoPortal => null;

        public Guid? AcessoPortalId => null;

        public Guid? SolicitacaoPermitida => null;
    }

    private sealed class Calendarios : ICalendarios
    {
        public Task<CalendarioUtil> DoTenantAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CalendarioUtil.Padrao(Tenant));

        public Task<CalendarioUtil> ParaEdicaoAsync(CancellationToken cancellationToken = default) => DoTenantAsync(cancellationToken);
    }

    private sealed class Relogio(DateTimeOffset agora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => agora;
    }
}
