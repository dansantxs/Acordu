using System.Text.RegularExpressions;
using Acordu.Application.Common;
using Acordu.Domain.Common;

namespace Acordu.Application.Clientes.Importacao;

/// <summary>O documento de uma linha, conferido pela regra do cadastro (RF-CLI-01).</summary>
/// <param name="Informado">A coluna tem valor, válido ou não.</param>
/// <param name="Valor">Normalizado; nulo se vazio ou inválido.</param>
/// <param name="Erro">A mensagem do cadastro, com a sugestão quando parece estrago da planilha (F21-19).</param>
internal sealed partial record DocumentoDaLinha(bool Informado, string? Valor, string? Erro)
{
    private const int TamanhoCpf = 11;

    private const int TamanhoCnpj = 14;

    public static DocumentoDaLinha Ler(string texto)
    {
        try
        {
            var valor = Documento.Normalizar(texto, ColunasImportacao.Documento);
            return new(valor is not null, valor, null);
        }
        catch (ArgumentException e)
        {
            var mensagem = ErroDeCampo.Mensagem(e);
            return new(true, null, EstragadoPelaPlanilha(texto.Trim())
                ? $"{mensagem} A planilha pode ter mudado o número: formate a coluna como texto e escreva o documento de novo."
                : mensagem);
        }
    }

    /// <summary>
    /// Notação científica, ou os zeros à esquerda perdidos: dígitos de menos ou 11 que só valem como CNPJ. O valor não é
    /// corrigido, só explicado.
    /// </summary>
    private static bool EstragadoPelaPlanilha(string texto)
    {
        if (NotacaoCientifica().IsMatch(texto))
            return true;
        if (!texto.All(char.IsAsciiDigit) || texto.Length >= TamanhoCnpj)
            return false;
        return texto.Length != TamanhoCpf || Valido(texto.PadLeft(TamanhoCnpj, '0'));
    }

    private static bool Valido(string documento)
    {
        try
        {
            return Documento.Normalizar(documento, ColunasImportacao.Documento) is not null;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    [GeneratedRegex(@"^\d+([.,]\d+)?E[+-]?\d+\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NotacaoCientifica();
}
