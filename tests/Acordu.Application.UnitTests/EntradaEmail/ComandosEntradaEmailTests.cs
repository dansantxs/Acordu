using Acordu.Application.Abstractions;
using Acordu.Application.Anexos;
using Acordu.Application.Common;
using Acordu.Application.Contratos;
using Acordu.Application.EntradaEmail;
using Acordu.Application.Solicitacoes;
using Acordu.Application.UnitTests.Exemplos;
using Acordu.Domain.Common;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.Events;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.UnitTests.EntradaEmail;

/// <summary>
/// Design do F15, D6 e §3 (ADR 0016, item 8): o e-mail aceito para a empresa deixa um registro de entrada, sem conteúdo,
/// e a repetição da mesma entrega não grava de novo; o automático, o laço e o filtro (F15e) dão o desfecho do descarte.
/// F15f (F15-10 a F15-13, F15-27; design §1.2 e D4): o e-mail novo de remetente conhecido abre a solicitação de origem
/// EMAIL, com a conversa no fio do e-mail. F15g (F15-14, F15-15;
/// design D14 e D15): os anexos um por um, a nota do sistema dos recusados e a lista deles no registro. F15h (F15-20,
/// F15-24 a F15-26, F15-70, F15-103; design D10): o não identificado vai à triagem, com o motivo e os anexos na chave da
/// triagem, uma vez só por entrega. F15i (F15-23, F15-30 a F15-32, F15-37, F15-40, F15-44, F15-86; design D3 e §1.2): a
/// resposta do contato ao endereço da conversa entra na solicitação como pelo portal; o token que não é de conversa
/// nenhuma da empresa segue como e-mail novo. F15j (F15-33 a F15-36, F15-38, F15-39, F15-46; design D13 e §1.2): sem a
/// citação; o colega responde; quem não é contato do cliente vai à triagem; a encerrada abre outra; os recusados da
/// resposta viram a nota e o aviso. F15n (F15-90 a F15-92; design D12): os limites por remetente, por empresa e por
/// solicitação retêm o excedente, que fica só no registro como RETIDO, e o primeiro retido da hora avisa no sino.
/// </summary>
public sealed class ComandosEntradaEmailTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly DestinoDeEntrada Destino = new("k7m2qd9w@entrada.acordu.app.br", "k7m2qd9w", null);
    private readonly Repositorio<EmailRecebido> _repositorio = new();
    private readonly Repositorio<Solicitacao> _solicitacoes = new();
    private readonly Repositorio<Interacao> _interacoes = new();
    private readonly Repositorio<ConversaPorEmail> _conversas = new();
    private readonly Repositorio<ItemTriagemEmail> _triagem = new();
    private readonly ContatosEmMemoria _contatos = new();
    private readonly UnidadeFalsa _unidade = new();
    private readonly ArmazenamentoFalso _armazenamento = new();
    private int _protocolo = 41;

    private ComandosEntradaEmail Comandos(
        ITenantContext? contexto = null,
        IUnitOfWork? unidade = null,
        IArmazenamentoArquivos? armazenamento = null,
        OpcoesEmailEntrada? opcoes = null)
    {
        var calendarios = new CalendariosFixos(Empresa);
        var abertura = new AberturaPeloContato(
            _solicitacoes, new Repositorio<Contrato>(), _interacoes, new SemContratos(), new Protocolo(() => ++_protocolo),
            calendarios, new RelogioDoTenant(calendarios, new RelogioFixo(Falsos.Agora)));
        return new(
            contexto ?? new ContextoDoDono(Empresa, Guid.NewGuid()),
            new RegistrosEmMemoria(_repositorio),
            _repositorio,
            _contatos,
            abertura,
            new RecebimentoAnexos(armazenamento ?? _armazenamento),
            _interacoes,
            _conversas,
            _triagem,
            unidade ?? _unidade,
            new RelogioFixo(Falsos.Agora),
            opcoes ?? OpcoesEmailEntrada.DaConfiguracao("entrada.acordu.app.br", remetenteDosAvisos: "nao-responda@send.acordu.app.br"),
            new ConversasEmMemoria(_conversas),
            _solicitacoes,
            new RespostaPeloContato(_interacoes, new RelogioDoTenant(calendarios, new RelogioFixo(Falsos.Agora))),
            new ContagensEmMemoria(_repositorio));
    }

    private static MensagemDeEntrada Mensagem(string? messageId = "abc@mail.exemplo.com") =>
        new(messageId, ["ana@cliente.com.br"], new string('a', 64));

    /// <summary>Um e-mail de remetente conhecido: um contato só, autenticidade confirmada.</summary>
    private static MensagemDeEntrada DoContato(string? messageId = "abc@mail.exemplo.com") =>
        Mensagem(messageId) with
        {
            Remetentes = ["Ana@Cliente.com.br"],
            Assunto = "RE: Fwd: Forno parou de novo",
            Texto = "O forno parou de novo hoje cedo.\r\n",
            Autenticidade = "pass",
        };

    private ContatoDeEntrada ContatoConhecido(bool clienteAtivo = true, bool contatoAtivo = true, Guid? usuario = null)
    {
        var contato = new ContatoDeEntrada(Guid.NewGuid(), Guid.NewGuid(), usuario, clienteAtivo, contatoAtivo);
        _contatos.Adicionar("ana@cliente.com.br", contato);
        return contato;
    }

    /// <summary>
    /// Uma solicitação do <paramref name="contato"/>, já com a conversa, e o destino da resposta a ela (o endereço da
    /// conversa, com o token dela); <paramref name="status"/> leva a solicitação ao status do caso.
    /// </summary>
    private (Solicitacao Solicitacao, DestinoDeEntrada Destino) Respondida(
        ContatoDeEntrada contato, Action<Solicitacao>? status = null, string titulo = "Forno parou")
    {
        var solicitacao = Solicitacao.Abrir(
            Guid.NewGuid(), Empresa, contato.ClienteId, 7, titulo, null, Prioridade.Media, OrigemSolicitacao.Email,
            contato.ContatoId, null, null, null, null, Falsos.Agora.AddDays(-5), CalendarioUtil.Padrao(Empresa));
        status?.Invoke(solicitacao);
        _solicitacoes.Adicionar(solicitacao);
        var conversa = ConversaPorEmail.Criar(Guid.NewGuid(), Empresa, contato.ClienteId, solicitacao.Id, Falsos.Agora.AddDays(-5));
        _conversas.Adicionar(conversa);
        return (solicitacao, new DestinoDeEntrada($"k7m2qd9w+{conversa.Token}@entrada.acordu.app.br", "k7m2qd9w", conversa.Token));
    }

    [Fact] // o remetente não é contato: o registro vai sem conteúdo, apontando o item da triagem (F15h)
    public async Task ReceberAsync_Novo_RegistraTriagemSemConteudo()
    {
        var desfecho = await Comandos().ReceberAsync(Mensagem(), Destino);

        desfecho.Should().Be(DesfechoEntrada.Triagem);
        _unidade.Gravacoes.Should().Be(1);
        var registro = _repositorio.Itens.Should().ContainSingle().Subject;
        registro.TenantId.Should().Be(Empresa);
        registro.Resultado.Should().Be(ResultadoEntradaEmail.Triagem);
        registro.ItemTriagemId.Should().Be(_triagem.Itens.Single().Id);
        registro.RecebidoEm.Should().Be(Falsos.Agora);
        registro.ChaveEntrada.Should().Be(ChaveDeEntrada.Calcular("abc@mail.exemplo.com", Destino.Endereco, new string('a', 64)));
        registro.RemetenteHash.Should().Be(ChaveDeEntrada.DoRemetente(["ana@cliente.com.br"]));
    }

    [Fact]
    public async Task ReceberAsync_MesmaEntregaDeNovo_RepetidaSemGravar()
    {
        await Comandos().ReceberAsync(Mensagem(), Destino);

        var desfecho = await Comandos().ReceberAsync(Mensagem(), Destino);

        desfecho.Should().Be(DesfechoEntrada.Repetida);
        _repositorio.Itens.Should().ContainSingle();
        _unidade.Gravacoes.Should().Be(1);
    }

    [Fact]
    public async Task ReceberAsync_OutroMessageId_OutroRegistro()
    {
        await Comandos().ReceberAsync(Mensagem(), Destino);

        await Comandos().ReceberAsync(Mensagem("outro@mail.exemplo.com"), Destino);

        _repositorio.Itens.Should().HaveCount(2);
    }

    [Theory] // F15-85, F15-87, F15-88: descarte registrado, como IGNORADO, sem criar nada
    [InlineData("automatico", DesfechoEntrada.Automatica)]
    [InlineData("laco", DesfechoEntrada.Laco)]
    [InlineData("filtro", DesfechoEntrada.Filtrada)]
    public async Task ReceberAsync_AutomaticoLacoOuFiltro_RegistraIgnoradoComODescarte(string caso, DesfechoEntrada esperado)
    {
        var mensagem = caso switch
        {
            "automatico" => Mensagem() with { Sinais = new SinaisDeAutomatico(AutoSubmitted: "auto-replied") },
            "laco" => Mensagem() with { Remetentes = ["nao-responda@send.acordu.app.br"] },
            _ => Mensagem() with { Filtro = "spam" },
        };

        var desfecho = await Comandos().ReceberAsync(mensagem, Destino);

        desfecho.Should().Be(esperado);
        var registro = _repositorio.Itens.Should().ContainSingle().Subject;
        registro.Resultado.Should().Be(ResultadoEntradaEmail.Ignorado);
        _unidade.Gravacoes.Should().Be(1);
    }

    [Fact]
    public async Task ReceberAsync_AutomaticoRepetido_RepetidaSemGravar() // a repetição vem antes do descarte (D6)
    {
        var automatico = Mensagem() with { Sinais = new SinaisDeAutomatico(TipoDoCorpo: "multipart/report") };
        await Comandos().ReceberAsync(automatico, Destino);

        var desfecho = await Comandos().ReceberAsync(automatico, Destino);

        desfecho.Should().Be(DesfechoEntrada.Repetida);
        _repositorio.Itens.Should().ContainSingle();
    }

    [Fact]
    public async Task ReceberAsync_SemTenantNoContexto_Recusa()
    {
        var receber = () => Comandos(new SemTenant()).ReceberAsync(Mensagem(), Destino);

        await receber.Should().ThrowAsync<InvalidOperationException>();
        _repositorio.Itens.Should().BeEmpty();
    }

    [Fact] // F15-10, F15-11, F15-13
    public async Task ReceberAsync_RemetenteConhecido_AbreSolicitacaoEmailComOContatoEARegistraSolicitacao()
    {
        var contato = ContatoConhecido();

        var desfecho = await Comandos().ReceberAsync(DoContato(), Destino);

        desfecho.Should().Be(DesfechoEntrada.Aberta);
        var solicitacao = _solicitacoes.Itens.Should().ContainSingle().Subject;
        solicitacao.TenantId.Should().Be(Empresa);
        solicitacao.Numero.Should().Be(42, "o próximo protocolo");
        solicitacao.Origem.Should().Be(OrigemSolicitacao.Email);
        solicitacao.Status.Should().Be(StatusSolicitacao.Aberta);
        solicitacao.ClienteId.Should().Be(contato.ClienteId);
        solicitacao.ContatoId.Should().Be(contato.ContatoId);
        solicitacao.Prioridade.Should().Be(Prioridade.Media);
        solicitacao.ResponsavelId.Should().BeNull();
        solicitacao.ContratoId.Should().BeNull("sem contrato vigente, sem SLA");
        solicitacao.Titulo.Should().Be("Forno parou de novo");
        solicitacao.Descricao.Should().Be("O forno parou de novo hoje cedo.");
        _interacoes.Itens.Should().BeEmpty("sem anexos, nenhuma mensagem");
        var registro = _repositorio.Itens.Should().ContainSingle().Subject;
        registro.Resultado.Should().Be(ResultadoEntradaEmail.Solicitacao);
        _unidade.Gravacoes.Should().Be(1, "a solicitação, a conversa e o registro na mesma transação");
    }

    [Fact] // design D4 e D9: a conversa nasce na abertura, com o fio do e-mail
    public async Task ReceberAsync_RemetenteConhecido_ConversaComOMessageIdEOAssuntoOriginal()
    {
        var contato = ContatoConhecido();

        await Comandos().ReceberAsync(DoContato(), Destino);

        var conversa = _conversas.Itens.Should().ContainSingle().Subject;
        conversa.SolicitacaoId.Should().Be(_solicitacoes.Itens.Single().Id);
        conversa.ClienteId.Should().Be(contato.ClienteId);
        conversa.MessageIdOrigem.Should().Be("abc@mail.exemplo.com");
        conversa.AssuntoOrigem.Should().Be("RE: Fwd: Forno parou de novo", "o assunto como o contato escreveu, para o Re: do fio");
        ConversaPorEmail.TokenValido(conversa.Token).Should().BeTrue();
    }

    [Fact] // design D4: sem Message-ID não há a que responder
    public async Task ReceberAsync_RemetenteConhecidoSemMessageId_AbreComConversaSemFio()
    {
        ContatoConhecido();

        var desfecho = await Comandos().ReceberAsync(DoContato(messageId: null), Destino);

        desfecho.Should().Be(DesfechoEntrada.Aberta);
        var conversa = _conversas.Itens.Should().ContainSingle().Subject;
        conversa.MessageIdOrigem.Should().BeNull();
        conversa.AssuntoOrigem.Should().BeNull();
    }

    [Fact] // design D4: um Message-ID maior que uma linha de cabeçalho não serve de fio; a solicitação abre do mesmo jeito
    public async Task ReceberAsync_RemetenteConhecidoComMessageIdGigante_AbreComConversaSemFio()
    {
        ContatoConhecido();

        var desfecho = await Comandos().ReceberAsync(DoContato(messageId: new string('m', 1_000) + "@mail.exemplo.com"), Destino);

        desfecho.Should().Be(DesfechoEntrada.Aberta);
        _solicitacoes.Itens.Should().ContainSingle();
        var conversa = _conversas.Itens.Should().ContainSingle().Subject;
        conversa.MessageIdOrigem.Should().BeNull();
        conversa.AssuntoOrigem.Should().BeNull();
    }

    [Fact] // design D4: o e-mail sem assunto guarda o assunto vazio (o aviso sai "Re: (#N)"), não nulo
    public async Task ReceberAsync_SemAssunto_ConversaComAssuntoOriginalVazio()
    {
        ContatoConhecido();

        await Comandos().ReceberAsync(DoContato() with { Assunto = null }, Destino);

        var conversa = _conversas.Itens.Should().ContainSingle().Subject;
        conversa.MessageIdOrigem.Should().Be("abc@mail.exemplo.com");
        conversa.AssuntoOrigem.Should().BeEmpty();
    }

    [Fact] // design §1.2: o autor é a conta do contato, ou o próprio contato sem ela
    public async Task ReceberAsync_ContatoComConta_AbreComOContatoDaSolicitacao()
    {
        var contato = ContatoConhecido(usuario: Guid.NewGuid());

        await Comandos().ReceberAsync(DoContato(), Destino);

        _solicitacoes.Itens.Single().ContatoId.Should().Be(contato.ContatoId);
    }

    [Theory] // F15-12
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("Re: Fwd:")]
    public async Task ReceberAsync_SemAssunto_TituloEmailSemAssunto(string? assunto)
    {
        ContatoConhecido();

        await Comandos().ReceberAsync(DoContato() with { Assunto = assunto }, Destino);

        _solicitacoes.Itens.Should().ContainSingle().Which.Titulo.Should().Be("E-mail sem assunto");
    }

    [Fact] // F15-13: corpo vazio deixa a descrição vazia
    public async Task ReceberAsync_CorpoVazio_SemDescricao()
    {
        ContatoConhecido();

        await Comandos().ReceberAsync(DoContato() with { Texto = null }, Destino);

        _solicitacoes.Itens.Should().ContainSingle().Which.Descricao.Should().BeNull();
    }

    [Theory] // F15-26: remetente conhecido só com autenticidade pass (D11); o contato declarado vai à triagem
    [InlineData("fail")]
    [InlineData("none")]
    [InlineData(null)]
    public async Task ReceberAsync_AutenticidadeQueNaoEPass_TriagemComoRemetenteNaoConfirmado(string? autenticidade)
    {
        ContatoConhecido();

        var desfecho = await Comandos().ReceberAsync(DoContato() with { Autenticidade = autenticidade }, Destino);

        desfecho.Should().Be(DesfechoEntrada.Triagem);
        _solicitacoes.Itens.Should().BeEmpty();
        _interacoes.Itens.Should().BeEmpty("nem mensagem");
        _conversas.Itens.Should().BeEmpty();
        _triagem.Itens.Should().ContainSingle().Which.Motivo.Should().Be(MotivoTriagem.RemetenteNaoConfirmado);
        _repositorio.Itens.Should().ContainSingle().Which.Resultado.Should().Be(ResultadoEntradaEmail.Triagem);
    }

    [Fact] // F15-24: contato em dois clientes não é remetente conhecido; a triagem guarda os clientes possíveis
    public async Task ReceberAsync_ContatoEmDoisClientes_TriagemComOsClientesPossiveis()
    {
        var um = ContatoConhecido();
        var outro = ContatoConhecido();

        var desfecho = await Comandos().ReceberAsync(DoContato(), Destino);

        desfecho.Should().Be(DesfechoEntrada.Triagem);
        _solicitacoes.Itens.Should().BeEmpty();
        var item = _triagem.Itens.Should().ContainSingle().Subject;
        item.Motivo.Should().Be(MotivoTriagem.MaisDeUmCliente);
        item.ClientesPossiveis.Should().BeEquivalentTo(new[] { um.ClienteId, outro.ClienteId });
    }

    [Theory] // F15-25
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task ReceberAsync_ContatoOuClienteInativo_TriagemComoContatoInativo(bool clienteAtivo, bool contatoAtivo)
    {
        ContatoConhecido(clienteAtivo, contatoAtivo);

        var desfecho = await Comandos().ReceberAsync(DoContato(), Destino);

        desfecho.Should().Be(DesfechoEntrada.Triagem);
        _solicitacoes.Itens.Should().BeEmpty();
        var item = _triagem.Itens.Should().ContainSingle().Subject;
        item.Motivo.Should().Be(MotivoTriagem.ContatoInativo);
        item.ClientesPossiveis.Should().BeEmpty();
    }

    [Fact] // um contato inativo ao lado do ativo do mesmo e-mail não atrapalha (o e-mail é único só entre os ativos)
    public async Task ReceberAsync_ContatoAtivoEOutroInativo_AbreComOAtivo()
    {
        ContatoConhecido(contatoAtivo: false);
        var ativo = ContatoConhecido();

        await Comandos().ReceberAsync(DoContato(), Destino);

        _solicitacoes.Itens.Should().ContainSingle().Which.ContatoId.Should().Be(ativo.ContatoId);
    }

    [Fact] // design §1.2: vários endereços no From contam como desconhecido (sem um remetente só no item)
    public async Task ReceberAsync_VariosRemetentes_TriagemComoDesconhecidoSemRemetente()
    {
        ContatoConhecido();

        var desfecho = await Comandos().ReceberAsync(
            DoContato() with { Remetentes = ["ana@cliente.com.br", "beto@cliente.com.br"] }, Destino);

        desfecho.Should().Be(DesfechoEntrada.Triagem);
        _solicitacoes.Itens.Should().BeEmpty();
        var item = _triagem.Itens.Should().ContainSingle().Subject;
        item.Motivo.Should().Be(MotivoTriagem.Desconhecido);
        item.RemetenteEmail.Should().BeNull();
    }

    [Fact] // F15-40: o token que não é de conversa nenhuma da empresa não conta; o e-mail segue como e-mail novo
    public async Task ReceberAsync_TokenQueNaoEDeConversaNenhuma_SegueComoEmailNovo()
    {
        var contato = ContatoConhecido();

        var desfecho = await Comandos().ReceberAsync(
            DoContato(), Destino with { Endereco = "k7m2qd9w+abcdefghjkmnpqrs@entrada.acordu.app.br", Token = "abcdefghjkmnpqrs" });

        desfecho.Should().Be(DesfechoEntrada.Aberta);
        _solicitacoes.Itens.Should().ContainSingle().Which.ContatoId.Should().Be(contato.ContatoId);
        _repositorio.Itens.Should().ContainSingle().Which.Resultado.Should().Be(ResultadoEntradaEmail.Solicitacao);
    }

    [Theory] // F15-40: token fora do formato (adulterado) nem vai ao banco; segue como e-mail novo
    [InlineData("curto")]
    [InlineData("abcdefghjkmnpqr0")]
    [InlineData("abcdefghjkmnpqrst")]
    public async Task ReceberAsync_TokenForaDoFormato_SegueComoEmailNovo(string token)
    {
        var (_, destino) = Respondida(ContatoConhecido());

        var desfecho = await Comandos().ReceberAsync(
            DoContato(), destino with { Endereco = $"k7m2qd9w+{token}@entrada.acordu.app.br", Token = token });

        desfecho.Should().Be(DesfechoEntrada.Aberta);
        _interacoes.Itens.Should().BeEmpty("nada entra na conversa que existe");
    }

    [Fact] // F15-30 (design §1.2): a resposta do contato entra como mensagem EXTERNA dele, no canal E-mail
    public async Task ReceberAsync_RespostaDoContatoDaSolicitacao_MensagemExternaNoCanalEmailERegistroMensagem()
    {
        var contato = ContatoConhecido();
        var (solicitacao, destino) = Respondida(contato, s => s.Iniciar(Falsos.Agora.AddHours(-1)));

        var desfecho = await Comandos().ReceberAsync(DoContato() with { Texto = "Liguei de novo e nada.\r\n" }, destino);

        desfecho.Should().Be(DesfechoEntrada.Respondida);
        var mensagem = _interacoes.Itens.Should().ContainSingle().Subject;
        mensagem.SolicitacaoId.Should().Be(solicitacao.Id);
        mensagem.ClienteId.Should().Be(contato.ClienteId);
        mensagem.AutorId.Should().Be(contato.ContatoId, "sem conta do portal, o autor é o próprio contato");
        mensagem.AutorEhCliente.Should().BeTrue();
        mensagem.Visibilidade.Should().Be(Visibilidade.Externa);
        mensagem.Canal.Should().Be(CanalMensagem.Email);
        mensagem.Texto.Should().Be("Liguei de novo e nada.");
        mensagem.RegistradaEm.Should().Be(Falsos.Agora, "o horário é o da recepção (D14)");
        mensagem.Eventos.Should().ContainSingle(e => e is InteracaoRegistrada, "os efeitos vêm do mesmo evento do portal");
        _solicitacoes.Itens.Should().ContainSingle("a resposta não abre outra solicitação");
        _conversas.Itens.Should().ContainSingle("nem outra conversa");
        var registro = _repositorio.Itens.Should().ContainSingle().Subject;
        registro.Resultado.Should().Be(ResultadoEntradaEmail.Mensagem);
        registro.SolicitacaoId.Should().Be(solicitacao.Id);
        _unidade.Gravacoes.Should().Be(1, "a mensagem e o registro na mesma transação");
    }

    [Fact] // design §1.2: com conta do portal, o autor é a conta
    public async Task ReceberAsync_RespostaDoContatoComConta_AutorEAConta()
    {
        var conta = Guid.NewGuid();
        var (_, destino) = Respondida(ContatoConhecido(usuario: conta));

        await Comandos().ReceberAsync(DoContato(), destino);

        _interacoes.Itens.Should().ContainSingle().Which.AutorId.Should().Be(conta);
    }

    [Fact] // F15-32 e F15-45: na RESOLVIDA, a mensagem entra e nada muda na resolução
    public async Task ReceberAsync_RespostaASolicitacaoResolvida_EntraSemMudarStatusNemResolucao()
    {
        var resolvidaEm = Falsos.Agora.AddDays(-2);
        var (solicitacao, destino) = Respondida(ContatoConhecido(), s =>
        {
            s.Iniciar(resolvidaEm.AddHours(-1));
            s.Resolver(new Solucao("Resistência trocada"), resolvidaEm, CalendarioUtil.Padrao(Empresa));
        });

        var desfecho = await Comandos().ReceberAsync(DoContato(), destino);

        desfecho.Should().Be(DesfechoEntrada.Respondida);
        _interacoes.Itens.Should().ContainSingle();
        solicitacao.Status.Should().Be(StatusSolicitacao.Resolvida, "reabrir é reprovar, com motivo, pelo link do aviso");
        solicitacao.ResolvidaEm.Should().Be(resolvidaEm, "o prazo do fechamento segue contado da resolução");
    }

    [Fact] // F15-44 (base): os anexos válidos da resposta entram na mensagem, com a chave da solicitação
    public async Task ReceberAsync_RespostaComAnexos_ValidosNaMensagemComAChaveDaSolicitacao()
    {
        var (solicitacao, destino) = Respondida(ContatoConhecido());
        var mensagem = DoContato() with { Texto = null, Anexos = [Anexo("foto.png", Png, "image/png")] };

        var desfecho = await Comandos().ReceberAsync(mensagem, destino);

        desfecho.Should().Be(DesfechoEntrada.Respondida);
        var interacao = _interacoes.Itens.Should().ContainSingle().Subject;
        interacao.Texto.Should().BeNull();
        var anexo = interacao.Anexos.Should().ContainSingle().Subject;
        anexo.NomeArquivo.Should().Be("foto.png");
        anexo.ChaveArmazenamento.Should().StartWith($"{Empresa}/{solicitacao.Id}/");
        _armazenamento.Enviadas.Should().ContainSingle();
    }

    [Fact] // F15-23: a mesma resposta entregue de novo não entra duas vezes
    public async Task ReceberAsync_MesmaRespostaDuasVezes_UmaMensagemSo()
    {
        var (_, destino) = Respondida(ContatoConhecido());
        await Comandos().ReceberAsync(DoContato(), destino);

        var desfecho = await Comandos().ReceberAsync(DoContato(), destino);

        desfecho.Should().Be(DesfechoEntrada.Repetida);
        _interacoes.Itens.Should().ContainSingle();
        _repositorio.Itens.Should().ContainSingle();
        _unidade.Gravacoes.Should().Be(1);
    }

    [Fact] // F15-23: a corrida de duas entregas iguais esbarra no índice do registro; os anexos da resposta saem do storage
    public async Task ReceberAsync_RespostaGravacaoFalha_DescartaOsAnexosEnviados()
    {
        var (_, destino) = Respondida(ContatoConhecido());
        var mensagem = DoContato() with { Anexos = [Anexo("foto.png", Png, "image/png")] };

        var receber = () => Comandos(unidade: new UnidadeQueFalha()).ReceberAsync(mensagem, destino);

        await receber.Should().ThrowAsync<InvalidOperationException>();
        _armazenamento.Enviadas.Should().ContainSingle();
        _armazenamento.Removidas.Should().BeEquivalentTo(_armazenamento.Enviadas.Select(e => e.Chave));
    }

    [Fact] // F15-86: a resposta automática ao endereço da conversa é descartada antes do token
    public async Task ReceberAsync_RespostaAutomaticaAConversa_DescartadaSemMensagem()
    {
        var (_, destino) = Respondida(ContatoConhecido());

        var desfecho = await Comandos().ReceberAsync(
            DoContato() with { Sinais = new SinaisDeAutomatico(AutoSubmitted: "auto-replied") }, destino);

        desfecho.Should().Be(DesfechoEntrada.Automatica);
        _interacoes.Itens.Should().BeEmpty();
        _repositorio.Itens.Should().ContainSingle().Which.Resultado.Should().Be(ResultadoEntradaEmail.Ignorado);
    }

    [Theory] // F15-39: quem não é contato ativo do cliente da solicitação vai à triagem, com a solicitação respondida
    [InlineData("desconhecido", MotivoTriagem.NaoContatoDaSolicitacao)]
    [InlineData("outro-cliente", MotivoTriagem.NaoContatoDaSolicitacao)]
    [InlineData("contato-inativo", MotivoTriagem.NaoContatoDaSolicitacao)]
    [InlineData("cliente-inativo", MotivoTriagem.NaoContatoDaSolicitacao)]
    [InlineData("varios-remetentes", MotivoTriagem.NaoContatoDaSolicitacao)]
    [InlineData("sem-autenticidade", MotivoTriagem.RemetenteNaoConfirmado)]
    public async Task ReceberAsync_RespostaDeQuemNaoEContatoDoCliente_TriagemComASolicitacaoRespondida(string caso, MotivoTriagem motivo)
    {
        var contato = caso switch
        {
            "contato-inativo" => ContatoConhecido(contatoAtivo: false),
            "cliente-inativo" => ContatoConhecido(clienteAtivo: false),
            _ => ContatoConhecido(),
        };
        var (solicitacao, destino) = Respondida(contato);
        _contatos.Adicionar("paulo@outrapadaria.com.br", new ContatoDeEntrada(Guid.NewGuid(), Guid.NewGuid(), null, true, true));
        var mensagem = (caso switch
        {
            "desconhecido" => DoContato() with { Remetentes = ["estranho@exemplo.com"] },
            "outro-cliente" => DoContato() with { Remetentes = ["paulo@outrapadaria.com.br"] },
            "varios-remetentes" => DoContato() with { Remetentes = ["ana@cliente.com.br", "bia@cliente.com.br"] },
            "sem-autenticidade" => DoContato() with { Autenticidade = "fail" },
            _ => DoContato(),
        }) with
        {
            Texto = "Segue o orçamento.\n\n> — Escreva sua resposta acima desta linha —\n> Recebemos sua solicitação #7",
            Anexos = [Anexo("orcamento.pdf", Pdf, "application/pdf")],
        };

        var desfecho = await Comandos().ReceberAsync(mensagem, destino);

        desfecho.Should().Be(DesfechoEntrada.Triagem);
        var item = _triagem.Itens.Should().ContainSingle().Subject;
        item.Motivo.Should().Be(motivo);
        item.SolicitacaoRespondidaId.Should().Be(solicitacao.Id);
        item.Texto.Should().Be("Segue o orçamento.", "o texto novo, sem a citação do aviso");
        item.Anexos.Should().ContainSingle().Which.ChaveArmazenamento.Should().StartWith($"{Empresa}/triagem/{item.Id}/");
        _interacoes.Itens.Should().BeEmpty("nada entra na solicitação (isolamento por cliente)");
        _solicitacoes.Itens.Should().ContainSingle("nem abre outra");
        _repositorio.Itens.Should().ContainSingle().Which.ItemTriagemId.Should().Be(item.Id);
    }

    [Fact] // F15-38: o colega do mesmo cliente responde; a mensagem é dele, e a solicitação continua do contato dela
    public async Task ReceberAsync_RespostaDoColegaDoCliente_MensagemDoColegaNoCanalEmail()
    {
        var contato = ContatoConhecido();
        var (solicitacao, destino) = Respondida(contato);
        var colega = new ContatoDeEntrada(contato.ClienteId, Guid.NewGuid(), null, true, true);
        _contatos.Adicionar("bia@cliente.com.br", colega);

        var desfecho = await Comandos().ReceberAsync(DoContato() with { Remetentes = ["Bia@Cliente.com.br"] }, destino);

        desfecho.Should().Be(DesfechoEntrada.Respondida);
        var mensagem = _interacoes.Itens.Should().ContainSingle().Subject;
        mensagem.AutorId.Should().Be(colega.ContatoId);
        mensagem.AutorEhCliente.Should().BeTrue();
        mensagem.Visibilidade.Should().Be(Visibilidade.Externa);
        mensagem.Canal.Should().Be(CanalMensagem.Email);
        solicitacao.ContatoId.Should().Be(contato.ContatoId, "os avisos continuam indo só ao contato da solicitação");
        _triagem.Itens.Should().BeEmpty();
    }

    [Theory] // F15-33: nada entra na encerrada; abre-se outra do cliente, de quem respondeu, "Continuação: <título>", em continuação à anterior
    [InlineData("fechada", false)]
    [InlineData("cancelada", false)]
    [InlineData("cancelada", true)]
    public async Task ReceberAsync_RespostaASolicitacaoEncerrada_AbreOutraDeQuemRespondeuEmContinuacao(string status, bool doColega)
    {
        var contato = ContatoConhecido();
        var (anterior, destino) = Respondida(contato, Encerrar(status));
        var colega = new ContatoDeEntrada(contato.ClienteId, Guid.NewGuid(), null, true, true);
        _contatos.Adicionar("bia@cliente.com.br", colega);
        var mensagem = DoContato("resposta@mail.exemplo.com") with
        {
            Remetentes = [doColega ? "bia@cliente.com.br" : "ana@cliente.com.br"],
            Assunto = "Re: Recebemos sua solicitação #7",
            Texto = "Parou de novo.\n\nEm qua., 25 de nov. de 2026 às 10:00, Acordu <x@entrada.acordu.app.br> escreveu:\n> Recebemos sua solicitação #7",
        };

        var desfecho = await Comandos().ReceberAsync(mensagem, destino);

        desfecho.Should().Be(DesfechoEntrada.Aberta);
        _interacoes.Itens.Should().BeEmpty("nada entra na encerrada (RF-SOL-13)");
        anterior.Status.Should().Be(status == "fechada" ? StatusSolicitacao.Fechada : StatusSolicitacao.Cancelada);
        var nova = _solicitacoes.Itens.Should().ContainSingle(s => s.Id != anterior.Id).Subject;
        nova.ClienteId.Should().Be(contato.ClienteId);
        nova.ContatoId.Should().Be(doColega ? colega.ContatoId : contato.ContatoId, "quem respondeu é quem escreveu");
        nova.Origem.Should().Be(OrigemSolicitacao.Email);
        nova.Status.Should().Be(StatusSolicitacao.Aberta);
        nova.Prioridade.Should().Be(Prioridade.Media);
        nova.Numero.Should().Be(42, "o próximo protocolo");
        nova.Titulo.Should().Be("Continuação: Forno parou", "o título da anterior, não o assunto da resposta (F15-11)");
        nova.Descricao.Should().Be("Em continuação à solicitação #7\n\nParou de novo.");
        var conversa = _conversas.Itens.Should().ContainSingle(c => c.SolicitacaoId == nova.Id).Subject;
        conversa.MessageIdOrigem.Should().Be("resposta@mail.exemplo.com", "os avisos da nova seguem no fio da resposta (D4)");
        var registro = _repositorio.Itens.Should().ContainSingle().Subject;
        registro.Resultado.Should().Be(ResultadoEntradaEmail.Solicitacao);
        registro.SolicitacaoId.Should().Be(nova.Id);
    }

    [Fact] // F15-33: o título "Continuação: <título da anterior>" é cortado no limite do título
    public async Task ReceberAsync_RespostaAEncerradaComTituloLongo_TituloDaNovaCortadoEm200()
    {
        var (anterior, destino) = Respondida(ContatoConhecido(), Encerrar("fechada"), new string('t', LimitesTexto.Titulo));

        await Comandos().ReceberAsync(DoContato(), destino);

        var nova = _solicitacoes.Itens.Should().ContainSingle(s => s.Id != anterior.Id).Subject;
        nova.Titulo.Should().HaveLength(LimitesTexto.Titulo).And.StartWith("Continuação: ttt");
    }

    [Fact] // F15-33 com F15-14 e F15-15: os anexos da resposta à encerrada vão à nova, e os recusados ao aviso de recebida dela
    public async Task ReceberAsync_RespostaAEncerradaComAnexos_ValidosNaNovaERecusadosNoRegistroDaAbertura()
    {
        var (anterior, destino) = Respondida(ContatoConhecido(), Encerrar("cancelada"));
        var mensagem = DoContato() with { Anexos = [Anexo("foto.png", Png, "image/png"), Anexo("programa.exe", Executavel)] };

        await Comandos().ReceberAsync(mensagem, destino);

        var nova = _solicitacoes.Itens.Should().ContainSingle(s => s.Id != anterior.Id).Subject;
        _interacoes.Itens.Should().HaveCount(2).And.OnlyContain(i => i.SolicitacaoId == nova.Id);
        _interacoes.Itens.Should().ContainSingle(i => i.AutorEhCliente).Which.Anexos.Should().ContainSingle()
            .Which.ChaveArmazenamento.Should().StartWith($"{Empresa}/{nova.Id}/");
        _interacoes.Itens.Should().ContainSingle(i => i.AutorId == AutoresDoSistema.EntradaEmail);
        var registro = _repositorio.Itens.Should().ContainSingle().Subject;
        registro.Recusados!.Itens.Should().ContainSingle().Which.NomeArquivo.Should().Be("programa.exe");
        registro.Eventos.Should().BeEmpty("o aviso de recebida da nova é que lista os recusados (F15-15)");
    }

    [Theory] // F15-36: só a citação (com a marcadora, com a atribuição, com linhas ">"), ou vazia: nenhuma mensagem
    [InlineData("\n\n> — Escreva sua resposta acima desta linha —\n> Recebemos sua solicitação #7", null)]
    [InlineData("Em qua., 25 de nov. de 2026 às 10:00, Acordu <x@entrada.acordu.app.br> escreveu:\n> Olá!", null)]
    [InlineData("> Olá, Ana!\n> Recebemos sua solicitação", null)]
    [InlineData("  \r\n ", null)]
    [InlineData("> Olá, Ana!", "cancelada")]
    public async Task ReceberAsync_RespostaSoComACitacao_NenhumaMensagemSoORegistro(string texto, string? status)
    {
        var (anterior, destino) = Respondida(ContatoConhecido(), status is null ? null : Encerrar(status));

        var desfecho = await Comandos().ReceberAsync(DoContato() with { Texto = texto }, destino);

        desfecho.Should().Be(DesfechoEntrada.RespostaVazia);
        _interacoes.Itens.Should().BeEmpty();
        _solicitacoes.Itens.Should().ContainSingle().Which.Id.Should().Be(anterior.Id, "nem abre outra");
        _triagem.Itens.Should().BeEmpty();
        _repositorio.Itens.Should().ContainSingle().Which.Resultado.Should().Be(ResultadoEntradaEmail.Ignorado);
    }

    [Theory] // F15-39 antes de F15-36 e F15-33: quem não é contato do cliente vai à triagem mesmo com a resposta vazia ou a solicitação encerrada
    [InlineData("", null)]
    [InlineData("> Olá, Ana!", null)]
    [InlineData("Posso ajudar?", "cancelada")]
    [InlineData("Posso ajudar?", "fechada")]
    public async Task ReceberAsync_RespostaVaziaOuAEncerradaDeQuemNaoEContato_TriagemSemIgnorarNemAbrirOutra(string texto, string? status)
    {
        var (solicitacao, destino) = Respondida(ContatoConhecido(), status is null ? null : Encerrar(status));
        _contatos.Adicionar("paulo@outrapadaria.com.br", new ContatoDeEntrada(Guid.NewGuid(), Guid.NewGuid(), null, true, true));

        var desfecho = await Comandos().ReceberAsync(
            DoContato() with { Remetentes = ["paulo@outrapadaria.com.br"], Texto = texto }, destino);

        desfecho.Should().Be(DesfechoEntrada.Triagem);
        var item = _triagem.Itens.Should().ContainSingle().Subject;
        item.Motivo.Should().Be(MotivoTriagem.NaoContatoDaSolicitacao);
        item.SolicitacaoRespondidaId.Should().Be(solicitacao.Id);
        _interacoes.Itens.Should().BeEmpty();
        _solicitacoes.Itens.Should().ContainSingle("nem abre outra");
        _repositorio.Itens.Should().ContainSingle().Which.Resultado.Should().Be(ResultadoEntradaEmail.Triagem);
    }

    [Fact] // F15-35 e F15-46: a mensagem guarda só o texto novo (acima da marcadora), com a assinatura
    public async Task ReceberAsync_RespostaComCitacao_MensagemSoComOTextoNovoEAAssinatura()
    {
        var (_, destino) = Respondida(ContatoConhecido());
        var texto = "Liguei de novo e nada.\r\n\r\n--\r\nAna Souza\r\nPadaria Bom Grão\r\n\r\n"
            + "Em qua., 25 de nov. de 2026 às 10:00, Acordu <x@entrada.acordu.app.br> escreveu:\r\n"
            + "> — Escreva sua resposta acima desta linha —\r\n>\r\n> Recebemos sua solicitação #7\r\n";

        await Comandos().ReceberAsync(DoContato() with { Texto = texto }, destino);

        _interacoes.Itens.Should().ContainSingle().Which.Texto.Should().Be("Liguei de novo e nada.\n\n--\nAna Souza\nPadaria Bom Grão");
    }

    [Fact] // F15-35 (D13): só HTML, o texto sem os blocos de citação que o leitor do MIME separa
    public async Task ReceberAsync_RespostaSoHtml_UsaOTextoSemOsBlocosDeCitacao()
    {
        var (_, destino) = Respondida(ContatoConhecido());
        var mensagem = DoContato() with { Texto = "Texto novo\nCitação inteira", TextoSemCitacaoHtml = "Texto novo\n" };

        await Comandos().ReceberAsync(mensagem, destino);

        _interacoes.Itens.Should().ContainSingle().Which.Texto.Should().Be("Texto novo");
    }

    [Fact] // F15-34: os válidos na mensagem; os recusados na nota do sistema e no registro, que avisa quem respondeu
    public async Task ReceberAsync_RespostaComValidosERecusados_ValidosNaMensagemNotaDoSistemaEAvisoAQuemRespondeu()
    {
        var contato = ContatoConhecido();
        var (solicitacao, destino) = Respondida(contato);
        var mensagem = DoContato() with { Anexos = [Anexo("foto.png", Png, "image/png"), Anexo("programa.exe", Executavel)] };

        var desfecho = await Comandos().ReceberAsync(mensagem, destino);

        desfecho.Should().Be(DesfechoEntrada.Respondida);
        var resposta = _interacoes.Itens.Should().ContainSingle(i => i.AutorEhCliente).Subject;
        var anexo = resposta.Anexos.Should().ContainSingle().Subject;
        anexo.NomeArquivo.Should().Be("foto.png");
        anexo.ChaveArmazenamento.Should().StartWith($"{Empresa}/{solicitacao.Id}/");
        var nota = _interacoes.Itens.Should().ContainSingle(i => !i.AutorEhCliente).Subject;
        nota.AutorId.Should().Be(AutoresDoSistema.EntradaEmail);
        nota.Visibilidade.Should().Be(Visibilidade.Interna);
        nota.Canal.Should().Be(CanalMensagem.Email);
        nota.Texto.Should().Contain("programa.exe").And.Contain("tipo de arquivo não permitido");
        nota.Eventos.Should().BeEmpty("a nota do sistema não avisa ninguém (F15-98)");
        var registro = _repositorio.Itens.Should().ContainSingle().Subject;
        registro.Resultado.Should().Be(ResultadoEntradaEmail.Mensagem);
        registro.Recusados!.Itens.Should().ContainSingle().Which.NomeArquivo.Should().Be("programa.exe");
        registro.Eventos.Should().ContainSingle().Which.Should().Be(
            new AnexosDoEmailRecusados(registro.Id, Empresa, solicitacao.Id, contato.ContatoId, Falsos.Agora));
    }

    [Fact] // F15-34 com F15-15: só recusados, sem texto nem válido: nenhuma mensagem do contato, só a nota e o aviso
    public async Task ReceberAsync_RespostaSoComRecusados_SoANotaDoSistemaEOAviso()
    {
        var (_, destino) = Respondida(ContatoConhecido());

        var desfecho = await Comandos().ReceberAsync(DoContato() with { Texto = null, Anexos = [Anexo("programa.exe", Executavel)] }, destino);

        desfecho.Should().Be(DesfechoEntrada.Respondida);
        _interacoes.Itens.Should().ContainSingle().Which.AutorId.Should().Be(AutoresDoSistema.EntradaEmail);
        _armazenamento.Enviadas.Should().BeEmpty();
        _repositorio.Itens.Should().ContainSingle().Which.Eventos.Should().ContainSingle(e => e is AnexosDoEmailRecusados);
    }

    /// <summary>Leva a solicitação a FECHADA (resolvida e fechada) ou a CANCELADA.</summary>
    private static Action<Solicitacao> Encerrar(string status)
    {
        if (status != "fechada")
            return s => s.Cancelar("Cliente desistiu", Falsos.Agora.AddHours(-1));
        return s =>
        {
            s.Iniciar(Falsos.Agora.AddDays(-3));
            s.Resolver(new Solucao("Feito"), Falsos.Agora.AddDays(-2), CalendarioUtil.Padrao(Empresa));
            s.Fechar(Falsos.Agora.AddDays(-1));
        };
    }

    [Fact] // F15-37: o "#N" do assunto não leva à solicitação N; o e-mail ao endereço da empresa é e-mail novo
    public async Task ReceberAsync_AssuntoComONumeroSemToken_AbreOutraSolicitacao()
    {
        var contato = ContatoConhecido();
        var (solicitacao, _) = Respondida(contato);

        var desfecho = await Comandos().ReceberAsync(DoContato() with { Assunto = $"Re: Forno parou (#{solicitacao.Numero})" }, Destino);

        desfecho.Should().Be(DesfechoEntrada.Aberta);
        _solicitacoes.Itens.Should().HaveCount(2);
        _interacoes.Itens.Should().BeEmpty("nada entra na #N");
    }

    [Fact] // F15-37: com o token, quem manda é o token; o "#N" de outra solicitação no assunto não desvia a resposta
    public async Task ReceberAsync_TokenDaConversaComOutroNumeroNoAssunto_EntraNaSolicitacaoDoToken()
    {
        var (solicitacao, destino) = Respondida(ContatoConhecido());

        var desfecho = await Comandos().ReceberAsync(DoContato() with { Assunto = "Re: Outro assunto (#99)" }, destino);

        desfecho.Should().Be(DesfechoEntrada.Respondida);
        _interacoes.Itens.Should().ContainSingle().Which.SolicitacaoId.Should().Be(solicitacao.Id);
        _solicitacoes.Itens.Should().ContainSingle();
    }

    [Fact] // F15-40: a conversa existe, mas a solicitação dela não (expurgada): segue como e-mail novo
    public async Task ReceberAsync_ConversaSemASolicitacao_SegueComoEmailNovo()
    {
        var contato = ContatoConhecido();
        var conversa = ConversaPorEmail.Criar(Guid.NewGuid(), Empresa, contato.ClienteId, Guid.NewGuid(), Falsos.Agora.AddDays(-5));
        _conversas.Adicionar(conversa);

        var desfecho = await Comandos().ReceberAsync(
            DoContato(), Destino with { Endereco = $"k7m2qd9w+{conversa.Token}@entrada.acordu.app.br", Token = conversa.Token });

        desfecho.Should().Be(DesfechoEntrada.Aberta);
        _solicitacoes.Itens.Should().ContainSingle().Which.ContatoId.Should().Be(contato.ContatoId);
        _interacoes.Itens.Should().BeEmpty();
    }

    [Fact] // F15-30 (D14): a resposta passa pelo teto do texto da mensagem (10.000)
    public async Task ReceberAsync_RespostaLonga_TextoCortadoNoLimiteDaMensagem()
    {
        var (_, destino) = Respondida(ContatoConhecido());

        var desfecho = await Comandos().ReceberAsync(DoContato() with { Texto = new string('x', 12_000) }, destino);

        desfecho.Should().Be(DesfechoEntrada.Respondida);
        _interacoes.Itens.Should().ContainSingle().Which.Texto.Should().HaveLength(LimitesTexto.TextoInteracao);
    }

    [Fact] // F15-85: o automático do contato conhecido não abre solicitação
    public async Task ReceberAsync_AutomaticoDeRemetenteConhecido_DescartaSemAbrir()
    {
        ContatoConhecido();

        var desfecho = await Comandos().ReceberAsync(
            DoContato() with { Sinais = new SinaisDeAutomatico(AutoSubmitted: "auto-replied") }, Destino);

        desfecho.Should().Be(DesfechoEntrada.Automatica);
        _solicitacoes.Itens.Should().BeEmpty();
        _conversas.Itens.Should().BeEmpty();
    }

    [Fact] // F15-97: a repetição da mesma entrega não abre a segunda
    public async Task ReceberAsync_MesmoEmailDoContatoDuasVezes_UmaSolicitacaoSo()
    {
        ContatoConhecido();
        await Comandos().ReceberAsync(DoContato(), Destino);

        var desfecho = await Comandos().ReceberAsync(DoContato(), Destino);

        desfecho.Should().Be(DesfechoEntrada.Repetida);
        _solicitacoes.Itens.Should().ContainSingle();
        _conversas.Itens.Should().ContainSingle();
        _unidade.Gravacoes.Should().Be(1);
    }

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];
    private static readonly byte[] Executavel = [0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00];
    private static readonly byte[] Pdf = "%PDF-1.7 conteudo"u8.ToArray();

    private static AnexoDeEntrada Anexo(string? nome, byte[] conteudo, string tipo = "application/octet-stream") =>
        new(nome, tipo, conteudo);

    [Fact] // F15-14: dentro da política (inclusive a imagem embutida, sem nome), a primeira mensagem EXTERNA do contato
    public async Task ReceberAsync_AnexosDentroDaPolitica_PrimeiraMensagemExternaDoContatoNoCanalEmailSemTexto()
    {
        var contato = ContatoConhecido();
        var mensagem = DoContato() with
        {
            Anexos = [Anexo("orcamento.pdf", Pdf, "application/pdf"), Anexo(null, Png, "image/png"), Anexo("foto.png", Png)],
        };

        var desfecho = await Comandos().ReceberAsync(mensagem, Destino);

        desfecho.Should().Be(DesfechoEntrada.Aberta);
        var solicitacao = _solicitacoes.Itens.Should().ContainSingle().Subject;
        var interacao = _interacoes.Itens.Should().ContainSingle("só a mensagem dos anexos: nada recusado, nada de nota").Subject;
        interacao.SolicitacaoId.Should().Be(solicitacao.Id);
        interacao.Visibilidade.Should().Be(Visibilidade.Externa);
        interacao.AutorEhCliente.Should().BeTrue();
        interacao.AutorId.Should().Be(contato.ContatoId, "sem conta do portal, o autor é o próprio contato");
        interacao.Canal.Should().Be(CanalMensagem.Email);
        interacao.Texto.Should().BeNull();
        interacao.Anexos.Select(a => (a.NomeArquivo, a.TipoConteudo)).Should().Equal(
            ("orcamento.pdf", TiposDeArquivo.Pdf), ("anexo-2.png", TiposDeArquivo.Png), ("foto.png", TiposDeArquivo.Png));
        interacao.Anexos.Should().OnlyContain(a => a.ChaveArmazenamento == $"{Empresa}/{solicitacao.Id}/{a.Id}");
        _armazenamento.Enviadas.Select(e => e.Chave).Should().Equal(interacao.Anexos.Select(a => a.ChaveArmazenamento));
        var registro = _repositorio.Itens.Should().ContainSingle().Subject;
        registro.SolicitacaoId.Should().Be(solicitacao.Id);
        registro.Recusados.Should().BeNull();
        _unidade.Gravacoes.Should().Be(1, "a solicitação, a mensagem, a conversa e o registro na mesma transação");
    }

    [Fact] // F15-15: os válidos entram, a nota do sistema lista os recusados e o registro os guarda para o aviso
    public async Task ReceberAsync_ParteForaDaPolitica_ValidosEntramNotaDoSistemaERegistroComOsRecusados()
    {
        ContatoConhecido();
        var grande = new byte[RecebimentoAnexos.Politica.TamanhoMaximoBytes + 1];
        Png.CopyTo(grande, 0);
        var mensagem = DoContato() with
        {
            Anexos =
            [
                Anexo("instalador.exe", [0x4D, 0x5A, 0x90, 0x00, 0x03]),
                Anexo("video.png", grande),
                .. Enumerable.Range(1, 6).Select(n => Anexo($"foto-{n}.png", Png)),
            ],
        };

        await Comandos().ReceberAsync(mensagem, Destino);

        var solicitacao = _solicitacoes.Itens.Should().ContainSingle("a solicitação é criada com os válidos").Subject;
        var doContato = _interacoes.Itens.Should().ContainSingle(i => i.AutorEhCliente).Subject;
        doContato.Anexos.Select(a => a.NomeArquivo).Should().Equal("foto-1.png", "foto-2.png", "foto-3.png", "foto-4.png", "foto-5.png");
        var nota = _interacoes.Itens.Should().ContainSingle(i => !i.AutorEhCliente).Subject;
        nota.SolicitacaoId.Should().Be(solicitacao.Id);
        nota.Visibilidade.Should().Be(Visibilidade.Interna);
        nota.AutorId.Should().Be(AutoresDoSistema.EntradaEmail);
        nota.Canal.Should().Be(CanalMensagem.Email);
        nota.Anexos.Should().BeEmpty();
        nota.Texto.Should().Be(
            """
            Anexos do e-mail que não entraram na solicitação:
            - instalador.exe: tipo de arquivo não permitido
            - video.png: maior que 20 MB
            - foto-6.png: além do limite de 5 anexos por e-mail
            """.ReplaceLineEndings("\n"));
        nota.Eventos.Should().BeEmpty("a nota do sistema não gera aviso, feed nem seguimento");
        var registro = _repositorio.Itens.Should().ContainSingle().Subject;
        registro.SolicitacaoId.Should().Be(solicitacao.Id);
        registro.Recusados!.Itens.Should().Equal(
            new AnexoRecusado("instalador.exe", MotivoRecusaAnexo.TipoNaoPermitido),
            new AnexoRecusado("video.png", MotivoRecusaAnexo.GrandeDemais),
            new AnexoRecusado("foto-6.png", MotivoRecusaAnexo.AlemDoLimite));
        _armazenamento.Enviadas.Should().HaveCount(5, "só os válidos sobem ao storage");
    }

    [Fact] // F15-15: todos recusados, a solicitação nasce sem a mensagem do contato, só com a nota
    public async Task ReceberAsync_TodosRecusados_SemMensagemDoContatoSoANota()
    {
        ContatoConhecido();
        var mensagem = DoContato() with { Anexos = [Anexo("conversa.eml", "From: a@b.c\r\n\r\noi"u8.ToArray(), "message/rfc822")] };

        var desfecho = await Comandos().ReceberAsync(mensagem, Destino);

        desfecho.Should().Be(DesfechoEntrada.Aberta);
        _solicitacoes.Itens.Should().ContainSingle();
        _interacoes.Itens.Should().ContainSingle().Which.AutorId.Should().Be(AutoresDoSistema.EntradaEmail);
        _armazenamento.Enviadas.Should().BeEmpty();
    }

    [Fact] // como no portal: a gravação que falha tira do storage o que já subiu
    public async Task ReceberAsync_GravacaoFalha_DescartaOsAnexosEnviados()
    {
        ContatoConhecido();
        var mensagem = DoContato() with { Anexos = [Anexo("foto.png", Png), Anexo("orcamento.pdf", Pdf)] };

        var receber = () => Comandos(unidade: new UnidadeQueFalha()).ReceberAsync(mensagem, Destino);

        await receber.Should().ThrowAsync<InvalidOperationException>();
        _armazenamento.Removidas.Should().BeEquivalentTo(_armazenamento.Enviadas.Select(e => e.Chave));
        _armazenamento.Removidas.Should().HaveCount(2);
    }

    [Fact] // F15-70: os anexos do não identificado sobem na chave da triagem, nunca na de uma solicitação
    public async Task ReceberAsync_RemetenteNaoIdentificadoComAnexos_SobemNaChaveDaTriagem()
    {
        var mensagem = DoContato() with { Anexos = [Anexo("foto.png", Png)] };

        var desfecho = await Comandos().ReceberAsync(mensagem, Destino);

        desfecho.Should().Be(DesfechoEntrada.Triagem);
        var item = _triagem.Itens.Should().ContainSingle().Subject;
        var enviada = _armazenamento.Enviadas.Should().ContainSingle().Subject;
        enviada.Chave.Should().StartWith($"{Empresa}/triagem/{item.Id}/");
        item.Anexos.Should().ContainSingle().Which.ChaveArmazenamento.Should().Be(enviada.Chave);
        _repositorio.Itens.Should().ContainSingle().Which.Recusados.Should().BeNull("os recusados da triagem ficam no item");
    }

    [Fact] // F15-97 com anexos: a repetição não sobe de novo nem repete a nota
    public async Task ReceberAsync_MesmoEmailComAnexosRecusadosDuasVezes_NadaDuplica()
    {
        ContatoConhecido();
        var mensagem = DoContato() with { Anexos = [Anexo("foto.png", Png), Anexo("programa.exe", [0x4D, 0x5A, 0x90, 0x00])] };
        await Comandos().ReceberAsync(mensagem, Destino);

        var desfecho = await Comandos().ReceberAsync(mensagem, Destino);

        desfecho.Should().Be(DesfechoEntrada.Repetida);
        _armazenamento.Enviadas.Should().ContainSingle("o anexo válido sobe uma vez só");
        _interacoes.Itens.Should().HaveCount(2, "a mensagem dos anexos e uma nota, sem repetir");
        _repositorio.Itens.Should().ContainSingle();
        _unidade.Gravacoes.Should().Be(1);
    }

    [Fact] // o descartado (automático) não sobe anexo nenhum nem cria nota
    public async Task ReceberAsync_AutomaticoComAnexos_NadaSobeNemViraNota()
    {
        ContatoConhecido();
        var mensagem = DoContato() with
        {
            Sinais = new SinaisDeAutomatico(AutoSubmitted: "auto-replied"),
            Anexos = [Anexo("foto.png", Png), Anexo("programa.exe", [0x4D, 0x5A, 0x90, 0x00])],
        };

        var desfecho = await Comandos().ReceberAsync(mensagem, Destino);

        desfecho.Should().Be(DesfechoEntrada.Automatica);
        _armazenamento.Enviadas.Should().BeEmpty();
        _interacoes.Itens.Should().BeEmpty();
        _repositorio.Itens.Should().ContainSingle().Which.Recusados.Should().BeNull();
    }

    [Fact] // falha no meio do envio ao storage: o que já subiu sai, e nada é gravado
    public async Task ReceberAsync_StorageFalhaNoMeio_DescartaOsJaEnviadosENadaGrava()
    {
        ContatoConhecido();
        var storage = new ArmazenamentoQueFalhaNoTerceiro();
        var mensagem = DoContato() with { Anexos = [Anexo("a.png", Png), Anexo("b.png", Png), Anexo("c.png", Png)] };

        var receber = () => Comandos(armazenamento: storage).ReceberAsync(mensagem, Destino);

        await receber.Should().ThrowAsync<IOException>();
        storage.Ficaram.Should().BeEmpty("nenhum objeto órfão no storage");
        _solicitacoes.Itens.Should().BeEmpty();
        _interacoes.Itens.Should().BeEmpty();
        _repositorio.Itens.Should().BeEmpty();
        _unidade.Gravacoes.Should().Be(0);
    }

    [Fact] // muitos recusados: a nota lista 20 e conta o resto; o registro guarda todos para o aviso
    public async Task ReceberAsync_MuitosRecusados_NotaComOTetoERegistroComTodos()
    {
        ContatoConhecido();
        var mensagem = DoContato() with
        {
            Anexos = [.. Enumerable.Range(1, 30).Select(n => Anexo($"{n}.exe", [0x4D, 0x5A, 0x90, 0x00]))],
        };

        await Comandos().ReceberAsync(mensagem, Destino);

        var nota = _interacoes.Itens.Should().ContainSingle().Subject;
        nota.Texto.Should().Contain("- 20.exe").And.NotContain("- 21.exe").And.EndWith("- e mais 10 arquivos");
        _repositorio.Itens.Should().ContainSingle().Which.Recusados!.Itens.Should().HaveCount(30);
    }

    [Fact] // D15 e RNF-SEG-03: a nota do sistema é INTERNA, sem anexos e sem evento, em qualquer combinação
    public async Task ReceberAsync_NotaDoSistema_InternaSemEventoDeAviso()
    {
        ContatoConhecido();
        var mensagem = DoContato() with { Anexos = [Anexo("foto.png", Png), Anexo("programa.exe", [0x4D, 0x5A, 0x90, 0x00])] };

        await Comandos().ReceberAsync(mensagem, Destino);

        var nota = _interacoes.Itens.Should().ContainSingle(i => AutoresDoSistema.Eh(i.AutorId)).Subject;
        nota.Visibilidade.Should().Be(Visibilidade.Interna);
        nota.Eventos.Should().BeEmpty();
        _interacoes.Itens.Where(i => !AutoresDoSistema.Eh(i.AutorId)).Should().OnlyContain(i => i.Visibilidade == Visibilidade.Externa);
    }

    [Fact] // F15-70: o item guarda remetente, nome, assunto, texto, a recepção e o motivo; nada é respondido nem avisado
    public async Task ReceberAsync_RemetenteDesconhecido_ItemComRemetenteAssuntoTextoEMotivoSemEvento()
    {
        var mensagem = Mensagem() with
        {
            Remetentes = ["Estranho@Outro.com.br"],
            NomeDoRemetente = "  Pedro\r\n Estranho ",
            Assunto = "Re: Orçamento\r\n do forno",
            Texto = "Quanto custa?\r\nObrigado.\0",
            Autenticidade = "pass",
        };

        var desfecho = await Comandos().ReceberAsync(mensagem, Destino);

        desfecho.Should().Be(DesfechoEntrada.Triagem);
        var item = _triagem.Itens.Should().ContainSingle().Subject;
        item.TenantId.Should().Be(Empresa);
        item.RemetenteEmail.Should().Be("estranho@outro.com.br", "normalizado como o e-mail dos contatos");
        item.RemetenteNome.Should().Be("Pedro Estranho");
        item.Assunto.Should().Be("Re: Orçamento do forno", "o assunto como veio, numa linha");
        item.Texto.Should().Be("Quanto custa?\nObrigado.", "o texto como a descrição da abertura (F15-13)");
        item.RecebidoEm.Should().Be(Falsos.Agora);
        item.Motivo.Should().Be(MotivoTriagem.Desconhecido);
        item.Anexos.Should().BeEmpty();
        item.Recusados.Should().BeNull();
        item.Eventos.Should().BeEmpty("nada é respondido ao remetente nem avisado à equipe");
        _solicitacoes.Itens.Should().BeEmpty();
        _interacoes.Itens.Should().BeEmpty();
        _conversas.Itens.Should().BeEmpty();
        _unidade.Gravacoes.Should().Be(1, "o item e o registro na mesma transação");
    }

    [Fact] // F15-20 (base): o desconhecido com a autenticidade falhando é só desconhecido
    public async Task ReceberAsync_DesconhecidoSemAutenticidade_TriagemComoDesconhecido()
    {
        var desfecho = await Comandos().ReceberAsync(Mensagem() with { Autenticidade = "fail" }, Destino);

        desfecho.Should().Be(DesfechoEntrada.Triagem);
        _triagem.Itens.Should().ContainSingle().Which.Motivo.Should().Be(MotivoTriagem.Desconhecido);
    }

    [Fact] // F15-70: e-mail sem From (nem assunto, nem corpo) também vai à triagem, sem remetente
    public async Task ReceberAsync_SemFromNemConteudo_TriagemSemRemetente()
    {
        var desfecho = await Comandos().ReceberAsync(Mensagem() with { Remetentes = [] }, Destino);

        desfecho.Should().Be(DesfechoEntrada.Triagem);
        var item = _triagem.Itens.Should().ContainSingle().Subject;
        item.RemetenteEmail.Should().BeNull();
        item.RemetenteNome.Should().BeNull();
        item.Assunto.Should().BeNull();
        item.Texto.Should().BeNull();
        _repositorio.Itens.Should().ContainSingle().Which.RemetenteHash.Should().BeNull();
    }

    [Fact] // F15-70 e D14: anexos um por um, como na abertura; os recusados ficam no item, sem nota (não há conversa)
    public async Task ReceberAsync_TriagemComAnexosForaDaPolitica_ValidosNoItemERecusadosComOMotivo()
    {
        var mensagem = Mensagem() with
        {
            Anexos =
            [
                Anexo("orcamento.pdf", Pdf, "application/pdf"),
                Anexo("programa.exe", [0x4D, 0x5A, 0x90, 0x00]),
                .. Enumerable.Range(1, 5).Select(n => Anexo($"foto-{n}.png", Png)),
            ],
        };

        await Comandos().ReceberAsync(mensagem, Destino);

        var item = _triagem.Itens.Should().ContainSingle().Subject;
        item.Anexos.Select(a => a.NomeArquivo).Should().Equal("orcamento.pdf", "foto-1.png", "foto-2.png", "foto-3.png", "foto-4.png");
        item.Anexos.Should().OnlyContain(a => a.ChaveArmazenamento.StartsWith($"{Empresa}/triagem/{item.Id}/", StringComparison.Ordinal));
        item.Recusados!.Itens.Select(r => (r.NomeArquivo, r.Motivo)).Should().Equal(
            ("programa.exe", MotivoRecusaAnexo.TipoNaoPermitido), ("foto-5.png", MotivoRecusaAnexo.AlemDoLimite));
        _armazenamento.Enviadas.Should().HaveCount(5, "só os válidos sobem");
        _interacoes.Itens.Should().BeEmpty("sem solicitação, sem nota do sistema");
    }

    [Fact] // F15-103: a repetição da mesma entrega não cria o segundo item nem sobe os anexos de novo
    public async Task ReceberAsync_MesmoEmailNaoIdentificadoDuasVezes_UmItemSo()
    {
        var mensagem = Mensagem() with { Anexos = [Anexo("foto.png", Png)] };
        await Comandos().ReceberAsync(mensagem, Destino);

        var desfecho = await Comandos().ReceberAsync(mensagem, Destino);

        desfecho.Should().Be(DesfechoEntrada.Repetida);
        _triagem.Itens.Should().ContainSingle();
        _armazenamento.Enviadas.Should().ContainSingle();
        _repositorio.Itens.Should().ContainSingle();
        _unidade.Gravacoes.Should().Be(1);
    }

    [Fact] // F15-103: a corrida de duas entregas iguais esbarra no índice do registro; os anexos da triagem saem do storage
    public async Task ReceberAsync_TriagemGravacaoFalha_DescartaOsAnexosEnviados()
    {
        var mensagem = Mensagem() with { Anexos = [Anexo("foto.png", Png), Anexo("orcamento.pdf", Pdf)] };

        var receber = () => Comandos(unidade: new UnidadeQueFalha()).ReceberAsync(mensagem, Destino);

        await receber.Should().ThrowAsync<InvalidOperationException>();
        _armazenamento.Enviadas.Should().HaveCount(2);
        _armazenamento.Removidas.Should().BeEquivalentTo(_armazenamento.Enviadas.Select(e => e.Chave));
    }

    [Theory] // F15-70 (D10): From com endereço inválido ou vazio é DESCONHECIDO, sem remetente, mesmo com contato de outro endereço
    [InlineData("sem-arroba")]
    [InlineData("")]
    [InlineData("@sem-local.com.br")]
    public async Task ReceberAsync_FromInvalidoOuVazio_TriagemComoDesconhecidoSemRemetente(string remetente)
    {
        ContatoConhecido();
        var mensagem = DoContato() with { Remetentes = [remetente] };

        var desfecho = await Comandos().ReceberAsync(mensagem, Destino);

        desfecho.Should().Be(DesfechoEntrada.Triagem);
        _solicitacoes.Itens.Should().BeEmpty();
        var item = _triagem.Itens.Should().ContainSingle().Subject;
        item.Motivo.Should().Be(MotivoTriagem.Desconhecido);
        item.RemetenteEmail.Should().BeNull();
        item.ClientesPossiveis.Should().BeEmpty();
    }

    [Fact] // F15-70: nome, assunto e texto enormes são cortados no limite do item; senão a entrada daria 5xx e o provedor reenviaria
    public async Task ReceberAsync_TriagemComCamposAlemDoLimite_CortadosNoLimiteSemFalhar()
    {
        var mensagem = Mensagem() with
        {
            NomeDoRemetente = new string('N', 300),
            Assunto = new string('A', 2_000),
            Texto = new string('T', 20_000),
        };

        var desfecho = await Comandos().ReceberAsync(mensagem, Destino);

        desfecho.Should().Be(DesfechoEntrada.Triagem);
        var item = _triagem.Itens.Should().ContainSingle().Subject;
        item.RemetenteNome.Should().HaveLength(LimitesTexto.Nome);
        item.Assunto.Should().HaveLength(ItemTriagemEmail.TamanhoAssunto);
        item.Texto.Should().HaveLength(LimitesTexto.Descricao);
    }

    [Theory] // D12: o descarte vem antes da triagem; o automático, o laço e o filtro de quem não é conhecido não criam item nem sobem anexo
    [InlineData("automatico", DesfechoEntrada.Automatica)]
    [InlineData("laco", DesfechoEntrada.Laco)]
    [InlineData("filtro", DesfechoEntrada.Filtrada)]
    public async Task ReceberAsync_DescarteDeRemetenteNaoIdentificado_NadaVaiATriagemNemSobeAnexo(string caso, DesfechoEntrada esperado)
    {
        var mensagem = caso switch
        {
            "automatico" => Mensagem() with { Sinais = new SinaisDeAutomatico(AutoSubmitted: "auto-replied") },
            "laco" => Mensagem() with { Remetentes = ["nao-responda@send.acordu.app.br"] },
            _ => Mensagem() with { Filtro = "spam" },
        };

        var desfecho = await Comandos().ReceberAsync(mensagem with { Anexos = [Anexo("foto.png", Png)] }, Destino);

        desfecho.Should().Be(esperado);
        _triagem.Itens.Should().BeEmpty();
        _armazenamento.Enviadas.Should().BeEmpty();
        _repositorio.Itens.Should().ContainSingle().Which.ItemTriagemId.Should().BeNull();
    }

    [Fact] // F15-24/F15-25: o cliente inativo de um contato com o mesmo e-mail não impede o ativo de outro cliente (um só candidato ativo)
    public async Task ReceberAsync_ContatoEmClienteInativoEEmClienteAtivo_AbreNoAtivo()
    {
        ContatoConhecido(clienteAtivo: false);
        var ativo = ContatoConhecido();

        var desfecho = await Comandos().ReceberAsync(DoContato(), Destino);

        desfecho.Should().Be(DesfechoEntrada.Aberta);
        _solicitacoes.Itens.Should().ContainSingle().Which.ClienteId.Should().Be(ativo.ClienteId);
        _triagem.Itens.Should().BeEmpty();
    }

    [Fact] // F15-24 + F15-26: dois clientes e autenticidade falhando é "não confirmado", sem clientes possíveis no item
    public async Task ReceberAsync_ContatoEmDoisClientesSemAutenticidade_NaoConfirmadoSemClientesPossiveis()
    {
        ContatoConhecido();
        ContatoConhecido();

        await Comandos().ReceberAsync(DoContato() with { Autenticidade = "fail" }, Destino);

        var item = _triagem.Itens.Should().ContainSingle().Subject;
        item.Motivo.Should().Be(MotivoTriagem.RemetenteNaoConfirmado);
        item.ClientesPossiveis.Should().BeEmpty();
    }

    /// <summary>Opções com limites pequenos: 2 novos por remetente e hora, 3 por empresa e dia, 2 respostas por solicitação.</summary>
    private static OpcoesEmailEntrada Limites(int remetente = 2, int empresa = 3, int solicitacao = 2) =>
        new(
            "entrada.acordu.app.br",
            dominioDosAvisos: "send.acordu.app.br",
            novasPorRemetentePorHora: remetente,
            porEmpresaPorDia: empresa,
            respostasPorSolicitacaoPorHora: solicitacao);

    /// <summary>Um registro anterior da empresa, <paramref name="minutosAtras"/> antes de agora.</summary>
    private void Anterior(
        ResultadoEntradaEmail resultado, int minutosAtras, string? remetente = null, Guid? solicitacao = null)
    {
        var id = Guid.NewGuid();
        var quando = Falsos.Agora.AddMinutes(-minutosAtras);
        var chave = ChaveDeEntrada.Calcular(id.ToString(), Destino.Endereco, new string('c', 64));
        _repositorio.Adicionar(resultado == ResultadoEntradaEmail.Retido
            ? EmailRecebido.Reter(id, Empresa, chave, remetente, quando, primeiroDaHora: false)
            : EmailRecebido.Registrar(
                id, Empresa, chave, remetente, resultado, quando,
                resultado is ResultadoEntradaEmail.Solicitacao or ResultadoEntradaEmail.Mensagem ? solicitacao ?? Guid.NewGuid() : null,
                itemTriagemId: resultado == ResultadoEntradaEmail.Triagem ? Guid.NewGuid() : null));
    }

    private static string HashDaAna => ChaveDeEntrada.DoRemetente(["ana@cliente.com.br"])!;

    private EmailRecebido Novo => _repositorio.Itens[^1];

    [Fact] // F15-90: o remetente conhecido que já abriu o máximo na hora não abre mais nem vai à triagem
    public async Task ReceberAsync_RemetenteNoLimiteDaHora_RetidoSemAbrirNemTriagemComOAvisoNoSino()
    {
        ContatoConhecido();
        Anterior(ResultadoEntradaEmail.Solicitacao, 10, HashDaAna);
        Anterior(ResultadoEntradaEmail.Solicitacao, 59, HashDaAna);

        var desfecho = await Comandos(opcoes: Limites()).ReceberAsync(DoContato(), Destino);

        desfecho.Should().Be(DesfechoEntrada.RetidaPeloRemetente);
        _solicitacoes.Itens.Should().BeEmpty();
        _interacoes.Itens.Should().BeEmpty();
        _conversas.Itens.Should().BeEmpty();
        _triagem.Itens.Should().BeEmpty();
        _armazenamento.Enviadas.Should().BeEmpty();
        Novo.Resultado.Should().Be(ResultadoEntradaEmail.Retido);
        Novo.RemetenteHash.Should().Be(HashDaAna);
        Novo.Eventos.Should().ContainSingle().Which.Should().Be(new EmailsRetidosPeloLimite(Novo.Id, Empresa, Falsos.Agora));
        _unidade.Gravacoes.Should().Be(1);
    }

    [Fact] // F15-90: a triagem do mesmo remetente também conta, e o desconhecido também é retido
    public async Task ReceberAsync_DesconhecidoComTriagemNoLimite_RetidoSemItem()
    {
        Anterior(ResultadoEntradaEmail.Triagem, 5, HashDaAna);
        Anterior(ResultadoEntradaEmail.Solicitacao, 5, HashDaAna);

        var desfecho = await Comandos(opcoes: Limites()).ReceberAsync(Mensagem() with { Anexos = [Anexo("foto.png", Png, "image/png")] }, Destino);

        desfecho.Should().Be(DesfechoEntrada.RetidaPeloRemetente);
        _triagem.Itens.Should().BeEmpty();
        _armazenamento.Enviadas.Should().BeEmpty("nada sobe ao storage");
        Novo.Resultado.Should().Be(ResultadoEntradaEmail.Retido);
    }

    [Fact] // F15-90: fora da janela, ou de outro remetente, ou descartado e retido não contam
    public async Task ReceberAsync_RemetenteComNovasForaDaHoraOuOutrosRemetentes_Abre()
    {
        ContatoConhecido();
        Anterior(ResultadoEntradaEmail.Solicitacao, 61, HashDaAna);
        Anterior(ResultadoEntradaEmail.Solicitacao, 90, HashDaAna);
        Anterior(ResultadoEntradaEmail.Solicitacao, 5, ChaveDeEntrada.DoRemetente(["bia@cliente.com.br"]));
        Anterior(ResultadoEntradaEmail.Ignorado, 5, HashDaAna);
        Anterior(ResultadoEntradaEmail.Retido, 5, HashDaAna);
        Anterior(ResultadoEntradaEmail.Mensagem, 5, HashDaAna);

        var desfecho = await Comandos(opcoes: Limites(empresa: 300)).ReceberAsync(DoContato(), Destino);

        desfecho.Should().Be(DesfechoEntrada.Aberta);
        _solicitacoes.Itens.Should().ContainSingle();
    }

    [Fact] // F15-90 × F15-33: a continuação da encerrada é um e-mail novo do remetente
    public async Task ReceberAsync_RespostaAEncerradaComRemetenteNoLimite_RetidaSemAbrirOutra()
    {
        var contato = ContatoConhecido();
        var (_, destino) = Respondida(contato, Encerrar("fechada"));
        Anterior(ResultadoEntradaEmail.Solicitacao, 1, HashDaAna);
        Anterior(ResultadoEntradaEmail.Solicitacao, 2, HashDaAna);

        var desfecho = await Comandos(opcoes: Limites()).ReceberAsync(DoContato() with { Texto = "Voltou a falhar." }, destino);

        desfecho.Should().Be(DesfechoEntrada.RetidaPeloRemetente);
        _solicitacoes.Itens.Should().ContainSingle("só a encerrada");
    }

    [Fact] // F15-91: a empresa que já recebeu o máximo no dia retém, antes de identificar e antes da resposta
    public async Task ReceberAsync_EmpresaNoLimiteDoDia_RetidoSemCriarNada()
    {
        var contato = ContatoConhecido();
        var (solicitacao, destino) = Respondida(contato, s => s.Iniciar(Falsos.Agora.AddHours(-1)));
        Anterior(ResultadoEntradaEmail.Solicitacao, 60 * 23, solicitacao: solicitacao.Id);
        Anterior(ResultadoEntradaEmail.Triagem, 120);
        Anterior(ResultadoEntradaEmail.Mensagem, 1, solicitacao: solicitacao.Id);

        var nova = await Comandos(opcoes: Limites()).ReceberAsync(DoContato("nova@mail.exemplo.com"), Destino);
        var resposta = await Comandos(opcoes: Limites()).ReceberAsync(DoContato("resposta@mail.exemplo.com"), destino);

        nova.Should().Be(DesfechoEntrada.RetidaPelaEmpresa);
        resposta.Should().Be(DesfechoEntrada.RetidaPelaEmpresa);
        _solicitacoes.Itens.Should().ContainSingle("só a que já existia");
        _interacoes.Itens.Should().BeEmpty();
        _triagem.Itens.Should().BeEmpty();
        _repositorio.Itens.TakeLast(2).Should().OnlyContain(e => e.Resultado == ResultadoEntradaEmail.Retido);
    }

    [Fact] // F15-91: o que passou de 24 horas, o descartado e o retido não contam no dia da empresa
    public async Task ReceberAsync_EmpresaComRegistrosQueNaoContam_Abre()
    {
        ContatoConhecido();
        Anterior(ResultadoEntradaEmail.Solicitacao, 60 * 24 + 1);
        Anterior(ResultadoEntradaEmail.Ignorado, 1);
        Anterior(ResultadoEntradaEmail.Ignorado, 2);
        Anterior(ResultadoEntradaEmail.Retido, 3);
        Anterior(ResultadoEntradaEmail.Triagem, 4);
        Anterior(ResultadoEntradaEmail.Triagem, 5);

        var desfecho = await Comandos(opcoes: Limites()).ReceberAsync(DoContato(), Destino);

        desfecho.Should().Be(DesfechoEntrada.Aberta);
    }

    [Fact] // D12: o automático, o laço e o filtro vêm antes do limite: o descarte não vira retido
    public async Task ReceberAsync_AutomaticoComEmpresaNoLimite_DescartadoComoAutomatico()
    {
        Anterior(ResultadoEntradaEmail.Triagem, 1);

        var desfecho = await Comandos(opcoes: Limites(empresa: 1))
            .ReceberAsync(Mensagem() with { Sinais = new SinaisDeAutomatico(AutoSubmitted: "auto-replied") }, Destino);

        desfecho.Should().Be(DesfechoEntrada.Automatica);
        Novo.Resultado.Should().Be(ResultadoEntradaEmail.Ignorado);
    }

    [Fact] // F15-92: a solicitação com o máximo de respostas na hora não recebe mais; nada entra, nenhum aviso
    public async Task ReceberAsync_SolicitacaoNoLimiteDeRespostas_RetidaSemMensagemNemNota()
    {
        var contato = ContatoConhecido();
        var (solicitacao, destino) = Respondida(contato, s => s.Iniciar(Falsos.Agora.AddHours(-1)));
        Anterior(ResultadoEntradaEmail.Mensagem, 30, solicitacao: solicitacao.Id);
        Anterior(ResultadoEntradaEmail.Mensagem, 59, solicitacao: solicitacao.Id);
        var mensagem = DoContato() with
        {
            Texto = "Mais uma.",
            Anexos = [Anexo("foto.png", Png, "image/png"), Anexo("programa.exe", "MZ"u8.ToArray())],
        };

        var desfecho = await Comandos(opcoes: Limites()).ReceberAsync(mensagem, destino);

        desfecho.Should().Be(DesfechoEntrada.RetidaPelaSolicitacao);
        _interacoes.Itens.Should().BeEmpty("nem a mensagem, nem a nota dos recusados");
        _armazenamento.Enviadas.Should().BeEmpty();
        Novo.Resultado.Should().Be(ResultadoEntradaEmail.Retido);
        Novo.SolicitacaoId.Should().BeNull();
        Novo.Recusados.Should().BeNull();
        Novo.Eventos.Should().ContainSingle().Which.Should().BeOfType<EmailsRetidosPeloLimite>(
            "o aviso é só o do sino, nunca o dos recusados (F15-34)");
    }

    [Fact] // F15-92: respostas de outra solicitação, ou de mais de uma hora, não contam
    public async Task ReceberAsync_RespostasDeOutraSolicitacaoOuForaDaHora_Entra()
    {
        var contato = ContatoConhecido();
        var (solicitacao, destino) = Respondida(contato, s => s.Iniciar(Falsos.Agora.AddHours(-1)));
        Anterior(ResultadoEntradaEmail.Mensagem, 61, solicitacao: solicitacao.Id);
        Anterior(ResultadoEntradaEmail.Mensagem, 1);
        Anterior(ResultadoEntradaEmail.Mensagem, 2);

        var desfecho = await Comandos(opcoes: Limites(empresa: 300)).ReceberAsync(DoContato() with { Texto = "Mais uma." }, destino);

        desfecho.Should().Be(DesfechoEntrada.Respondida);
    }

    [Fact] // F15-92 × F15-39: quem não é contato do cliente não passa pelo limite da solicitação, e sim pelo do remetente
    public async Task ReceberAsync_RespostaDeQuemNaoEContatoComSolicitacaoNoLimite_VaiATriagem()
    {
        var (solicitacao, destino) = Respondida(new ContatoDeEntrada(Guid.NewGuid(), Guid.NewGuid(), null, true, true));
        Anterior(ResultadoEntradaEmail.Mensagem, 1, solicitacao: solicitacao.Id);
        Anterior(ResultadoEntradaEmail.Mensagem, 2, solicitacao: solicitacao.Id);

        var desfecho = await Comandos(opcoes: Limites(empresa: 300)).ReceberAsync(DoContato() with { Texto = "Sou outro." }, destino);

        desfecho.Should().Be(DesfechoEntrada.Triagem);
    }

    [Fact] // F15-90: no máximo um aviso por hora na empresa, qualquer que seja o limite que reteve
    public async Task ReceberAsync_SegundoRetidoNaHora_SemOutroAviso()
    {
        ContatoConhecido();
        Anterior(ResultadoEntradaEmail.Retido, 0); // 13:00, a hora cheia de agora
        Anterior(ResultadoEntradaEmail.Solicitacao, 1, HashDaAna);

        var desfecho = await Comandos(opcoes: Limites(remetente: 1)).ReceberAsync(DoContato(), Destino);

        desfecho.Should().Be(DesfechoEntrada.RetidaPeloRemetente);
        Novo.Resultado.Should().Be(ResultadoEntradaEmail.Retido);
        Novo.Eventos.Should().BeEmpty("já houve um retido nesta hora cheia");
    }

    [Fact] // F15-90: o retido da hora anterior não segura o aviso desta
    public async Task ReceberAsync_RetidoNaHoraAnterior_AvisaDeNovo()
    {
        ContatoConhecido();
        Anterior(ResultadoEntradaEmail.Retido, 1); // 12:59, a hora cheia anterior (agora é 13:00)
        Anterior(ResultadoEntradaEmail.Solicitacao, 1, HashDaAna);

        await Comandos(opcoes: Limites(remetente: 1)).ReceberAsync(DoContato(), Destino);

        Novo.Eventos.Should().ContainSingle().Which.Should().BeOfType<EmailsRetidosPeloLimite>();
    }

    [Fact] // D6: a repetição do retido continua repetição, sem outro registro
    public async Task ReceberAsync_RetidoEntregueDeNovo_Repetida()
    {
        Anterior(ResultadoEntradaEmail.Triagem, 1);
        await Comandos(opcoes: Limites(empresa: 1)).ReceberAsync(Mensagem(), Destino);

        var desfecho = await Comandos(opcoes: Limites(empresa: 1)).ReceberAsync(Mensagem(), Destino);

        desfecho.Should().Be(DesfechoEntrada.Repetida);
        _repositorio.Itens.Should().HaveCount(2);
    }

    [Fact] // F15-90, borda: um abaixo do máximo ainda abre (o máximo entra; o seguinte é retido)
    public async Task ReceberAsync_RemetenteUmAbaixoDoLimiteDaHora_Abre()
    {
        ContatoConhecido();
        Anterior(ResultadoEntradaEmail.Solicitacao, 10, HashDaAna);

        var desfecho = await Comandos(opcoes: Limites()).ReceberAsync(DoContato(), Destino);

        desfecho.Should().Be(DesfechoEntrada.Aberta);
        Novo.Resultado.Should().Be(ResultadoEntradaEmail.Solicitacao);
        Novo.Eventos.OfType<EmailsRetidosPeloLimite>().Should().BeEmpty("nada retido, nada de aviso no sino");
    }

    [Fact] // F15-91, borda: um abaixo do máximo do dia ainda abre
    public async Task ReceberAsync_EmpresaUmAbaixoDoLimiteDoDia_Abre()
    {
        ContatoConhecido();
        Anterior(ResultadoEntradaEmail.Triagem, 10);
        Anterior(ResultadoEntradaEmail.Mensagem, 20);

        var desfecho = await Comandos(opcoes: Limites()).ReceberAsync(DoContato(), Destino);

        desfecho.Should().Be(DesfechoEntrada.Aberta);
    }

    [Fact] // F15-92, borda: um abaixo do máximo da hora ainda entra
    public async Task ReceberAsync_SolicitacaoUmAbaixoDoLimiteDeRespostas_Entra()
    {
        var contato = ContatoConhecido();
        var (solicitacao, destino) = Respondida(contato, s => s.Iniciar(Falsos.Agora.AddHours(-1)));
        Anterior(ResultadoEntradaEmail.Mensagem, 30, solicitacao: solicitacao.Id);

        var desfecho = await Comandos(opcoes: Limites(empresa: 300)).ReceberAsync(DoContato() with { Texto = "Mais uma." }, destino);

        desfecho.Should().Be(DesfechoEntrada.Respondida);
        _interacoes.Itens.Should().ContainSingle();
    }

    [Fact] // F15-90, borda: sem um endereço só no From não há remetente a contar; vale o limite da empresa
    public async Task ReceberAsync_SemRemetenteIdentificavelComNovasDeOutrosNaHora_NaoEhRetidoPeloRemetente()
    {
        Anterior(ResultadoEntradaEmail.Triagem, 5);
        Anterior(ResultadoEntradaEmail.Triagem, 6);

        var desfecho = await Comandos(opcoes: Limites(remetente: 1, empresa: 300))
            .ReceberAsync(DoContato() with { Remetentes = ["ana@cliente.com.br", "bia@cliente.com.br"] }, Destino);

        desfecho.Should().Be(DesfechoEntrada.Triagem);
        Novo.Resultado.Should().Be(ResultadoEntradaEmail.Triagem);
    }

    [Fact] // F15-91 × F15-90: o limite da empresa vale também sem remetente identificável
    public async Task ReceberAsync_SemRemetenteIdentificavelComEmpresaNoLimite_RetidaPelaEmpresa()
    {
        Anterior(ResultadoEntradaEmail.Triagem, 5);
        Anterior(ResultadoEntradaEmail.Triagem, 6);
        Anterior(ResultadoEntradaEmail.Triagem, 7);

        var desfecho = await Comandos(opcoes: Limites()).ReceberAsync(Mensagem() with { Remetentes = [] }, Destino);

        desfecho.Should().Be(DesfechoEntrada.RetidaPelaEmpresa);
        Novo.Resultado.Should().Be(ResultadoEntradaEmail.Retido);
        Novo.RemetenteHash.Should().BeNull();
    }

    [Fact] // F15-90/F15-91, D6: o retido grava só o registro, sem conteúdo, solicitação, item, recusados nem anexo no storage
    public async Task ReceberAsync_Retido_RegistroSemConteudoNemSolicitacaoNemItem()
    {
        ContatoConhecido();
        Anterior(ResultadoEntradaEmail.Solicitacao, 1, HashDaAna);

        await Comandos(opcoes: Limites(remetente: 1)).ReceberAsync(
            DoContato() with { Anexos = [Anexo("foto.png", Png, "image/png")] }, Destino);

        Novo.Resultado.Should().Be(ResultadoEntradaEmail.Retido);
        Novo.SolicitacaoId.Should().BeNull();
        Novo.ItemTriagemId.Should().BeNull();
        Novo.Recusados.Should().BeNull();
        _armazenamento.Enviadas.Should().BeEmpty();
        _interacoes.Itens.Should().BeEmpty();
    }

    /// <summary>Storage cujo terceiro envio falha; guarda o que ficou (enviado e não removido).</summary>
    private sealed class ArmazenamentoQueFalhaNoTerceiro : IArmazenamentoArquivos
    {
        private readonly HashSet<string> _objetos = [];
        private int _envios;

        public IReadOnlyCollection<string> Ficaram => _objetos;

        public Task EnviarAsync(string chave, Stream conteudo, long tamanhoBytes, string tipoConteudo, CancellationToken cancellationToken = default)
        {
            if (++_envios == 3)
                throw new IOException("storage fora do ar");
            _objetos.Add(chave);
            return Task.CompletedTask;
        }

        public Task CopiarAsync(string origem, string destino, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task RemoverAsync(string chave, CancellationToken cancellationToken = default)
        {
            _objetos.Remove(chave);
            return Task.CompletedTask;
        }

        public Uri UrlDeDownload(string chave, string nomeArquivo, string tipoConteudo, TimeSpan validade) => new("https://exemplo.invalid/");
    }

    /// <summary>Contexto sem empresa (escopo que ninguém definiu).</summary>
    private sealed class SemTenant : ITenantContext
    {
        public Guid? TenantId => null;

        public bool EhCliente => false;

        public Guid? ClienteId => null;

        public Guid? UsuarioId => null;

        public string? Papel => null;

        public IReadOnlySet<string> Permissoes { get; } = new HashSet<string>();

        public EscopoPortal? EscopoPortal => null;

        public Guid? AcessoPortalId => null;

        public Guid? SolicitacaoPermitida => null;
    }

    /// <summary>As conversas do repositório em memória, procuradas pelo token como a consulta da Infrastructure.</summary>
    private sealed class ConversasEmMemoria(Repositorio<ConversaPorEmail> conversas) : IConversasPorEmail
    {
        public Task<ConversaPorEmail?> DaSolicitacaoAsync(Guid solicitacaoId, CancellationToken cancellationToken = default) =>
            Task.FromResult(conversas.Itens.Find(c => c.SolicitacaoId == solicitacaoId));

        public Task<ConversaPorEmail?> PorTokenAsync(string token, CancellationToken cancellationToken = default) =>
            Task.FromResult(conversas.Itens.Find(c => c.Token == token));
    }

    /// <summary>Os contatos por e-mail (já normalizado), como a consulta da Infrastructure devolve.</summary>
    private sealed class ContatosEmMemoria : IContatosDeEntrada
    {
        private readonly List<(string Email, ContatoDeEntrada Contato)> _contatos = [];

        public void Adicionar(string email, ContatoDeEntrada contato) => _contatos.Add((email, contato));

        public Task<IReadOnlyList<ContatoDeEntrada>> PorEmailAsync(string email, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ContatoDeEntrada>>([.. _contatos.Where(c => c.Email == email).Select(c => c.Contato)]);
    }

    private sealed class Protocolo(Func<int> proximo) : IGeradorProtocolo
    {
        public Task<int> ProximoNumeroSolicitacaoAsync(CancellationToken cancellationToken = default) => Task.FromResult(proximo());
    }

    /// <summary>Nenhum contrato vigente: a solicitação sai sem SLA, como no portal.</summary>
    private sealed class SemContratos : IConsultasContrato
    {
        public Task<IReadOnlyList<Guid>> VigentesDoClienteAsync(Guid clienteId, DateOnly hoje, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Guid>>([]);

        public Task<ConsumoContratoDto?> ConsumoAsync(
            Guid contratoId, MesReferencia periodo, DateOnly hoje, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<SomasEvolucaoConsumo?> SomasEvolucaoAsync(
            Guid contratoId, MesReferencia ultimoMes, DateOnly hoje, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ResultadoPaginado<ContratoResumoDto>> ListarAsync(
            Guid? clienteId, StatusContrato? status, string? ordem, Paginacao paginacao, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ContratoDto?> DetalharAsync(Guid id, DateOnly hoje, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> ExisteAtivoSobrepostoAsync(
            Guid clienteId, TipoContrato tipo, Periodo vigencia, Guid? ignorar, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<ContratoDoTipo>> DoTipoNaDataAsync(
            Guid clienteId, TipoContrato tipo, DateOnly data, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    /// <summary>A consulta "já existe" sobre os itens do repositório em memória.</summary>
    private sealed class RegistrosEmMemoria(Repositorio<EmailRecebido> repositorio) : IEmailsRecebidos
    {
        public Task<bool> ExisteAsync(string chaveEntrada, CancellationToken cancellationToken = default) =>
            Task.FromResult(repositorio.Itens.Exists(e => e.ChaveEntrada == chaveEntrada));

        public Task<AnexosRecusados?> RecusadosDaAberturaAsync(Guid solicitacaoId, CancellationToken cancellationToken = default) =>
            Task.FromResult(repositorio.Itens.Find(e => e.SolicitacaoId == solicitacaoId)?.Recusados);

        public Task<AnexosRecusados?> RecusadosAsync(Guid emailRecebidoId, CancellationToken cancellationToken = default) =>
            Task.FromResult(repositorio.Itens.Find(e => e.Id == emailRecebidoId)?.Recusados);
    }

    /// <summary>As contagens dos limites sobre os itens do repositório em memória, com as regras da Infrastructure.</summary>
    internal sealed class ContagensEmMemoria(Repositorio<EmailRecebido> repositorio) : IContagensDeEntrada
    {
        public Task<int> DaEmpresaAsync(DateTimeOffset desde, CancellationToken cancellationToken = default) =>
            Task.FromResult(repositorio.Itens.Count(e => e.RecebidoEm >= desde && LimitesDeEntrada.ContamNaEmpresa.Contains(e.Resultado)));

        public Task<int> DoRemetenteAsync(string remetenteHash, DateTimeOffset desde, CancellationToken cancellationToken = default) =>
            Task.FromResult(repositorio.Itens.Count(e =>
                e.RemetenteHash == remetenteHash && e.RecebidoEm >= desde && LimitesDeEntrada.ContamNoRemetente.Contains(e.Resultado)));

        public Task<int> DaSolicitacaoAsync(Guid solicitacaoId, DateTimeOffset desde, CancellationToken cancellationToken = default) =>
            Task.FromResult(repositorio.Itens.Count(e =>
                e.SolicitacaoId == solicitacaoId && e.Resultado == ResultadoEntradaEmail.Mensagem && e.RecebidoEm >= desde));

        public Task<bool> HouveRetidoAsync(DateTimeOffset desde, CancellationToken cancellationToken = default) =>
            Task.FromResult(repositorio.Itens.Exists(e => e.Resultado == ResultadoEntradaEmail.Retido && e.RecebidoEm >= desde));
    }

    /// <summary>A gravação que falha, como a corrida de duas entregas iguais no índice do registro.</summary>
    private sealed class UnidadeQueFalha : IUnitOfWork
    {
        public Task SalvarAsync(CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("índice único");
    }
}
