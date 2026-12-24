using System.Security.Cryptography;

namespace Acordu.Infrastructure.Seguranca;

/// <summary>
/// Cifra do segredo do aplicativo autenticador (ADR 0021, item 2; design do F20, D6): AES-256-GCM do .NET, com a chave de 32
/// bytes de <c>Conta__ChaveSegundoFator</c> (base64; secret <c>API_SEGUNDO_FATOR_CHAVE</c>), fora do banco e sem SDK de
/// provedor (ADR 0010). O texto cifrado é <c>[id da chave (1)][nonce (12)][tag (16)][cifrado]</c>, com a conta como dado
/// associado (o cifrado de uma conta não decifra em outra). O id é o primeiro byte do SHA-256 da chave.
/// <para>
/// Rotação: <c>Conta__ChaveSegundoFatorAnterior</c> (opcional) decifra o que foi cifrado com a anterior, e o próximo código
/// aceito regrava com a atual (<see cref="Decifrar"/> diz quando). Chave ausente ou inválida impede a subida: perder a
/// chave tranca todas as contas com o segundo fator ligado (segurança §6).
/// </para>
/// </summary>
public sealed class CifraSegundoFator
{
    public const int TamanhoChave = 32;
    private const int TamanhoNonce = 12;
    private const int TamanhoTag = 16;
    private const int Cabecalho = 1 + TamanhoNonce + TamanhoTag;

    private readonly byte[] _atual;
    private readonly byte _idAtual;
    private readonly byte[]? _anterior;
    private readonly byte _idAnterior;

    public CifraSegundoFator(byte[] atual, byte[]? anterior = null)
    {
        ArgumentNullException.ThrowIfNull(atual);
        if (atual.Length != TamanhoChave || anterior is { Length: not TamanhoChave })
            throw new ArgumentException($"A chave do segundo fator precisa de {TamanhoChave} bytes.", nameof(atual));
        _atual = [.. atual];
        _idAtual = IdDa(_atual);
        if (anterior is not null)
        {
            _anterior = [.. anterior];
            _idAnterior = IdDa(_anterior);
        }
    }

    /// <summary>
    /// Lê as chaves da configuração (base64 de 32 bytes). A atual é obrigatória; a anterior, opcional. Ausente ou inválida
    /// → <see cref="InvalidOperationException"/>: a API não sobe (design §1.2, "Configuração").
    /// </summary>
    public static CifraSegundoFator DaConfiguracao(string? chave, string? anterior)
    {
        var atual = Ler(chave)
            ?? throw new InvalidOperationException(
                "Conta:ChaveSegundoFator ausente ou inválida: use 32 bytes em base64 (Conta__ChaveSegundoFator; openssl rand -base64 32).");
        byte[]? antiga = null;
        if (!string.IsNullOrWhiteSpace(anterior))
        {
            antiga = Ler(anterior)
                ?? throw new InvalidOperationException(
                    "Conta:ChaveSegundoFatorAnterior inválida: use 32 bytes em base64 (Conta__ChaveSegundoFatorAnterior).");
        }

        return new CifraSegundoFator(atual, antiga);
    }

    /// <summary>Cifra o segredo da conta com a chave atual (nonce novo a cada chamada).</summary>
    public byte[] Cifrar(byte[] segredo, Guid usuarioId)
    {
        ArgumentNullException.ThrowIfNull(segredo);
        var saida = new byte[Cabecalho + segredo.Length];
        saida[0] = _idAtual;
        var nonce = saida.AsSpan(1, TamanhoNonce);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(_atual, TamanhoTag);
        aes.Encrypt(nonce, segredo, saida.AsSpan(Cabecalho), saida.AsSpan(1 + TamanhoNonce, TamanhoTag), usuarioId.ToByteArray());
        return saida;
    }

    /// <summary>
    /// Decifra o segredo da conta. <c>ComAnterior</c>: foi cifrado com a chave anterior e deve ser regravado com a atual no
    /// próximo código aceito. Cifrado que nenhuma das chaves abre → <see cref="CryptographicException"/>.
    /// </summary>
    public (byte[] Segredo, bool ComAnterior) Decifrar(byte[] cifrado, Guid usuarioId)
    {
        ArgumentNullException.ThrowIfNull(cifrado);
        if (cifrado.Length <= Cabecalho)
            throw new CryptographicException("Segredo cifrado do segundo fator fora do formato.");
        var id = cifrado[0];
        // O id é de um byte: com a colisão (1 em 256) entre a atual e a anterior, a tag do GCM decide qual abre.
        if (id == _idAtual && TentarDecifrar(_atual, cifrado, usuarioId) is { } comAtual)
            return (comAtual, false);
        if (_anterior is not null && id == _idAnterior && TentarDecifrar(_anterior, cifrado, usuarioId) is { } comAnterior)
            return (comAnterior, true);
        throw new CryptographicException("Nenhuma chave do segundo fator decifra este segredo.");
    }

    private static byte[]? TentarDecifrar(byte[] chave, byte[] cifrado, Guid usuarioId)
    {
        var segredo = new byte[cifrado.Length - Cabecalho];
        try
        {
            using var aes = new AesGcm(chave, TamanhoTag);
            aes.Decrypt(
                cifrado.AsSpan(1, TamanhoNonce), cifrado.AsSpan(Cabecalho), cifrado.AsSpan(1 + TamanhoNonce, TamanhoTag), segredo,
                usuarioId.ToByteArray());
            return segredo;
        }
        catch (AuthenticationTagMismatchException)
        {
            return null;
        }
    }

    private static byte IdDa(byte[] chave) => SHA256.HashData(chave)[0];

    private static byte[]? Ler(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
            return null;
        var buffer = new byte[TamanhoChave + 3];
        return Convert.TryFromBase64String(texto.Trim(), buffer, out var lidos) && lidos == TamanhoChave ? buffer[..lidos] : null;
    }
}
