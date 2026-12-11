using Acordu.Application.Abstractions;
using Acordu.Application.Auditoria;
using Acordu.Application.Common;
using Acordu.Domain.Acesso;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;

namespace Acordu.Application.Entregas;

/// <summary>
/// Marcar e desmarcar um anexo como entrega formal (RF-POR-10; F17, design D2 e D6; contrato §7). Ordem das conferências,
/// igual nas duas: permissão (<c>403</c>) → anexo de interação da empresa (<c>404</c>) → <c>422 entrega-nao-permitida</c>
/// → conversa encerrada (<c>409 solicitacao-encerrada</c>) → mesmo estado (sucesso sem gravar nem trilha) →
/// <c>409 entrega-lida</c> (só ao desmarcar) → só leitura (<c>422 empresa-somente-leitura</c>, na gravação). Sem
/// <c>If-Match</c>: as rotas levam a um estado e são idempotentes.
/// </summary>
public sealed class ComandosEntrega
{
    /// <summary>Tipo do alvo na trilha (<c>entrega.marcacao</c> e <c>entrega.desmarcacao</c>): a solicitação.</summary>
    public const string AlvoTrilha = "solicitacao";

    private readonly ITenantContext _contexto;
    private readonly IEntregasFormais _entregas;
    private readonly IRepositorio<Solicitacao> _solicitacoes;
    private readonly IAuditoria _auditoria;
    private readonly IUnitOfWork _unidade;
    private readonly TimeProvider _relogio;

    public ComandosEntrega(
        ITenantContext contexto,
        IEntregasFormais entregas,
        IRepositorio<Solicitacao> solicitacoes,
        IAuditoria auditoria,
        IUnitOfWork unidade,
        TimeProvider relogio)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(entregas);
        ArgumentNullException.ThrowIfNull(solicitacoes);
        ArgumentNullException.ThrowIfNull(auditoria);
        ArgumentNullException.ThrowIfNull(unidade);
        ArgumentNullException.ThrowIfNull(relogio);
        _contexto = contexto;
        _entregas = entregas;
        _solicitacoes = solicitacoes;
        _auditoria = auditoria;
        _unidade = unidade;
        _relogio = relogio;
    }

    /// <summary>
    /// Marca o anexo como entrega, não lida (F17-02): "enviada em" é o momento da mensagem e "marcada em" é agora. Já
    /// marcado, inclusive por outra marcação gravada ao mesmo tempo (índice único), responde sem gravar e sem trilha (F17-05).
    /// </summary>
    public async Task MarcarAsync(Guid anexoId, CancellationToken cancellationToken = default)
    {
        var interacao = await ConferirAsync(anexoId, cancellationToken);
        if (await _entregas.MarcadoAsync(anexoId, cancellationToken))
            return;

        var entrega = EntregaFormal.Marcar(Guid.CreateVersion7(), interacao, anexoId, _contexto.Usuario(), _relogio.GetUtcNow());
        _entregas.Adicionar(entrega);
        Trilha(AcoesAuditoria.EntregaMarcacao, entrega);
        try
        {
            await _unidade.SalvarAsync(cancellationToken);
        }
        catch (Exception excecao) when (_entregas.MarcacaoSimultanea(excecao))
        {
            // A outra marcação gravou primeiro: esta foi desfeita inteira (entrega e trilha), e o anexo já é entrega.
        }
    }

    /// <summary>
    /// Desmarca a entrega sem leitura (F17-03): a marca some, e o arquivo e a mensagem não mudam. Com leitura, recusa com
    /// <c>409 entrega-lida</c> (F17-04). A leitura é conferida depois de travar a linha da entrega (design D2), então uma
    /// leitura gravada ao mesmo tempo nunca fica numa entrega desmarcada (F17-14). Já desmarcada responde sem gravar (F17-05).
    /// </summary>
    public async Task DesmarcarAsync(Guid anexoId, CancellationToken cancellationToken = default)
    {
        await ConferirAsync(anexoId, cancellationToken);
        var entrega = await _entregas.TravarAsync(anexoId, cancellationToken);
        if (entrega is not null)
        {
            EntregaFormal.GarantirDesmarcavel(await _entregas.LidaAsync(entrega.Id, cancellationToken));
            _entregas.Remover(entrega);
            Trilha(AcoesAuditoria.EntregaDesmarcacao, entrega);
        }

        // Sem entrega, só fecha a transação aberta pela trava (nada a gravar, nada na trilha).
        await _unidade.SalvarAsync(cancellationToken);
    }

    /// <summary>
    /// As conferências comuns, na ordem do design D6: permissão, anexo de interação visível, regra de quem pode ser entrega e
    /// conversa aberta (a RESOLVIDA continua aberta, F17-10).
    /// </summary>
    private async Task<Interacao> ConferirAsync(Guid anexoId, CancellationToken cancellationToken)
    {
        _contexto.Exigir(Permissoes.SolicitacaoComentar);
        var interacao = await _entregas.InteracaoDoAnexoAsync(anexoId, cancellationToken)
            ?? throw new NaoEncontradoException("Anexo não encontrado.");
        EntregaFormal.GarantirPermitida(interacao, anexoId);
        var solicitacao = await _solicitacoes.ObterPorIdAsync(interacao.SolicitacaoId, cancellationToken)
            ?? throw new NaoEncontradoException("Anexo não encontrado.");
        solicitacao.GarantirConversaAberta(doCliente: false, Visibilidade.Externa, comAnexos: false);
        return interacao;
    }

    /// <summary>
    /// A linha da trilha (F17-13): alvo a solicitação, sem o nome do arquivo. Também a da marcação no envio da resposta
    /// (F17c; design §1.2 "Trilha": uma linha por entrega).
    /// </summary>
    internal static void Trilha(IAuditoria auditoria, string acao, EntregaFormal entrega) =>
        auditoria.Registrar(acao, AlvoTrilha, entrega.SolicitacaoId, new { anexoId = entrega.AnexoId, interacaoId = entrega.InteracaoId });

    private void Trilha(string acao, EntregaFormal entrega) => Trilha(_auditoria, acao, entrega);
}
