using Acordu.Application.Abstractions;
using Acordu.Application.AcessosPortal;
using Acordu.Application.Common;
using Acordu.Domain.Entities;

namespace Acordu.Application.Clientes;

/// <summary>
/// O que anonimizar faz, sem perguntar quem pediu (design do F22, §1.3): apaga os dados de identificação, corta o acesso ao
/// portal, os convites e os links, e apaga a conta sem outro uso, numa transação só. Quem confere a permissão é quem chama: a
/// ação da equipe (<see cref="AnonimizacaoDeContato"/>); o comando de manutenção que refaz depois de uma restauração
/// (<c>refazer-anonimizacoes</c>) não tem usuário.
/// </summary>
public sealed class NucleoDaAnonimizacao
{
    private readonly IControleVersao _versoes;
    private readonly ITravaDaConta _trava;
    private readonly IContasDoContato _contas;
    private readonly RevogacaoAcessoPortal _revogacao;
    private readonly IUnitOfWork _unidade;
    private readonly IContatosSimultaneos _simultaneos;

    public NucleoDaAnonimizacao(
        IControleVersao versoes,
        ITravaDaConta trava,
        IContasDoContato contas,
        RevogacaoAcessoPortal revogacao,
        IUnitOfWork unidade,
        IContatosSimultaneos simultaneos)
    {
        ArgumentNullException.ThrowIfNull(versoes);
        ArgumentNullException.ThrowIfNull(trava);
        ArgumentNullException.ThrowIfNull(contas);
        ArgumentNullException.ThrowIfNull(revogacao);
        ArgumentNullException.ThrowIfNull(unidade);
        ArgumentNullException.ThrowIfNull(simultaneos);
        _versoes = versoes;
        _trava = trava;
        _contas = contas;
        _revogacao = revogacao;
        _unidade = unidade;
        _simultaneos = simultaneos;
    }

    /// <summary>Grava tudo e devolve o número do rótulo. O contato ainda não pode estar anonimizado.</summary>
    /// <param name="versao">A versão do cliente que a pessoa viu; nula, a que acabou de ser lida.</param>
    /// <param name="numero">O número a repor; nulo, o próximo do cliente.</param>
    /// <param name="registrarNaTrilha">Chamado antes de gravar, para o registro ir na mesma transação.</param>
    public async Task<int> AnonimizarAsync(
        Cliente cliente,
        Contato contato,
        string? versao,
        DateTimeOffset em,
        int? numero,
        Action registrarNaTrilha,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cliente);
        ArgumentNullException.ThrowIfNull(contato);
        ArgumentNullException.ThrowIfNull(registrarNaTrilha);

        // Conferida e mudada mesmo sem If-Match (design do F22, D5): duas anonimizações no mesmo cliente, até de contatos
        // diferentes, escolheriam o mesmo número, e quem tem a ficha aberta de antes relê.
        _versoes.Esperar(cliente, versao ?? _versoes.Versao(cliente));

        // Uma conta que entre ou saia do contato depois desta leitura muda a versão dele, e a gravação vira 409.
        var candidatas = await _contas.CandidatasAsync(cliente, contato, cancellationToken);
        foreach (var conta in candidatas)
            await _trava.TravarAsync(conta, cancellationToken);

        // Antes do domínio, que apaga o UsuarioId de que a revogação precisa.
        var ligada = contato.UsuarioId;
        await _revogacao.RevogarAsync(cliente, contato.Id, cancellationToken);
        await _contas.ApagarSemOutroUsoAsync(candidatas, cliente, contato.Id, ligada, cancellationToken);
        cliente.AnonimizarContato(contato.Id, em, numero);
        registrarNaTrilha();
        try
        {
            await _unidade.SalvarAsync(cancellationToken);
        }
        catch (Exception excecao) when (_simultaneos.NumeroGravadoNoMeio(excecao))
        {
            throw new ListaDesatualizadaException("O recurso foi alterado por outra requisição. Recarregue e tente de novo.", excecao);
        }

        return contato.NumeroAnonimizacao!.Value;
    }
}
