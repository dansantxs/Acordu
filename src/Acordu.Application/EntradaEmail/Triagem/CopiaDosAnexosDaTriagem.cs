using Acordu.Application.Anexos;
using Acordu.Domain.Entities;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.EntradaEmail.Triagem;

/// <summary>
/// A cópia dos anexos de um item para a chave da solicitação, comum à conversão e à junção (design do F15, D10). Se outra
/// pessoa tratou o item entre a leitura e a cópia, os arquivos dele já saíram do storage e a cópia falha antes da gravação:
/// é a mesma corrida do <c>DELETE ... WHERE xmin</c>, e vira <see cref="TriagemJaTratadaException"/> (<c>409</c>, F15-81),
/// não um erro interno. Com o item ainda na triagem, a falha passa como veio.
/// </summary>
internal static class CopiaDosAnexosDaTriagem
{
    public static async Task<IReadOnlyList<NovoAnexo>> CopiarAsync(
        RecebimentoAnexos anexos, ITriagemEmail triagem, ItemTriagemEmail item, Guid solicitacaoId, CancellationToken cancellationToken)
    {
        try
        {
            return await anexos.CopiarDaTriagemAsync(item.TenantId, solicitacaoId, item.Anexos, cancellationToken);
        }
        catch (Exception excecao) when (excecao is not OperationCanceledException)
        {
            if (await triagem.ExisteAsync(item.Id, cancellationToken))
                throw;
            throw new TriagemJaTratadaException("Este e-mail já foi tratado por outra pessoa da equipe.", excecao);
        }
    }
}
