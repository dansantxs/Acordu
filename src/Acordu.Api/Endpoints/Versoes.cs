using System.Globalization;
using Acordu.Application.Common;
using Microsoft.Net.Http.Headers;

namespace Acordu.Api.Endpoints;

/// <summary>Leitura do <c>If-Match</c> (convenções §4): a versão recebida no recurso, com ou sem aspas; outra coisa → <c>400</c> em <c>errors</c>.</summary>
internal static class Versoes
{
    public static string? IfMatch(HttpRequest requisicao)
    {
        var valor = requisicao.Headers[HeaderNames.IfMatch].ToString().Trim();
        if (valor.Length == 0)
            return null;
        if (valor.StartsWith("W/", StringComparison.Ordinal))
            valor = valor[2..];
        valor = valor.Trim('"');
        return uint.TryParse(valor, NumberStyles.None, CultureInfo.InvariantCulture, out _)
            ? valor
            : throw ErroDeCampo.Criar("If-Match", "If-Match deve trazer a versão recebida no recurso.");
    }
}
