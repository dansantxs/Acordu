using Acordu.Application.Abstractions;
using Acordu.Application.Abstractions.Eventos;
using Acordu.Application.AcessosPortal;
using Acordu.Application.Common;
using Acordu.Application.EntradaEmail;
using Acordu.Application.Notificacoes;
using Acordu.Application.Notificacoes.Canais;
using Acordu.Application.Solicitacoes;
using Acordu.Domain.Common;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.Events;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.UnitTests.Notificacoes;

/// <summary>
/// Spec do F15, F15c (F15-51, F15-52; design D3, D9): quando o aviso cria a conversa da solicitação e quando não, e a
/// ordem "grava a conversa, depois envia" que faz o segundo de dois avisos simultâneos falhar antes de enviar. F15g
/// (F15-15, F15-98): o aviso de recebida da origem EMAIL lista os anexos que não entraram, lidos do registro de entrada.
/// F15j (F15-34, F15-38, F15-41): os recusados da resposta vão a quem respondeu, sem link, com a liberação de sempre.
/// </summary>
public sealed class AvisosAoContatoConversaTests
{
    private static readonly DateTimeOffset Agora = new(2026, 10, 6, 13, 0, 0, TimeSpan.Zero);
    private static readonly Guid Criador = Guid.NewGuid();

    private readonly Tenant _tenant = Tenant.Criar(Guid.NewGuid(), "Estúdio Traço", Agora.AddDays(-1), Criador, TimeSpan.FromDays(30));
    private readonly Cliente _cliente;
    private readonly Solicitacao _solicitacao;
    private readonly Repositorio<Solicitacao> _solicitacoes = new();
    private readonly Repositorio<Cliente> _clientes = new();
    private readonly Repositorio<AcessoPortal> _acessos = new();
    private readonly Repositorio<ConversaPorEmail> _novasConversas = new();
    private readonly ConversasFalsas _conversas = new();
    private readonly RegistrosFalsos _registros = new();
    private readonly UnidadeFalsa _unidade = new();
    private readonly CanalFalso _canal = new();
    private readonly TravaFalsa _trava;

    public AvisosAoContatoConversaTests()
    {
        typeof(Tenant).GetProperty(nameof(Tenant.EnvioLiberadoEm))!.SetValue(_tenant, (DateTimeOffset?)Agora.AddDays(-1));
        _cliente = Cliente.Criar(Guid.NewGuid(), _tenant.Id, "Bom Grão", null, null);
        var contato = _cliente.AdicionarContato("Carlos Prado", "carlos@bomgrao.com.br", null, null);
        _solicitacao = Solicitacao.Abrir(
            Guid.NewGuid(), _tenant.Id, _cliente.Id, 7, "Trocar a logo", null, Prioridade.Media, OrigemSolicitacao.Interna,
            contato.Id, null, null, null, null, Agora, CalendarioUtil.Padrao(_tenant.Id));
        _solicitacoes.Itens.Add(_solicitacao);
        _clientes.Itens.Add(_cliente);
        _conversas.Gravadas = _novasConversas.Itens;
        _trava = new TravaFalsa(_solicitacoes);
    }

    private AvisosAoContato Montar(string? dominio)
    {
        var calendarios = new CalendariosFixos(_tenant.Id);
        var tenantAtual = new TenantFixo(_tenant);
        var relogio = new RelogioDoTenant(calendarios, new RelogioFixo(Agora));
        return new AvisosAoContato(
            _solicitacoes, _clientes, new Repositorio<Interacao>(),
            new LinksDoContato(_acessos, new AcessosFalsos(), _trava, relogio, _unidade, new FalhasFalsas()), new VinculosFalsos(),
            _novasConversas, _conversas, _registros, tenantAtual, new SeletorDeCanal([_canal]), OpcoesEmailEntrada.DaConfiguracao(dominio),
            new EnderecosPublicos(new Uri("https://app.acordu.app.br")),
            relogio, _unidade,
            new EnvioATerceiros(tenantAtual, new BloqueadosFalsos(), new OrigemFalsa()),
            _trava);
    }

