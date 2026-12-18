using Acordu.Application.Common;
using Acordu.Application.Recorrencias;
using Acordu.Application.UnitTests.Exemplos;
using Acordu.Domain.Acesso;
using Acordu.Domain.Enums;

namespace Acordu.Application.UnitTests.Recorrencias;

/// <summary>
/// F18f (design D5): clientes no alvo, prévia do alvo e histórico das ocorrências: a ordem das conferências (403, 404,
/// 400), o contrato que as horas consumiriam hoje pela <see cref="ContratoDaOcorrencia"/> (<c>temContrato</c> sempre,
/// <c>contrato</c> só com <c>contrato.ver</c>) e o responsável pela <see cref="ResponsavelDaOcorrencia"/>. "Hoje" é
/// 06/10/2026 no fuso do tenant.
/// </summary>
public sealed class LeituraRecorrenciasTests
{
    private const string Condominio = "condomínio";

    private static readonly DateOnly Hoje = Falsos.Hoje;

    private readonly Guid _empresa = Guid.NewGuid();
    private readonly ConsultasFalsas _consultas = new();
    private readonly Guid _ana = Guid.NewGuid();
    private readonly Guid _bruno = Guid.NewGuid();

    public LeituraRecorrenciasTests()
    {
        _consultas.Equipe.AddRange([new Referencia(_ana, "Ana Lima"), new Referencia(_bruno, "Bruno Reis")]);
    }

    private static string[] Todas => [Permissoes.RecorrenciaVer, Permissoes.TarefaVer, Permissoes.ContratoVer];

    private LeituraRecorrencias Leitura(params string[] permissoes) => new(
        new ContextoDoDono(_empresa, Guid.NewGuid(), permissoes.Length == 0 ? Todas : permissoes),
        _consultas,
        new RelogioDoTenant(new CalendariosFixos(_empresa), new RelogioFixo(Falsos.Agora)));

    private RecorrenciaDto PorEtiqueta(TipoContrato? tipo = TipoContrato.MensalFixo, Guid? responsavel = null)
    {
        var recorrencia = Recorrencia(TipoAlvoRecorrencia.Etiqueta, null, Condominio, null, tipo, responsavel);
        _consultas.Recorrencias[recorrencia.Id] = recorrencia;
        return recorrencia;
    }

    private RecorrenciaDto PorCliente(Guid clienteId, Guid? contratoId, Guid? responsavel = null)
    {
        var recorrencia = Recorrencia(TipoAlvoRecorrencia.Cliente, clienteId, null, contratoId, null, responsavel);
        _consultas.Recorrencias[recorrencia.Id] = recorrencia;
        return recorrencia;
    }

    private static RecorrenciaDto Recorrencia(
        TipoAlvoRecorrencia tipoAlvo, Guid? clienteId, string? etiqueta, Guid? contratoId, TipoContrato? tipo, Guid? responsavel) =>
        new(Guid.NewGuid(), tipoAlvo, clienteId, clienteId is null ? null : "Cliente", etiqueta, etiqueta is null ? null : 0,
            contratoId, tipo, new ModeloTarefaDto("Fechamento mensal", null, responsavel, null, true, []),
            new RegraRecorrenciaDto(Periodicidade.Mensal, 31, 3, Hoje, null), new DateOnly(2026, 10, 31),
            StatusRecorrencia.Ativa, "1");

    private ClienteDoAlvo Cliente(string nome, Guid? responsavel = null)
    {
        var cliente = new ClienteDoAlvo(Guid.NewGuid(), nome, responsavel);
        _consultas.Clientes.Add(cliente);
        return cliente;
    }

    private ContratoDoAlvo Contrato(
        Guid clienteId, StatusContrato status = StatusContrato.Ativo, DateOnly? inicio = null, DateOnly? fim = null,
        TipoContrato tipo = TipoContrato.MensalFixo)
    {
        var contrato = new ContratoDoAlvo(Guid.NewGuid(), clienteId, tipo, status, inicio ?? new DateOnly(2026, 1, 1), fim);
        _consultas.Contratos.Add(contrato);
        return contrato;
    }

