using Acordu.Application.Abstractions;
using Acordu.Application.Anexos;
using Acordu.Application.Auditoria;
using Acordu.Application.Common;
using Acordu.Domain.Acesso;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.EntradaEmail.Triagem;

/// <summary>
/// Ações da equipe sobre a triagem de e-mails (RF-SOL-15; design do F15, D10): descartar (F15-76); converter e juntar
/// ficam em <see cref="ConversaoTriagemEmail"/> e <see cref="JuncaoTriagemEmail"/>, com as mesmas regras comuns. Ordem das conferências (contrato §2): permissão (<c>403</c>) → item (<c>404</c> se não
/// existe na empresa) → só leitura na gravação (<c>422 empresa-somente-leitura</c>) → versão no SQL (<c>409
/// triagem-ja-tratada</c> na corrida). Sem <c>If-Match</c>: o item não muda, só existe ou já saiu (D10).
/// </summary>
public sealed class ComandosTriagemEmail
{
    /// <summary>Tipo do alvo na trilha (<c>triagem.descarte</c>, <c>triagem.conversao</c> e <c>triagem.juncao</c>).</summary>
    public const string AlvoTrilha = "triagem-email";

    private readonly ITenantContext _contexto;
    private readonly ITriagemEmail _triagem;
    private readonly RecebimentoAnexos _anexos;
    private readonly IAuditoria _auditoria;
    private readonly IUnitOfWork _unidade;

    public ComandosTriagemEmail(
        ITenantContext contexto, ITriagemEmail triagem, RecebimentoAnexos anexos, IAuditoria auditoria, IUnitOfWork unidade)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(triagem);
        ArgumentNullException.ThrowIfNull(anexos);
        ArgumentNullException.ThrowIfNull(auditoria);
        ArgumentNullException.ThrowIfNull(unidade);
        _contexto = contexto;
        _triagem = triagem;
        _anexos = anexos;
        _auditoria = auditoria;
        _unidade = unidade;
    }

    /// <summary>
    /// Apaga o item e os anexos dele (F15-76), sem responder nada ao remetente. A trilha <c>triagem.descarte</c> leva só o
    /// motivo (sem o endereço nem o texto, ADR 0008). Os arquivos saem do storage depois do commit, em melhor esforço.
    /// </summary>
    public async Task DescartarAsync(Guid id, CancellationToken cancellationToken = default)
    {
        _contexto.Exigir(Permissoes.SolicitacaoCriar);
        var item = await _triagem.ObterAsync(id, cancellationToken) ?? throw LeituraTriagemEmail.ItemNaoEncontrado();

        var arquivos = item.Anexos
            .Select(a => new NovoAnexo(a.NomeArquivo, a.TipoConteudo, a.TamanhoBytes, a.ChaveArmazenamento, a.Id))
            .ToList();
        _triagem.Remover(item);
        _auditoria.Registrar(AcoesAuditoria.TriagemDescarte, AlvoTrilha, item.Id, new { motivo = item.Motivo });
        try
        {
            await _unidade.SalvarAsync(cancellationToken);
        }
        catch (Exception excecao) when (_triagem.SaiuNoMeio(excecao))
        {
            throw new TriagemJaTratadaException("Este e-mail já foi tratado por outra pessoa da equipe.", excecao);
        }

        await _anexos.DescartarAsync(arquivos);
    }
}
