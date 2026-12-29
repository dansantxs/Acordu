using Acordu.Application.Clientes.Importacao;
using Acordu.Domain.Entities;

namespace Acordu.Application.UnitTests.Clientes.Importacao;

/// <summary>A empresa que a importação lê, em memória, com a ordem das chamadas.</summary>
internal sealed class EmpresaFalsa : IImportacaoClientes
{
    private readonly List<ClienteCadastrado> _clientes = [];

    private readonly List<ContatoCadastrado> _contatosAtivos = [];

    public List<PessoaDaEquipe> Equipe { get; } = [];

    public List<string> Chamadas { get; } = [];

    /// <summary>Os clientes que a confirmação de contatos carregou para gravar.</summary>
    public List<Cliente> Carregados { get; } = [];

    /// <summary>Contatos que alguém cadastra à mão logo antes de a confirmação carregar os clientes.</summary>
    public List<ContatoCadastrado> CadastradosNoMeio { get; } = [];

    /// <summary>O cliente que some entre a lista e o carregamento.</summary>
    public Guid? SumidoNoMeio { get; set; }

    /// <summary>O cliente que alguém inativa entre a lista e o carregamento.</summary>
    public Guid? InativadoNoMeio { get; set; }

    /// <summary>A falha da gravação que esta empresa reconhece como o contato cadastrado ao mesmo tempo.</summary>
    public Exception? FalhaDoContatoSimultaneo { get; set; }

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

    public Task<IReadOnlyList<Cliente>> ClientesComContatosAsync(
        IReadOnlyCollection<Guid> clientes, CancellationToken cancellationToken = default)
    {
        Chamadas.Add("clientes com contatos");
        foreach (var c in _clientes.Where(c => clientes.Contains(c.Id) && c.Id != SumidoNoMeio))
        {
            var cliente = Domain.Entities.Cliente.Criar(c.Id, Guid.NewGuid(), c.Nome, c.Documento, null);
            foreach (var contato in _contatosAtivos.Concat(CadastradosNoMeio).Where(x => x.ClienteId == c.Id))
                cliente.AdicionarContato("Cadastrado", contato.Email, "1", null);
            if (!c.Ativo || c.Id == InativadoNoMeio)
                cliente.Inativar();
            Carregados.Add(cliente);
        }

        return Task.FromResult<IReadOnlyList<Cliente>>(Carregados);
    }

    public bool ContatoSimultaneo(Exception excecao) => ReferenceEquals(excecao, FalhaDoContatoSimultaneo);

    public Task<IReadOnlyList<PessoaDaEquipe>> EquipeAsync(CancellationToken cancellationToken = default)
    {
        Chamadas.Add("equipe");
        return Task.FromResult<IReadOnlyList<PessoaDaEquipe>>(Equipe);
    }
}
