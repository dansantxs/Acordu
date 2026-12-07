using Acordu.Application.Abstractions;
using Acordu.Application.Anexos;
using Acordu.Application.Solicitacoes;
using Acordu.Domain.Common;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.EntradaEmail;

/// <summary>
/// O e-mail aceito para uma empresa (RF-SOL-11; design do F15, D6), no escopo com o tenant dela fixado (ADR 0016, item 3):
/// as guardas de isolamento e de só leitura valem como em qualquer gravação. Grava o registro de entrada na mesma
/// transação do efeito; a repetição da mesma entrega não grava de novo (F15-97). Antes da identificação, o automático, o
/// laço e o filtro do provedor são descartados (<see cref="DescarteDeEntrada"/>; D11, D12): ficam só no registro, como
/// <see cref="ResultadoEntradaEmail.Ignorado"/>, e nada é criado nem respondido (F15-85, F15-87, F15-88).
/// <para>
/// O e-mail novo (ao endereço da empresa, sem token) de remetente conhecido (<see cref="IdentificacaoDoRemetente"/>) abre
/// a solicitação (F15-10 a F15-13, F15-27): origem EMAIL, o cliente e o contato do remetente, prioridade MÉDIA, sem
/// responsável, com o contrato como no portal (<see cref="AberturaPeloContato"/>), e a <see cref="ConversaPorEmail"/> com o
/// <c>Message-ID</c> e o assunto do e-mail, para os avisos seguirem no fio dele (D4, D9). Os anexos passam pela política um
/// por um (<see cref="AnexosDaEntrada"/>; D14): os válidos viram a primeira mensagem EXTERNA do contato, no canal E-mail
/// (F15-14), e os recusados, uma nota do sistema (D15) e a lista guardada no registro, que o aviso de recebida lê (F15-15).
/// Os avisos saem pelos manipuladores de sempre, depois do commit (F15-16 a F15-18).
/// </para>
/// <para>
/// O remetente não identificado vai à triagem da empresa (D10; F15-20, F15-24 a F15-26, F15-70): um
/// <see cref="ItemTriagemEmail"/> com o remetente, o assunto, o texto, o motivo (<see cref="IdentificacaoDoRemetente.Classificar"/>)
/// e os anexos pela mesma política, os válidos no storage na chave da triagem; nada é respondido nem avisado.
/// </para>
/// <para>
/// A resposta ao endereço da conversa (D3; F15-30 a F15-32, F15-45) é da solicitação do token, procurado só dentro da
/// empresa do código; o token que não é de conversa nenhuma da empresa (adulterado, de outra empresa, expurgado) não
/// conta: o e-mail segue como e-mail novo (F15-40), e o "#N" do assunto nunca conta (F15-37). Na resposta, só o texto
/// novo, sem a citação (<see cref="CitacaoDaResposta"/>; D13, F15-35, F15-46). Quem responde precisa ser contato ativo do
/// cliente da solicitação, com a autenticidade confirmada (o da solicitação ou um colega, F15-38); senão, o e-mail vai à
/// triagem com a solicitação respondida (F15-39). A resposta só com a citação não cria nada (F15-36). À solicitação
/// FECHADA ou CANCELADA, abre-se outra do mesmo cliente, de quem respondeu, com o título "Continuação: " e o da anterior e
/// "em continuação" à anterior na descrição (F15-33). Às
/// demais, a resposta entra como pelo portal (<see cref="RespostaPeloContato"/>): mensagem EXTERNA de quem respondeu, no
/// canal E-mail, com os anexos válidos; os recusados viram a nota do sistema e o aviso a quem respondeu (F15-34).
/// </para>
/// <para>
/// Os limites de entrada (<see cref="LimitesDeEntrada"/>; D12, F15-90 a F15-92): o da empresa logo depois dos descartes, o
/// do remetente antes de abrir ou de ir à triagem e o da solicitação antes de a resposta entrar. O excedente fica só no
/// registro, como <see cref="ResultadoEntradaEmail.Retido"/>: nada é criado nem respondido, e o primeiro retido da hora na
/// empresa avisa no sino quem tem <c>solicitacao.criar</c> (<see cref="EmailRecebido.Reter"/>).
/// </para>
/// </summary>
public sealed class ComandosEntradaEmail
{
    private readonly ITenantContext _contexto;
    private readonly IEmailsRecebidos _registros;
    private readonly IRepositorio<EmailRecebido> _repositorio;
    private readonly IContatosDeEntrada _contatos;
    private readonly AberturaPeloContato _abertura;
    private readonly RecebimentoAnexos _anexos;
    private readonly IRepositorio<Interacao> _interacoes;
    private readonly IRepositorio<ConversaPorEmail> _conversas;
    private readonly IRepositorio<ItemTriagemEmail> _triagem;
    private readonly IUnitOfWork _unidade;
    private readonly TimeProvider _relogio;
    private readonly OpcoesEmailEntrada _opcoes;
    private readonly IConversasPorEmail _conversasDoDestino;
    private readonly IRepositorio<Solicitacao> _solicitacoes;
    private readonly RespostaPeloContato _resposta;
    private readonly IContagensDeEntrada _contagens;

