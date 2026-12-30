using Acordu.Application.Abstractions;
using Acordu.Application.Auditoria;
using Acordu.Application.Common;
using Acordu.Domain.Acesso;
using Acordu.Domain.Entities;

namespace Acordu.Application.Clientes;

/// <summary>
/// Anonimiza um contato a pedido do titular (RF-CLI-12, F22; design do F22, D3 a D5 e D7): a ação da equipe, com a permissão,
/// o <c>404</c>, a trilha de quem pediu e a linha de log. O que ela faz está no <see cref="NucleoDaAnonimizacao"/>. Não tem
/// volta.
/// </summary>
public sealed class AnonimizacaoDeContato
{
    private readonly ITenantContext _contexto;
    private readonly IRepositorio<Cliente> _clientes;
    private readonly NucleoDaAnonimizacao _nucleo;
    private readonly RelogioDoTenant _relogio;
    private readonly IAuditoria _auditoria;
    private readonly IRegistroDeAnonimizacao _registro;

    public AnonimizacaoDeContato(
        ITenantContext contexto,
        IRepositorio<Cliente> clientes,
        NucleoDaAnonimizacao nucleo,
        RelogioDoTenant relogio,
        IAuditoria auditoria,
        IRegistroDeAnonimizacao registro)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(clientes);
        ArgumentNullException.ThrowIfNull(nucleo);
        ArgumentNullException.ThrowIfNull(relogio);
        ArgumentNullException.ThrowIfNull(auditoria);
        ArgumentNullException.ThrowIfNull(registro);
        _contexto = contexto;
        _clientes = clientes;
        _nucleo = nucleo;
        _relogio = relogio;
        _auditoria = auditoria;
        _registro = registro;
    }

    /// <summary>Em contato já anonimizado não faz nada, qualquer que seja a versão: repetir o pedido é seguro (F22-07).</summary>
    public async Task AnonimizarAsync(Guid clienteId, Guid contatoId, string? versao, CancellationToken cancellationToken = default)
    {
        _contexto.Exigir(Permissoes.ClienteGerenciar);
        var cliente = await _clientes.ObterPorIdAsync(clienteId, cancellationToken)
            ?? throw new NaoEncontradoException("Cliente não encontrado.");
        var contato = cliente.Contatos.FirstOrDefault(c => c.Id == contatoId)
            ?? throw new NaoEncontradoException("Contato não encontrado.");
        if (contato.AnonimizadoEm is not null)
            return;

        var agora = _relogio.Agora;
        var numero = await _nucleo.AnonimizarAsync(
            cliente, contato, versao, agora, numero: null,
            () => _auditoria.Registrar(AcoesAuditoria.ContatoAnonimizacao, "contato", contato.Id, new { clienteId = cliente.Id }),
            cancellationToken);

        _registro.Registrar(new AnonimizacaoFeita(
            cliente.TenantId, cliente.Id, contato.Id, _contexto.UsuarioId!.Value, numero, agora));
    }
}
