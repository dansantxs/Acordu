using Acordu.Application.Abstractions;
using Acordu.Application.Common;
using Acordu.Application.Recorrencias;
using Acordu.Application.UnitTests.Exemplos;
using Acordu.Domain.Acesso;
using Acordu.Domain.Common;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.Exceptions;

namespace Acordu.Application.UnitTests.Recorrencias;

/// <summary>
/// F18e (design D5): criar e editar a recorrência por etiqueta, os erros de campo do alvo, da etiqueta e do tipo de
/// contrato, o tipo do alvo fixo e a permissão antes de tudo. "Hoje" é 06/10/2026 no fuso do tenant.
/// </summary>
public sealed class ComandosRecorrenciaTests
{
    private const string Condominio = "condomínio";

    private static readonly DateOnly Hoje = Falsos.Hoje;

    private readonly Guid _empresa = Guid.NewGuid();
    private readonly Repositorio<RecorrenciaTarefa> _recorrencias = new();
    private readonly Repositorio<Cliente> _clientes = new();
    private readonly Repositorio<Contrato> _contratos = new();
    private readonly HashSet<Guid> _equipe = [];
    private readonly UnidadeFalsa _unidade = new();
    private readonly VersoesAnotadas _versoes = new();

    private ComandosRecorrencia Comandos(params string[] permissoes) => new(
        new ContextoDoDono(
            _empresa, Guid.NewGuid(),
            permissoes.Length == 0 ? [Permissoes.RecorrenciaVer, Permissoes.RecorrenciaGerenciar] : permissoes),
        _recorrencias,
        _clientes,
        _contratos,
        new EquipeFixa(_equipe),
        _unidade,
        _versoes,
        new RelogioDoTenant(new CalendariosFixos(_empresa), new RelogioFixo(Falsos.Agora)));

    private static ModeloTarefaDto Modelo(Guid? responsavelId = null, string titulo = "Fechamento mensal") =>
        new(titulo, "Rotina do mês", responsavelId, 90, true, ["Conciliar extratos", "Emitir guias"]);

    /// <summary>Mensal, dia 31, 3 dias de antecedência, início ausente (hoje).</summary>
    private static RegraRecorrenciaDto Mensal(int dia = 31) => new(Periodicidade.Mensal, dia, 3, null, null);

    private static NovaRecorrenciaRequest PorEtiqueta(
        string? etiqueta = Condominio, string? tipoContrato = "MENSAL_FIXO", Guid? responsavelId = null, Guid? contratoId = null,
        Guid? clienteId = null) =>
        new(Modelo(responsavelId), Mensal(), clienteId, contratoId, etiqueta, tipoContrato);

    private static EdicaoRecorrenciaRequest Edicao(
        string? etiqueta = "condomínio comercial", string? tipoContrato = "BANCO_HORAS", Guid? responsavelId = null,
        RegraRecorrenciaDto? regra = null, Guid? clienteId = null, Guid? contratoId = null, string titulo = "Fechamento do mês") =>
        new(Modelo(responsavelId, titulo), regra ?? Mensal(), contratoId, etiqueta, tipoContrato, clienteId);

    private Cliente ClienteAtivo()
    {
        var cliente = Cliente.Criar(Guid.NewGuid(), _empresa, "Condomínio Azul", null, null);
        _clientes.Adicionar(cliente);
        return cliente;
    }

    private async Task<RecorrenciaTarefa> CriadaAsync(NovaRecorrenciaRequest? dados = null)
    {
        var id = await Comandos().CriarAsync(dados ?? PorEtiqueta());
        return _recorrencias.Itens.Single(r => r.Id == id);
    }

    private RecorrenciaTarefa PorCliente(Cliente cliente)
    {
        var recorrencia = RecorrenciaTarefa.Criar(
            Guid.NewGuid(), _empresa, cliente.Id, null,
            new Domain.ValueObjects.ModeloTarefa("Fechamento mensal", null, null, [], null, true),
            new Domain.ValueObjects.RegraRecorrencia(Periodicidade.Mensal, 31, 3, Hoje), Hoje);
        _recorrencias.Adicionar(recorrencia);
        return recorrencia;
    }