    public ComandosEntradaEmail(
        ITenantContext contexto,
        IEmailsRecebidos registros,
        IRepositorio<EmailRecebido> repositorio,
        IContatosDeEntrada contatos,
        AberturaPeloContato abertura,
        RecebimentoAnexos anexos,
        IRepositorio<Interacao> interacoes,
        IRepositorio<ConversaPorEmail> conversas,
        IRepositorio<ItemTriagemEmail> triagem,
        IUnitOfWork unidade,
        TimeProvider relogio,
        OpcoesEmailEntrada opcoes,
        IConversasPorEmail conversasDoDestino,
        IRepositorio<Solicitacao> solicitacoes,
        RespostaPeloContato resposta,
        IContagensDeEntrada contagens)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(registros);
        ArgumentNullException.ThrowIfNull(repositorio);
        ArgumentNullException.ThrowIfNull(contatos);
        ArgumentNullException.ThrowIfNull(abertura);
        ArgumentNullException.ThrowIfNull(anexos);
        ArgumentNullException.ThrowIfNull(interacoes);
        ArgumentNullException.ThrowIfNull(conversas);
        ArgumentNullException.ThrowIfNull(triagem);
        ArgumentNullException.ThrowIfNull(unidade);
        ArgumentNullException.ThrowIfNull(relogio);
        ArgumentNullException.ThrowIfNull(opcoes);
        ArgumentNullException.ThrowIfNull(conversasDoDestino);
        ArgumentNullException.ThrowIfNull(solicitacoes);
        ArgumentNullException.ThrowIfNull(resposta);
        ArgumentNullException.ThrowIfNull(contagens);
        _contexto = contexto;
        _registros = registros;
        _repositorio = repositorio;
        _contatos = contatos;
        _abertura = abertura;
        _anexos = anexos;
        _interacoes = interacoes;
        _conversas = conversas;
        _triagem = triagem;
        _unidade = unidade;
        _relogio = relogio;
        _opcoes = opcoes;
        _conversasDoDestino = conversasDoDestino;
        _solicitacoes = solicitacoes;
        _resposta = resposta;
        _contagens = contagens;
    }

    /// <summary>
    /// Trata o e-mail que chegou a <paramref name="destino"/> na empresa do contexto. A corrida de duas entregas iguais
    /// esbarra no índice único da chave (nada da segunda fica, nem a solicitação), e quem chama trata como repetição.
    /// </summary>
    public async Task<DesfechoEntrada> ReceberAsync(
        MensagemDeEntrada mensagem, DestinoDeEntrada destino, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mensagem);
        ArgumentNullException.ThrowIfNull(destino);
        var tenantId = _contexto.TenantId
            ?? throw new InvalidOperationException("A entrada por e-mail roda no escopo da empresa do destino.");

        var chave = ChaveDeEntrada.Calcular(mensagem.MessageId, destino.Endereco, mensagem.HashDoConteudo);
        if (await _registros.ExisteAsync(chave, cancellationToken))
            return DesfechoEntrada.Repetida;

        // Automático, laço e filtro (D12: depois da empresa, antes do limite e da identificação): descarte registrado.
        if (DescarteDeEntrada.Avaliar(mensagem, _opcoes) is { } descarte)
            return await GravarAsync(Registro(tenantId, chave, mensagem, ResultadoEntradaEmail.Ignorado), descarte, cancellationToken);

        // O limite da empresa (D12: depois dos descartes, antes da identificação e de tudo o mais; F15-91).
        if (LimitesDeEntrada.Atingido(
                await _contagens.DaEmpresaAsync(_relogio.GetUtcNow() - LimitesDeEntrada.Dia, cancellationToken), _opcoes.PorEmpresaPorDia))
        {
            return await ReterAsync(tenantId, chave, mensagem, DesfechoEntrada.RetidaPelaEmpresa, cancellationToken);
        }

        // A resposta ao endereço da conversa (D3): o token só vale dentro da empresa do código. Sem conversa (adulterado, de
        // outra empresa, de solicitação que não existe mais), o e-mail segue como e-mail novo ou vai à triagem (F15-40).
        if (await SolicitacaoDoDestinoAsync(destino, cancellationToken) is { } respondida)
            return await ResponderAsync(tenantId, chave, mensagem, respondida, cancellationToken);

        var identificacao = await IdentificarAsync(mensagem, cancellationToken);
        var descricao = ConteudoDaAbertura.Descricao(mensagem.Texto);
        if (identificacao.Contato is not { } contato)
            return await TriarAsync(tenantId, chave, mensagem, identificacao, descricao, null, cancellationToken);

        return await AbrirAsync(
            tenantId, chave, mensagem, contato, ConteudoDaAbertura.Titulo(mensagem.Assunto), descricao,
            AnexosDaEntrada.Separar(mensagem.Anexos, RecebimentoAnexos.Politica),
            cancellationToken);
    }

    /// <summary>
    /// A solicitação da conversa do token do destino, procurado só na empresa do contexto (D3); nula sem token, com um token
    /// fora do formato (sem ir ao banco) ou sem conversa com ele (F15-40).
    /// </summary>
    private async Task<Solicitacao?> SolicitacaoDoDestinoAsync(DestinoDeEntrada destino, CancellationToken cancellationToken)
    {
        if (destino.Token is not { } token || !ConversaPorEmail.TokenValido(token))
            return null;
        return await _conversasDoDestino.PorTokenAsync(token, cancellationToken) is { } conversa
            ? await _solicitacoes.ObterPorIdAsync(conversa.SolicitacaoId, cancellationToken)
            : null;
    }

    /// <summary>
    /// A resposta ao endereço da conversa da <paramref name="solicitacao"/>, nesta ordem:
    /// <list type="number">
    /// <item>quem responde não é contato ativo do cliente dela, ou não confirmou a autenticidade: triagem, com a solicitação
    /// respondida (F15-39, F15-26);</item>
    /// <item>sem texto novo (só a citação, D13) nem anexo: nada é criado, só o registro (F15-36);</item>
    /// <item>solicitação FECHADA ou CANCELADA: nada entra nela, e abre-se outra do mesmo cliente com quem respondeu como
    /// contato e o título "Continuação: " e o da anterior (F15-33);</item>
    /// <item>senão, a mensagem EXTERNA de quem respondeu (o contato da solicitação ou o colega, F15-38), no canal E-mail,
    /// como pelo portal (RF-POR-05, RF-SOL-13; F15-30 a F15-32), com os anexos válidos na chave da solicitação (subidos antes
    /// do commit, tirados de novo se a gravação falhar, inclusive na corrida de duas entregas iguais, F15-23); os recusados
    /// viram a nota do sistema e vão ao registro, que avisa quem respondeu (F15-34). Os avisos ao contato da solicitação
    /// seguem só para ele (a mensagem de um contato nunca gera aviso a contato, F15-56).</item>
    /// </list>
    /// </summary>
    private async Task<DesfechoEntrada> ResponderAsync(
        Guid tenantId, string chave, MensagemDeEntrada mensagem, Solicitacao solicitacao, CancellationToken cancellationToken)
    {
        var texto = ConteudoDaAbertura.TextoDaResposta(mensagem.TextoSemCitacaoHtml ?? mensagem.Texto);
        var identificacao = await IdentificarNaRespostaAsync(mensagem, solicitacao, cancellationToken);
        if (identificacao.Contato is not { } contato)
            return await TriarAsync(tenantId, chave, mensagem, identificacao, texto, solicitacao.Id, cancellationToken);

        var separacao = AnexosDaEntrada.Separar(mensagem.Anexos, RecebimentoAnexos.Politica);
        if (texto is null && separacao.Validos.Count == 0 && separacao.Recusados is null)
        {
            return await GravarAsync(
                Registro(tenantId, chave, mensagem, ResultadoEntradaEmail.Ignorado), DesfechoEntrada.RespostaVazia,
                cancellationToken);
        }

        if (solicitacao.EstaFinalizada)
        {
            return await AbrirAsync(
                tenantId, chave, mensagem, contato, ConteudoDaAbertura.TituloEmContinuacao(solicitacao.Titulo),
                ConteudoDaAbertura.DescricaoEmContinuacao(solicitacao.Numero, texto), separacao, cancellationToken);
        }

        // O limite da solicitação (F15-92): a resposta além do máximo da hora não entra, e nenhum aviso sai.
        if (LimitesDeEntrada.Atingido(
                await _contagens.DaSolicitacaoAsync(solicitacao.Id, _relogio.GetUtcNow() - LimitesDeEntrada.Hora, cancellationToken),
                _opcoes.RespostasPorSolicitacaoPorHora))
        {
            return await ReterAsync(tenantId, chave, mensagem, DesfechoEntrada.RetidaPelaSolicitacao, cancellationToken);
        }

        var enviados = await _anexos.EnviarAsync(tenantId, solicitacao.Id, separacao.Validos, cancellationToken);
        try
        {
            // Só os recusados, sem texto nem válido: nenhuma mensagem do contato, só a nota (como na abertura, F15-15).
            if (texto is not null || enviados.Count > 0)
            {
                // Como na sessão de link: sem conta do portal, o autor é o próprio contato (design §1.2).
                _resposta.Responder(solicitacao, contato.UsuarioId ?? contato.ContatoId, texto, CanalMensagem.Email, enviados);
            }

            if (separacao.Recusados is { } recusados)
                AnotarRecusados(tenantId, solicitacao.ClienteId, solicitacao.Id, recusados);
            return await GravarAsync(
                EmailRecebido.RegistrarResposta(
                    Guid.CreateVersion7(), tenantId, chave, ChaveDeEntrada.DoRemetente(mensagem.Remetentes),
                    _relogio.GetUtcNow(), solicitacao.Id, contato.ContatoId, separacao.Recusados),
                DesfechoEntrada.Respondida,
                cancellationToken);
        }
        catch
        {
            await _anexos.DescartarAsync(enviados);
            throw;
        }
    }

    /// <summary>
    /// Quem responde à conversa da <paramref name="solicitacao"/>: um endereço só no <c>From</c>, de um contato ativo do
    /// cliente dela (ativo), com a autenticidade confirmada (D11); senão, o motivo da triagem
    /// (<see cref="IdentificacaoDoRemetente.DaSolicitacao"/>). O <c>From</c> sem um endereço só não é de contato nenhum.
    /// </summary>
    private async Task<Identificacao> IdentificarNaRespostaAsync(
        MensagemDeEntrada mensagem, Solicitacao solicitacao, CancellationToken cancellationToken)
    {
        if (IdentificacaoDoRemetente.EmailDoRemetente(mensagem.Remetentes) is not { } email)
            return Identificacao.NaTriagem(MotivoTriagem.NaoContatoDaSolicitacao);
        return IdentificacaoDoRemetente.DaSolicitacao(
            IdentificacaoDoRemetente.AutenticidadeOk(mensagem.Autenticidade),
            await _contatos.PorEmailAsync(email, cancellationToken),
            solicitacao.ClienteId);
    }

    /// <summary>
    /// O contato do remetente conhecido: um endereço só no <c>From</c>, autenticidade confirmada (D11; o redirecionamento
    /// da caixa do prestador mantém o remetente original e passa pelo DKIM dele, F15-27) e exatamente um contato ativo de
    /// cliente ativo com aquele e-mail na empresa; senão, o motivo da triagem (D10). O envelope não conta: serve só para o
    /// automático. Os contatos são procurados mesmo com a autenticidade falhando, para o motivo dizer se o remetente
    /// declarado é de um contato (F15-26).
    /// </summary>
    private async Task<Identificacao> IdentificarAsync(MensagemDeEntrada mensagem, CancellationToken cancellationToken)
    {
        if (IdentificacaoDoRemetente.EmailDoRemetente(mensagem.Remetentes) is not { } email)
            return Identificacao.NaTriagem(MotivoTriagem.Desconhecido);

        return IdentificacaoDoRemetente.Classificar(
            IdentificacaoDoRemetente.AutenticidadeOk(mensagem.Autenticidade),
            await _contatos.PorEmailAsync(email, cancellationToken));
    }

    /// <summary>
    /// O e-mail de remetente não identificado na triagem (D10; F15-70): o item com o remetente, o assunto, o
    /// <paramref name="texto"/> (o do e-mail novo como na abertura, F15-13; o da resposta sem a citação, D13), o motivo, a
    /// solicitação respondida (F15-39) e os anexos pela mesma política um por um (D14), os válidos subindo ao storage na
    /// chave da triagem antes do commit e saindo de novo se a gravação falhar (inclusive a corrida de duas entregas iguais,
    /// F15-103). Nada é respondido ao remetente nem avisado (sem <i>backscatter</i>; ADR 0016, item 4): o item não registra
    /// evento.
    /// </summary>
    private async Task<DesfechoEntrada> TriarAsync(
        Guid tenantId,
        string chave,
        MensagemDeEntrada mensagem,
        Identificacao identificacao,
        string? texto,
        Guid? solicitacaoRespondidaId,
        CancellationToken cancellationToken)
    {
        if (await RemetenteNoLimiteAsync(mensagem, cancellationToken))
            return await ReterAsync(tenantId, chave, mensagem, DesfechoEntrada.RetidaPeloRemetente, cancellationToken);

        var itemId = Guid.CreateVersion7();
        var separacao = AnexosDaEntrada.Separar(mensagem.Anexos, RecebimentoAnexos.Politica);
        var enviados = await _anexos.EnviarParaTriagemAsync(tenantId, itemId, separacao.Validos, cancellationToken);
        try
        {
            _triagem.Adicionar(ItemTriagemEmail.Receber(
                itemId,
                tenantId,
                IdentificacaoDoRemetente.EmailDoRemetente(mensagem.Remetentes),
                ConteudoDaAbertura.NomeDoRemetente(mensagem.NomeDoRemetente),
                ConteudoDaAbertura.AssuntoOriginal(mensagem.Assunto),
                texto,
                identificacao.Motivo ?? MotivoTriagem.Desconhecido,
                identificacao.ClientesPossiveis,
                enviados,
                separacao.Recusados,
                RecebimentoAnexos.Politica,
                _relogio.GetUtcNow(),
                solicitacaoRespondidaId));
            return await GravarAsync(
                Registro(tenantId, chave, mensagem, ResultadoEntradaEmail.Triagem, itemTriagemId: itemId), DesfechoEntrada.Triagem,
                cancellationToken);
        }
        catch
        {
            await _anexos.DescartarAsync(enviados);
            throw;
        }
    }

    /// <summary>
    /// A solicitação aberta pelo <paramref name="contato"/> (F15-10; e a continuação da encerrada, F15-33), com o
    /// <paramref name="titulo"/> e a <paramref name="descricao"/> já prontos: os anexos válidos sobem ao storage antes do commit, com a chave da
    /// solicitação, como no portal, e saem de novo se a gravação falhar (inclusive a corrida de duas entregas iguais no
    /// índice do registro).
    /// </summary>
    private async Task<DesfechoEntrada> AbrirAsync(
        Guid tenantId,
        string chave,
        MensagemDeEntrada mensagem,
        ContatoDeEntrada contato,
        string titulo,
        string? descricao,
        SeparacaoDosAnexos separacao,
        CancellationToken cancellationToken)
    {
        if (await RemetenteNoLimiteAsync(mensagem, cancellationToken))
            return await ReterAsync(tenantId, chave, mensagem, DesfechoEntrada.RetidaPeloRemetente, cancellationToken);

        var solicitacaoId = Guid.CreateVersion7();
        var enviados = await _anexos.EnviarAsync(tenantId, solicitacaoId, separacao.Validos, cancellationToken);
        try
        {
            await AbrirSolicitacaoAsync(
                tenantId, solicitacaoId, mensagem, contato, titulo, descricao, enviados, separacao.Recusados, cancellationToken);
            return await GravarAsync(
                Registro(tenantId, chave, mensagem, ResultadoEntradaEmail.Solicitacao, solicitacaoId, separacao.Recusados),
                DesfechoEntrada.Aberta,
                cancellationToken);
        }
        catch
        {
            await _anexos.DescartarAsync(enviados);
            throw;
        }
    }

    private async Task AbrirSolicitacaoAsync(
        Guid tenantId,
        Guid solicitacaoId,
        MensagemDeEntrada mensagem,
        ContatoDeEntrada contato,
        string titulo,
        string? descricao,
        IReadOnlyList<NovoAnexo> anexos,
        AnexosRecusados? recusados,
        CancellationToken cancellationToken)
    {
        var solicitacao = await _abertura.AbrirAsync(
            new AberturaDoContato(
                solicitacaoId,
                tenantId,
                contato.ClienteId,
                contato.ContatoId,
                // Como na sessão de link: sem conta do portal, o autor é o próprio contato (design §1.2).
                contato.UsuarioId ?? contato.ContatoId,
                titulo,
                descricao,
                Prioridade.Media,
                OrigemSolicitacao.Email,
                CanalMensagem.Email,
                anexos),
            cancellationToken);
        var agora = _relogio.GetUtcNow();

        // Os recusados, para a equipe (D15): nota INTERNA do autor do sistema, no canal da entrada; nunca no portal nem em
        // aviso (F15-98). O contato fica sabendo pelo aviso de recebida, que lê a lista do registro (F15-15).
        if (recusados is not null)
            AnotarRecusados(tenantId, contato.ClienteId, solicitacao.Id, recusados);

        // O fio dos avisos (D4): o Message-ID e o assunto do e-mail que abriu. Sem Message-ID (ou com um maior que uma linha
        // de cabeçalho), não há a que responder: a conversa nasce sem o fio, e os avisos saem com os assuntos de sempre.
        _conversas.Adicionar(mensagem.MessageId is { Length: <= ConversaPorEmail.TamanhoCabecalho } messageId
            ? ConversaPorEmail.DaAberturaPorEmail(
                Guid.CreateVersion7(), tenantId, contato.ClienteId, solicitacao.Id, messageId,
                ConteudoDaAbertura.AssuntoOriginal(mensagem.Assunto), agora)
            : ConversaPorEmail.Criar(Guid.CreateVersion7(), tenantId, contato.ClienteId, solicitacao.Id, agora));
    }

    /// <summary>
    /// A nota do sistema com os anexos recusados de um e-mail (D15; F15-15, F15-34): INTERNA, do autor do sistema, no canal
    /// da entrada; nunca no portal nem em aviso (F15-98).
    /// </summary>
    private void AnotarRecusados(Guid tenantId, Guid clienteId, Guid solicitacaoId, AnexosRecusados recusados) =>
        _interacoes.Adicionar(Interacao.RegistrarNotaDoSistema(
            Guid.CreateVersion7(), tenantId, clienteId, solicitacaoId, AutoresDoSistema.EntradaEmail,
            AnexosDaEntrada.TextoDaNota(recusados, RecebimentoAnexos.Politica), CanalMensagem.Email, _relogio.GetUtcNow()));

    /// <summary>
    /// O remetente (pelo hash do <c>From</c>) já mandou, na última hora, o máximo de e-mails novos à empresa (F15-90). Sem
    /// um endereço só no <c>From</c> não há remetente a contar: vale só o limite da empresa.
    /// </summary>
    private async Task<bool> RemetenteNoLimiteAsync(MensagemDeEntrada mensagem, CancellationToken cancellationToken) =>
        ChaveDeEntrada.DoRemetente(mensagem.Remetentes) is { } remetente
        && LimitesDeEntrada.Atingido(
            await _contagens.DoRemetenteAsync(remetente, _relogio.GetUtcNow() - LimitesDeEntrada.Hora, cancellationToken),
            _opcoes.NovasPorRemetentePorHora);

    /// <summary>
    /// O e-mail retido por um limite (D12; F15-90 a F15-92): só o registro RETIDO, nada criado nem respondido. O primeiro
    /// retido da hora cheia na empresa leva o aviso no sino (<see cref="EmailRecebido.Reter"/>); a chave do sino por hora
    /// segura a corrida de dois primeiros.
    /// </summary>
    private async Task<DesfechoEntrada> ReterAsync(
        Guid tenantId, string chave, MensagemDeEntrada mensagem, DesfechoEntrada desfecho, CancellationToken cancellationToken)
    {
        var agora = _relogio.GetUtcNow();
        var primeiroDaHora = !await _contagens.HouveRetidoAsync(LimitesDeEntrada.InicioDaHora(agora), cancellationToken);
        return await GravarAsync(
            EmailRecebido.Reter(
                Guid.CreateVersion7(), tenantId, chave, ChaveDeEntrada.DoRemetente(mensagem.Remetentes), agora, primeiroDaHora),
            desfecho,
            cancellationToken);
    }

    private EmailRecebido Registro(
        Guid tenantId,
        string chave,
        MensagemDeEntrada mensagem,
        ResultadoEntradaEmail resultado,
        Guid? solicitacaoId = null,
        AnexosRecusados? recusados = null,
        Guid? itemTriagemId = null) =>
        EmailRecebido.Registrar(
            Guid.CreateVersion7(),
            tenantId,
            chave,
            ChaveDeEntrada.DoRemetente(mensagem.Remetentes),
            resultado,
            _relogio.GetUtcNow(),
            solicitacaoId,
            recusados,
            itemTriagemId);

    private async Task<DesfechoEntrada> GravarAsync(
        EmailRecebido registro, DesfechoEntrada desfecho, CancellationToken cancellationToken)
    {
        _repositorio.Adicionar(registro);
        await _unidade.SalvarAsync(cancellationToken);
        return desfecho;
    }
}
