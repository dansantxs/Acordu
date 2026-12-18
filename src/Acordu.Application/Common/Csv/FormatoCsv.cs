using System.Globalization;

namespace Acordu.Application.Common.Csv;

/// <summary>
/// Datas, instantes e documentos como a tela os mostra (convenções §3, "Exportação CSV"; RNF-LOC-01): data civil
/// <c>dd/mm/aaaa</c>, instante <c>dd/mm/aaaa hh:mm</c> no fuso da empresa, CPF e CNPJ com a pontuação.
/// </summary>
public static class FormatoCsv
{
    public static string Data(DateOnly data) => data.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    public static string? Data(DateOnly? data) => data is { } valor ? Data(valor) : null;

    public static string Instante(DateTimeOffset instante, TimeZoneInfo fuso)
    {
        ArgumentNullException.ThrowIfNull(fuso);
        return TimeZoneInfo.ConvertTime(instante, fuso).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
    }

    public static string? Instante(DateTimeOffset? instante, TimeZoneInfo fuso) =>
        instante is { } valor ? Instante(valor, fuso) : null;

    /// <summary>
    /// O documento guardado (só caracteres, em maiúsculas) com a pontuação da tela: CPF <c>000.000.000-00</c> até 11
    /// caracteres sem letra; senão CNPJ <c>00.000.000/0000-00</c> (o alfanumérico fica <c>12.ABC.345/01DE-35</c>).
    /// </summary>
    public static string? Documento(string? documento)
    {
        if (string.IsNullOrEmpty(documento))
            return null;
        var caracteres = string.Concat(documento.Where(char.IsAsciiLetterOrDigit)).ToUpperInvariant();
        var cpf = caracteres.Length <= 11 && !caracteres.Any(char.IsAsciiLetter);
        return Moldar(caracteres, cpf ? "###.###.###-##" : "##.###.###/####-##");
    }

    /// <summary>Tempo em minutos inteiros com o <c>hh:mm</c> ao lado (ADR 0004): dois campos.</summary>
    public static EscritorCsv Tempo(this EscritorCsv csv, int? minutos)
    {
        ArgumentNullException.ThrowIfNull(csv);
        return minutos is { } valor ? csv.Numero(valor).Valor(EscritorCsv.HorasEMinutos(valor)) : csv.Vazios(2);
    }

    private static string Moldar(string caracteres, string molde)
    {
        var saida = new System.Text.StringBuilder();
        var i = 0;
        foreach (var simbolo in molde)
        {
            if (i >= caracteres.Length)
                break;
            saida.Append(simbolo == '#' ? caracteres[i++] : simbolo);
        }

        return saida.ToString();
    }
}
