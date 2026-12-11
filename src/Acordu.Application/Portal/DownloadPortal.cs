using Acordu.Application.Abstractions;
using Acordu.Application.Anexos;
using Acordu.Application.Common;
using Acordu.Application.Entregas;
using Acordu.Domain.Acesso;
using Acordu.Domain.Enums;

namespace Acordu.Application.Portal;

/// <summary>
/// Download de um anexo pelo portal, com conta ou pela sessão de link (contrato §12, segurança §7; F17, design D3): só
/// anexo de interação EXTERNA de solicitação visível ao contato (escopo, cliente e link; senão <c>404</c> e nada é
/// gravado). Se o anexo é entrega formal, a leitura é registrada antes e <b>só então</b> a URL assinada sai; falha na
/// gravação sobe (<c>500</c>) sem URL. A rota é <c>GET</c>, mas grava rastro, como a troca do link grava a trilha.
/// O download da equipe (<see cref="DownloadAnexos"/>) não registra leitura (F17-21).
/// </summary>
public sealed class DownloadPortal
{
    private readonly ITenantContext _contexto;
    private readonly IPortalAtual _portal;
    private readonly IConsultasPortal _consultas;
    private readonly RegistroDeLeitura _leituras;
    private readonly RecebimentoAnexos _anexos;

    public DownloadPortal(
        ITenantContext contexto,
        IPortalAtual portal,
        IConsultasPortal consultas,
        RegistroDeLeitura leituras,
        RecebimentoAnexos anexos)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(portal);
        ArgumentNullException.ThrowIfNull(consultas);
        ArgumentNullException.ThrowIfNull(leituras);
        ArgumentNullException.ThrowIfNull(anexos);
        _contexto = contexto;
        _portal = portal;
        _consultas = consultas;
        _leituras = leituras;
        _anexos = anexos;
    }

    /// <summary>
    /// URL assinada do anexo (✓L). A leitura de entrega vai em nome do contato da sessão (no link, o do acesso, F17-18),
    /// com a via <c>LINK</c> na sessão de link e <c>PORTAL</c> na conta.
    /// </summary>
    public async Task<Uri> UrlAsync(Guid anexoId, CancellationToken cancellationToken = default)
    {
        _contexto.Exigir(Permissoes.PortalSolicitacaoVer);
        var contato = await _portal.ContatoAsync(cancellationToken);
        var anexo = await _consultas.AnexoAsync(contato, anexoId, cancellationToken)
            ?? throw new NaoEncontradoException("Anexo não encontrado.");
        var via = contato.SolicitacaoPermitida is null ? ViaLeitura.Portal : ViaLeitura.Link;
        await _leituras.RegistrarAsync(anexoId, contato.ContatoId, via, cancellationToken);
        return _anexos.UrlDeDownload(anexo);
    }
}