    private SolicitacaoAberta Evento() => new(_solicitacao.Id, _tenant.Id, _cliente.Id, 7, OrigemSolicitacao.Interna, Agora);

    [Fact]
    public async Task Aviso_RecebimentoLigadoComDominio_CriaAConversaAntesDeEnviarEUsaOEnderecoDela()
    {
        _tenant.LigarRecebimentoEmail();
        _canal.AoEnviar = () => _unidade.Salvamentos.Should().Be(2, "a conversa e o link são gravados antes de enviar");

        await Montar("entrada.acordu.app.br").TratarAsync(Evento(), CancellationToken.None);

        var conversa = _novasConversas.Itens.Should().ContainSingle().Subject;
        conversa.SolicitacaoId.Should().Be(_solicitacao.Id);
        conversa.ClienteId.Should().Be(_cliente.Id);
        conversa.TenantId.Should().Be(_tenant.Id);
        _canal.Avisos.Should().ContainSingle().Which.EnderecoDaConversa
            .Should().Be($"{_tenant.CodigoEntrada}+{conversa.Token}@entrada.acordu.app.br");
    }

    [Fact]
    public async Task Aviso_ConversaJaExiste_NaoCriaOutraEReusaOToken() // F15-51: um token por solicitação
    {
        _tenant.LigarRecebimentoEmail();
        var existente = ConversaPorEmail.Criar(Guid.NewGuid(), _tenant.Id, _cliente.Id, _solicitacao.Id, Agora);
        _conversas.Existentes.Add(existente);

        await Montar("entrada.acordu.app.br").TratarAsync(Evento(), CancellationToken.None);

        _novasConversas.Itens.Should().BeEmpty();
        _canal.Avisos.Should().ContainSingle().Which.EnderecoDaConversa.Should().Contain("+" + existente.Token + "@");
    }

    [Fact]
    public async Task Aviso_RecebimentoLigadoSemDominioDeEntrada_ComoDesligado() // F15-52: sem endereço para responder
    {
        _tenant.LigarRecebimentoEmail();
        typeof(Tenant).GetProperty(nameof(Tenant.ResponderPara))!.SetValue(_tenant, "atendimento@estudiotraco.com.br");

        await Montar(null).TratarAsync(Evento(), CancellationToken.None);

        _novasConversas.Itens.Should().BeEmpty();
        var aviso = _canal.Avisos.Should().ContainSingle().Subject;
        aviso.EnderecoDaConversa.Should().BeNull();
        aviso.ResponderPara.Should().Be("atendimento@estudiotraco.com.br");
    }

    [Fact]
    public async Task Aviso_RecebimentoDesligado_NaoCriaConversa() // F15-52
    {
        await Montar("entrada.acordu.app.br").TratarAsync(Evento(), CancellationToken.None);

        _novasConversas.Itens.Should().BeEmpty();
        _canal.Avisos.Should().ContainSingle().Which.EnderecoDaConversa.Should().BeNull();
    }

    [Fact]
    public async Task Aviso_GravacaoDaConversaEsbarraNoIndiceUnico_FalhaSemEnviar() // corrida de dois avisos (D9)
    {
        _tenant.LigarRecebimentoEmail();
        _unidade.FalharNoSalvamento = 1;

        var acao = () => Montar("entrada.acordu.app.br").TratarAsync(Evento(), CancellationToken.None);

        await acao.Should().ThrowAsync<InvalidOperationException>();
        _canal.Avisos.Should().BeEmpty("a outbox repete o aviso, já com a conversa gravada pelo outro");
        _acessos.Itens.Should().BeEmpty("a conversa vem antes da trava, e o link depois dela (design do F23, D7)");
    }

