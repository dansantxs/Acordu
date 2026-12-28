namespace Acordu.Application.Clientes.Importacao;

/// <summary>
/// O que a importação lê da empresa do contexto (design do F21, D6): cada método é uma consulta só, qualquer que seja o
/// tamanho do arquivo.
/// </summary>
public interface IImportacaoClientes
{
    /// <summary>Os clientes da empresa, ativos primeiro, menos os de exemplo (F21-74).</summary>
    Task<IReadOnlyList<ClienteCadastrado>> ClientesAsync(CancellationToken cancellationToken = default);

    /// <summary>As pessoas da equipe; contato do portal não conta (F21-51).</summary>
    Task<IReadOnlyList<PessoaDaEquipe>> EquipeAsync(CancellationToken cancellationToken = default);
}

/// <param name="Documento">Como o domínio o guarda: sem pontuação e em maiúsculas.</param>
public sealed record ClienteCadastrado(Guid Id, string Nome, string? Documento, bool Ativo);

public sealed record PessoaDaEquipe(Guid Id, string Nome);
