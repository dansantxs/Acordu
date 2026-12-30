using Acordu.Application.Abstractions;
using Acordu.Application.Common;
using Acordu.Domain.Acesso;
using Acordu.Domain.Entities;
using Acordu.Domain.Exceptions;

namespace Acordu.Application.Clientes;

/// <summary>
/// O que a janela de confirmação mostra antes de anonimizar um contato (F22-56 a F22-58; design do F22, D7). Só lê, então vale
/// também na empresa só leitura. Nada aqui diz o que vai acontecer com a conta do portal nem se a pessoa está em outra empresa
/// (F22-28): por isso não usa o <see cref="IContasDoContato"/>.
/// </summary>
public sealed class PreviaDaAnonimizacao
{
    private readonly ITenantContext _contexto;
    private readonly IRepositorio<Cliente> _clientes;
    private readonly IConsultasCliente _consultas;

    public PreviaDaAnonimizacao(ITenantContext contexto, IRepositorio<Cliente> clientes, IConsultasCliente consultas)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(clientes);
        ArgumentNullException.ThrowIfNull(consultas);
        _contexto = contexto;
        _clientes = clientes;
        _consultas = consultas;
    }

    public async Task<PreviaAnonimizacaoDto> ObterAsync(Guid clienteId, Guid contatoId, CancellationToken cancellationToken = default)
    {
        _contexto.Exigir(Permissoes.ClienteGerenciar);
        var cliente = await _clientes.ObterPorIdAsync(clienteId, cancellationToken)
            ?? throw new NaoEncontradoException("Cliente não encontrado.");
        var contato = cliente.Contatos.FirstOrDefault(c => c.Id == contatoId)
            ?? throw new NaoEncontradoException("Contato não encontrado.");
        if (contato.AnonimizadoEm is not null)
            throw new TransicaoInvalidaException("Este contato já foi anonimizado.");

        return await _consultas.PreverAnonimizacaoAsync(cliente.Id, contato.Id, contato.Email, cancellationToken);
    }
}