    [Fact] // design do F23, D7: a conversa salva, e salvar soltaria a trava; o link nasce depois da trava, e o envio, fora dela
    public async Task Aviso_ComConversaNova_ConversaDepoisTravaDepoisLinkEEnvioForaDaTrava()
    {
        _tenant.LigarRecebimentoEmail();
        _trava.AoTravar = () =>
        {
            _novasConversas.Itens.Should().ContainSingle();
            // A segunda trava é a da substituição dos links anteriores (F23b), depois do envio.
            _unidade.Salvamentos.Should().Be(_trava.Travas);
            _acessos.Itens.Should().HaveCount(_trava.Travas - 1);
            _canal.Avisos.Should().HaveCount(_trava.Travas - 1);
        };
        _canal.AoEnviar = () => _unidade.Salvamentos.Should().Be(2, "o save que solta a trava vem antes do envio");

        await Montar("entrada.acordu.app.br").TratarAsync(Evento(), CancellationToken.None);

        _trava.Travas.Should().Be(2);
        _acessos.Itens.Should().ContainSingle();
        _canal.Avisos.Should().ContainSingle();
    }

    [Fact] // design do F23, D7: o contato trocado entre a leitura e a trava; o aviso e o link são só do novo
    public async Task Aviso_ContatoTrocadoAntesDaTrava_LinkEEnvioSoParaONovo()
    {
        var novo = _cliente.AdicionarContato("Bia Lima", "bia@bomgrao.com.br", null, null);
        _trava.AoTravar = () => _solicitacao.TrocarContato(novo.Id, Agora);

        await Montar(null).TratarAsync(Evento(), CancellationToken.None);

        var aviso = _canal.Avisos.Should().ContainSingle().Subject;
        aviso.EmailContato.Should().Be("bia@bomgrao.com.br");
        aviso.Texto.Should().Contain("Olá, Bia Lima!").And.NotContain("Carlos");
        _acessos.Itens.Should().ContainSingle().Which.ContatoId.Should().Be(novo.Id);
    }

    [Fact] // o cliente lido antes não tem o novo: falha sem enviar, e a outbox repete com a leitura de agora
    public async Task Aviso_ContatoNovoForaDaLeitura_FalhaSemEnviarNemEmitirLink()
    {
        _trava.AoTravar = () => _solicitacao.TrocarContato(Guid.NewGuid(), Agora);

        var acao = () => Montar(null).TratarAsync(Evento(), CancellationToken.None);

        await acao.Should().ThrowAsync<InvalidOperationException>();
        _canal.Avisos.Should().BeEmpty();
        _acessos.Itens.Should().BeEmpty();
    }

    /// <summary>Solicitação aberta por e-mail (F15f) do mesmo contato, com a conversa que nasceu na abertura, no fio do e-mail.</summary>
    private SolicitacaoAberta AbertaPorEmail(OrigemSolicitacao origem = OrigemSolicitacao.Email, bool comFio = true)
    {
        var solicitacao = Solicitacao.Abrir(
            Guid.NewGuid(), _tenant.Id, _cliente.Id, 8, "Forno parou", null, Prioridade.Media, origem,
            _cliente.Contatos[0].Id, null, null, null, null, Agora, CalendarioUtil.Padrao(_tenant.Id));
        _solicitacoes.Itens.Add(solicitacao);
        _conversas.Existentes.Add(comFio
            ? ConversaPorEmail.DaAberturaPorEmail(
                Guid.NewGuid(), _tenant.Id, _cliente.Id, solicitacao.Id, "abc123@mail.bomgrao.com.br", "Forno parou", Agora)
            : ConversaPorEmail.Criar(Guid.NewGuid(), _tenant.Id, _cliente.Id, solicitacao.Id, Agora));
        return new SolicitacaoAberta(solicitacao.Id, _tenant.Id, _cliente.Id, 8, origem, Agora);
    }

