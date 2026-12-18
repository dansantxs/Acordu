namespace Acordu.Application.Common;

/// <summary>
/// Ordem pedida a uma listagem (contrato §1, Ordenação; convenções §3, "Ordenação das listagens"): <c>?ordem=campo</c>
/// ou <c>?ordem=-campo</c>, com o nome do campo do DTO. Sem valor, a lista usa a ordem padrão dela.
/// </summary>
public readonly record struct OrdemDaLista(string Campo, bool Decrescente)
{
    /// <summary>Nula sem valor (a ordem padrão); valor fora de <paramref name="aceitas"/> → <c>400</c> em <c>errors.ordem</c>.</summary>
    public static OrdemDaLista? Ler(string? valor, IReadOnlyList<string> aceitas)
    {
        ArgumentNullException.ThrowIfNull(aceitas);
        var texto = valor?.Trim();
        if (string.IsNullOrEmpty(texto))
            return null;
        var decrescente = texto.StartsWith('-');
        var campo = decrescente ? texto[1..] : texto;
        if (!aceitas.Contains(campo, StringComparer.Ordinal))
            throw ErroDeCampo.Criar("ordem", $"A ordem aceita {Lista(aceitas)} (com - para decrescente).");
        return new OrdemDaLista(campo, decrescente);
    }

    private static string Lista(IReadOnlyList<string> aceitas) =>
        aceitas.Count == 1 ? aceitas[0] : $"{string.Join(", ", aceitas.Take(aceitas.Count - 1))} ou {aceitas[^1]}";
}

/// <summary>Ordens que cada listagem aceita (design do F19, §1.2), na ordem das colunas da tela.</summary>
public static class OrdensDasListagens
{
    public static readonly IReadOnlyList<string> Solicitacoes = ["abertaEm", "numero", "prioridade", "prazoResolucao"];

    public static readonly IReadOnlyList<string> Clientes = ["nome"];

    public static readonly IReadOnlyList<string> Contratos = ["clienteNome", "inicio"];

    public static readonly IReadOnlyList<string> Projetos = ["nome", "prazo"];

    public static readonly IReadOnlyList<string> Recorrencias = ["proximaData"];

    public static readonly IReadOnlyList<string> Auditoria = ["ocorridoEm"];
}
