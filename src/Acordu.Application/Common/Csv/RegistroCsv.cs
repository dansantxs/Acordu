namespace Acordu.Application.Common.Csv;

/// <summary>Um registro do CSV, com os campos já sem as aspas e sem o apóstrofo da exportação.</summary>
/// <param name="Numero">
/// Posição no arquivo a partir de 1, contando os registros em branco: é o número da linha na planilha, onde um campo com
/// quebra de linha ocupa uma linha só.
/// </param>
public sealed record RegistroCsv(int Numero, IReadOnlyList<string> Campos);
