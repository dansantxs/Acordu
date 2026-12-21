using Acordu.Application.Common;

namespace Acordu.Application.Auditoria;

/// <summary>Leitura da trilha do tenant do contexto, mais recentes primeiro (ou na ordem do filtro).</summary>
public interface IConsultasAuditoria
{
    Task<ResultadoPaginado<RegistroAuditoriaDto>> ListarAsync(
        FiltroAuditoria filtro, Paginacao paginacao, CancellationToken cancellationToken = default);

    /// <summary>
    /// O número de cada solicitação da empresa entre <paramref name="ids"/>, numa leitura (a coluna Item do CSV da trilha,
    /// F19f). Id que não é de uma solicitação visível fica de fora.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, int>> NumerosDasSolicitacoesAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default);
}
