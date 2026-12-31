using Acordu.Application.Abstractions;
using Acordu.Application.Anexos;
using Acordu.Application.Common;
using Acordu.Application.Solicitacoes;
using Acordu.Domain.Acesso;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.Exceptions;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.Portal;

/// <summary>
/// Escritas do contato no portal (contrato §12): abrir solicitação, responder (sempre EXTERNA; a resposta retoma a
/// solicitação que aguardava o cliente, §3.1), aprovar e reprovar a entrega. Solicitação fora do escopo → 404.
/// </summary>
public sealed class ComandosPortal
{
    private readonly ITenantContext _contexto;
    private readonly IPortalAtual _portal;
    private readonly IRepositorio<Solicitacao> _solicitacoes;
    private readonly IRepositorio<Cliente> _clientes;
    private readonly AberturaPeloContato _abertura;
    private readonly RespostaPeloContato _resposta;
    private readonly ICalendarios _calendarios;
    private readonly RelogioDoTenant _relogio;
    private readonly IUnitOfWork _unidade;
    private readonly RecebimentoAnexos _anexos;
    private readonly ITravaDaSolicitacao _trava;

    public ComandosPortal(
        ITenantContext contexto,
        IPortalAtual portal,
        IRepositorio<Solicitacao> solicitacoes,
        IRepositorio<Cliente> clientes,
        AberturaPeloContato abertura,
        RespostaPeloContato resposta,
        ICalendarios calendarios,
        RelogioDoTenant relogio,
        IUnitOfWork unidade,
        RecebimentoAnexos anexos,
        ITravaDaSolicitacao trava)
    {
        ArgumentNullException.ThrowIfNull(trava);
        _trava = trava;
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(portal);
        ArgumentNullException.ThrowIfNull(solicitacoes);
        ArgumentNullException.ThrowIfNull(clientes);
        ArgumentNullException.ThrowIfNull(abertura);
        ArgumentNullException.ThrowIfNull(resposta);
        ArgumentNullException.ThrowIfNull(calendarios);
        ArgumentNullException.ThrowIfNull(relogio);
        ArgumentNullException.ThrowIfNull(unidade);
        ArgumentNullException.ThrowIfNull(anexos);
        _contexto = contexto;
        _portal = portal;
        _solicitacoes = solicitacoes;
        _clientes = clientes;
        _abertura = abertura;
        _resposta = resposta;
        _calendarios = calendarios;
        _relogio = relogio;
        _unidade = unidade;
        _anexos = anexos;
    }

    /// <summary>
    /// Origem PORTAL, com o contato logado como contato da solicitação (é o que o escopo PROPRIAS usa). Contrato: o único
    /// ATIVO vigente do cliente, se houver exatamente um; senão fica sem SLA, como na abertura interna sem contrato. O
    /// núcleo é o mesmo da abertura por e-mail (<see cref="AberturaPeloContato"/>; design do F15, §1.2).
    /// </summary>
    /// <remarks>
    /// Anexos (RF-POR-01) viram a primeira interação EXTERNA, do contato, sem texto (a descrição já está na solicitação).
    /// São enviados ao storage antes do commit, com a chave da solicitação nova, e descartados se a gravação falhar.
    /// </remarks>
    public async Task<Guid> AbrirSolicitacaoAsync(
        NovaSolicitacaoPortalRequest dados, IReadOnlyList<ArquivoRecebido>? arquivos = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        _contexto.Exigir(Permissoes.PortalSolicitacaoCriar);
        var contato = await _portal.ContatoAsync(cancellationToken);
        var cliente = await _clientes.ObterPorIdAsync(contato.ClienteId, cancellationToken);
        if (cliente is null || !cliente.Ativo)
            throw new AcessoNegadoException("Acesso ao portal removido.");

        var solicitacaoId = Guid.CreateVersion7();
        var anexos = await _anexos.EnviarAsync(cliente.TenantId, solicitacaoId, arquivos, cancellationToken);
        try
        {
            return await GravarAberturaAsync(solicitacaoId, cliente, contato, dados, anexos, cancellationToken);
        }
        catch
        {
            await _anexos.DescartarAsync(anexos);
            throw;
        }
    }

    private async Task<Guid> GravarAberturaAsync(
        Guid solicitacaoId,
        Cliente cliente,
        ContatoDoPortal contato,
        NovaSolicitacaoPortalRequest dados,
        IReadOnlyList<NovoAnexo> anexos,
        CancellationToken cancellationToken)
    {
        var solicitacao = await _abertura.AbrirAsync(
            new AberturaDoContato(
                solicitacaoId,
                cliente.TenantId,
                cliente.Id,
                contato.ContatoId,
                // Sessão de link não tem usuário: o autor é o contato (os nomes caem no contato do cliente).
                _contexto.UsuarioId ?? contato.ContatoId,
                dados.Titulo,
                dados.Descricao,
                dados.Prioridade ?? Prioridade.Media,
                OrigemSolicitacao.Portal,
                CanalMensagem.Portal,
                anexos),
            cancellationToken);
        await _unidade.SalvarAsync(cancellationToken);
        return solicitacao.Id;
    }

