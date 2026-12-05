namespace Acordu.Application.Abstractions;

/// <summary>
/// Object storage dos anexos (segurança §7): bucket privado, chave sem o nome original. O download é por URL pré-assinada
/// de curta duração, sempre como <c>attachment</c>.
/// </summary>
public interface IArmazenamentoArquivos
{
    Task EnviarAsync(string chave, Stream conteudo, long tamanhoBytes, string tipoConteudo, CancellationToken cancellationToken = default);

    /// <summary>
    /// Copia o objeto de <paramref name="origem"/> para <paramref name="destino"/> no mesmo bucket, sem passar o conteúdo
    /// pela API (a conversão da triagem leva os anexos à chave da solicitação; design do F15, D10). A origem fica.
    /// </summary>
    Task CopiarAsync(string origem, string destino, CancellationToken cancellationToken = default);

    /// <summary>Remove o objeto (idempotente).</summary>
    Task RemoverAsync(string chave, CancellationToken cancellationToken = default);

    /// <summary>URL de download que vale por <paramref name="validade"/>, com o nome original no Content-Disposition.</summary>
    Uri UrlDeDownload(string chave, string nomeArquivo, string tipoConteudo, TimeSpan validade);
}
