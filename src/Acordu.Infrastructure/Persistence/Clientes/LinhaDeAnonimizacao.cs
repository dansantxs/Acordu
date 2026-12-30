using System.Globalization;
using System.Text.RegularExpressions;
using Acordu.Application.Clientes;

namespace Acordu.Infrastructure.Persistence.Clientes;

/// <summary>
/// Lê de volta a mensagem que o <see cref="RegistroDeAnonimizacao"/> escreve (EventId 700). A linha inteira precisa ser a
/// mensagem: um trecho igual dentro de outro texto do log não vale, porque o comando que a lê apaga dados sem volta.
/// </summary>
public static partial class LinhaDeAnonimizacao
{
    private const string Guia = "[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}";

    /// <summary>Nulo se a linha não está no formato.</summary>
    public static AnonimizacaoFeita? Ler(string? linha)
    {
        var partes = Formato().Match(linha?.Trim('\uFEFF', ' ', '\t', '\r') ?? string.Empty);
        if (!partes.Success
            || !int.TryParse(partes.Groups["numero"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var numero) || numero < 1
            || !DateTimeOffset.TryParseExact(
                partes.Groups["em"].Value, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var em))
            return null;
        return new AnonimizacaoFeita(Id("empresa"), Id("cliente"), Id("contato"), Id("autor"), numero, em.ToUniversalTime());

        Guid Id(string nome) => Guid.ParseExact(partes.Groups[nome].Value, "D");
    }

    [GeneratedRegex(
        $@"\AContato anonimizado: empresa=(?<empresa>{Guia}) cliente=(?<cliente>{Guia}) contato=(?<contato>{Guia}) autor=(?<autor>{Guia}) numero=(?<numero>[0-9]+) em=(?<em>\S+)\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Formato();
}