    /// <summary>
    /// Resposta do cliente, sempre EXTERNA. Devolve o Id da interação. Autor: o usuário do contato ou, na sessão de link
    /// (sem conta), o Id do próprio contato. Anexos opcionais, como nos comentários da equipe. O núcleo é o mesmo da
    /// resposta a um aviso por e-mail (<see cref="RespostaPeloContato"/>; design do F15, §1.2).
    /// </summary>
    public async Task<Guid> ResponderAsync(
        Guid solicitacaoId, RespostaPortalRequest dados, IReadOnlyList<ArquivoRecebido>? arquivos = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var solicitacao = await CarregarAsync(solicitacaoId, Permissoes.PortalSolicitacaoComentar, cancellationToken);
        RespostaPeloContato.GarantirConversaAberta(solicitacao, comAnexos: arquivos is { Count: > 0 });
        var contato = await _portal.ContatoAsync(cancellationToken);
        var anexos = await _anexos.EnviarAsync(solicitacao.TenantId, solicitacao.Id, arquivos, cancellationToken);
        try
        {
            return await RegistrarRespostaAsync(solicitacao, contato, dados, anexos, cancellationToken);
        }
        catch
        {
            await _anexos.DescartarAsync(anexos);
            throw;
        }
    }

    private async Task<Guid> RegistrarRespostaAsync(
        Solicitacao solicitacao, ContatoDoPortal contato, RespostaPortalRequest dados, IReadOnlyList<NovoAnexo> anexos,
        CancellationToken cancellationToken)
    {
        // Sessão de link não tem usuário: o autor é o contato (os nomes caem no contato do cliente).
        var interacao = _resposta.Responder(
            solicitacao, _contexto.UsuarioId ?? contato.ContatoId, dados.Texto, CanalMensagem.Portal, anexos);
        await _unidade.SalvarAsync(cancellationToken);
        return interacao.Id;
    }

    /// <summary>Aprova a entrega: RESOLVIDA → FECHADA.</summary>
    public async Task AprovarAsync(Guid solicitacaoId, CancellationToken cancellationToken = default)
    {
        var solicitacao = await TravarParaDecidirAsync(solicitacaoId, cancellationToken);
        ExigirAguardandoAprovacao(solicitacao);
        solicitacao.Fechar(_relogio.Agora);
        await _unidade.SalvarAsync(cancellationToken);
    }

    /// <summary>Reprova a entrega com motivo: RESOLVIDA → EM_ANDAMENTO, com novo ciclo de SLA.</summary>
    public async Task ReprovarAsync(Guid solicitacaoId, ReprovacaoPortalRequest dados, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var solicitacao = await TravarParaDecidirAsync(solicitacaoId, cancellationToken);
        ExigirAguardandoAprovacao(solicitacao);
        if (string.IsNullOrWhiteSpace(dados.Motivo))
            throw ErroDeCampo.Criar("motivo", "Conte o que ficou faltando na entrega.");
        solicitacao.Reabrir(dados.Motivo, _relogio.Agora, await _calendarios.DoTenantAsync(cancellationToken));
        await _unidade.SalvarAsync(cancellationToken);
    }

    private static void ExigirAguardandoAprovacao(Solicitacao solicitacao)
    {
        if (solicitacao.Status != StatusSolicitacao.Resolvida)
            throw new TransicaoInvalidaException("A solicitação não está aguardando a sua aprovação.");
    }

    /// <summary>
    /// Aprovar e reprovar travam a solicitação e só depois leem o acesso do contato (design do F23, D7): se a troca do
    /// contato ficou pronta antes, quem perdeu o acesso no meio do caminho recebe 404 (F23-78).
    /// </summary>
    private async Task<Solicitacao> TravarParaDecidirAsync(Guid id, CancellationToken cancellationToken)
    {
        _contexto.Exigir(Permissoes.PortalSolicitacaoAprovar);
        var solicitacao = await _trava.TravarAsync(id, cancellationToken);
        var contato = await _portal.RelerAsync(cancellationToken);
        if (solicitacao is null || contato is null || !contato.Ve(solicitacao.Id, solicitacao.ContatoId))
            throw new NaoEncontradoException("Solicitação não encontrada.");
        return solicitacao;
    }

    /// <summary>Pelos filtros do contato e pela regra de visibilidade (escopo ou link); fora disso, 404.</summary>
    private async Task<Solicitacao> CarregarAsync(Guid id, string permissao, CancellationToken cancellationToken)
    {
        _contexto.Exigir(permissao);
        var contato = await _portal.ContatoAsync(cancellationToken);
        var solicitacao = await _solicitacoes.ObterPorIdAsync(id, cancellationToken);
        if (solicitacao is null || !contato.Ve(solicitacao.Id, solicitacao.ContatoId))
            throw new NaoEncontradoException("Solicitação não encontrada.");
        return solicitacao;
    }
}
