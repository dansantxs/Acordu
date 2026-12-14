namespace Acordu.Domain.Common;

/// <summary>
/// Normalização da etiqueta (RF-CLI-07), a mesma no cliente e no alvo da recorrência por etiqueta (F18, design D1):
/// aparada, com espaços internos simples e até <see cref="LimitesTexto.Etiqueta"/> caracteres. A comparação entre
/// etiquetas é pela grafia exata depois de normalizada (como o filtro da lista de clientes).
/// </summary>
public static class Etiquetas
{
    /// <summary>
    /// Etiqueta aparada e com espaços internos simples; vazia (ou só espaços) vira <see cref="string.Empty"/>.
    /// Acima do limite lança <see cref="ArgumentException"/> em <paramref name="parametro"/>.
    /// </summary>
    public static string Normalizar(string? etiqueta, string parametro = "etiqueta")
    {
        var normalizada = string.Join(
            ' ', (etiqueta ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        if (normalizada.Length > LimitesTexto.Etiqueta)
            throw new ArgumentException($"Cada etiqueta tem no máximo {LimitesTexto.Etiqueta} caracteres.", parametro);
        return normalizada;
    }

    /// <summary>Como <see cref="Normalizar"/>, mas vazia (ou só espaços) lança <see cref="ArgumentException"/>.</summary>
    public static string Obrigatoria(string? etiqueta, string parametro = "etiqueta")
    {
        var normalizada = Normalizar(etiqueta, parametro);
        return normalizada.Length == 0
            ? throw new ArgumentException("A etiqueta é obrigatória.", parametro)
            : normalizada;
    }
}
