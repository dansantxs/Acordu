using Acordu.Application.Common;
using Acordu.Application.Common.Csv;

namespace Acordu.Application.Clientes.Importacao;

/// <summary>As colunas de um arquivo da importação.</summary>
public sealed class EsquemaImportacao
{
    private readonly string _nomeDoModelo;

    private readonly Dictionary<string, string> _porChave;

    /// <param name="colunas">As do modelo, na ordem dele.</param>
    /// <param name="foraDoModelo">Conhecidas na leitura, mas que o modelo não traz.</param>
    /// <param name="exigidas">Cada grupo pede ao menos uma das suas colunas no cabeçalho.</param>
    internal EsquemaImportacao(
        string nomeDoModelo,
        IReadOnlyList<string> colunas,
        IReadOnlyList<string> foraDoModelo,
        IReadOnlyList<IReadOnlyList<string>> exigidas)
    {
        _nomeDoModelo = nomeDoModelo;
        Colunas = colunas;
        Exigidas = exigidas;
        _porChave = colunas.Concat(foraDoModelo).ToDictionary(ChaveDeNome.De, StringComparer.Ordinal);
    }

    public IReadOnlyList<string> Colunas { get; }

    public IReadOnlyList<IReadOnlyList<string>> Exigidas { get; }

    /// <summary>A coluna conhecida com esse título, a menos de maiúsculas, acentos e espaços; nulo se não há.</summary>
    public string? Reconhecer(string titulo) => _porChave.GetValueOrDefault(ChaveDeNome.De(titulo));

    /// <summary>O modelo para baixar: só o cabeçalho (F21-01).</summary>
    public ArquivoCsv Modelo()
    {
        var csv = new EscritorCsv();
        foreach (var coluna in Colunas)
            csv.Valor(coluna);
        return new ArquivoCsv(csv.FimDaLinha().ParaBytes(), _nomeDoModelo);
    }
}
