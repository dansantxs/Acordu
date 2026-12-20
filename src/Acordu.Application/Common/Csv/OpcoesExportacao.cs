using System.Globalization;

namespace Acordu.Application.Common.Csv;

/// <summary>
/// Limite de linhas de um arquivo exportado de uma listagem (design do F19, D4; pergunta 4 da spec): <c>Exportacao__MaximoLinhas</c>,
/// padrão 10.000. Só os testes mudam o valor (notas do arquiteto, premissa 9); não entra no <c>deploy.yml</c>. Valor presente e
/// inválido (não inteiro ou menor que 1) impede a subida.
/// </summary>
public sealed record OpcoesExportacao
{
    public const string ChaveMaximoLinhas = "Exportacao__MaximoLinhas";
    public const int MaximoLinhasPadrao = 10_000;

    public OpcoesExportacao(int maximoLinhas = MaximoLinhasPadrao)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maximoLinhas, 1);
        MaximoLinhas = maximoLinhas;
    }

    public int MaximoLinhas { get; }

    public static OpcoesExportacao DaConfiguracao(string? maximoLinhas)
    {
        var texto = maximoLinhas?.Trim();
        if (string.IsNullOrEmpty(texto))
            return new OpcoesExportacao();
        if (!int.TryParse(texto, NumberStyles.Integer, CultureInfo.InvariantCulture, out var valor) || valor < 1)
            throw new InvalidOperationException($"{ChaveMaximoLinhas} precisa ser um número inteiro de linhas maior que zero.");
        return new OpcoesExportacao(valor);
    }
}
