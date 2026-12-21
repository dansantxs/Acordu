namespace Acordu.Application.Common.Csv;

/// <summary>
/// O que uma coluna precisa para escrever a linha: o fuso da empresa (instantes, RNF-LOC-01) e o dia de hoje nele (o projeto
/// atrasado, F19-32), calculado por quem exporta a partir do relógio injetado.
/// </summary>
public sealed record ContextoCsv(TimeZoneInfo Fuso, DateOnly? Hoje = null)
{
    /// <summary>O dia de hoje no fuso da empresa; a coluna que o usa só é escrita pela <see cref="ExportacaoListagem"/>, que o passa.</summary>
    public DateOnly DiaDeHoje => Hoje ?? throw new InvalidOperationException("O contexto do CSV não recebeu o dia de hoje.");
}

/// <summary>
/// Uma coluna da listagem no arquivo (design do F19, §1.2; F19-28): o id do catálogo (o mesmo do front), os cabeçalhos
/// dos campos em que ela sai, sempre os mesmos e juntos, e quem escreve esses campos de uma linha. <paramref name="Escrever"/>
/// escreve exatamente um campo por cabeçalho.
/// </summary>
public sealed record ColunaCsv<T>(string Id, IReadOnlyList<string> Cabecalhos, Action<EscritorCsv, T, ContextoCsv> Escrever);

/// <summary>
/// Catálogo de colunas de uma listagem exportável (convenções §3, "Exportação CSV"; design do F19, D4 e §1.2): as colunas
/// na ordem da tela, a que identifica a linha (fixa, sai sempre) e o nome do arquivo. <see cref="Escolher"/> lê o
/// <c>?coluna=</c> repetido; <see cref="Escrever"/> monta o arquivo com o cabeçalho e uma linha por item.
/// </summary>
public sealed class CatalogoCsv<T>
{
    public const string Parametro = "coluna";

    public CatalogoCsv(string listagem, string fixa, IReadOnlyList<ColunaCsv<T>> colunas)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(listagem);
        ArgumentNullException.ThrowIfNull(colunas);
        if (colunas.Count == 0 || colunas.Select(c => c.Id).Distinct(StringComparer.Ordinal).Count() != colunas.Count)
            throw new ArgumentException("O catálogo precisa de colunas com ids distintos.", nameof(colunas));
        if (!colunas.Any(c => c.Id == fixa))
            throw new ArgumentException("A coluna fixa precisa estar no catálogo.", nameof(fixa));
        Listagem = listagem;
        Fixa = fixa;
        Colunas = colunas;
    }

    /// <summary>Nome da listagem no arquivo (<c>solicitacoes</c> → <c>solicitacoes-2026-12-17.csv</c>).</summary>
    public string Listagem { get; }

    /// <summary>A coluna que identifica a linha: não se esconde na tela e sai sempre no arquivo.</summary>
    public string Fixa { get; }

    public IReadOnlyList<ColunaCsv<T>> Colunas { get; }

    public IReadOnlyList<string> Ids => [.. Colunas.Select(c => c.Id)];

    /// <summary>
    /// As colunas pedidas, na ordem do pedido. Sem nenhuma, todas (as padrão da tela). Repetida conta uma vez; a fixa, se
    /// faltar, entra antes da primeira pedida que vem depois dela na tela. Id que a listagem não tem → <c>400</c> em
    /// <c>errors.coluna</c> com as aceitas (F19-102), antes de qualquer leitura.
    /// </summary>
    public IReadOnlyList<ColunaCsv<T>> Escolher(IReadOnlyList<string>? pedidas)
    {
        var ids = (pedidas ?? []).Select(p => p?.Trim() ?? string.Empty).ToList();
        if (ids.Count == 0)
            return Colunas;
        var desconhecidas = ids.Where(id => !Colunas.Any(c => c.Id == id)).Distinct(StringComparer.Ordinal).ToList();
        if (desconhecidas.Count > 0)
        {
            throw ErroDeCampo.Criar(
                Parametro,
                $"A coluna {string.Join(", ", desconhecidas.Select(d => d.Length == 0 ? "(vazia)" : d))} não existe nesta lista. "
                + $"Aceitas: {string.Join(", ", Ids)}.");
        }

        var escolhidas = ids.Distinct(StringComparer.Ordinal).Select(id => Colunas.Single(c => c.Id == id)).ToList();
        if (!escolhidas.Any(c => c.Id == Fixa))
        {
            var posicaoDaFixa = Posicao(Fixa);
            var antes = escolhidas.FindIndex(c => Posicao(c.Id) > posicaoDaFixa);
            escolhidas.Insert(antes < 0 ? escolhidas.Count : antes, Colunas.Single(c => c.Id == Fixa));
        }

        return escolhidas;
    }

    /// <summary>O cabeçalho e uma linha por item, só com as <paramref name="colunas"/> (vindas de <see cref="Escolher"/>).</summary>
    public EscritorCsv Escrever(IReadOnlyList<ColunaCsv<T>> colunas, IEnumerable<T> itens, ContextoCsv contexto)
    {
        ArgumentNullException.ThrowIfNull(colunas);
        ArgumentNullException.ThrowIfNull(itens);
        ArgumentNullException.ThrowIfNull(contexto);
        var csv = new EscritorCsv();
        foreach (var cabecalho in colunas.SelectMany(c => c.Cabecalhos))
            csv.Valor(cabecalho);
        csv.FimDaLinha();
        foreach (var item in itens)
        {
            foreach (var coluna in colunas)
                coluna.Escrever(csv, item, contexto);
            csv.FimDaLinha();
        }

        return csv;
    }

    private int Posicao(string id) => Colunas.ToList().FindIndex(c => c.Id == id);
}
