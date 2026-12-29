using Acordu.Application.Anexos;
using Acordu.Application.Common;
using Acordu.Application.Common.Csv;

namespace Acordu.Application.Clientes.Importacao;

/// <summary>
/// Lê o arquivo de uma importação ou o recusa inteiro (design do F21, §1.4), nesta ordem: envio sem arquivo, tamanho
/// (<c>413</c>), arquivo vazio, o que não é CSV, coluna que falta, coluna repetida e linhas (aspas abertas, limite, nenhuma
/// linha). Fora o tamanho, a recusa é <c>400</c> em <c>errors.arquivo</c>. A prévia e a confirmação chamam esta leitura
/// antes de qualquer outra conferência e por isso recusam igual (F21-71).
/// </summary>
public static class LeituraDoArquivo
{
    /// <summary>Campo do arquivo no formulário e dos erros dele em <c>errors</c>.</summary>
    public const string Campo = "arquivo";

    public const int TamanhoMaximoBytes = 2 * 1024 * 1024;

    public const int MaximoLinhas = 1000;

    private const string SemLinhas = "O arquivo não tem nenhuma linha para importar.";

    /// <summary>Separadores aceitos; no empate vale o primeiro, o do modelo.</summary>
    private static readonly char[] Separadores = [EscritorCsv.Separador, ','];

    /// <param name="arquivos">Os arquivos do envio; só um é aceito.</param>
    public static async Task<ArquivoImportado> LerAsync(
        EsquemaImportacao esquema, IReadOnlyList<ArquivoRecebido> arquivos, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(esquema);
        ArgumentNullException.ThrowIfNull(arquivos);
        if (arquivos.Count != 1)
            throw Recusa(arquivos.Count == 0 ? "Escolha o arquivo CSV para importar." : "Envie um arquivo de cada vez.");
        if (arquivos[0].TamanhoBytes > TamanhoMaximoBytes)
            throw new CsvGrandeDemaisException();

        return Interpretar(esquema, await BytesAsync(arquivos[0], cancellationToken));
    }

    /// <summary>Recusa do arquivo inteiro. A mensagem vai ao log da exceção: nada do conteúdo do arquivo entra nela.</summary>
    internal static ArgumentException Recusa(string mensagem) => ErroDeCampo.Criar(Campo, mensagem);

    private static async Task<byte[]> BytesAsync(ArquivoRecebido arquivo, CancellationToken cancellationToken)
    {
        var bytes = new byte[arquivo.TamanhoBytes];
        await using var origem = arquivo.Abrir();
        await origem.ReadExactlyAsync(bytes, cancellationToken);
        return bytes;
    }

    private static ArquivoImportado Interpretar(EsquemaImportacao esquema, byte[] bytes)
    {
        if (bytes.Length == 0)
            throw Recusa(SemLinhas);
        var texto = DecodificadorCsv.Ler(bytes)
            ?? throw Recusa("O arquivo não é um CSV. Na planilha, use Salvar como e escolha o formato CSV.");
        if (string.IsNullOrWhiteSpace(texto))
            throw Recusa(SemLinhas);

        var (leitor, titulos) = Abrir(esquema, texto);
        var cabecalho = CabecalhoImportado.Ler(titulos, esquema);
        var linhas = new List<LinhaImportada>();
        while (leitor.Ler() is { } registro)
        {
            if (registro.Campos.All(string.IsNullOrWhiteSpace))
                continue;
            if (linhas.Count == MaximoLinhas)
                throw Recusa("O arquivo tem mais de 1.000 linhas. Divida-o em arquivos menores.");
            linhas.Add(new LinhaImportada(registro, cabecalho));
        }

        if (leitor.LinhaDasAspasAbertas is { } linha)
            throw AspasAbertas(linha);
        return linhas.Count > 0 ? new ArquivoImportado([.. cabecalho.Posicoes.Keys], cabecalho.Ignoradas, linhas) : throw Recusa(SemLinhas);
    }

    /// <summary>
    /// O separador é o que reconhece mais títulos na primeira linha (D5): vírgula dentro de um valor não engana. Devolve o
    /// leitor já depois do cabeçalho.
    /// </summary>
    private static (LeitorCsv Leitor, IReadOnlyList<string> Titulos) Abrir(EsquemaImportacao esquema, string texto)
    {
        var candidatos = Separadores.Select(separador =>
        {
            var leitor = new LeitorCsv(texto, separador);
            var titulos = leitor.Ler()?.Campos ?? [];
            return (Leitor: leitor, Titulos: titulos, Reconhecidos: titulos.Count(t => esquema.Reconhecer(t) is not null));
        }).ToList();
        var escolhido = candidatos.MaxBy(c => c.Reconhecidos);
        // Aspas abertas já no cabeçalho escondem os títulos: dizer onde abrem ajuda mais do que dizer que falta coluna.
        if (escolhido.Reconhecidos == 0
            && candidatos.Select(c => c.Leitor.LinhaDasAspasAbertas).FirstOrDefault(l => l is not null) is { } linha)
            throw AspasAbertas(linha);
        return (escolhido.Leitor, escolhido.Titulos);
    }

    private static ArgumentException AspasAbertas(int linha) =>
        Recusa($"A linha {linha} tem aspas que abrem e não fecham. Corrija a linha e envie de novo.");
}
