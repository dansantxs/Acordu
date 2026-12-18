using System.Text.Json;
using Acordu.Application.Common;

namespace Acordu.Application.Auditoria;

/// <summary>
/// Registro da trilha de auditoria (contrato §11a). <see cref="Usuario"/> nulo: o sistema (job) ou um link do portal.
/// <see cref="Frase"/>: o que aconteceu, sem o autor, montado pela <see cref="FraseAuditoria"/> (F19, design D5).
/// </summary>
public sealed record RegistroAuditoriaDto(
    Guid Id,
    DateTimeOffset OcorridoEm,
    string Acao,
    string Frase,
    Referencia? Usuario,
    string? AlvoTipo,
    Guid? AlvoId,
    JsonElement? Dados,
    string? Ip);

/// <summary>
/// Filtros do <c>GET /auditoria</c>. Datas no fuso do tenant, inclusivas. <see cref="Ordem"/>: <c>ocorridoEm</c> ou
/// <c>-ocorridoEm</c> (<see cref="OrdensDasListagens.Auditoria"/>); nula, a padrão (mais recente primeiro).
/// </summary>
public sealed record FiltroAuditoria(DateOnly? De, DateOnly? Ate, string? Acao, Guid? UsuarioId, Guid? AlvoId, string? Ordem = null);
