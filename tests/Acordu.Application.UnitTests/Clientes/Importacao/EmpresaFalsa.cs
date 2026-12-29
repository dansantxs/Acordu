using Acordu.Application.Clientes.Importacao;

namespace Acordu.Application.UnitTests.Clientes.Importacao;

/// <summary>A empresa que a importação lê, em memória, com a ordem das chamadas.</summary>
internal sealed class EmpresaFalsa : IImportacaoClientes
{
    private readonly List<ClienteCadastrado> _clientes = [];

    private readonly List<ContatoCadastrado> _contatosAtivos = [];

    public List<PessoaDaEquipe> Equipe { get; } = [];

    public List<string> Chamadas { get; } = [];

    public int Leituras => Chamadas.Count(c => c != "trava");

    public ClienteCadastrado Cliente(string nome, string? documento = null, bool ativo = true)
    {
        var cliente = new ClienteCadastrado(Guid.NewGuid(), nome, documento, ativo);
        _clientes.Add(cliente);
        return cliente;
    }

    public void ContatoAtivo(ClienteCadastrado cliente, string email) => _contatosAtivos.Add(new(cliente.Id, email));

    public Task TravarAsync(CancellationToken cancellationToken = default)
    {
        Chamadas.Add("trava");
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ClienteCadastrado>> ClientesAsync(CancellationToken cancellationToken = default)
    {
        Chamadas.Add("clientes");
        return Task.FromResult<IReadOnlyList<ClienteCadastrado>>(_clientes);
    }

    public Task<IReadOnlyList<ContatoCadastrado>> ContatosAtivosAsync(
        IReadOnlyCollection<Guid> clientes, CancellationToken cancellationToken = default)
    {
        Chamadas.Add("contatos");
        return Task.FromResult<IReadOnlyList<ContatoCadastrado>>([.. _contatosAtivos.Where(c => clientes.Contains(c.ClienteId))]);
    }

    public Task<IReadOnlyList<PessoaDaEquipe>> EquipeAsync(CancellationToken cancellationToken = default)
    {
        Chamadas.Add("equipe");
        return Task.FromResult<IReadOnlyList<PessoaDaEquipe>>(Equipe);
    }
}