    [Fact] // F15-16, F15-50: a conversa da abertura serve ao aviso: o endereço dela e o fio do e-mail
    public async Task Aviso_OrigemEmailRecebimentoLigado_LevaOEnderecoDaConversaEOFio()
    {
        _tenant.LigarRecebimentoEmail();
        var evento = AbertaPorEmail();

        await Montar("entrada.acordu.app.br").TratarAsync(evento, CancellationToken.None);

        _novasConversas.Itens.Should().BeEmpty("a conversa já nasceu na abertura");
        var aviso = _canal.Avisos.Should().ContainSingle().Subject;
        aviso.Origem.Should().Be(OrigemSolicitacao.Email);
        aviso.EnderecoDaConversa.Should().Contain("+" + _conversas.Existentes[0].Token + "@entrada.acordu.app.br");
        aviso.MessageIdOrigem.Should().Be("abc123@mail.bomgrao.com.br");
        aviso.AssuntoOrigem.Should().Be("Forno parou");
    }

    [Fact] // design D4: o fio segue a origem; o endereço da conversa segue o recebimento (F15-52)
    public async Task Aviso_OrigemEmailRecebimentoDesligado_LevaOFioSemOEnderecoDaConversa()
    {
        var evento = AbertaPorEmail();

        await Montar("entrada.acordu.app.br").TratarAsync(evento, CancellationToken.None);

        var aviso = _canal.Avisos.Should().ContainSingle().Subject;
        aviso.EnderecoDaConversa.Should().BeNull();
        aviso.MessageIdOrigem.Should().Be("abc123@mail.bomgrao.com.br");
        aviso.AssuntoOrigem.Should().Be("Forno parou");
        _novasConversas.Itens.Should().BeEmpty();
    }

    [Fact] // design D4: sem Message-ID, a conversa existe sem o fio, e o aviso sai com os assuntos de sempre
    public async Task Aviso_OrigemEmailSemFioGuardado_SemMessageIdNemAssuntoDeOrigem()
    {
        _tenant.LigarRecebimentoEmail();
        var evento = AbertaPorEmail(comFio: false);

        await Montar("entrada.acordu.app.br").TratarAsync(evento, CancellationToken.None);

        var aviso = _canal.Avisos.Should().ContainSingle().Subject;
        aviso.MessageIdOrigem.Should().BeNull();
        aviso.AssuntoOrigem.Should().BeNull();
        aviso.EnderecoDaConversa.Should().NotBeNull();
    }

    [Fact] // design D4: desligado e sem conversa, nada é criado nem lido, mesmo na origem EMAIL (F15-52)
    public async Task Aviso_OrigemEmailRecebimentoDesligadoSemConversa_NaoCriaConversaNemFio()
    {
        var evento = AbertaPorEmail();
        _conversas.Existentes.Clear();

        await Montar("entrada.acordu.app.br").TratarAsync(evento, CancellationToken.None);

        _novasConversas.Itens.Should().BeEmpty();
        var aviso = _canal.Avisos.Should().ContainSingle().Subject;
        aviso.EnderecoDaConversa.Should().BeNull();
        aviso.MessageIdOrigem.Should().BeNull();
    }

    [Theory] // F15-51: as outras origens seguem como antes, mesmo que uma conversa com fio exista
    [InlineData(OrigemSolicitacao.Portal)]
    [InlineData(OrigemSolicitacao.Interna)]
    public async Task Aviso_OutraOrigem_NuncaLevaOFio(OrigemSolicitacao origem)
    {
        _tenant.LigarRecebimentoEmail();
        var evento = AbertaPorEmail(origem);

        await Montar("entrada.acordu.app.br").TratarAsync(evento, CancellationToken.None);

        var aviso = _canal.Avisos.Should().ContainSingle().Subject;
        aviso.MessageIdOrigem.Should().BeNull();
        aviso.AssuntoOrigem.Should().BeNull();
    }

