using Acordu.Application.Common.Csv;

namespace Acordu.Application.Clientes.Importacao;

/// <summary>Uma linha de dado do arquivo enviado.</summary>
public sealed class LinhaImportada
{
    private readonly RegistroCsv _registro;

    private readonly CabecalhoImportado _cabecalho;

    internal LinhaImportada(RegistroCsv registro, CabecalhoImportado cabecalho)
    {
        _registro = registro;
        _cabecalho = cabecalho;
    }

    /// <summary>O número da linha na planilha; o cabeçalho é a linha 1.</summary>
    public int Numero => _registro.Numero;

    /// <summary>
    /// Por que a linha inteira tem erro, ou nulo: mais campos do que o cabeçalho, mesmo vazios, ou valor numa coluna sem
    /// título. Nos dois casos os valores podem ter mudado de coluna (F21-10).
    /// </summary>
    public string? ErroDosCamposAMais =>
        PassaDoCabecalho ? "A linha tem mais campos do que o cabeçalho. Confira se algum valor mudou de coluna."
        : ValoresSemTitulo.Any()
            ? "A linha tem valor numa coluna sem título. Confira se algum valor mudou de coluna, ou dê um título à coluna."
            : null;

    public bool TemCamposAMais => ErroDosCamposAMais is not null;

    /// <summary>Os valores das colunas sem título e os campos depois da última coluna do cabeçalho, como vieram.</summary>
    public IEnumerable<string> CamposAMais => ValoresSemTitulo.Concat(_registro.Campos.Skip(_cabecalho.TotalDeColunas));

    private bool PassaDoCabecalho => _registro.Campos.Count > _cabecalho.TotalDeColunas;

    /// <summary>A célula vazia não conta: a planilha completa com elas as linhas mais curtas.</summary>
    private IEnumerable<string> ValoresSemTitulo => _cabecalho.SemTitulo
        .TakeWhile(posicao => posicao < _registro.Campos.Count)
        .Select(posicao => _registro.Campos[posicao])
        .Where(valor => !string.IsNullOrWhiteSpace(valor));

    /// <summary>O valor como veio, ou vazio se o arquivo não tem a coluna ou a linha acabou antes dela.</summary>
    public string Valor(string coluna) =>
        _cabecalho.Posicoes.TryGetValue(coluna, out var posicao) && posicao < _registro.Campos.Count
            ? _registro.Campos[posicao]
            : string.Empty;
}
