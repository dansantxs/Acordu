using Acordu.Application.Abstractions;
using Acordu.Application.Common;
using Acordu.Application.Solicitacoes;
using Acordu.Domain.Entities;

namespace Acordu.Application.AcessosPortal;

/// <summary>
/// Os links sem senha de um contato para uma solicitação (F23, D1; segurança §5.3): a emissão, num ponto só para os avisos e
/// para o link gerado à mão, e o que acontece com eles depois do envio de um aviso.
/// </summary>
public sealed class LinksDoContato
{
    private readonly IRepositorio<AcessoPortal> _acessos;
    private readonly IAcessosDoPortal _acessosDoPortal;
    private readonly ITravaDaSolicitacao _trava;
    private readonly RelogioDoTenant _relogio;
    private readonly IUnitOfWork _unidade;
    private readonly IFalhasNosLinks _falhas;

    public LinksDoContato(
        IRepositorio<AcessoPortal> acessos,
        IAcessosDoPortal acessosDoPortal,
        ITravaDaSolicitacao trava,
        RelogioDoTenant relogio,
        IUnitOfWork unidade,
        IFalhasNosLinks falhas)
    {
        ArgumentNullException.ThrowIfNull(acessos);
        ArgumentNullException.ThrowIfNull(acessosDoPortal);
        ArgumentNullException.ThrowIfNull(trava);
        ArgumentNullException.ThrowIfNull(relogio);
        ArgumentNullException.ThrowIfNull(unidade);
        ArgumentNullException.ThrowIfNull(falhas);
        _acessos = acessos;
        _acessosDoPortal = acessosDoPortal;
        _trava = trava;
        _relogio = relogio;
        _unidade = unidade;
        _falhas = falhas;
    }

    /// <summary>
    /// Emite um link, sempre depois do último do contato na solicitação, sem mexer nos outros. Não grava: quem chama trava a
    /// solicitação antes, para as emissões terem ordem, e salva depois.
    /// </summary>
    public async Task<AcessoPortalEmitido> EmitirAsync(
        Solicitacao solicitacao, Guid contatoId, TimeSpan validade, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitacao);
        var ultima = await _acessosDoPortal.UltimaEmissaoAsync(solicitacao.Id, contatoId, cancellationToken);
        var emitido = AcessoPortal.Emitir(
            Guid.CreateVersion7(), solicitacao.TenantId, solicitacao.ClienteId, solicitacao.Id, contatoId, _relogio.Agora, validade, ultima);
        _acessos.Adicionar(emitido.Acesso);
        return emitido;
    }

    /// <summary>
    /// O aviso com o link <paramref name="enviado"/> saiu: ele substitui os emitidos antes dele. Os de depois, de outro aviso
    /// ao mesmo tempo, ficam. Nunca lança.
    /// </summary>
    public Task SubstituirAnterioresAsync(AcessoPortal enviado)
    {
        ArgumentNullException.ThrowIfNull(enviado);
        return AcertarAsync(enviado, (link, agora) =>
        {
            if (link.EmitidoAntesDe(enviado))
                link.Substituir(agora);
        });
    }

    /// <summary>O aviso com o link <paramref name="recusado"/> não saiu: só ele é revogado. Nunca lança.</summary>
    public Task DescartarAsync(AcessoPortal recusado)
    {
        ArgumentNullException.ThrowIfNull(recusado);
        return AcertarAsync(recusado, (link, agora) =>
        {
            if (link.Id == recusado.Id)
                link.Revogar(agora);
        });
    }

    /// <summary>
    /// Relê os links com a solicitação travada e grava. Quem revoga sem a trava (inativar ou anonimizar o contato) pode gravar
    /// no meio, e o banco pode falhar: tenta mais uma vez e, falhando de novo, só registra. Não lança nem se cancela, porque o
    /// envio já terminou e a outbox mandaria o e-mail outra vez. Cada falha é desfeita antes de seguir: a segunda tentativa, e
    /// quem trata a mensagem depois neste escopo, não herdam a transação abortada nem a mudança que não foi gravada.
    /// </summary>
    private async Task AcertarAsync(AcessoPortal doAviso, Action<AcessoPortal, DateTimeOffset> acertar)
    {
        for (var tentativa = 1; ; tentativa++)
        {
            try
            {
                if (await _trava.TravarAsync(doAviso.SolicitacaoId, CancellationToken.None) is not null)
                {
                    var agora = _relogio.Agora;
                    foreach (var link in await _acessosDoPortal.LinksNaoRevogadosAsync(
                        doAviso.SolicitacaoId, doAviso.ContatoId, CancellationToken.None))
                    {
                        acertar(link, agora);
                    }
                }

                await _unidade.SalvarAsync(CancellationToken.None);
                return;
            }
            catch (Exception ex)
            {
                await _acessosDoPortal.DesfazerAsync(doAviso.SolicitacaoId, doAviso.ContatoId);
                if (tentativa < 2)
                    continue;
                _falhas.Registrar(doAviso.SolicitacaoId, ex);
                return;
            }
        }
    }
}
