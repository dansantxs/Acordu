using Acordu.Application.Anexos;
using Acordu.Application.Clientes.Importacao;
using Acordu.Application.Common.Csv;

namespace Acordu.Api.Endpoints;

/// <summary>
/// O arquivo do formulário de uma importação (design do F21, §1.4), comum à prévia e à confirmação: só em memória, com o
/// corpo limitado ao arquivo e à folga do envelope multipart.
/// </summary>
internal static class EnvioDeImportacao
{
    /// <summary>O tamanho máximo do arquivo e 64 KB de envelope.</summary>
    public const int TamanhoMaximoCorpo = LeituraDoArquivo.TamanhoMaximoBytes + (64 * 1024);

    /// <summary>Os arquivos do campo <c>arquivo</c>; vazio quando o corpo não é um formulário que dê para ler (F21-76).</summary>
    public static async Task<IReadOnlyList<ArquivoRecebido>> LerAsync(HttpRequest requisicao, CancellationToken cancellationToken)
    {
        try
        {
            var formulario = await FormularioComAnexos.LerAsync(
                requisicao, LeituraDoArquivo.Campo, TamanhoMaximoCorpo, cancellationToken, limiteDeMemoria: TamanhoMaximoCorpo);
            return formulario?.Arquivos ?? [];
        }
        catch (BadHttpRequestException e) when (e.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            // O teto do Kestrel fala em anexos no ManipuladorExcecoes; aqui a recusa é a mesma do arquivo acima do limite.
            throw new CsvGrandeDemaisException();
        }
        catch (Exception e) when (e is InvalidDataException or (IOException and not BadHttpRequestException))
        {
            // Multipart sem delimitador ou cortado: para quem envia, não chegou arquivo nenhum.
            return [];
        }
    }
}
