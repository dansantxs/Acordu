using System.Globalization;
using System.Text;

namespace Acordu.Application.Common;

/// <summary>
/// Chave de comparação de um nome (design do F21, D6): sem acentos, em maiúsculas e com os espaços aparados e juntos. É a
/// única regra de "mesmo nome" da importação: os dois lados da comparação passam por ela.
/// </summary>
public static class ChaveDeNome
{
    public static string De(string? nome)
    {
        if (string.IsNullOrWhiteSpace(nome))
            return string.Empty;
        var chave = new StringBuilder(nome.Length);
        var espaco = false;
        foreach (var c in nome.Normalize(NormalizationForm.FormD))
        {
            if (char.IsWhiteSpace(c))
            {
                espaco = chave.Length > 0;
                continue;
            }

            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                continue;
            if (espaco)
                chave.Append(' ');
            espaco = false;
            chave.Append(char.ToUpperInvariant(c));
        }

        return chave.ToString();
    }
}
