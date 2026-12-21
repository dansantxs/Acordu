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
public sealed record FiltroAuditoria(DateOnly? De, DateOnly? Ate, string? Acao, Guid? UsuarioId, Guid? AlvoId, string? Ordem = null)
{
    /// <summary>
    /// Confere o período antes de qualquer leitura (F19-64, decisão de 21/12/2026): <see cref="Ate"/> antes de <see cref="De"/>
    /// → <c>400</c> em <c>errors.ate</c>, com o texto do relatório de horas, da agenda e do Panorama. Vale para a lista e o CSV.
    /// </summary>
    public void Validar()
    {
        if (De is { } de && Ate is { } ate && ate < de)
            throw ErroDeCampo.Criar("ate", "O fim do período não pode ser anterior ao início.");
    }
}
