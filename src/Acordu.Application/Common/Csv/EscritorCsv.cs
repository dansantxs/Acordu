using System.Text;

namespace Acordu.Application.Common.Csv;

/// <summary>
/// Escritor de CSV de formato fixo (convenções §3, "Exportação CSV"; design do F16, D5), sem pacote: UTF-8 com BOM,
/// separador <c>;</c> e quebra de linha <c>\r\n</c>, que o Excel em português abre direto nas colunas. Campo com
/// <c>;</c>, aspas, <c>\r</c> ou <c>\n</c> sai entre aspas, com as aspas duplicadas (RFC 4180). Campo de
/// <b>texto</b> (<see cref="Texto"/>: nomes vindos de quem usa) que começa por <c>=</c>, <c>+</c>, <c>-</c>,
/// <c>@</c>, tabulação ou <c>\r</c> ganha um apóstrofo na frente, para a planilha mostrar o texto em vez de executar
/// uma fórmula (OWASP, injeção de fórmula em CSV). Valores gerados pela API (<see cref="Valor"/>: números, horas,
/// datas, rótulos fixos) nunca passam por essa regra.
/// </summary>
public sealed class EscritorCsv
{
    public const char Separador = ';';

    private const string QuebraDeLinha = "\r\n";

    private static readonly char[] Inicios = ['=', '+', '-', '@', '\t', '\r'];

    private static readonly char[] Especiais = [Separador, '"', '\r', '\n'];

    private readonly StringBuilder _texto = new();

    private bool _inicioDaLinha = true;

    /// <summary>Caractere que, no começo do campo, a planilha leria como fórmula. O <see cref="LeitorCsv"/> usa a mesma lista.</summary>
    internal static bool IniciaFormula(char caractere) => Array.IndexOf(Inicios, caractere) >= 0;

    /// <summary>Campo de texto livre (nome de pessoa, de cliente): neutralizado contra fórmula e citado se preciso.</summary>
    public EscritorCsv Texto(string? valor)
    {
        var campo = valor ?? string.Empty;
        if (campo.Length > 0 && IniciaFormula(campo[0]))
            campo = "'" + campo;
        return Campo(campo);
    }

    /// <summary>Valor gerado pela API (número, hora, data, rótulo fixo): só citado se preciso, nunca com apóstrofo.</summary>
    public EscritorCsv Valor(string? valor) => Campo(valor ?? string.Empty);

    /// <summary>Número inteiro na cultura invariante (sem separador de milhar); nulo sai vazio.</summary>
    public EscritorCsv Numero(int? valor) =>
        Campo(valor?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty);

    /// <summary>Campos vazios, para manter as colunas alinhadas.</summary>
    public EscritorCsv Vazios(int quantidade)
    {
        for (var i = 0; i < quantidade; i++)
            Campo(string.Empty);
        return this;
    }

    /// <summary>Fecha a linha atual com <c>\r\n</c>.</summary>
    public EscritorCsv FimDaLinha()
    {
        _texto.Append(QuebraDeLinha);
        _inicioDaLinha = true;
        return this;
    }

    /// <summary>O arquivo em UTF-8 com BOM.</summary>
    public byte[] ParaBytes()
    {
        var preambulo = Encoding.UTF8.GetPreamble();
        var corpo = Encoding.UTF8.GetBytes(_texto.ToString());
        var bytes = new byte[preambulo.Length + corpo.Length];
        preambulo.CopyTo(bytes, 0);
        corpo.CopyTo(bytes, preambulo.Length);
        return bytes;
    }

    /// <summary>O texto, sem o BOM (para os testes e para quem já escreve num fluxo com o BOM).</summary>
    public override string ToString() => _texto.ToString();

    /// <summary>Tempo em minutos como <c>hh:mm</c>, horas sem limite de 24 (<c>152:30</c>) e sinal no negativo (<c>-01:00</c>).</summary>
    public static string HorasEMinutos(int minutos)
    {
        var absoluto = Math.Abs((long)minutos);
        var texto = string.Create(
            System.Globalization.CultureInfo.InvariantCulture, $"{absoluto / 60:00}:{absoluto % 60:00}");
        return minutos < 0 ? "-" + texto : texto;
    }

    private EscritorCsv Campo(string campo)
    {
        if (!_inicioDaLinha)
            _texto.Append(Separador);
        _inicioDaLinha = false;
        if (campo.IndexOfAny(Especiais) >= 0)
            _texto.Append('"').Append(campo.Replace("\"", "\"\"", StringComparison.Ordinal)).Append('"');
        else
            _texto.Append(campo);
        return this;
    }
}