    [Fact] // F18-01
    public async Task CriarAsync_PorEtiquetaComTipo_AtivaSemClienteComEtiquetaTipoEProximaData()
    {
        var recorrencia = await CriadaAsync();

        recorrencia.Status.Should().Be(StatusRecorrencia.Ativa);
        recorrencia.PorEtiqueta.Should().BeTrue();
        recorrencia.ClienteId.Should().BeNull();
        recorrencia.ContratoId.Should().BeNull();
        recorrencia.Etiqueta.Should().Be(Condominio);
        recorrencia.TipoContrato.Should().Be(TipoContrato.MensalFixo);
        recorrencia.ProximaData.Should().Be(new DateOnly(2026, 10, 31));
        recorrencia.Regra.Inicio.Should().Be(Hoje);
        recorrencia.TenantId.Should().Be(_empresa);
        _unidade.Gravacoes.Should().Be(1);
    }

    [Fact] // F18-01 (pergunta 1: "sem contrato") e pergunta 3 (etiqueta que nenhum cliente tem)
    public async Task CriarAsync_PorEtiquetaSemTipoNemClientes_SemContratoEAceita()
    {
        var recorrencia = await CriadaAsync(PorEtiqueta(etiqueta: "academia", tipoContrato: null));

        recorrencia.Etiqueta.Should().Be("academia");
        recorrencia.TipoContrato.Should().BeNull();
        _clientes.Itens.Should().BeEmpty();
    }

