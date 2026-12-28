using Acordu.Application.Common.Csv;

namespace Acordu.Application.Clientes.Importacao;

/// <summary>
/// O CSV das linhas com erro, para corrigir e reenviar (F21-44, F21-45; design do F21, D9 e §1.4): as colunas do modelo,
/// "Exemplo" se o arquivo enviado a tinha, "Linha" e "Erros". As colunas que a importação não conhece ficam de fora. Os
/// valores vão como foram enviados, com a proteção contra fórmula do <see cref="EscritorCsv"/>, que a leitura desfaz.
/// </summary>
internal static class LinhasRecusadas
{
    /// <returns>O arquivo, ou nulo sem linha com erro.</returns>
    public static byte[]? Escrever(
        EsquemaImportacao esquema,
        ArquivoImportado arquivo,
        IEnumerable<(LinhaImportada Linha, IReadOnlyList<ErroDaLinhaDto> Erros)> conferidas)
    {
        var recusadas = conferidas.Where(c => c.Erros.Count > 0).ToList();
        if (recusadas.Count == 0)
            return null;

        List<string> colunas = [.. esquema.Colunas];
        if (arquivo.Colunas.Contains(ColunasImportacao.Exemplo))
            colunas.Add(ColunasImportacao.Exemplo);
        var csv = new EscritorCsv();
        foreach (var titulo in colunas)
            csv.Valor(titulo);
        csv.Valor(ColunasImportacao.Linha).Valor(ColunasImportacao.Erros).FimDaLinha();
        foreach (var (linha, erros) in recusadas)
        {
            foreach (var coluna in colunas)
                csv.Texto(linha.Valor(coluna));
            csv.Numero(linha.Numero).Texto(string.Join(' ', erros.Select(Descrever)));
            // Os campos a mais continuam sobrando depois da última coluna: sem eles, a linha reenviada sem correção passaria
            // com os valores talvez trocados de coluna. Se a planilha completar o cabeçalho, ficam sob coluna sem título, que
            // também é erro.
            foreach (var campo in linha.CamposAMais)
                csv.Texto(campo);
            csv.FimDaLinha();
        }

        return csv.ParaBytes();
    }

    private static string Descrever(ErroDaLinhaDto erro) =>
        erro.Coluna is { } coluna ? $"{coluna}: {erro.Mensagem}" : erro.Mensagem;
}
