using Acordu.Application.Common;
using Acordu.Domain.Enums;

namespace Acordu.Application.Recorrencias;

/// <summary>Leituras de recorrências. Nulo quando não existe ou não é visível no contexto.</summary>
public interface IConsultasRecorrencia
{
    Task<ResultadoPaginado<RecorrenciaResumoDto>> ListarAsync(
        Guid? clienteId, StatusRecorrencia? status, Paginacao paginacao, CancellationToken cancellationToken = default);

    Task<RecorrenciaDto?> DetalharAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>ATIVAS do tenant com geração devida em <paramref name="hoje"/> (próxima data − antecedência ≤ hoje).</summary>
    Task<IReadOnlyList<Guid>> DevidasAsync(DateOnly hoje, CancellationToken cancellationToken = default);

    /// <summary>
    /// Clientes no alvo de uma etiqueta agora (F18, D3 passo 3): os ativos do tenant com a etiqueta pela grafia exata, como
    /// o filtro <c>?etiqueta=</c> da lista de clientes, pelo Id.
    /// </summary>
    Task<IReadOnlyList<ClienteNoAlvo>> ClientesNoAlvoAsync(string etiqueta, CancellationToken cancellationToken = default);

    /// <summary>Clientes que já têm a tarefa da ocorrência (recorrência, data) (F18, D3 passo 4; índice do D2).</summary>
    Task<IReadOnlySet<Guid>> ClientesComTarefaAsync(
        Guid recorrenciaId, DateOnly dataReferencia, CancellationToken cancellationToken = default);
}

/// <summary>Cliente no alvo de uma recorrência por etiqueta, com o responsável interno dele (RF-CLI-06).</summary>
public sealed record ClienteNoAlvo(Guid Id, Guid? ResponsavelId);