    [Fact] // F18-02
    public async Task CriarAsync_ClienteEEtiquetaJuntos_ErroNoAlvoSemGravar()
    {
        var cliente = ClienteAtivo();

        var criar = () => Comandos().CriarAsync(PorEtiqueta(clienteId: cliente.Id));

        (await criar.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("alvo");
        _recorrencias.Itens.Should().BeEmpty();
        _unidade.Gravacoes.Should().Be(0);
    }

    [Fact] // F18-02
    public async Task CriarAsync_NemClienteNemEtiqueta_ErroNoAlvoSemGravar()
    {
        var criar = () => Comandos().CriarAsync(new NovaRecorrenciaRequest(Modelo(), Mensal()));

        (await criar.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("alvo");
        _recorrencias.Itens.Should().BeEmpty();
        _unidade.Gravacoes.Should().Be(0);
    }

    [Theory] // F18-03
    [InlineData("")]
    [InlineData("    ")]
    [InlineData("condomínio residencial do bairro")]
    public async Task CriarAsync_EtiquetaVaziaSoEspacosOuAcimaDe30_ErroNaEtiquetaSemGravar(string etiqueta)
    {
        var criar = () => Comandos().CriarAsync(PorEtiqueta(etiqueta));

        (await criar.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("etiqueta");
        _recorrencias.Itens.Should().BeEmpty();
        _unidade.Gravacoes.Should().Be(0);
    }

    [Theory] // F18-03
    [InlineData(null)]
    [InlineData("")]
    [InlineData("    ")]
    [InlineData("condomínio residencial do bairro")]
    public async Task EditarAsync_EtiquetaAusenteVaziaSoEspacosOuAcimaDe30_ErroNaEtiquetaENadaMuda(string? etiqueta)
    {
        var recorrencia = await CriadaAsync();

        var editar = () => Comandos().EditarAsync(recorrencia.Id, Edicao(etiqueta), null);

        (await editar.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("etiqueta");
        recorrencia.Etiqueta.Should().Be(Condominio);
        recorrencia.Modelo.Titulo.Should().Be("Fechamento mensal");
        _unidade.Gravacoes.Should().Be(1, "só a criação gravou");
    }

    [Fact] // F18-04
    public async Task CriarAsync_EtiquetaComEspacosNasPontasERepetidos_GravaAparadaComEspacosSimples()
    {
        var recorrencia = await CriadaAsync(PorEtiqueta("   condomínio    comercial  "));

        recorrencia.Etiqueta.Should().Be("condomínio comercial");
    }

    [Fact] // F18-04
    public async Task EditarAsync_EtiquetaComEspacosNasPontasERepetidos_GravaAparadaComEspacosSimples()
    {
        var recorrencia = await CriadaAsync();

        await Comandos().EditarAsync(recorrencia.Id, Edicao("  sala   comercial "), null);

        recorrencia.Etiqueta.Should().Be("sala comercial");
    }

    [Fact] // F18-06
    public async Task CriarAsync_PorEtiquetaComContratoId_ErroNoContratoSemGravar()
    {
        var criar = () => Comandos().CriarAsync(PorEtiqueta(contratoId: Guid.NewGuid()));

        (await criar.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("contratoId");
        _recorrencias.Itens.Should().BeEmpty();
    }

    [Fact] // F18-06 (na edição)
    public async Task EditarAsync_PorEtiquetaComContratoId_ErroNoContratoENadaMuda()
    {
        var recorrencia = await CriadaAsync();

        var editar = () => Comandos().EditarAsync(recorrencia.Id, Edicao(contratoId: Guid.NewGuid()), null);

        (await editar.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("contratoId");
        recorrencia.Etiqueta.Should().Be(Condominio);
    }

    [Theory] // F18-07
    [InlineData("MENSAL")]
    [InlineData("")]
    [InlineData("1")]
    public async Task CriarAsync_TipoDeContratoQueNaoExiste_ErroNoTipoSemGravar(string tipo)
    {
        var criar = () => Comandos().CriarAsync(PorEtiqueta(tipoContrato: tipo));

        (await criar.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("tipoContrato");
        _recorrencias.Itens.Should().BeEmpty();
    }

    [Theory] // F18-07: os três tipos no formato da API
    [InlineData("MENSAL_FIXO", TipoContrato.MensalFixo)]
    [InlineData("BANCO_HORAS", TipoContrato.BancoHoras)]
    [InlineData("AVULSO", TipoContrato.Avulso)]
    public async Task CriarAsync_TipoDeContratoNoFormatoDaApi_GravaOTipo(string texto, TipoContrato tipo)
    {
        var recorrencia = await CriadaAsync(PorEtiqueta(tipoContrato: texto));

        recorrencia.TipoContrato.Should().Be(tipo);
    }

    [Fact] // D5: tipoContrato com cliente → errors.tipoContrato
    public async Task CriarAsync_PorClienteComTipoDeContrato_ErroNoTipoSemGravar()
    {
        var cliente = ClienteAtivo();

        var criar = () => Comandos().CriarAsync(
            new NovaRecorrenciaRequest(Modelo(), Mensal(), cliente.Id, TipoContrato: "MENSAL_FIXO"));

        (await criar.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("tipoContrato");
        _recorrencias.Itens.Should().BeEmpty();
    }

    [Fact] // F18-08
    public async Task CriarAsync_PorEtiquetaComResponsavelForaDaEquipe_ErroNoResponsavelSemGravar()
    {
        var criar = () => Comandos().CriarAsync(PorEtiqueta(responsavelId: Guid.NewGuid()));

        (await criar.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("modelo.responsavelId");
        _recorrencias.Itens.Should().BeEmpty();
    }

    [Fact] // F18-08: checado só quando muda
    public async Task EditarAsync_PorEtiquetaResponsavelNovoForaDaEquipeOuOAtualQueSaiu_ErroSoNoNovo()
    {
        var atual = Guid.NewGuid();
        _equipe.Add(atual);
        var recorrencia = await CriadaAsync(PorEtiqueta(responsavelId: atual));
        _equipe.Remove(atual);

        var trocar = () => Comandos().EditarAsync(recorrencia.Id, Edicao(responsavelId: Guid.NewGuid()), null);
        (await trocar.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("modelo.responsavelId");
        recorrencia.Modelo.Titulo.Should().Be("Fechamento mensal");

        await Comandos().EditarAsync(recorrencia.Id, Edicao(responsavelId: atual), null);
        recorrencia.Modelo.Titulo.Should().Be("Fechamento do mês");
        recorrencia.Modelo.ResponsavelId.Should().Be(atual);
    }

    [Fact] // F18-09
    public async Task EditarAsync_PorEtiquetaRegraIgual_TrocaEtiquetaModeloETipoSemRecalcularAData()
    {
        var recorrencia = await CriadaAsync();

        await Comandos().EditarAsync(recorrencia.Id, Edicao(), null);

        recorrencia.Etiqueta.Should().Be("condomínio comercial");
        recorrencia.TipoContrato.Should().Be(TipoContrato.BancoHoras);
        recorrencia.Modelo.Titulo.Should().Be("Fechamento do mês");
        recorrencia.ProximaData.Should().Be(new DateOnly(2026, 10, 31));
        _unidade.Gravacoes.Should().Be(2);
    }

    [Fact] // F18-09: tipo ausente = sem contrato; regra diferente recalcula a partir de hoje
    public async Task EditarAsync_PorEtiquetaRegraDiferenteSemTipo_RecalculaAPartirDeHojeESemContrato()
    {
        var recorrencia = await CriadaAsync();

        await Comandos().EditarAsync(recorrencia.Id, Edicao(tipoContrato: null, regra: Mensal(dia: 10)), null);

        recorrencia.TipoContrato.Should().BeNull();
        recorrencia.ProximaData.Should().Be(new DateOnly(2026, 10, 10));
    }

    [Fact] // F18-09: pausada também é editável
    public async Task EditarAsync_PorEtiquetaPausada_EditaESeguePausada()
    {
        var recorrencia = await CriadaAsync();
        await Comandos().PausarAsync(recorrencia.Id, null);

        await Comandos().EditarAsync(recorrencia.Id, Edicao(), null);

        recorrencia.Status.Should().Be(StatusRecorrencia.Pausada);
        recorrencia.Etiqueta.Should().Be("condomínio comercial");
    }

    [Fact] // F18-10
    public async Task EditarAsync_PorEtiquetaComCliente_ErroNoAlvoENadaMuda()
    {
        var recorrencia = await CriadaAsync();

        var editar = () => Comandos().EditarAsync(recorrencia.Id, Edicao(clienteId: ClienteAtivo().Id), null);

        (await editar.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("alvo");
        recorrencia.ClienteId.Should().BeNull();
        recorrencia.Etiqueta.Should().Be(Condominio);
        _unidade.Gravacoes.Should().Be(1);
    }

    [Fact] // F18-10
    public async Task EditarAsync_PorClienteComEtiqueta_ErroNoAlvoENadaMuda()
    {
        var cliente = ClienteAtivo();
        var recorrencia = PorCliente(cliente);

        var editar = () => Comandos().EditarAsync(recorrencia.Id, Edicao(tipoContrato: null), null);

        (await editar.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("alvo");
        recorrencia.ClienteId.Should().Be(cliente.Id);
        recorrencia.Etiqueta.Should().BeNull();
        _unidade.Gravacoes.Should().Be(0);
    }

    [Fact] // D5: tipoContrato na edição da por cliente → errors.tipoContrato
    public async Task EditarAsync_PorClienteComTipoDeContrato_ErroNoTipoENadaMuda()
    {
        var recorrencia = PorCliente(ClienteAtivo());

        var editar = () => Comandos().EditarAsync(recorrencia.Id, Edicao(etiqueta: null), null);

        (await editar.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("tipoContrato");
        recorrencia.TipoContrato.Should().BeNull();
    }

    [Fact] // F18-11
    public async Task EditarAsync_PorEtiquetaEncerrada_TransicaoInvalidaENadaMuda()
    {
        var recorrencia = await CriadaAsync();
        await Comandos().EncerrarAsync(recorrencia.Id, null);

        var editar = () => Comandos().EditarAsync(recorrencia.Id, Edicao(), null);

        await editar.Should().ThrowAsync<TransicaoInvalidaException>();
        recorrencia.Etiqueta.Should().Be(Condominio);
        recorrencia.Modelo.Titulo.Should().Be("Fechamento mensal");
        _unidade.Gravacoes.Should().Be(2, "a criação e o encerramento");
    }

    [Fact] // F18-12: a versão do If-Match chega ao controle de versão em toda gravação
    public async Task EditarPausarRetomarEncerrar_PorEtiqueta_EsperamAVersaoDoIfMatch()
    {
        var recorrencia = await CriadaAsync();

        await Comandos().EditarAsync(recorrencia.Id, Edicao(), "1");
        await Comandos().PausarAsync(recorrencia.Id, "2");
        await Comandos().RetomarAsync(recorrencia.Id, "3");
        await Comandos().EncerrarAsync(recorrencia.Id, "4");

        _versoes.Esperadas.Should().Equal((recorrencia.Id, "1"), (recorrencia.Id, "2"), (recorrencia.Id, "3"), (recorrencia.Id, "4"));
    }

    [Fact] // F18-13
    public async Task CriarAsync_SemGerenciarComCorpoInvalido_AcessoNegadoAntesDeValidar()
    {
        var criar = () => Comandos(Permissoes.RecorrenciaVer).CriarAsync(new NovaRecorrenciaRequest(Modelo(), Mensal()));

        await criar.Should().ThrowAsync<AcessoNegadoException>();
        _recorrencias.Itens.Should().BeEmpty();
    }

    [Fact] // F18-13
    public async Task EditarPausarRetomarEncerrar_PorEtiquetaSemGerenciar_AcessoNegadoENadaMuda()
    {
        var recorrencia = await CriadaAsync();
        var leitor = Comandos(Permissoes.RecorrenciaVer);

        await ((Func<Task>)(() => leitor.EditarAsync(recorrencia.Id, Edicao(etiqueta: ""), null))).Should().ThrowAsync<AcessoNegadoException>();
        await ((Func<Task>)(() => leitor.PausarAsync(recorrencia.Id, null))).Should().ThrowAsync<AcessoNegadoException>();
        await ((Func<Task>)(() => leitor.RetomarAsync(recorrencia.Id, null))).Should().ThrowAsync<AcessoNegadoException>();
        await ((Func<Task>)(() => leitor.EncerrarAsync(recorrencia.Id, null))).Should().ThrowAsync<AcessoNegadoException>();

        recorrencia.Status.Should().Be(StatusRecorrencia.Ativa);
        recorrencia.Etiqueta.Should().Be(Condominio);
        _versoes.Esperadas.Should().BeEmpty();
    }

    [Fact] // F18-15
    public async Task EditarAsync_IdQueNaoExisteComCorpoInvalido_NaoEncontradoAntesDoCorpo()
    {
        var editar = () => Comandos().EditarAsync(Guid.NewGuid(), Edicao(etiqueta: ""), null);

        await editar.Should().ThrowAsync<NaoEncontradoException>();
    }

    [Fact] // pausar, retomar e encerrar valem para o grupo todo (pergunta 4)
    public async Task PausarRetomarEncerrar_PorEtiqueta_TransicoesDeSempre()
    {
        var recorrencia = await CriadaAsync();

        await Comandos().PausarAsync(recorrencia.Id, null);
        recorrencia.Status.Should().Be(StatusRecorrencia.Pausada);
        await Comandos().RetomarAsync(recorrencia.Id, null);
        recorrencia.Status.Should().Be(StatusRecorrencia.Ativa);
        recorrencia.ProximaData.Should().Be(new DateOnly(2026, 10, 31));
        await Comandos().EncerrarAsync(recorrencia.Id, null);
        recorrencia.Status.Should().Be(StatusRecorrencia.Encerrada);
    }

    private sealed class EquipeFixa(HashSet<Guid> membros) : IMembrosDaEquipe
    {
        public Task<bool> EhDaEquipeAsync(Guid usuarioId, CancellationToken cancellationToken = default) =>
            Task.FromResult(membros.Contains(usuarioId));
    }

    /// <summary>Anota cada versão esperada (o conflito em si é do <c>SaveChanges</c>, conferido no teste funcional).</summary>
    private sealed class VersoesAnotadas : IControleVersao
    {
        public List<(Guid Id, string? Versao)> Esperadas { get; } = [];

        public string Versao(EntidadeBase raiz) => "0";

        public void Esperar(EntidadeBase raiz, string? versaoEsperada)
        {
            if (versaoEsperada is not null)
                Esperadas.Add((raiz.Id, versaoEsperada));
        }
    }
}
