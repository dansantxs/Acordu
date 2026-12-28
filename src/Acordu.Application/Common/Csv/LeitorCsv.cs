using System.Text;

namespace Acordu.Application.Common.Csv;

/// <summary>
/// Leitor de CSV (convenções §3, "Importação CSV"; design do F21, D4 e D11), par do <see cref="EscritorCsv"/>: RFC 4180 com
/// o separador escolhido por quem chama e quebra de linha <c>\r\n</c>, <c>\n</c> ou <c>\r</c>. As aspas só valem no começo
/// do campo; no meio dele são texto. O apóstrofo que o escritor põe antes de um início de fórmula sai; qualquer outro
/// fica (<c>'Kombi</c>).
/// </summary>
public sealed class LeitorCsv
{
    private readonly string _texto;

    private readonly char _separador;

    private int _posicao;

    private int _numero;

    public LeitorCsv(string texto, char separador)
    {
        ArgumentNullException.ThrowIfNull(texto);
        _texto = texto;
        _separador = separador;
    }

    /// <summary>Número do registro em que abriram aspas que o arquivo nunca fecha; nulo enquanto isso não acontece.</summary>
    public int? LinhaDasAspasAbertas { get; private set; }

    /// <summary>O próximo registro, ou nulo no fim do arquivo ou nas aspas abertas (<see cref="LinhaDasAspasAbertas"/>).</summary>
    public RegistroCsv? Ler()
    {
        if (LinhaDasAspasAbertas is not null || _posicao >= _texto.Length)
            return null;
        _numero++;
        var campos = new List<string>();
        while (true)
        {
            if (LerCampo() is not { } campo)
            {
                LinhaDasAspasAbertas = _numero;
                return null;
            }

            campos.Add(SemApostrofo(campo));
            if (_posicao >= _texto.Length)
                break;
            var fim = _texto[_posicao++];
            if (fim == _separador)
                continue;
            if (fim == '\r' && _posicao < _texto.Length && _texto[_posicao] == '\n')
                _posicao++;
            break;
        }

        return new RegistroCsv(_numero, campos);
    }

    /// <summary>Lê até o separador ou a quebra de linha, sem consumi-los; nulo se o arquivo acaba dentro das aspas.</summary>
    private string? LerCampo()
    {
        if (_posicao >= _texto.Length || _texto[_posicao] != '"')
            return SemAspas();

        var campo = new StringBuilder();
        _posicao++;
        while (true)
        {
            var aspas = _texto.IndexOf('"', _posicao);
            if (aspas < 0)
                return null;
            campo.Append(_texto, _posicao, aspas - _posicao);
            _posicao = aspas + 1;
            if (_posicao >= _texto.Length || _texto[_posicao] != '"')
                break;
            campo.Append('"');
            _posicao++;
        }

        // Texto entre o fecho das aspas e o separador: fica, como nas planilhas.
        return campo.Append(SemAspas()).ToString();
    }

    private string SemAspas()
    {
        var fim = _texto.AsSpan(_posicao).IndexOfAny(_separador, '\r', '\n');
        var campo = fim < 0 ? _texto[_posicao..] : _texto.Substring(_posicao, fim);
        _posicao += campo.Length;
        return campo;
    }

    private static string SemApostrofo(string campo) =>
        campo.Length > 1 && campo[0] == '\'' && EscritorCsv.IniciaFormula(campo[1]) ? campo[1..] : campo;
}
