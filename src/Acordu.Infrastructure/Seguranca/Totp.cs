using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Acordu.Infrastructure.Seguranca;

/// <summary>
/// TOTP próprio (RFC 6238 sobre o HOTP do RFC 4226; ADR 0021, item 1; design do F20, D7): HMAC-SHA1 do .NET, 6 dígitos,
/// passo de 30 s, segredo de 20 bytes, aceitando o passo atual e um de cada lado (relógio do celular). Só aceita passo maior
/// que o último aceito da conta: o código já usado não entra de novo na mesma janela (F20-51). Sem dependência.
/// </summary>
public static class Totp
{
    public const int Digitos = 6;
    public const int PassoSegundos = 30;
    public const int TamanhoSegredo = 20;

    /// <summary>Quantos passos de cada lado do atual valem (o relógio do celular adiantado ou atrasado).</summary>
    public const int Tolerancia = 1;

    /// <summary>Segredo novo, de <see cref="TamanhoSegredo"/> bytes aleatórios.</summary>
    public static byte[] NovoSegredo() => RandomNumberGenerator.GetBytes(TamanhoSegredo);

    /// <summary>O passo do instante: segundos Unix divididos por <see cref="PassoSegundos"/>.</summary>
    public static long Passo(DateTimeOffset instante) => instante.ToUnixTimeSeconds() / PassoSegundos;

    /// <summary>O código de 6 dígitos do passo (HOTP do RFC 4226 com o contador igual ao passo).</summary>
    public static string Codigo(byte[] segredo, long passo)
    {
        ArgumentNullException.ThrowIfNull(segredo);
        Span<byte> contador = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(contador, passo);
        Span<byte> hash = stackalloc byte[HMACSHA1.HashSizeInBytes];
        // O RFC 6238 e os aplicativos autenticadores usam HMAC-SHA1 (ADR 0021, item 1); como HMAC, o SHA-1 continua seguro
        // aqui (a fraqueza conhecida é de colisão, que o HMAC não usa).
#pragma warning disable CA5350
        HMACSHA1.HashData(segredo, contador, hash);
#pragma warning restore CA5350
        var deslocamento = hash[^1] & 0x0f;
        var binario = ((hash[deslocamento] & 0x7f) << 24)
            | (hash[deslocamento + 1] << 16)
            | (hash[deslocamento + 2] << 8)
            | hash[deslocamento + 3];
        return (binario % 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// O passo em que <paramref name="codigo"/> confere (o atual ± <see cref="Tolerancia"/>), só entre os maiores que
    /// <paramref name="ultimoPasso"/>; nulo se nenhum confere. Comparação em tempo constante.
    /// </summary>
    public static long? Conferir(byte[] segredo, string codigo, DateTimeOffset agora, long? ultimoPasso)
    {
        ArgumentNullException.ThrowIfNull(segredo);
        ArgumentNullException.ThrowIfNull(codigo);
        var digitado = Encoding.ASCII.GetBytes(codigo);
        var atual = Passo(agora);
        long? aceito = null;
        for (var passo = atual - Tolerancia; passo <= atual + Tolerancia; passo++)
        {
            if (ultimoPasso is { } ultimo && passo <= ultimo)
                continue;
            var esperado = Encoding.ASCII.GetBytes(Codigo(segredo, passo));
            if (CryptographicOperations.FixedTimeEquals(esperado, digitado) && aceito is null)
                aceito = passo;
        }

        return aceito;
    }

    /// <summary>
    /// A URI do QR para o aplicativo (design D8): emissor <c>Acordu</c> (o produto, não o fornecedor; ADR 0017) e o e-mail da
    /// conta no rótulo.
    /// </summary>
    public static string Uri(string chaveBase32, string email)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(chaveBase32);
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        return $"otpauth://totp/Acordu:{System.Uri.EscapeDataString(email)}?secret={chaveBase32}&issuer=Acordu"
            + $"&algorithm=SHA1&digits={Digitos}&period={PassoSegundos}";
    }

    private const string AlfabetoBase32 = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    /// <summary>Base32 do RFC 4648, sem o preenchimento (<c>=</c>): a chave em texto e no QR.</summary>
    public static string Base32(byte[] dados)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var texto = new StringBuilder((dados.Length * 8 + 4) / 5);
        var acumulado = 0;
        var bits = 0;
        foreach (var b in dados)
        {
            acumulado = (acumulado << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                texto.Append(AlfabetoBase32[(acumulado >> (bits - 5)) & 31]);
                bits -= 5;
            }
        }

        if (bits > 0)
            texto.Append(AlfabetoBase32[(acumulado << (5 - bits)) & 31]);
        return texto.ToString();
    }

    /// <summary>O inverso de <see cref="Base32"/> (para os testes e para quem digita a chave).</summary>
    public static byte[] DeBase32(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var limpo = texto.Replace(" ", string.Empty, StringComparison.Ordinal).TrimEnd('=').ToUpperInvariant();
        var bytes = new List<byte>(limpo.Length * 5 / 8);
        var acumulado = 0;
        var bits = 0;
        foreach (var c in limpo)
        {
            var valor = AlfabetoBase32.IndexOf(c, StringComparison.Ordinal);
            if (valor < 0)
                throw new FormatException("Texto fora do base32.");
            acumulado = (acumulado << 5) | valor;
            bits += 5;
            if (bits >= 8)
            {
                bytes.Add((byte)((acumulado >> (bits - 8)) & 0xff));
                bits -= 8;
            }
        }

        return [.. bytes];
    }
}
