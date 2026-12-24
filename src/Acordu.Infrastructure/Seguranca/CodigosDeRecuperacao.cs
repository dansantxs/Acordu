using System.Security.Cryptography;
using Acordu.Domain.Common;

namespace Acordu.Infrastructure.Seguranca;

/// <summary>O que foi digitado no campo do código (design do F20, D9): o campo aceita os dois tipos.</summary>
public enum TipoDoCodigo
{
    /// <summary>Nada digitado.</summary>
    Vazio = 0,

    /// <summary>6 dígitos: o código do aplicativo.</summary>
    Aplicativo = 1,

    /// <summary>12 símbolos do alfabeto: um código de recuperação.</summary>
    Recuperacao = 2,

    /// <summary>Outra coisa: <c>400</c> sem contar para o bloqueio (F20-59).</summary>
    ForaDoFormato = 3,
}

/// <summary>
/// Os códigos de recuperação e a leitura do campo do código (ADR 0021, item 3; design do F20, D9): 10 códigos de 12
/// símbolos do alfabeto base32 de Crockford (sem I, L, O e U; 60 bits), mostrados como <c>XXXX-XXXX-XXXX</c>. A entrada é
/// normalizada (maiúsculas, sem espaços nem hífens) antes do hash e da classificação.
/// </summary>
public static class CodigosDeRecuperacao
{
    public const int Quantidade = 10;
    public const int Tamanho = 12;
    private const string Alfabeto = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    /// <summary>Um código novo, normalizado (12 símbolos, sem hífens).</summary>
    public static string Novo() => new(RandomNumberGenerator.GetItems<char>(Alfabeto, Tamanho));

    /// <summary>Como a pessoa vê o código: em três grupos de quatro.</summary>
    public static string Mostrar(string normalizado)
    {
        ArgumentNullException.ThrowIfNull(normalizado);
        return normalizado.Length == Tamanho
            ? $"{normalizado[..4]}-{normalizado[4..8]}-{normalizado[8..]}"
            : normalizado;
    }

    /// <summary>Maiúsculas, sem espaços nem hífens (também tira os espaços do código do aplicativo).</summary>
    public static string Normalizar(string? digitado) =>
        string.Concat((digitado ?? string.Empty).Where(c => !char.IsWhiteSpace(c) && c != '-')).ToUpperInvariant();

    /// <summary>
    /// O tipo do que foi digitado, já normalizado: 6 dígitos → aplicativo; 12 símbolos do alfabeto → recuperação; vazio;
    /// outra coisa → fora do formato (F20-59).
    /// </summary>
    public static TipoDoCodigo Classificar(string? digitado)
    {
        var codigo = Normalizar(digitado);
        if (codigo.Length == 0)
            return TipoDoCodigo.Vazio;
        if (codigo.Length == Totp.Digitos && codigo.All(char.IsAsciiDigit))
            return TipoDoCodigo.Aplicativo;
        if (codigo.Length == Tamanho && codigo.All(c => Alfabeto.Contains(c, StringComparison.Ordinal)))
            return TipoDoCodigo.Recuperacao;
        return TipoDoCodigo.ForaDoFormato;
    }

    /// <summary>SHA-256 do código normalizado, como fica no banco.</summary>
    public static string Hash(string digitado) => TokenSeguro.Hash(Normalizar(digitado));
}
