using Acordu.Application.Abstractions;
using Acordu.Application.Common;
using Acordu.Application.Relatorios;
using Acordu.Domain.Acesso;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.UnitTests.Relatorios;

/// <summary>
/// Contrato §11g e read side §6b: período, validação em campo, totais, linhas, filtros e comparação com o contratado do
/// relatório de horas (F16a, F16b, F16d).
/// </summary>
public sealed class LeituraRelatorioHorasTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Ana = Guid.NewGuid();
    private static readonly Guid Padaria = Guid.NewGuid();

    // 01/11/2026 01:00 UTC = 31/10/2026 22:00 em Brasília: o mês corrente da empresa ainda é outubro.
    private static readonly DateTimeOffset VirandoOMes = new(2026, 11, 1, 1, 0, 0, TimeSpan.Zero);

    private readonly ConsultasFalsas _consultas = new();

    private LeituraRelatorioHoras Leitura(DateTimeOffset? agora = null, params string[] permissoes) =>
        new(new Contexto(permissoes.Length == 0 ? [Permissoes.ApontamentoVer] : permissoes), _consultas,
            new RelogioDoTenant(new Calendarios(), new Relogio(agora ?? VirandoOMes)));

    [Fact] // F16-01
    public async Task ObterAsync_SemPeriodo_MesCorrenteNoFusoDaEmpresa()
    {
        var relatorio = await Leitura().ObterAsync(null, null, null);

        relatorio.De.Should().Be(new DateOnly(2026, 10, 1), "às 22h de 31/10 em Brasília o mês ainda é outubro, embora em UTC já seja novembro");
        relatorio.Ate.Should().Be(new DateOnly(2026, 10, 31));
        _consultas.Pedido.Should().Be((AgrupamentoHoras.Pessoa, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)));
        relatorio.Agrupamento.Should().Be(AgrupamentoHoras.Pessoa);
    }

    [Theory] // F16-01: o mês corrente é o do fuso da empresa (Brasília, UTC-3), não o do relógio em UTC
    [InlineData("2026-10-31T23:59:59+00:00", "2026-10-01", "2026-10-31")]
    [InlineData("2026-11-01T02:59:59+00:00", "2026-10-01", "2026-10-31")] // 23:59:59 de 31/10 em Brasília
    [InlineData("2026-11-01T03:00:00+00:00", "2026-11-01", "2026-11-30")] // 00:00 de 01/11 em Brasília
    [InlineData("2027-01-01T02:59:59+00:00", "2026-12-01", "2026-12-31")] // virada do ano
    [InlineData("2027-01-01T03:00:00+00:00", "2027-01-01", "2027-01-31")]
    [InlineData("2028-03-01T02:59:59+00:00", "2028-02-01", "2028-02-29")] // fevereiro bissexto
    public async Task ObterAsync_SemPeriodo_ViradaDoMesNoFusoDaEmpresa(string agora, string de, string ate)
    {
        var relatorio = await Leitura(DateTimeOffset.Parse(agora, System.Globalization.CultureInfo.InvariantCulture)).ObterAsync(null, null, null);

        relatorio.De.Should().Be(DateOnly.Parse(de, System.Globalization.CultureInfo.InvariantCulture));
        relatorio.Ate.Should().Be(DateOnly.Parse(ate, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact] // F16-02
    public async Task ObterAsync_PeriodoInformado_PassaDeEAteInclusivosAConsulta()
    {
        var relatorio = await Leitura().ObterAsync("2026-09-10", "2026-09-20", "CLIENTE");

        _consultas.Pedido.Should().Be((AgrupamentoHoras.Cliente, new DateOnly(2026, 9, 10), new DateOnly(2026, 9, 20)));
        relatorio.De.Should().Be(new DateOnly(2026, 9, 10));
        relatorio.Ate.Should().Be(new DateOnly(2026, 9, 20));
    }

    [Fact] // F16-03
    public async Task ObterAsync_FaturavelENaoFaturavel_TotalDaLinhaEhASoma()
    {
        _consultas.Somas.Add(new SomaHorasGrupo(Ana, "Ana Lima", 150, 45));

        var relatorio = await Leitura().ObterAsync(null, null, null);

        var linha = relatorio.Linhas.Single();
        linha.Pessoa.Should().Be(new Referencia(Ana, "Ana Lima"));
        linha.Cliente.Should().BeNull();
        linha.FaturavelMinutos.Should().Be(150);
        linha.NaoFaturavelMinutos.Should().Be(45);
        linha.TotalMinutos.Should().Be(195);
    }

    [Fact] // F16-04
    public async Task ObterAsync_VariasLinhas_TotalGeralEhASomaDasLinhasNaOrdemDaConsulta()
    {
        _consultas.Somas.AddRange(
        [
            new SomaHorasGrupo(Padaria, "Padaria Bom Grão", 300, 60),
            new SomaHorasGrupo(null, null, 90, 30),
            new SomaHorasGrupo(Guid.NewGuid(), "Contábil Silva", 0, 45),
        ]);

        var relatorio = await Leitura().ObterAsync(null, null, "cliente");

        relatorio.Linhas.Select(l => l.TotalMinutos).Should().Equal(360, 120, 45);
        relatorio.Total.Should().Be(new TotaisHorasDto(525, 390, 135));
    }

    [Fact] // F16-05
    public async Task ObterAsync_SemApontamentos_SemLinhasETotaisZero()
    {
        var relatorio = await Leitura().ObterAsync("2026-03-01", "2026-03-31", null);

        relatorio.Linhas.Should().BeEmpty();
        relatorio.Total.Should().Be(new TotaisHorasDto(0, 0, 0));
    }

    [Fact] // F16-07
    public async Task ObterAsync_Periodo366Dias_Responde()
    {
        var relatorio = await Leitura().ObterAsync("2027-01-01", "2028-01-01", null);

        relatorio.Ate.Should().Be(new DateOnly(2028, 1, 1));
        _consultas.Pedido.Should().NotBeNull();
    }

    [Theory] // F16-08
    [InlineData("2026-01-01", "2027-01-02")]
    [InlineData("2025-01-01", "2026-10-01")]
    public async Task ObterAsync_PeriodoAcimaDe366Dias_ErroEmAteSemConsultar(string de, string ate)
    {
        var acao = () => Leitura().ObterAsync(de, ate, null);

        (await acao.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("ate");
        _consultas.Pedido.Should().BeNull();
    }

    [Fact] // F16-08
    public async Task ObterAsync_SoDeHaMaisDeUmAno_ErroEmAte()
    {
        var acao = () => Leitura().ObterAsync("2025-01-01", null, null);

        (await acao.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("ate");
    }

    [Fact] // F16-09
    public async Task ObterAsync_DeDepoisDeAte_ErroEmAte()
    {
        var acao = () => Leitura().ObterAsync("2026-10-10", "2026-10-09", null);

        var erro = (await acao.Should().ThrowAsync<ArgumentException>()).Which;
        erro.ParamName.Should().Be("ate");
        erro.Message.Should().StartWith("O fim do período não pode ser anterior ao início.");
        _consultas.Pedido.Should().BeNull();
    }

    [Theory] // F16-10
    [InlineData("2026-02-30", "2026-03-31", "de")]
    [InlineData("ontem", "2026-03-31", "de")]
    [InlineData("2026-3-1", "2026-03-31", "de")]
    [InlineData("01/03/2026", "2026-03-31", "de")]
    [InlineData("2026-03-01", "2026-02-30", "ate")]
    [InlineData("2026-03-01", "texto", "ate")]
    [InlineData("2026-03-01", "2026-13-01", "ate")]
    public async Task ObterAsync_DataInvalida_ErroNoCampoDaData(string de, string ate, string campo)
    {
        var acao = () => Leitura().ObterAsync(de, ate, null);

        var erro = (await acao.Should().ThrowAsync<ArgumentException>()).Which;
        erro.ParamName.Should().Be(campo);
        erro.Message.Should().StartWith("Data inválida.");
        _consultas.Pedido.Should().BeNull();
    }

    [Theory] // F16-11
    [InlineData("PROJETO")]
    [InlineData("tarefa")]
    [InlineData("1")]
    public async Task ObterAsync_AgrupamentoDesconhecido_ErroEmAgrupamento(string agrupamento)
    {
        var acao = () => Leitura().ObterAsync(null, null, agrupamento);

        var erro = (await acao.Should().ThrowAsync<ArgumentException>()).Which;
        erro.ParamName.Should().Be("agrupamento");
        erro.Message.Should().StartWith("Agrupe por pessoa, cliente ou contrato.");
        _consultas.Pedido.Should().BeNull();
    }

    [Theory]
    [InlineData("pessoa", AgrupamentoHoras.Pessoa)]
    [InlineData(" Cliente ", AgrupamentoHoras.Cliente)]
    [InlineData("contrato", AgrupamentoHoras.Contrato)]
    [InlineData("", AgrupamentoHoras.Pessoa)]
    public async Task ObterAsync_AgrupamentoSemDiferenciarMaiusculas_Aceita(string agrupamento, AgrupamentoHoras esperado)
    {
        var relatorio = await Leitura().ObterAsync(null, null, agrupamento);

        relatorio.Agrupamento.Should().Be(esperado);
    }

    [Fact] // F16-14, F16-15
    public async Task ObterAsync_PorCliente_LinhaDoClienteESemCliente()
    {
        _consultas.Somas.AddRange([new SomaHorasGrupo(Padaria, "Padaria Bom Grão", 60, 0), new SomaHorasGrupo(null, null, 30, 0)]);

        var relatorio = await Leitura().ObterAsync(null, null, "CLIENTE");

        relatorio.Linhas[0].Cliente.Should().Be(new Referencia(Padaria, "Padaria Bom Grão"));
        relatorio.Linhas[0].Pessoa.Should().BeNull();
        relatorio.Linhas[1].Cliente.Should().BeNull("cliente nulo é a linha \"Sem cliente\"");
        relatorio.Linhas[1].TotalMinutos.Should().Be(30);
    }

    [Fact] // F16-35
    public async Task ObterAsync_SemApontamentoVer_NegaAntesDeValidar()
    {
        var acao = () => Leitura(null, Permissoes.DashboardVer, Permissoes.ContratoVer).ObterAsync("texto", null, "PROJETO");

        await acao.Should().ThrowAsync<AcessoNegadoException>();
        _consultas.Pedido.Should().BeNull();
    }

    [Fact] // F16-29
    public async Task ObterAsync_FiltroPorCliente_ConfereOClienteEPassaOFiltroAConsulta()
    {
        _consultas.Clientes.Add(Padaria);

        await Leitura().ObterAsync(null, null, "CLIENTE", Padaria.ToString());

        _consultas.ClienteConferido.Should().Be(Padaria);
        _consultas.Filtro.Should().Be(new FiltroRelatorioHoras(Padaria, null, null));
    }

    [Fact] // F16-30
    public async Task ObterAsync_ClienteForaDaEmpresa_404SemConsultar()
    {
        var acao = () => Leitura().ObterAsync(null, null, null, Guid.NewGuid().ToString());

        (await acao.Should().ThrowAsync<NaoEncontradoException>()).Which.Message.Should().Be("Cliente não encontrado.");
        _consultas.Pedido.Should().BeNull();
    }

    [Fact] // F16-30: o 404 do cliente vem antes do 400 dos outros parâmetros
    public async Task ObterAsync_ClienteForaDaEmpresaComParametroInvalido_404AntesDo400()
    {
        var acao = () => Leitura().ObterAsync("texto", "2026-02-30", "PROJETO", Guid.NewGuid().ToString(), null, "x");

        await acao.Should().ThrowAsync<NaoEncontradoException>();
    }

    [Fact] // F16-30: a permissão vem antes do 404
    public async Task ObterAsync_SemApontamentoVerComClienteDeFora_403SemConferirOCliente()
    {
        var acao = () => Leitura(null, Permissoes.ClienteVer).ObterAsync(null, null, null, Guid.NewGuid().ToString());

        await acao.Should().ThrowAsync<AcessoNegadoException>();
        _consultas.ClienteConferido.Should().BeNull();
    }

    [Theory] // dado inválido: identificador que não é Guid sai no campo, sem consultar
    [InlineData("abc", null, "clienteId")]
    [InlineData("00000000-0000-0000-0000-000000000000", null, "clienteId")]
    [InlineData(null, "123", "responsavelId")]
    public async Task ObterAsync_IdentificadorInvalido_ErroNoCampo(string? clienteId, string? responsavelId, string campo)
    {
        var acao = () => Leitura().ObterAsync(null, null, null, clienteId, null, responsavelId);

        var erro = (await acao.Should().ThrowAsync<ArgumentException>()).Which;
        erro.ParamName.Should().Be(campo);
        erro.Message.Should().StartWith("Identificador inválido.");
        _consultas.Pedido.Should().BeNull();
        _consultas.ClienteConferido.Should().BeNull();
    }

    [Fact] // F16-31, F16-32, F16-33
    public async Task ObterAsync_FiltrosCombinados_PassaOsTresAConsultaComAEtiquetaAparada()
    {
        _consultas.Clientes.Add(Padaria);

        await Leitura().ObterAsync(null, null, null, Padaria.ToString(), "  Varejo ", Ana.ToString());

        _consultas.Filtro.Should().Be(new FiltroRelatorioHoras(Padaria, "Varejo", Ana));
    }

    [Fact] // F16-31, F16-32
    public async Task ObterAsync_FiltrosVazios_SemFiltro()
    {
        await Leitura().ObterAsync(null, null, null, " ", "  ", "");

        _consultas.Filtro.Should().Be(FiltroRelatorioHoras.Nenhum);
        _consultas.ClienteConferido.Should().BeNull();
    }

    [Fact] // F16-34
    public async Task ObterAsync_EtiquetaOuResponsavelSemCliente_VazioSemConferirExistencia()
    {
        var relatorio = await Leitura().ObterAsync(null, null, null, null, "Ninguém tem", Guid.NewGuid().ToString());

        relatorio.Linhas.Should().BeEmpty();
        relatorio.Total.Should().Be(new TotaisHorasDto(0, 0, 0));
        _consultas.ClienteConferido.Should().BeNull("só o clienteId responde 404; etiqueta e responsável filtram");
    }

    [Fact] // F16-16, F16-17
    public async Task ObterAsync_PorContrato_LinhaComClienteEContratoESemContratoESemCliente()
    {
        var contrato = Mensal(1200);
        _consultas.Somas.AddRange([
            new SomaHorasGrupo(Padaria, "Padaria Bom Grão", 300, 60, contrato),
            new SomaHorasGrupo(Padaria, "Padaria Bom Grão", 90, 0),
            new SomaHorasGrupo(null, null, 30, 0)]);

        var relatorio = await Leitura(null, Permissoes.ApontamentoVer).ObterAsync(null, null, "CONTRATO");

        relatorio.Agrupamento.Should().Be(AgrupamentoHoras.Contrato);
        _consultas.Pedido!.Value.Agrupamento.Should().Be(AgrupamentoHoras.Contrato);
        relatorio.Linhas[0].Cliente.Should().Be(new Referencia(Padaria, "Padaria Bom Grão"));
        relatorio.Linhas[0].Contrato.Should().Be(new ContratoDaLinhaDto(contrato.Id, TipoContrato.MensalFixo, contrato.Inicio));
        relatorio.Linhas[0].Pessoa.Should().BeNull();
        relatorio.Linhas[1].Cliente.Should().Be(new Referencia(Padaria, "Padaria Bom Grão"));
        relatorio.Linhas[1].Contrato.Should().BeNull("contrato nulo com cliente é a linha \"Sem contrato\" daquele cliente");
        relatorio.Linhas[2].Cliente.Should().BeNull("cliente nulo é a linha \"Sem cliente\"");
        relatorio.Linhas[2].Contrato.Should().BeNull();
        relatorio.Total.Should().Be(new TotaisHorasDto(480, 420, 60));
    }

    [Fact] // F16-19, F16-20
    public async Task ObterAsync_MensalFixoNumMes_ComparacaoDoMesPeloCalculoConsumo()
    {
        var contrato = Mensal(1200);
        _consultas.Somas.Add(new SomaHorasGrupo(Padaria, "Padaria Bom Grão", 1260, 30, contrato));
        _consultas.Comparacao = new SomasComparacao([new SomaConsumoMes(contrato.Id, new MesReferencia(2026, 10), 1260, 0)], []);

        var relatorio = await PorContrato().ObterAsync("2026-10-01", "2026-10-31", "CONTRATO");

        relatorio.ComparacaoVisivel.Should().BeTrue();
        var linha = relatorio.Linhas.Single();
        linha.Comparacoes.Should().Equal(new ComparacaoContratoDto(ReferenciaComparacao.Mes, "2026-10", null, 1200, 1260, -60, 105, true));
        linha.Passou.Should().BeTrue();
        var pedido = _consultas.PedidoComparacao!.Value;
        pedido.Mensais.Should().Equal(contrato.Id);
        pedido.Bancos.Should().BeEmpty();
        (pedido.PrimeiroMes, pedido.UltimoMes).Should().Be((new MesReferencia(2026, 10), new MesReferencia(2026, 10)));
    }

    [Fact] // F16-19: dentro da franquia, com ajuste no mês, não passou
    public async Task ObterAsync_MensalFixoDentroDaFranquia_NaoPassouComAjusteDoMesNoContratado()
    {
        var contrato = Mensal(600);
        _consultas.Somas.Add(new SomaHorasGrupo(Padaria, "Padaria Bom Grão", 450, 0, contrato));
        _consultas.Comparacao = new SomasComparacao([new SomaConsumoMes(contrato.Id, new MesReferencia(2026, 10), 450, 120)], []);

        var linha = (await PorContrato().ObterAsync("2026-10-01", "2026-10-31", "CONTRATO")).Linhas.Single();

        linha.Comparacoes.Should().Equal(new ComparacaoContratoDto(ReferenciaComparacao.Mes, "2026-10", null, 720, 450, 270, 62, false));
        linha.Passou.Should().BeFalse();
    }

    [Fact] // F16-21, read side §11: mês fora da vigência fica fora
    public async Task ObterAsync_MensalFixoEmTresMeses_UmaComparacaoPorMesDaVigenciaEPassouSeAlgumPassou()
    {
        var contrato = Mensal(600, inicio: new DateOnly(2026, 9, 15));
        _consultas.Somas.Add(new SomaHorasGrupo(Padaria, "Padaria Bom Grão", 1000, 0, contrato));
        _consultas.Comparacao = new SomasComparacao(
            [new SomaConsumoMes(contrato.Id, new MesReferencia(2026, 9), 700, 0), new SomaConsumoMes(contrato.Id, new MesReferencia(2026, 10), 300, 0)],
            []);

        var linha = (await PorContrato().ObterAsync("2026-08-01", "2026-10-31", "CONTRATO")).Linhas.Single();

        linha.Comparacoes.Should().Equal(
            new ComparacaoContratoDto(ReferenciaComparacao.Mes, "2026-09", null, 600, 700, -100, 116, true),
            new ComparacaoContratoDto(ReferenciaComparacao.Mes, "2026-10", null, 600, 300, 300, 50, false));
        linha.Passou.Should().BeTrue("setembro passou da franquia");
        _consultas.PedidoComparacao!.Value.PrimeiroMes.Should().Be(new MesReferencia(2026, 8));
    }

    [Fact] // F16-21, read side §11: mês depois do fim da vigência (contrato encerrado) fica fora; mês sem horas compara com zero
    public async Task ObterAsync_MensalFixoEncerradoNoMeio_SoOsMesesDaVigencia()
    {
        var contrato = Mensal(600, inicio: new DateOnly(2026, 1, 1), fim: new DateOnly(2026, 8, 10));
        _consultas.Somas.Add(new SomaHorasGrupo(Padaria, "Padaria Bom Grão", 100, 0, contrato));
        _consultas.Comparacao = new SomasComparacao([new SomaConsumoMes(contrato.Id, new MesReferencia(2026, 8), 100, 0)], []);

        var linha = (await PorContrato().ObterAsync("2026-07-01", "2026-10-31", "CONTRATO")).Linhas.Single();

        linha.Comparacoes!.Select(c => (c.Mes, c.ConsumidoMinutos)).Should().Equal(("2026-07", 0), ("2026-08", 100));
        linha.Passou.Should().BeFalse();
    }

    [Fact] // F16-21 (premissa 5 do F16d): MENSAL_FIXO com franquia sem nenhum mês na vigência: lista vazia e não passou
    public async Task ObterAsync_MensalFixoSemNenhumMesNaVigencia_ComparacoesVaziasENaoPassou()
    {
        var contrato = Mensal(600, inicio: new DateOnly(2026, 12, 1));
        _consultas.Somas.Add(new SomaHorasGrupo(Padaria, "Padaria Bom Grão", 100, 0, contrato));

        var linha = (await PorContrato().ObterAsync("2026-10-01", "2026-10-31", "CONTRATO")).Linhas.Single();

        linha.TotalMinutos.Should().Be(100);
        linha.Comparacoes.Should().NotBeNull().And.BeEmpty();
        linha.Passou.Should().BeFalse();
    }

    [Fact] // F16-22
    public async Task ObterAsync_MensalFixoPeriodoDentroDoMes_ComparaOMesInteiroEAsHorasSaoAsDoPeriodo()
    {
        var contrato = Mensal(1200);
        _consultas.Somas.Add(new SomaHorasGrupo(Padaria, "Padaria Bom Grão", 200, 0, contrato));
        _consultas.Comparacao = new SomasComparacao([new SomaConsumoMes(contrato.Id, new MesReferencia(2026, 10), 900, 0)], []);

        var linha = (await PorContrato().ObterAsync("2026-10-10", "2026-10-20", "CONTRATO")).Linhas.Single();

        linha.TotalMinutos.Should().Be(200);
        linha.Comparacoes.Should().ContainSingle().Which.Should().Be(
            new ComparacaoContratoDto(ReferenciaComparacao.Mes, "2026-10", null, 1200, 900, 300, 75, false));
        _consultas.Pedido.Should().Be((AgrupamentoHoras.Contrato, new DateOnly(2026, 10, 10), new DateOnly(2026, 10, 20)));
        _consultas.PedidoComparacao!.Value.UltimoMes.Should().Be(new MesReferencia(2026, 10));
    }

    [Theory] // F16-23, F16-24 (D3): corte no menor entre o ate e hoje (31/10/2026 no fuso da empresa)
    [InlineData("2026-09-01", "2026-09-30", "2026-09-30")]
    [InlineData("2026-10-10", "2026-10-20", "2026-10-20")]
    [InlineData("2026-10-01", "2026-12-31", "2026-10-31")]
    public async Task ObterAsync_BancoDeHoras_SaldoAcumuladoAteOCorte(string de, string ate, string corte)
    {
        var contrato = Banco(1200);
        _consultas.Somas.Add(new SomaHorasGrupo(Padaria, "Padaria Bom Grão", 300, 0, contrato));
        _consultas.Comparacao = new SomasComparacao([], [new SomaConsumoAcumulado(contrato.Id, 900, 600)]);

        var linha = (await PorContrato().ObterAsync(de, ate, "CONTRATO")).Linhas.Single();

        var dataDoCorte = DateOnly.Parse(corte, System.Globalization.CultureInfo.InvariantCulture);
        _consultas.PedidoComparacao!.Value.Corte.Should().Be(dataDoCorte);
        _consultas.PedidoComparacao!.Value.Bancos.Should().Equal(contrato.Id);
        linha.Comparacoes.Should().Equal(
            new ComparacaoContratoDto(ReferenciaComparacao.Acumulado, null, dataDoCorte, 1800, 900, 900, 50, false));
        linha.Passou.Should().BeFalse();
    }

    [Fact] // F16-25
    public async Task ObterAsync_BancoDeHorasNegativo_Passou()
    {
        var contrato = Banco(600);
        _consultas.Somas.Add(new SomaHorasGrupo(Padaria, "Padaria Bom Grão", 300, 0, contrato));
        _consultas.Comparacao = new SomasComparacao([], [new SomaConsumoAcumulado(contrato.Id, 700, 0)]);

        var linha = (await PorContrato().ObterAsync("2026-10-01", "2026-10-31", "CONTRATO")).Linhas.Single();

        linha.Comparacoes.Should().ContainSingle().Which.SaldoMinutos.Should().Be(-100);
        linha.Passou.Should().BeTrue();
    }

    [Fact] // F16-26
    public async Task ObterAsync_AvulsoEMensalSemFranquia_SoAsHorasSemComparacaoNemConsulta()
    {
        _consultas.Somas.AddRange([
            new SomaHorasGrupo(Padaria, "Padaria Bom Grão", 300, 0, new ContratoDaSoma(Guid.NewGuid(), TipoContrato.Avulso, new DateOnly(2026, 1, 1), null, null)),
            new SomaHorasGrupo(Padaria, "Padaria Bom Grão", 200, 0, Mensal(null))]);

        var relatorio = await PorContrato().ObterAsync(null, null, "CONTRATO");

        relatorio.ComparacaoVisivel.Should().BeTrue("a pessoa tem contrato.ver; só esses contratos não têm contratado");
        relatorio.Linhas.Should().AllSatisfy(l =>
        {
            l.Comparacoes.Should().BeNull();
            l.Passou.Should().BeNull();
        });
        _consultas.PedidoComparacao.Should().BeNull();
    }

    [Fact] // F16-28
    public async Task ObterAsync_SemContratoVer_HorasSemComparacaoNemConsulta()
    {
        var contrato = Banco(600);
        _consultas.Somas.Add(new SomaHorasGrupo(Padaria, "Padaria Bom Grão", 300, 0, contrato));
        _consultas.Comparacao = new SomasComparacao([], [new SomaConsumoAcumulado(contrato.Id, 700, 0)]);

        var relatorio = await Leitura(null, Permissoes.ApontamentoVer, Permissoes.ClienteVer).ObterAsync(null, null, "CONTRATO");

        relatorio.ComparacaoVisivel.Should().BeFalse();
        var linha = relatorio.Linhas.Single();
        linha.Contrato.Should().NotBeNull("o contrato da linha continua identificado");
        linha.TotalMinutos.Should().Be(300);
        linha.Comparacoes.Should().BeNull();
        linha.Passou.Should().BeNull();
        _consultas.PedidoComparacao.Should().BeNull();
    }

    [Theory] // comparação só no agrupamento por contrato
    [InlineData("PESSOA")]
    [InlineData("CLIENTE")]
    public async Task ObterAsync_OutroAgrupamentoComContratoVer_SemComparacao(string agrupamento)
    {
        _consultas.Somas.Add(new SomaHorasGrupo(Padaria, "Padaria Bom Grão", 300, 0));

        var relatorio = await PorContrato().ObterAsync(null, null, agrupamento);

        relatorio.ComparacaoVisivel.Should().BeFalse();
        relatorio.Linhas.Single().Contrato.Should().BeNull();
        relatorio.Linhas.Single().Comparacoes.Should().BeNull();
        _consultas.PedidoComparacao.Should().BeNull();
    }

    private LeituraRelatorioHoras PorContrato() => Leitura(null, Permissoes.ApontamentoVer, Permissoes.ContratoVer);

    private static ContratoDaSoma Mensal(int? franquia, DateOnly? inicio = null, DateOnly? fim = null) =>
        new(Guid.NewGuid(), TipoContrato.MensalFixo, inicio ?? new DateOnly(2026, 1, 1), fim, franquia);

    private static ContratoDaSoma Banco(int franquia) =>
        new(Guid.NewGuid(), TipoContrato.BancoHoras, new DateOnly(2026, 1, 1), null, franquia);

    private sealed class ConsultasFalsas : IConsultasRelatorioHoras
    {
        public List<SomaHorasGrupo> Somas { get; } = [];

        public SomasComparacao Comparacao { get; set; } = SomasComparacao.Nenhuma;

        public (Guid[] Mensais, Guid[] Bancos, MesReferencia PrimeiroMes, MesReferencia UltimoMes, DateOnly Corte)? PedidoComparacao { get; private set; }

        public HashSet<Guid> Clientes { get; } = [];

        public (AgrupamentoHoras Agrupamento, DateOnly De, DateOnly Ate)? Pedido { get; private set; }

        public FiltroRelatorioHoras? Filtro { get; private set; }

        public Guid? ClienteConferido { get; private set; }

        public Task<IReadOnlyList<SomaHorasGrupo>> SomarAsync(
            AgrupamentoHoras agrupamento,
            DateOnly de,
            DateOnly ate,
            FiltroRelatorioHoras? filtro = null,
            CancellationToken cancellationToken = default)
        {
            Pedido = (agrupamento, de, ate);
            Filtro = filtro;
            return Task.FromResult<IReadOnlyList<SomaHorasGrupo>>(Somas);
        }

        public Task<bool> ClienteExisteAsync(Guid clienteId, CancellationToken cancellationToken = default)
        {
            ClienteConferido = clienteId;
            return Task.FromResult(Clientes.Contains(clienteId));
        }

        public Task<SomasComparacao> SomarComparacaoAsync(
            IReadOnlyCollection<Guid> mensais,
            IReadOnlyCollection<Guid> bancos,
            MesReferencia primeiroMes,
            MesReferencia ultimoMes,
            DateOnly corte,
            CancellationToken cancellationToken = default)
        {
            PedidoComparacao = ([.. mensais], [.. bancos], primeiroMes, ultimoMes, corte);
            return Task.FromResult(Comparacao);
        }
    }

    private sealed class Contexto(IEnumerable<string> permissoes) : ITenantContext
    {
        public Guid? TenantId => Tenant;

        public bool EhCliente => false;

        public Guid? ClienteId => null;

        public Guid? UsuarioId => Ana;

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