    private sealed class Repositorio<T> : IRepositorio<T>
        where T : EntidadeBase
    {
        public List<T> Itens { get; } = [];

        public Task<T?> ObterPorIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Itens.Find(i => i.Id == id));

        public void Adicionar(T entidade) => Itens.Add(entidade);

        public void Remover(T entidade) => Itens.Remove(entidade);
    }

    [Fact] // F15-15: o aviso de recebida diz ao contato quais arquivos não entraram, com o motivo
    public async Task Aviso_RecebidaOrigemEmailComRecusados_ListaOsArquivosQueNaoEntraram()
    {
        var evento = AbertaPorEmail();
        _registros.Recusados[evento.SolicitacaoId] = new AnexosRecusados(
        [
            new AnexoRecusado("instalador.exe", MotivoRecusaAnexo.TipoNaoPermitido),
            new AnexoRecusado("video.mp4", MotivoRecusaAnexo.GrandeDemais),
            new AnexoRecusado("foto-6.png", MotivoRecusaAnexo.AlemDoLimite),
        ]);

        await Montar("entrada.acordu.app.br").TratarAsync(evento, CancellationToken.None);

        var aviso = _canal.Avisos.Should().ContainSingle().Subject;
        aviso.Assunto.Should().Be("Recebemos sua solicitação #8");
        aviso.Texto.Should().Contain("Estes arquivos do seu e-mail não entraram na solicitação:")
            .And.Contain("- instalador.exe (tipo de arquivo não permitido)")
            .And.Contain("- video.mp4 (maior que 20 MB)")
            .And.Contain("- foto-6.png (além do limite de 5 anexos por e-mail)");
    }

    [Fact] // F15-14: sem recusados, o aviso de recebida é o de sempre
    public async Task Aviso_RecebidaOrigemEmailSemRecusados_SemALista()
    {
        var evento = AbertaPorEmail();

        await Montar("entrada.acordu.app.br").TratarAsync(evento, CancellationToken.None);

        _canal.Avisos.Should().ContainSingle().Which.Texto.Should().NotContain("não entraram");
    }

    [Fact] // a lista é só da abertura por e-mail: as outras origens nem consultam o registro de entrada
    public async Task Aviso_RecebidaOutraOrigem_NaoConsultaOsRecusados()
    {
        var evento = AbertaPorEmail(OrigemSolicitacao.Portal);
        _registros.Recusados[evento.SolicitacaoId] = new AnexosRecusados([new AnexoRecusado("a.exe", MotivoRecusaAnexo.TipoNaoPermitido)]);

        await Montar("entrada.acordu.app.br").TratarAsync(evento, CancellationToken.None);

        _registros.Consultas.Should().Be(0);
        _canal.Avisos.Should().ContainSingle().Which.Texto.Should().NotContain("a.exe");
    }

    /// <summary>O registro da resposta com um recusado e o evento a quem respondeu (o colega Bia, do mesmo cliente).</summary>
    private (AnexosDoEmailRecusados Evento, Contato Colega) RespostaComRecusado()
    {
        var colega = _cliente.AdicionarContato("Bia Lima", "bia@bomgrao.com.br", null, null);
        var registro = Guid.NewGuid();
        _registros.Recusados[registro] = new AnexosRecusados([new AnexoRecusado("instalador.exe", MotivoRecusaAnexo.TipoNaoPermitido)]);
        return (new AnexosDoEmailRecusados(registro, _tenant.Id, _solicitacao.Id, colega.Id, Agora), colega);
    }

    [Fact] // F15-34 e F15-38: o aviso vai a quem respondeu (o colega), com a lista, só com o número (sem o título), sem link
    public async Task AnexosRecusados_RespostaDoColega_AvisoAEleSoComONumeroEAListaSemLink()
    {
        _tenant.LigarRecebimentoEmail();
        var (evento, colega) = RespostaComRecusado();

        await Montar("entrada.acordu.app.br").TratarAsync(evento, CancellationToken.None);

        var aviso = _canal.Avisos.Should().ContainSingle().Subject;
        aviso.Categoria.Should().Be("aviso-anexos-recusados");
        aviso.EmailContato.Should().Be(colega.Email);
        aviso.NomeContato.Should().Be("Bia Lima");
        aviso.Assunto.Should().Be("Arquivos não recebidos na solicitação #7");
        aviso.Texto.Should().Contain("Recebemos o seu e-mail na solicitação #7.")
            .And.NotContain("Trocar a logo", "o colega pode não ver a solicitação no portal; o aviso cita só o número")
            .And.Contain("Estes arquivos do seu e-mail não entraram na solicitação:")
            .And.Contain("- instalador.exe (tipo de arquivo não permitido)")
            .And.NotContain("/portal/");
        aviso.EnderecoDaConversa.Should().NotBeNull("responder ao aviso volta à conversa");
        _acessos.Itens.Should().BeEmpty("o link daria ao colega o acesso que o portal não dá (RNF-SEG-02)");
    }

    [Fact] // F15-41: empresa não liberada para enviar, nenhum aviso
    public async Task AnexosRecusados_EmpresaNaoLiberada_NadaSai()
    {
        typeof(Tenant).GetProperty(nameof(Tenant.EnvioLiberadoEm))!.SetValue(_tenant, (DateTimeOffset?)null);
        var (evento, _) = RespostaComRecusado();

        await Montar("entrada.acordu.app.br").TratarAsync(evento, CancellationToken.None);

        _canal.Avisos.Should().BeEmpty();
    }

    [Theory] // quem respondeu ficou inativo, ou o registro já expirou: nada sai
    [InlineData("inativo")]
    [InlineData("expirado")]
    public async Task AnexosRecusados_ContatoInativoOuSemRegistro_NadaSai(string caso)
    {
        var (evento, colega) = RespostaComRecusado();
        if (caso == "inativo")
            _cliente.InativarContato(colega.Id);
        else
            _registros.Recusados.Clear();

        await Montar("entrada.acordu.app.br").TratarAsync(evento, CancellationToken.None);

        _canal.Avisos.Should().BeEmpty();
    }

    private sealed class RegistrosFalsos : IEmailsRecebidos
    {
        public Dictionary<Guid, AnexosRecusados> Recusados { get; } = new();

        public int Consultas { get; private set; }

        public Task<bool> ExisteAsync(string chaveEntrada, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);

        public Task<AnexosRecusados?> RecusadosDaAberturaAsync(Guid solicitacaoId, CancellationToken cancellationToken = default)
        {
            Consultas++;
            return Task.FromResult(Recusados.GetValueOrDefault(solicitacaoId));
        }

        public Task<AnexosRecusados?> RecusadosAsync(Guid emailRecebidoId, CancellationToken cancellationToken = default)
        {
            Consultas++;
            return Task.FromResult(Recusados.GetValueOrDefault(emailRecebidoId));
        }
    }

    private sealed class ConversasFalsas : IConversasPorEmail
    {
        public List<ConversaPorEmail> Existentes { get; } = [];

        public List<ConversaPorEmail> Gravadas { get; set; } = [];

        public Task<ConversaPorEmail?> DaSolicitacaoAsync(Guid solicitacaoId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Existentes.Concat(Gravadas).FirstOrDefault(c => c.SolicitacaoId == solicitacaoId));

        public Task<ConversaPorEmail?> PorTokenAsync(string token, CancellationToken cancellationToken = default) =>
            Task.FromResult(Existentes.Concat(Gravadas).FirstOrDefault(c => c.Token == token));
    }

    private sealed class UnidadeFalsa : IUnitOfWork
    {
        public int Salvamentos { get; private set; }

        public int FalharNoSalvamento { get; set; }

        public Task SalvarAsync(CancellationToken cancellationToken = default)
        {
            Salvamentos++;
            if (Salvamentos == FalharNoSalvamento)
                throw new InvalidOperationException("índice único");
            return Task.CompletedTask;
        }
    }

    private sealed class CanalFalso : ICanalDeAviso
    {
        public List<AvisoAoContato> Avisos { get; } = [];

        public Action? AoEnviar { get; set; }

        public CanalAviso Canal => CanalAviso.Email;

        public Task<bool> EnviarAsync(AvisoAoContato aviso, CancellationToken cancellationToken = default)
        {
            AoEnviar?.Invoke();
            Avisos.Add(aviso);
            return Task.FromResult(true);
        }
    }

    private sealed class TenantFixo(Tenant tenant) : ITenantAtual
    {
        public Task<Tenant> ObterAsync(CancellationToken cancellationToken = default) => Task.FromResult(tenant);
    }

    /// <summary>A trava devolve o que está gravado; <see cref="AoTravar"/> é o que outra transação gravou antes de ela valer.</summary>
    private sealed class TravaFalsa(Repositorio<Solicitacao> solicitacoes) : ITravaDaSolicitacao
    {
        public Action? AoTravar { get; set; }

        public int Travas { get; private set; }

        public Task<Solicitacao?> TravarAsync(Guid solicitacaoId, CancellationToken cancellationToken = default)
        {
            Travas++;
            AoTravar?.Invoke();
            return solicitacoes.ObterPorIdAsync(solicitacaoId, cancellationToken);
        }
    }

    private sealed class AcessosFalsos : IAcessosDoPortal
    {
        public Task<IReadOnlyList<AcessoPortal>> LinksNaoRevogadosAsync(
            Guid solicitacaoId, Guid contatoId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AcessoPortal>>([]);

        public Task<DateTimeOffset?> UltimaEmissaoAsync(
            Guid solicitacaoId, Guid contatoId, CancellationToken cancellationToken = default) => Task.FromResult<DateTimeOffset?>(null);

        public Task DesfazerAsync(Guid solicitacaoId, Guid contatoId) => Task.CompletedTask;

        public Task<IReadOnlyList<ConvitePortal>> ConvitesPendentesAsync(Guid contatoId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ConvitePortal>>([]);

        public Task<IReadOnlyList<AcessoPortal>> LinksNaoRevogadosAsync(Guid contatoId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AcessoPortal>>([]);
    }

    private sealed class FalhasFalsas : IFalhasNosLinks
    {
        public void Registrar(Guid solicitacaoId, Exception erro) => throw new InvalidOperationException("Falha inesperada.", erro);
    }

    private sealed class VinculosFalsos : IVinculos
    {
        public Task<Vinculo?> DoUsuarioAsync(Guid usuarioId, CancellationToken cancellationToken = default) => Task.FromResult<Vinculo?>(null);

        public Task<int> ContarDonosAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);

        public Task<int> ContarPorPapelAsync(Guid papelId, CancellationToken cancellationToken = default) => Task.FromResult(0);

        public Task RevogarSessoesAsync(Guid usuarioId, DateTimeOffset agora, string motivo, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<bool> EmailJaVinculadoAsync(string email, CancellationToken cancellationToken = default) => Task.FromResult(false);
    }

    private sealed class BloqueadosFalsos : IEnviosBloqueados
    {
        public void Registrar(string categoria)
        {
        }
    }

    private sealed class OrigemFalsa : IOrigemDoEvento
    {
        public Guid? AutorId => null;

        public Guid? MensagemId => null;

        public DateTimeOffset? OcorridoEm => null;
    }

    private sealed class CalendariosFixos(Guid tenantId) : ICalendarios
    {
        public Task<CalendarioUtil> DoTenantAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CalendarioUtil.Padrao(tenantId));

        public Task<CalendarioUtil> ParaEdicaoAsync(CancellationToken cancellationToken = default) => DoTenantAsync(cancellationToken);
    }

    private sealed class RelogioFixo(DateTimeOffset agora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => agora;
    }
}
