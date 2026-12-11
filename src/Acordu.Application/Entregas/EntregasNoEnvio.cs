using System.Globalization;
using Acordu.Application.Common;
using Acordu.Domain.Enums;

namespace Acordu.Application.Entregas;

/// <summary>
/// O campo <c>entregas</c> do envio da resposta (F17c; design D5; contrato §7): a posição (a partir de 0) de cada arquivo
/// marcado como entrega, na ordem dos <c>anexos</c>. Conferido antes de qualquer arquivo subir; qualquer erro é
/// <c>400 validacao</c> em <c>errors.entregas</c> e nada é gravado (F17-08, F17-09).
/// </summary>
public static class EntregasNoEnvio
{
    /// <summary>Nome do campo no multipart e no <c>errors</c> da resposta.</summary>
    public const string Campo = "entregas";

    /// <summary>
    /// Lê os valores do campo como posições: só dígitos (sem sinal, espaço nem separador). Valor que não é inteiro →
    /// <c>400</c> no campo. Nenhum valor → lista vazia.
    /// </summary>
    public static IReadOnlyList<int> Ler(IEnumerable<string?>? valores)
    {
        if (valores is null)
            return [];
        var posicoes = new List<int>();
        foreach (var valor in valores)
        {
            if (!int.TryParse(valor, NumberStyles.None, CultureInfo.InvariantCulture, out var posicao))
            {
                throw ErroDeCampo.Criar(Campo, "Informe a posição do arquivo na mensagem (0 para o primeiro, 1 para o segundo…).");
            }

            posicoes.Add(posicao);
        }

        return posicoes;
    }

    /// <summary>
    /// As regras que dependem da mensagem: só a resposta EXTERNA leva entrega (F17-08), sem posição repetida e só posições
    /// dos arquivos enviados (F17-09).
    /// </summary>
    public static void Validar(IReadOnlyList<int>? posicoes, Visibilidade visibilidade, int arquivos)
    {
        if (posicoes is null || posicoes.Count == 0)
            return;
        if (visibilidade != Visibilidade.Externa)
            throw ErroDeCampo.Criar(Campo, "Só a resposta ao cliente pode ter arquivo marcado como entrega formal.");
        if (posicoes.Distinct().Count() != posicoes.Count)
            throw ErroDeCampo.Criar(Campo, "O mesmo arquivo foi marcado como entrega mais de uma vez.");
        if (posicoes.Any(p => p < 0 || p >= arquivos))
            throw ErroDeCampo.Criar(Campo, "A entrega aponta um arquivo que não está na mensagem.");
    }
}
