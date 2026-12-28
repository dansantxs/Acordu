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

    /// <summary>Mais campos do que o cabeçalho, mesmo vazios: os valores podem ter mudado de coluna (F21-10).</summary>
    public bool TemCamposAMais => _registro.Campos.Count > _cabecalho.TotalDeColunas;

    /// <summary>Os campos depois da última coluna do cabeçalho, como vieram.</summary>
    public IEnumerable<string> CamposAMais => _registro.Campos.Skip(_cabecalho.TotalDeColunas);

    /// <summary>O valor como veio, ou vazio se o arquivo não tem a coluna ou a linha acabou antes dela.</summary>
    public string Valor(string coluna) =>
        _cabecalho.Posicoes.TryGetValue(coluna, out var posicao) && posicao < _registro.Campos.Count
            ? _registro.Campos[posicao]
            : string.Empty;
}
