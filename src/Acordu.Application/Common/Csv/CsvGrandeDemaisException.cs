namespace Acordu.Application.Common.Csv;

/// <summary>O CSV enviado para importar passa do tamanho máximo → 413 <c>arquivo-grande-demais</c>.</summary>
public sealed class CsvGrandeDemaisException : Exception
{
    public CsvGrandeDemaisException()
        : base("O arquivo passa do limite de 2 MB. Divida-o em arquivos menores.")
    {
    }

    public CsvGrandeDemaisException(string message)
        : base(message)
    {
    }

    public CsvGrandeDemaisException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
