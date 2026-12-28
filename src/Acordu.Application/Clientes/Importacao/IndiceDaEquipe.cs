using Acordu.Application.Common;

namespace Acordu.Application.Clientes.Importacao;

/// <summary>A equipe pelo nome, para a coluna Responsável (F21-24, F21-25). Nome de duas pessoas não identifica nenhuma.</summary>
internal sealed class IndiceDaEquipe(IEnumerable<PessoaDaEquipe> pessoas)
{
    private readonly ILookup<string, Guid> _porNome =
        pessoas.ToLookup(p => ChaveDeNome.De(p.Nome), p => p.Id, StringComparer.Ordinal);

    /// <summary>O Id da pessoa, ou por que o nome não serve; os dois nulos com a coluna vazia.</summary>
    public (Guid? Id, string? Erro) Procurar(string nome)
    {
        if (string.IsNullOrWhiteSpace(nome))
            return (null, null);
        var ids = _porNome[ChaveDeNome.De(nome)].Take(2).ToList();
        return ids.Count switch
        {
            0 => (null, "Não há ninguém da equipe com este nome. Corrija o nome ou deixe a coluna vazia."),
            1 => (ids[0], null),
            _ => (null, "Mais de uma pessoa da equipe tem este nome. Deixe a coluna vazia e escolha o responsável depois, no cadastro do cliente."),
        };
    }
}
