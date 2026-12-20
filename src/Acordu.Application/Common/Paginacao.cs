namespace Acordu.Application.Common;

/// <summary>Página de uma listagem (contrato §1): <c>{ itens, pagina, tamanhoPagina, total }</c>.</summary>
public sealed record ResultadoPaginado<T>(IReadOnlyList<T> Itens, int Pagina, int TamanhoPagina, int Total);

/// <summary>Parâmetros de paginação normalizados: página ≥ 1, tamanho entre 1 e 200 (padrão 50); a exportação lê sem o teto.</summary>
public readonly record struct Paginacao
{
    public const int TamanhoPadrao = 50;
    public const int TamanhoMaximo = 200;

    public Paginacao(int? pagina, int? tamanhoPagina)
    {
        Pagina = pagina is > 0 ? pagina.Value : 1;
        TamanhoPagina = tamanhoPagina is > 0 ? Math.Min(tamanhoPagina.Value, TamanhoMaximo) : TamanhoPadrao;
    }

    private Paginacao(int linhas)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(linhas, 1);
        Pagina = 1;
        TamanhoPagina = linhas;
        SemTotal = true;
    }

    /// <summary>
    /// A lista inteira para a exportação (design do F19, D4): a primeira "página" com até <paramref name="linhas"/> linhas
    /// (o máximo + 1, para ver o excesso), sem o teto de 200 e sem contar o total: as linhas saem de uma leitura só.
    /// </summary>
    public static Paginacao Exportacao(int linhas) => new(linhas);

    public int Pagina { get; }

    public int TamanhoPagina { get; }

    public int Pular => (Pagina - 1) * TamanhoPagina;

    /// <summary>
    /// Leitura da exportação: a consulta não conta o total (o <see cref="ResultadoPaginado{T}.Total"/> sai com a quantidade
    /// lida), para o arquivo vir de uma leitura só (F19-39).
    /// </summary>
    public bool SemTotal { get; }
}
