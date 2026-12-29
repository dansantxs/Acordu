using Acordu.Domain.Entities;

namespace Acordu.Application.Clientes.Importacao;

/// <summary>
/// O que a importação lê da empresa do contexto (design do F21, D6): cada leitura é uma consulta só, qualquer que seja o
/// tamanho do arquivo. E a trava que põe em fila as confirmações da empresa (D8).
/// </summary>
public interface IImportacaoClientes
{
    /// <summary>
    /// Espera as outras confirmações da mesma empresa e segura as próximas até o fim da transação da unidade de trabalho,
    /// que começa aqui (F21-43). O que decide a gravação é lido depois dela.
    /// </summary>
    Task TravarAsync(CancellationToken cancellationToken = default);

    /// <summary>Os clientes da empresa, ativos primeiro, menos os de exemplo (F21-74).</summary>
    Task<IReadOnlyList<ClienteCadastrado>> ClientesAsync(CancellationToken cancellationToken = default);

    /// <summary>Os contatos ativos dos clientes dados; os inativos não contam para "já existe" (F21-36).</summary>
    Task<IReadOnlyList<ContatoCadastrado>> ContatosAtivosAsync(
        IReadOnlyCollection<Guid> clientes, CancellationToken cancellationToken = default);

    /// <summary>
    /// Os clientes dados, com todos os contatos, para a confirmação conferir e gravar sobre a mesma leitura: um contato
    /// cadastrado à mão depois dela só pode esbarrar no banco (<see cref="ContatoSimultaneo"/>).
    /// </summary>
    Task<IReadOnlyList<Cliente>> ClientesComContatosAsync(
        IReadOnlyCollection<Guid> clientes, CancellationToken cancellationToken = default);

    /// <summary>As pessoas da equipe; contato do portal não conta (F21-51).</summary>
    Task<IReadOnlyList<PessoaDaEquipe>> EquipeAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// A gravação esbarrou no índice único dos contatos ativos (cliente e e-mail): alguém gravou o mesmo contato pela ficha
    /// durante a importação, que não o segura na trava (design do F21, D8; F21-70).
    /// </summary>
    bool ContatoSimultaneo(Exception excecao);
}

/// <param name="Documento">Como o domínio o guarda: sem pontuação e em maiúsculas.</param>
public sealed record ClienteCadastrado(Guid Id, string Nome, string? Documento, bool Ativo);

/// <summary>O que identifica um contato na importação: o cliente e o e-mail (RF-CLI-02).</summary>
/// <param name="Email">Como o domínio o guarda: em minúsculas.</param>
public sealed record ContatoCadastrado(Guid ClienteId, string Email);

public sealed record PessoaDaEquipe(Guid Id, string Nome);
