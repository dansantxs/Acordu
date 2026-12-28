namespace Acordu.Application.Common;

/// <summary>Entrada inválida num campo do corpo → 400 <c>validacao</c> com o campo em <c>errors</c>.</summary>
public static class ErroDeCampo
{
    /// <param name="campo">Nome do campo como no JSON (camelCase).</param>
    public static ArgumentException Criar(string campo, string mensagem) => new(mensagem, campo);

    /// <summary>
    /// A mensagem do erro sem o sufixo "(Parameter 'x')" do .NET. É a única limpeza: a resposta de erro da Api e a prévia da
    /// importação mostram o mesmo texto para o mesmo valor (F21-16).
    /// </summary>
    public static string Mensagem(ArgumentException erro)
    {
        ArgumentNullException.ThrowIfNull(erro);
        var mensagem = erro.Message.Split('\n')[0];
        if (erro.ParamName is { } campo)
            mensagem = mensagem.Replace($" (Parameter '{campo}')", "", StringComparison.Ordinal);
        return mensagem.Trim();
    }
}
