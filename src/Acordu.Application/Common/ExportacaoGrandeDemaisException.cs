using System.Globalization;
using Acordu.Application.Common.Csv;

namespace Acordu.Application.Common;

/// <summary>
/// Lista inteira acima do limite da exportação (design do F19, D4; F19-103) → 422 <c>exportacao-grande-demais</c>, com o
/// <see cref="Limite"/> na resposta e a mensagem que pede para filtrar; nenhum arquivo, nem parcial.
/// </summary>
public sealed class ExportacaoGrandeDemaisException : Exception
{
    public ExportacaoGrandeDemaisException()
        : this(OpcoesExportacao.MaximoLinhasPadrao)
    {
    }

    public ExportacaoGrandeDemaisException(int limite)
        : base(Mensagem(limite))
    {
        Limite = limite;
    }

    public ExportacaoGrandeDemaisException(string message)
        : base(message)
    {
        Limite = OpcoesExportacao.MaximoLinhasPadrao;
    }

    public ExportacaoGrandeDemaisException(string message, Exception innerException)
        : base(message, innerException)
    {
        Limite = OpcoesExportacao.MaximoLinhasPadrao;
    }

    /// <summary>O máximo de linhas de um arquivo (<c>Exportacao__MaximoLinhas</c>).</summary>
    public int Limite { get; }

    /// <summary>"A lista passou de 10.000 linhas. Filtre para exportar." (milhar com ponto, como na tela).</summary>
    public static string Mensagem(int limite) =>
        $"A lista passou de {limite.ToString("#,0", CultureInfo.InvariantCulture).Replace(',', '.')} linhas. Filtre para exportar.";
}
