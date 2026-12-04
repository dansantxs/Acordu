using Acordu.Application.Abstractions;
using Acordu.Application.Anexos;
using Acordu.Application.Common;
using Acordu.Domain.Acesso;

namespace Acordu.Application.EntradaEmail.Triagem;

/// <summary>
/// Leitura da triagem pela equipe (RF-SOL-15; design do F15, D10; contrato §18): lista do mais novo, contagem de pendentes,
/// detalhe e download de anexo, todos com <c>solicitacao.criar</c> (sem ela, <c>403</c>, F15-72). O item de outra empresa,
/// já tratado ou apagado pelo diário não existe (<c>404</c>). A leitura segue igual na empresa só leitura.
/// </summary>
public sealed class LeituraTriagemEmail
{
    private readonly ITenantContext _contexto;
    private readonly IConsultasTriagemEmail _consultas;
    private readonly RecebimentoAnexos _anexos;

    public LeituraTriagemEmail(ITenantContext contexto, IConsultasTriagemEmail consultas, RecebimentoAnexos anexos)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(consultas);
        ArgumentNullException.ThrowIfNull(anexos);
        _contexto = contexto;
        _consultas = consultas;
        _anexos = anexos;
    }

    public Task<ResultadoPaginado<ItemTriagemResumoDto>> ListarAsync(Paginacao paginacao, CancellationToken cancellationToken = default)
    {
        _contexto.Exigir(Permissoes.SolicitacaoCriar);
        return _consultas.ListarAsync(paginacao, cancellationToken);
    }

    public async Task<ResumoTriagemDto> ResumoAsync(CancellationToken cancellationToken = default)
    {
        _contexto.Exigir(Permissoes.SolicitacaoCriar);
        return new ResumoTriagemDto(await _consultas.PendentesAsync(cancellationToken));
    }

    public async Task<ItemTriagemDto> DetalharAsync(Guid id, CancellationToken cancellationToken = default)
    {
        _contexto.Exigir(Permissoes.SolicitacaoCriar);
        return await _consultas.DetalharAsync(id, cancellationToken) ?? throw ItemNaoEncontrado();
    }

    /// <summary>A URL assinada de 5 minutos do anexo, como nos anexos das solicitações (segurança §7).</summary>
    public async Task<Uri> UrlDoAnexoAsync(Guid itemId, Guid anexoId, CancellationToken cancellationToken = default)
    {
        _contexto.Exigir(Permissoes.SolicitacaoCriar);
        var anexo = await _consultas.AnexoAsync(itemId, anexoId, cancellationToken)
            ?? throw new NaoEncontradoException("Anexo não encontrado.");
        return _anexos.UrlDeDownload(anexo);
    }

    internal static NaoEncontradoException ItemNaoEncontrado() =>
        new("E-mail da triagem não encontrado: já foi tratado ou não existe mais.");
}
