using Acordu.Application.Anexos;
using Acordu.Application.Common;

namespace Acordu.Application.EntradaEmail.Triagem;

/// <summary>
/// Leitura da triagem de e-mails (read side, "Triagem e entrada por e-mail"; contrato §18), sob os filtros do contexto: só os
/// itens da empresa (F15-78), e nada no contexto do contato. A permissão é conferida por <see cref="LeituraTriagemEmail"/>.
/// </summary>
public interface IConsultasTriagemEmail
{
    /// <summary>Os itens da empresa, do mais novo para o mais antigo (F15-71).</summary>
    Task<ResultadoPaginado<ItemTriagemResumoDto>> ListarAsync(Paginacao paginacao, CancellationToken cancellationToken = default);

    /// <summary>Quantos itens aguardam (F15-71, a contagem da casca).</summary>
    Task<int> PendentesAsync(CancellationToken cancellationToken = default);

    /// <summary>O item inteiro, ou nulo se não existe na empresa (já tratado, apagado pelo diário ou de outra).</summary>
    Task<ItemTriagemDto?> DetalharAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>O anexo <paramref name="anexoId"/> do item <paramref name="itemId"/>, ou nulo se um dos dois não existe na empresa.</summary>
    Task<AnexoArmazenado?> AnexoAsync(Guid itemId, Guid anexoId, CancellationToken cancellationToken = default);
}
