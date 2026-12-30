using Acordu.Application.Auditoria;
using Acordu.Application.Clientes;
using Acordu.Infrastructure.MultiTenancy;
using Acordu.Infrastructure.Persistence.Auditoria;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Acordu.Infrastructure.Persistence.Clientes;

/// <summary>
/// Repõe, num banco restaurado de um backup, as anonimizações feitas depois da cópia (F22-68 a F22-74; design do F22, D2). A
/// fonte são as linhas de log de cada uma (<see cref="LinhaDeAnonimizacao"/>). Não é rota nem job: só o comando
/// <c>refazer-anonimizacoes</c> usa. Cada anonimização roda num escopo próprio com o tenant da empresa fixado, sem usuário
/// nem permissão (o sistema agindo, como no <c>ExecutorPorTenant</c>), marcado para valer também na empresa só leitura
/// (<see cref="AcorduDbContext.PermitirReposicaoDeAnonimizacoes"/>), e na própria transação: uma falha não para as outras.
/// </summary>
public sealed class RefazerAnonimizacoes
{
    private readonly IServiceScopeFactory _escopos;

    public RefazerAnonimizacoes(IServiceScopeFactory escopos)
    {
        ArgumentNullException.ThrowIfNull(escopos);
        _escopos = escopos;
    }

    /// <summary>As migrations desta versão que faltam no banco: a cópia pode ser anterior às colunas da anonimização.</summary>
    public async Task<int> MigrationsPendentesAsync(CancellationToken cancellationToken = default)
    {
        await using var escopo = _escopos.CreateAsyncScope();
        var db = escopo.ServiceProvider.GetRequiredService<AcorduDbContext>();
        return (await db.Database.GetPendingMigrationsAsync(cancellationToken)).Count();
    }

    /// <summary>
    /// Refaz todas e informa cada uma. A de número já usado (só acontece se alguém anonimizou no banco restaurado antes do
    /// comando) fica para o fim: o próximo número que ela recebe não pode ser o de outra que ainda vem.
    /// </summary>
    public async Task ExecutarAsync(
        IEnumerable<AnonimizacaoFeita> anonimizacoes, Action<AnonimizacaoRefeita> informar, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(anonimizacoes);
        ArgumentNullException.ThrowIfNull(informar);
        var adiadas = new List<AnonimizacaoFeita>();
        foreach (var anonimizacao in anonimizacoes)
        {
            if (await RefazerAsync(anonimizacao, trocarNumero: false, cancellationToken) is { } refeita)
                informar(refeita);
            else
                adiadas.Add(anonimizacao);
        }

        foreach (var anonimizacao in adiadas)
            informar((await RefazerAsync(anonimizacao, trocarNumero: true, cancellationToken))!);
    }

    /// <summary>Nulo quando o número já é de outro contato e <paramref name="trocarNumero"/> não permite dar o próximo.</summary>
    private async Task<AnonimizacaoRefeita?> RefazerAsync(
        AnonimizacaoFeita feita, bool trocarNumero, CancellationToken cancellationToken)
    {
        try
        {
            await using var escopo = _escopos.CreateAsyncScope();
            escopo.ServiceProvider.GetRequiredService<ContextoTenant>().DefinirEquipe(feita.TenantId);
            var db = escopo.ServiceProvider.GetRequiredService<AcorduDbContext>();
            db.PermitirReposicaoDeAnonimizacoes();

            if (!await db.Tenants.AnyAsync(t => t.Id == feita.TenantId, cancellationToken))
                return new AnonimizacaoRefeita(feita, DesfechoDaReposicao.EmpresaNaoExiste);
            if (await db.Clientes.SingleOrDefaultAsync(c => c.Id == feita.ClienteId, cancellationToken) is not { } cliente)
                return new AnonimizacaoRefeita(feita, DesfechoDaReposicao.ClienteNaoExiste);
            if (cliente.Contatos.FirstOrDefault(c => c.Id == feita.ContatoId) is not { } contato)
                return new AnonimizacaoRefeita(feita, DesfechoDaReposicao.ContatoNaoExiste);
            if (contato.AnonimizadoEm is not null)
                return new AnonimizacaoRefeita(feita, DesfechoDaReposicao.JaEstava);

            var usado = cliente.Contatos.Any(c => c.NumeroAnonimizacao == feita.Numero);
            if (usado && !trocarNumero)
                return null;

            var numero = await escopo.ServiceProvider.GetRequiredService<NucleoDaAnonimizacao>().AnonimizarAsync(
                cliente, contato, versao: null, feita.Em, usado ? null : feita.Numero,
                () => db.Add(RegistroAuditoria.Criar(
                    feita.TenantId, feita.AutorId, AcoesAuditoria.ContatoAnonimizacao, "contato", contato.Id,
                    TrilhaDeAuditoria.Serializar(new { clienteId = cliente.Id }), ip: null, feita.Em)),
                cancellationToken);
            return new AnonimizacaoRefeita(feita, DesfechoDaReposicao.Refeita) { Numero = numero };
        }
        catch (Exception erro) when (erro is not OperationCanceledException)
        {
            return new AnonimizacaoRefeita(feita, DesfechoDaReposicao.Falhou) { Erro = erro };
        }
    }
}

/// <summary>O que aconteceu com uma anonimização a repor.</summary>
public sealed record AnonimizacaoRefeita(AnonimizacaoFeita Pedida, DesfechoDaReposicao Desfecho)
{
    /// <summary>O número do rótulo que ficou, na refeita: outro que não o pedido se ele já era de outro contato.</summary>
    public int? Numero { get; init; }

    /// <summary>Na que falhou. A mensagem pode ter dado pessoal: quem informa mostra só o tipo.</summary>
    public Exception? Erro { get; init; }
}

public enum DesfechoDaReposicao
{
    Refeita,
    JaEstava,
    EmpresaNaoExiste,
    ClienteNaoExiste,
    ContatoNaoExiste,
    Falhou,
}
