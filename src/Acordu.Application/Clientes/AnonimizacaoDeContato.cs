using Acordu.Application.Abstractions;
using Acordu.Application.AcessosPortal;
using Acordu.Application.Auditoria;
using Acordu.Application.Common;
using Acordu.Domain.Acesso;
using Acordu.Domain.Entities;

namespace Acordu.Application.Clientes;

/// <summary>
/// Anonimiza um contato a pedido do titular (RF-CLI-12, F22; design do F22, D3 a D5 e D7): apaga os dados de identificação,
/// corta o acesso ao portal, os convites e os links, e deixa um registro na trilha, tudo numa transação. Não tem volta.
/// </summary>
public sealed class AnonimizacaoDeContato
{
    private readonly ITenantContext _contexto;
    private readonly IRepositorio<Cliente> _clientes;
    private readonly IControleVersao _versoes;
    private readonly ITravaDaConta _trava;
    private readonly RevogacaoAcessoPortal _revogacao;
    private readonly RelogioDoTenant _relogio;
    private readonly IAuditoria _auditoria;
    private readonly IUnitOfWork _unidade;
    private readonly IContatosSimultaneos _simultaneos;
    private readonly IRegistroDeAnonimizacao _registro;

    public AnonimizacaoDeContato(
        ITenantContext contexto,
        IRepositorio<Cliente> clientes,
        IControleVersao versoes,
        ITravaDaConta trava,
        RevogacaoAcessoPortal revogacao,
        RelogioDoTenant relogio,
        IAuditoria auditoria,
        IUnitOfWork unidade,
        IContatosSimultaneos simultaneos,
        IRegistroDeAnonimizacao registro)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(clientes);
        ArgumentNullException.ThrowIfNull(versoes);
        ArgumentNullException.ThrowIfNull(trava);
        ArgumentNullException.ThrowIfNull(revogacao);
        ArgumentNullException.ThrowIfNull(relogio);
        ArgumentNullException.ThrowIfNull(auditoria);
        ArgumentNullException.ThrowIfNull(unidade);
        ArgumentNullException.ThrowIfNull(simultaneos);
        ArgumentNullException.ThrowIfNull(registro);
        _contexto = contexto;
        _clientes = clientes;
        _versoes = versoes;
        _trava = trava;
        _revogacao = revogacao;
        _relogio = relogio;
        _auditoria = auditoria;
        _unidade = unidade;
        _simultaneos = simultaneos;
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

        // Conferida e mudada mesmo sem If-Match (design do F22, D5): duas anonimizações no mesmo cliente, até de contatos
        // diferentes, escolheriam o mesmo número, e quem tem a ficha aberta de antes relê.
        _versoes.Esperar(cliente, versao ?? _versoes.Versao(cliente));
        if (contato.UsuarioId is { } conta)
            await _trava.TravarAsync(conta, cancellationToken);

        // Antes do domínio, que apaga o UsuarioId de que a revogação precisa.
        await _revogacao.RevogarAsync(cliente, contato.Id, cancellationToken);
        var agora = _relogio.Agora;
        cliente.AnonimizarContato(contato.Id, agora);
        _auditoria.Registrar(AcoesAuditoria.ContatoAnonimizacao, "contato", contato.Id, new { clienteId = cliente.Id });
        try
        {
            await _unidade.SalvarAsync(cancellationToken);
        }
        catch (Exception excecao) when (_simultaneos.NumeroGravadoNoMeio(excecao))
        {
            throw new ListaDesatualizadaException("O recurso foi alterado por outra requisição. Recarregue e tente de novo.", excecao);
        }

        _registro.Registrar(new AnonimizacaoFeita(
            cliente.TenantId, cliente.Id, contato.Id, _contexto.UsuarioId!.Value, contato.NumeroAnonimizacao!.Value, agora));
    }
}
