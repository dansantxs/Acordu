using System.Text.Json;
using Acordu.Application.Common;
using Acordu.Domain.Common;
using Acordu.Domain.Enums;

namespace Acordu.Application.Recorrencias;

/// <summary>
/// Campos do alvo por etiqueta lidos do corpo (F18e, design D5), com o erro no campo do JSON. Os mesmos valem para a
/// prévia do alvo do F18f.
/// </summary>
public static class CamposRecorrencia
{
    /// <summary>
    /// Etiqueta normalizada como a do cliente (aparada, espaços internos simples; F18-04); vazia, só espaços ou acima de
    /// 30 caracteres → <c>400</c> em <c>errors.etiqueta</c> (F18-03).
    /// </summary>
    public static string Etiqueta(string? etiqueta) => Etiquetas.Obrigatoria(etiqueta, "etiqueta");

    /// <summary>
    /// Tipo de contrato no formato dos enums da API (<c>MENSAL_FIXO</c>); nulo = sem contrato. Valor desconhecido →
    /// <c>400</c> em <c>errors.tipoContrato</c> (F18-07).
    /// </summary>
    public static TipoContrato? TipoContrato(string? valor)
    {
        if (valor is null)
            return null;
        foreach (var tipo in Enum.GetValues<TipoContrato>())
        {
            if (string.Equals(JsonNamingPolicy.SnakeCaseUpper.ConvertName(tipo.ToString()), valor.Trim(), StringComparison.OrdinalIgnoreCase))
                return tipo;
        }

        throw ErroDeCampo.Criar("tipoContrato", "Tipo de contrato desconhecido.");
    }
}