    [Fact] // F18-18
    public async Task ClientesNoAlvoAsync_PorEtiqueta_ClientesPeloNomeComContratoResponsavelEQuantidade()
    {
        var recorrencia = PorEtiqueta(responsavel: _bruno);
        var azul = Cliente("Condomínio Azul", responsavel: _ana);
        var bela = Cliente("Condomínio Bela Vista");
        var central = Cliente("Condomínio Central");
        var contratoAzul = Contrato(azul.Id, fim: new DateOnly(2026, 12, 31));
        var contratoBela = Contrato(bela.Id);
        Contrato(central.Id);

        var alvo = await Leitura().ClientesNoAlvoAsync(recorrencia.Id);

        alvo.Quantidade.Should().Be(3);
        alvo.Itens.Select(i => i.Cliente.Nome).Should().Equal("Condomínio Azul", "Condomínio Bela Vista", "Condomínio Central");
        alvo.Itens[0].TemContrato.Should().BeTrue();
        alvo.Itens[0].Contrato.Should().Be(new ContratoNoAlvoDto(contratoAzul.Id, TipoContrato.MensalFixo, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)));
        alvo.Itens[1].Contrato!.Id.Should().Be(contratoBela.Id);
        alvo.Itens[0].Responsavel.Should().Be(new Referencia(_ana, "Ana Lima"), "o responsável interno do cliente, da equipe");
        alvo.Itens[1].Responsavel.Should().Be(new Referencia(_bruno, "Bruno Reis"), "sem o do cliente, o da recorrência");
        _consultas.PedidoDeContratos.Should().Be((TipoContrato.MensalFixo, Hoje, 3), "uma consulta só, do tipo, com a data de hoje");
    }

    [Fact] // F18-18 (pergunta 2): responsável fora da equipe não vale
    public async Task ClientesNoAlvoAsync_ResponsavelForaDaEquipe_CaiParaODaRecorrenciaOuNenhum()
    {
        var saiu = Guid.NewGuid();
        var recorrencia = PorEtiqueta(responsavel: saiu);
        Cliente("Condomínio Azul", responsavel: saiu);
        Cliente("Condomínio Bela Vista", responsavel: _ana);

        var alvo = await Leitura().ClientesNoAlvoAsync(recorrencia.Id);

        alvo.Itens[0].Responsavel.Should().BeNull("nem o do cliente nem o da recorrência são da equipe");
        alvo.Itens[1].Responsavel!.Id.Should().Be(_ana);
    }

    [Fact] // F18-21
    public async Task ClientesNoAlvoAsync_ClienteSemContratoDoTipoVigente_HorasAvulsasComOuSemContratoVer()
    {
        var recorrencia = PorEtiqueta();
        var semContrato = Cliente("Condomínio Azul");
        var suspenso = Cliente("Condomínio Bela Vista");
        Contrato(suspenso.Id, StatusContrato.Suspenso);
        var outroTipo = Cliente("Condomínio Central");
        Contrato(outroTipo.Id, tipo: TipoContrato.BancoHoras);
        var vencido = Cliente("Condomínio Dourado");
        Contrato(vencido.Id, fim: Hoje.AddDays(-1));

        foreach (var permissoes in new[] { Todas, [Permissoes.RecorrenciaVer] })
        {
            var alvo = await Leitura(permissoes).ClientesNoAlvoAsync(recorrencia.Id);

            alvo.Quantidade.Should().Be(4, "quem não tem contrato continua no alvo e recebe as tarefas");
            alvo.Itens.Should().OnlyContain(i => !i.TemContrato && i.Contrato == null);
        }
    }

    [Fact] // F18-18 (D4): dois candidatos (ENCERRADO e ATIVO que se cruzam), vale o ATIVO
    public async Task ClientesNoAlvoAsync_EncerradoEAtivoNaData_EscolheOAtivo()
    {
        var recorrencia = PorEtiqueta();
        var azul = Cliente("Condomínio Azul");
        Contrato(azul.Id, StatusContrato.Encerrado, inicio: new DateOnly(2026, 9, 1));
        var ativo = Contrato(azul.Id, inicio: new DateOnly(2026, 1, 1));

        var alvo = await Leitura().ClientesNoAlvoAsync(recorrencia.Id);

        alvo.Itens.Single().Contrato!.Id.Should().Be(ativo.Id);
    }

    [Fact] // F18-75
    public async Task ClientesNoAlvoAsync_SemContratoVer_TemContratoSemOContrato()
    {
        var recorrencia = PorEtiqueta();
        var azul = Cliente("Condomínio Azul");
        Contrato(azul.Id);
        Cliente("Condomínio Bela Vista");

        var alvo = await Leitura(Permissoes.RecorrenciaVer).ClientesNoAlvoAsync(recorrencia.Id);

        alvo.Itens[0].TemContrato.Should().BeTrue();
        alvo.Itens[0].Contrato.Should().BeNull("sem contrato.ver, só se tem contrato do tipo");
        alvo.Itens[1].TemContrato.Should().BeFalse("horas avulsas");
        alvo.Itens[1].Contrato.Should().BeNull();
    }

    [Fact] // F18-21 ("sem contrato", pergunta 1)
    public async Task ClientesNoAlvoAsync_RecorrenciaSemContrato_TodosAvulsosSemLerContratos()
    {
        var recorrencia = PorEtiqueta(tipo: null);
        var azul = Cliente("Condomínio Azul");
        Contrato(azul.Id);

        var alvo = await Leitura().ClientesNoAlvoAsync(recorrencia.Id);

        alvo.Itens.Single().TemContrato.Should().BeFalse();
        _consultas.PedidoDeContratos.Should().BeNull();
    }

    [Fact] // F18-05
    public async Task ClientesNoAlvoAsync_NenhumClienteComAEtiqueta_ZeroSemMaisLeituras()
    {
        var recorrencia = PorEtiqueta();

        var alvo = await Leitura().ClientesNoAlvoAsync(recorrencia.Id);

        alvo.Quantidade.Should().Be(0);
        alvo.Itens.Should().BeEmpty();
        _consultas.PedidoDeContratos.Should().BeNull();
    }

    [Fact] // D5: na por cliente, o cliente dela com o contrato escolhido nela e o responsável do modelo
    public async Task ClientesNoAlvoAsync_PorCliente_OClienteComOContratoDelaEOResponsavelDoModelo()
    {
        var padaria = Cliente("Padaria Bom Grão", responsavel: _ana);
        var contrato = Contrato(padaria.Id, tipo: TipoContrato.BancoHoras);
        var recorrencia = PorCliente(padaria.Id, contrato.Id, responsavel: _bruno);

        var alvo = await Leitura().ClientesNoAlvoAsync(recorrencia.Id);

        _consultas.PedidoDeClientes.Should().Be(((string?)null, (Guid?)padaria.Id));
        var item = alvo.Itens.Single();
        item.Contrato!.Id.Should().Be(contrato.Id);
        item.Contrato.Tipo.Should().Be(TipoContrato.BancoHoras);
        item.Responsavel!.Id.Should().Be(_bruno, "na por cliente vale só o da recorrência");
    }

    [Theory] // D5: contrato da por cliente fora da vigência hoje ou SUSPENSO → horas avulsas, como no apontamento
    [InlineData(StatusContrato.Suspenso, "2026-01-01", null)]
    [InlineData(StatusContrato.Ativo, "2026-10-07", null)]
    [InlineData(StatusContrato.Encerrado, "2026-01-01", "2026-10-05")]
    public async Task ClientesNoAlvoAsync_PorClienteComContratoQueNaoValeHoje_HorasAvulsas(StatusContrato status, string inicio, string? fim)
    {
        var padaria = Cliente("Padaria Bom Grão");
        var contrato = Contrato(
            padaria.Id, status, DateOnly.Parse(inicio, System.Globalization.CultureInfo.InvariantCulture),
            fim is null ? null : DateOnly.Parse(fim, System.Globalization.CultureInfo.InvariantCulture));
        var recorrencia = PorCliente(padaria.Id, contrato.Id);

        var alvo = await Leitura().ClientesNoAlvoAsync(recorrencia.Id);

        alvo.Itens.Single().TemContrato.Should().BeFalse();
    }

    [Fact] // F18-24
    public async Task ClientesNoAlvoAsync_SemRecorrenciaVer_AcessoNegadoSemLer()
    {
        var recorrencia = PorEtiqueta();

        var ler = () => Leitura(Permissoes.TarefaVer, Permissoes.ContratoVer).ClientesNoAlvoAsync(recorrencia.Id);

        await ler.Should().ThrowAsync<AcessoNegadoException>();
        _consultas.Leituras.Should().Be(0);
    }

    [Fact] // F18-70
    public async Task ClientesNoAlvoAsync_RecorrenciaQueNaoExiste_NaoEncontrado()
    {
        var ler = () => Leitura().ClientesNoAlvoAsync(Guid.NewGuid());

        await ler.Should().ThrowAsync<NaoEncontradoException>();
    }

    [Fact] // F18-71
    public async Task PreviaDoAlvoAsync_EtiquetaNaoSalva_ClientesComContratoDoTipoEResponsavelSemGravar()
    {
        var azul = Cliente("Condomínio Azul");
        Cliente("Condomínio Bela Vista", responsavel: _ana);
        var contrato = Contrato(azul.Id, tipo: TipoContrato.BancoHoras);

        var alvo = await Leitura().PreviaDoAlvoAsync("  condomínio  ", "banco_horas", _bruno.ToString());

        _consultas.PedidoDeClientes.Should().Be(((string?)Condominio, (Guid?)null), "a etiqueta normalizada como na criação");
        alvo.Quantidade.Should().Be(2);
        alvo.Itens[0].Contrato!.Id.Should().Be(contrato.Id);
        alvo.Itens[0].Responsavel!.Id.Should().Be(_bruno);
        alvo.Itens[1].Responsavel!.Id.Should().Be(_ana);
        _consultas.PedidoDeContratos!.Value.Tipo.Should().Be(TipoContrato.BancoHoras);
    }

    [Theory] // F18-71: sem tipo de contrato, todos avulsos; responsável fora da equipe conta como nenhum
    [InlineData(null)]
    [InlineData("")]
    public async Task PreviaDoAlvoAsync_SemTipoEResponsavelForaDaEquipe_AvulsosSemResponsavel(string? tipo)
    {
        Cliente("Condomínio Azul");

        var alvo = await Leitura().PreviaDoAlvoAsync(Condominio, tipo, Guid.NewGuid().ToString());

        alvo.Itens.Single().TemContrato.Should().BeFalse();
        alvo.Itens.Single().Responsavel.Should().BeNull();
    }

    [Theory] // F18-72
    [InlineData(null)]
    [InlineData("")]
    [InlineData("    ")]
    [InlineData("condomínio residencial do bairro")]
    public async Task PreviaDoAlvoAsync_EtiquetaAusenteVaziaSoEspacosOuAcimaDe30_ErroNaEtiqueta(string? etiqueta)
    {
        var ler = () => Leitura().PreviaDoAlvoAsync(etiqueta, null, null);

        (await ler.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("etiqueta");
        _consultas.Leituras.Should().Be(0);
    }

    [Theory] // D5: parâmetros da prévia com o erro no campo
    [InlineData("MENSAL", null, "tipoContrato")]
    [InlineData(null, "nao-e-id", "responsavelId")]
    public async Task PreviaDoAlvoAsync_TipoDesconhecidoOuResponsavelMalformado_ErroNoCampo(string? tipo, string? responsavel, string campo)
    {
        var ler = () => Leitura().PreviaDoAlvoAsync(Condominio, tipo, responsavel);

        (await ler.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be(campo);
    }

    [Fact] // F18-74
    public async Task PreviaDoAlvoAsync_SemRecorrenciaVer_AcessoNegadoAntesDosParametros()
    {
        var ler = () => Leitura(Permissoes.TarefaVer).PreviaDoAlvoAsync(string.Empty, "x", "y");

        await ler.Should().ThrowAsync<AcessoNegadoException>();
        _consultas.Leituras.Should().Be(0);
    }

    [Fact] // F18-52
    public async Task TarefasAsync_ComFiltroPorCliente_PassaRecorrenciaClienteEPagina()
    {
        var recorrencia = PorEtiqueta();
        var azul = Guid.NewGuid();
        _consultas.ClientesDaEmpresa.Add(azul);

        await Leitura().TarefasAsync(recorrencia.Id, azul.ToString(), 2, 10);

        _consultas.PedidoDeTarefas.Should().Be((recorrencia.Id, (Guid?)azul, new Paginacao(2, 10)));
    }

    [Theory] // F18-68
    [InlineData(Permissoes.RecorrenciaVer)]
    [InlineData(Permissoes.ContratoVer)]
    public async Task TarefasAsync_SemTarefaVer_AcessoNegadoSemLer(string permissao)
    {
        var recorrencia = PorEtiqueta();

        var ler = () => Leitura(permissao).TarefasAsync(recorrencia.Id, null, null, null);

        await ler.Should().ThrowAsync<AcessoNegadoException>();
        _consultas.Leituras.Should().Be(0);
    }

    [Fact] // F18-70: o 404 da recorrência vem antes do clienteId
    public async Task TarefasAsync_RecorrenciaQueNaoExiste_NaoEncontradoAntesDoClienteId()
    {
        var ler = () => Leitura().TarefasAsync(Guid.NewGuid(), "nao-e-id", null, null);

        await ler.Should().ThrowAsync<NaoEncontradoException>();
    }

    [Fact] // F18-69
    public async Task TarefasAsync_ClienteDeOutraEmpresaOuQueNaoExiste_NaoEncontradoSemLerTarefas()
    {
        var recorrencia = PorEtiqueta();

        var ler = () => Leitura().TarefasAsync(recorrencia.Id, Guid.NewGuid().ToString(), null, null);

        (await ler.Should().ThrowAsync<NaoEncontradoException>()).Which.Message.Should().Contain("Cliente");
        _consultas.PedidoDeTarefas.Should().BeNull();
    }

    [Fact] // D5: clienteId malformado → 400 no campo
    public async Task TarefasAsync_ClienteIdMalformado_ErroNoCampo()
    {
        var recorrencia = PorEtiqueta();

        var ler = () => Leitura().TarefasAsync(recorrencia.Id, "nao-e-id", null, null);

        (await ler.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("clienteId");
    }

    /// <summary>Consultas em memória: clientes e contratos já como o banco os filtraria (ativos, do tipo, na data).</summary>
    private sealed class ConsultasFalsas : IConsultasRecorrencia
    {
        public Dictionary<Guid, RecorrenciaDto> Recorrencias { get; } = [];

        public List<ClienteDoAlvo> Clientes { get; } = [];

        public List<ContratoDoAlvo> Contratos { get; } = [];

        public List<Referencia> Equipe { get; } = [];

        public HashSet<Guid> ClientesDaEmpresa { get; } = [];

        public int Leituras { get; private set; }

        public (string? Etiqueta, Guid? ClienteId)? PedidoDeClientes { get; private set; }

        public (TipoContrato Tipo, DateOnly Data, int Clientes)? PedidoDeContratos { get; private set; }

        public (Guid Recorrencia, Guid? Cliente, Paginacao Paginacao)? PedidoDeTarefas { get; private set; }

        public Task<RecorrenciaDto?> DetalharAsync(Guid id, CancellationToken cancellationToken = default)
        {
            Leituras++;
            return Task.FromResult(Recorrencias.GetValueOrDefault(id));
        }

        public Task<bool> ExisteAsync(Guid id, CancellationToken cancellationToken = default)
        {
            Leituras++;
            return Task.FromResult(Recorrencias.ContainsKey(id));
        }

        public Task<IReadOnlyList<ClienteDoAlvo>> ClientesDoAlvoAsync(
            string? etiqueta, Guid? clienteId, CancellationToken cancellationToken = default)
        {
            Leituras++;
            PedidoDeClientes = (etiqueta, clienteId);
            return Task.FromResult<IReadOnlyList<ClienteDoAlvo>>([.. Clientes
                .Where(c => clienteId == null || c.Id == clienteId)
                .OrderBy(c => c.Nome, StringComparer.Ordinal)]);
        }

        public Task<IReadOnlyList<ContratoDoAlvo>> ContratosDoTipoAsync(
            IReadOnlyCollection<Guid> clienteIds, TipoContrato tipo, DateOnly data, CancellationToken cancellationToken = default)
        {
            Leituras++;
            PedidoDeContratos = (tipo, data, clienteIds.Count);
            return Task.FromResult<IReadOnlyList<ContratoDoAlvo>>([.. Contratos.Where(c =>
                clienteIds.Contains(c.ClienteId) && c.Tipo == tipo && c.Status != StatusContrato.Suspenso
                && c.Inicio <= data && (c.Fim == null || c.Fim >= data))]);
        }

        public Task<ContratoDoAlvo?> ContratoAsync(Guid contratoId, CancellationToken cancellationToken = default)
        {
            Leituras++;
            return Task.FromResult(Contratos.SingleOrDefault(c => c.Id == contratoId));
        }

        public Task<IReadOnlyList<Referencia>> EquipeAsync(CancellationToken cancellationToken = default)
        {
            Leituras++;
            return Task.FromResult<IReadOnlyList<Referencia>>(Equipe);
        }

        public Task<bool> ClienteExisteAsync(Guid clienteId, CancellationToken cancellationToken = default)
        {
            Leituras++;
            return Task.FromResult(ClientesDaEmpresa.Contains(clienteId));
        }

        public Task<ResultadoPaginado<TarefaDaRecorrenciaDto>> TarefasAsync(
            Guid recorrenciaId, Guid? clienteId, Paginacao paginacao, CancellationToken cancellationToken = default)
        {
            Leituras++;
            PedidoDeTarefas = (recorrenciaId, clienteId, paginacao);
            return Task.FromResult(new ResultadoPaginado<TarefaDaRecorrenciaDto>([], paginacao.Pagina, paginacao.TamanhoPagina, 0));
        }

        public Task<ResultadoPaginado<RecorrenciaResumoDto>> ListarAsync(
            Guid? clienteId, StatusRecorrencia? status, string? ordem, Paginacao paginacao, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<Guid>> DevidasAsync(DateOnly hoje, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<ClienteNoAlvo>> ClientesNoAlvoAsync(string etiqueta, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlySet<Guid>> ClientesComTarefaAsync(
            Guid recorrenciaId, DateOnly dataReferencia, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
