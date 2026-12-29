using System.Globalization;
using System.Text;

namespace Acordu.Application.Common;

/// <summary>
/// Chave de comparação de um nome (design do F21, D6): sem acentos, em maiúsculas e com os espaços aparados e juntos. É a
/// única regra de "mesmo nome" da importação: os dois lados da comparação passam por ela.
/// </summary>
public static class ChaveDeNome
{
    /// <summary>
    /// O caractere que o <see cref="string.Normalize()"/> não aceita. O arquivo com ele é recusado antes, mas um nome já
    /// cadastrado pode tê-lo, e um cadastro só não pode derrubar a prévia da empresa inteira.
    /// </summary>
    private const int Invalido = 0xFFFE;

    public static string De(string? nome)
    {
        if (string.IsNullOrWhiteSpace(nome))
            return string.Empty;
        var chave = new StringBuilder();
        var espaco = false;
        // Um caractere de cada vez: no texto inteiro, o Normalize reordena as marcas seguidas, e uma célula só de marcas
        // custaria o quadrado do tamanho. Como as marcas sem largura saem da chave, a ordem delas não importa; as com
        // largura, raras, ficam na ordem em que vieram.
        foreach (var original in nome.EnumerateRunes())
        {
            if (original.IsAscii)
                Juntar(original);
            else
                foreach (var parte in Decompor(original).EnumerateRunes())
                    Juntar(parte);
        }

        return chave.ToString();

        void Juntar(Rune caractere)
        {
            if (Rune.IsWhiteSpace(caractere))
            {
                espaco = chave.Length > 0;
                return;
            }

            if (Rune.GetUnicodeCategory(caractere) == UnicodeCategory.NonSpacingMark)
                return;
            if (espaco)
                chave.Append(' ');
            espaco = false;
            chave.Append(Rune.ToUpperInvariant(caractere).ToString());
        }
    }

    private static string Decompor(Rune caractere) =>
        (caractere.Value == Invalido ? Rune.ReplacementChar : caractere).ToString().Normalize(NormalizationForm.FormD);
}
