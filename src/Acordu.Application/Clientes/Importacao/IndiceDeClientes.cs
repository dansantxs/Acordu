using Acordu.Application.Common;

namespace Acordu.Application.Clientes.Importacao;

/// <summary>
/// A regra de "mesmo cliente" da importação (spec do F21 §2; design, D6), a mesma para os cadastrados e para as linhas
/// repetidas no arquivo: o mesmo documento ou, se um dos lados não tem documento, o mesmo nome. Mesmo nome com documentos
/// diferentes são dois clientes.
/// </summary>
internal sealed class IndiceDeClientes<T>
{
    private readonly Dictionary<string, T> _porDocumento = new(StringComparer.Ordinal);

    private readonly Dictionary<string, T> _porNome = new(StringComparer.Ordinal);

    private readonly Dictionary<string, T> _porNomeSemDocumento = new(StringComparer.Ordinal);

    /// <summary>Entre os que têm o mesmo dado, vale o incluído primeiro.</summary>
    /// <param name="documento">Normalizado pelo domínio; nulo sem documento.</param>
    public void Incluir(string nome, string? documento, T valor)
    {
        var chave = ChaveDeNome.De(nome);
        _porNome.TryAdd(chave, valor);
        if (documento is null)
            _porNomeSemDocumento.TryAdd(chave, valor);
        else
            _porDocumento.TryAdd(documento, valor);
    }

    /// <param name="documento">
    /// O da linha. O inválido não identifica ninguém, mas mostra que a linha tem documento: só casa pelo nome com quem não tem.
    /// </param>
    public Coincidencia<T>? Procurar(string nome, DocumentoDaLinha documento)
    {
        ArgumentNullException.ThrowIfNull(documento);
        if (documento.Valor is { } valor && _porDocumento.TryGetValue(valor, out var peloDocumento))
            return new(peloDocumento, ColunasImportacao.Documento);
        var chave = ChaveDeNome.De(nome);
        return chave.Length > 0 && (documento.Informado ? _porNomeSemDocumento : _porNome).TryGetValue(chave, out var peloNome)
            ? new(peloNome, ColunasImportacao.Nome)
            : null;
    }
}

/// <param name="Coluna">O que coincidiu: Documento ou Nome.</param>
internal sealed record Coincidencia<T>(T Valor, string Coluna);
