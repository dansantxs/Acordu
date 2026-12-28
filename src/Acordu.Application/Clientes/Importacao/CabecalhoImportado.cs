using Acordu.Application.Common;

namespace Acordu.Application.Clientes.Importacao;

/// <summary>A primeira linha do arquivo enviado, já conferida contra o esquema (F21-02, F21-03, F21-05).</summary>
internal sealed class CabecalhoImportado
{
    private CabecalhoImportado(
        int totalDeColunas, IReadOnlyDictionary<string, int> posicoes, IReadOnlyList<int> semTitulo, IReadOnlyList<string> ignoradas)
    {
        TotalDeColunas = totalDeColunas;
        Posicoes = posicoes;
        SemTitulo = semTitulo;
        Ignoradas = ignoradas;
    }

    public int TotalDeColunas { get; }

    /// <summary>Posição de cada coluna conhecida que o arquivo traz.</summary>
    public IReadOnlyDictionary<string, int> Posicoes { get; }

    /// <summary>
    /// Posições das colunas sem título, em ordem. A planilha as cria ao salvar, quando alguma linha tem mais campos do que o
    /// cabeçalho.
    /// </summary>
    public IReadOnlyList<int> SemTitulo { get; }

    /// <summary>Títulos que a importação não conhece, como vieram. Coluna sem título fica de fora.</summary>
    public IReadOnlyList<string> Ignoradas { get; }

    public static CabecalhoImportado Ler(IReadOnlyList<string> titulos, EsquemaImportacao esquema)
    {
        var reconhecidas = titulos.Select(esquema.Reconhecer).ToList();
        ExigirColunas(reconhecidas, esquema);

        var posicoes = new Dictionary<string, int>(StringComparer.Ordinal);
        var desconhecidas = new Dictionary<string, int>(StringComparer.Ordinal);
        var semTitulo = new List<int>();
        var ignoradas = new List<string>();
        for (var i = 0; i < titulos.Count; i++)
        {
            if (reconhecidas[i] is { } coluna)
            {
                if (!posicoes.TryAdd(coluna, i))
                    throw LeituraDoArquivo.Recusa($"A coluna {coluna} aparece mais de uma vez. Deixe só uma.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(titulos[i]))
            {
                semTitulo.Add(i);
                continue;
            }

            // O título desconhecido é conteúdo do arquivo e não entra na mensagem, que iria ao log da exceção.
            if (!desconhecidas.TryAdd(ChaveDeNome.De(titulos[i]), i))
            {
                var primeira = desconhecidas[ChaveDeNome.De(titulos[i])];
                throw LeituraDoArquivo.Recusa(
                    $"A {primeira + 1}ª e a {i + 1}ª coluna têm o mesmo título. Deixe só uma ou mude o título.");
            }

            ignoradas.Add(titulos[i].Trim());
        }

        return new CabecalhoImportado(titulos.Count, posicoes, semTitulo, ignoradas);
    }

    private static void ExigirColunas(List<string?> reconhecidas, EsquemaImportacao esquema)
    {
        var faltam = esquema.Exigidas
            .Where(grupo => !grupo.Any(reconhecidas.Contains))
            .Select(grupo => string.Join(" ou ", grupo))
            .ToList();
        if (faltam.Count > 0)
        {
            throw LeituraDoArquivo.Recusa(
                (faltam.Count == 1 ? $"Falta a coluna {faltam[0]}" : $"Faltam as colunas {string.Join(", ", faltam)}")
                + " na primeira linha do arquivo. Confira os títulos com os do modelo.");
        }
    }
}
