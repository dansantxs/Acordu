using Acordu.Application.Abstractions;
using Acordu.Application.EntradaEmail;
using Acordu.Infrastructure.MultiTenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Acordu.Infrastructure.Persistence.EntradaEmail;

/// <summary>
/// Passo <c>expurgo-email-entrada</c> do job diário (spec do F15, F15-108; design D6 e D16; ADR 0016, item 11): apaga o
/// registro de entrada (<see cref="Domain.Entities.EmailRecebido"/>) com mais de <see cref="OpcoesEmailEntrada.DiasRegistro"/>
/// dias (padrão 7), de todos os tenants de uma vez, inclusive os só leitura. É expurgo de retenção de dado pessoal, como
/// <c>expurgo-auditoria</c> e <c>expurgo-notificacoes</c>, não operação da empresa: roda fora do <c>ExecutorPorTenant</c>.
/// <para>
/// Ponto revisado de <c>IgnoreQueryFilters</c> e de remoção por <c>ExecuteDelete</c>, fora das guardas de isolamento e de
/// só leitura (convenções §1; ADR 0015, itens 3 e 4): declara que toca só o <c>EmailRecebido</c> vencido e, no
/// <see cref="ExpurgarTriagemAsync"/>, o <see cref="Domain.Entities.ItemTriagemEmail"/> não tratado há
/// <see cref="OpcoesEmailEntrada.DiasTriagem"/> dias (padrão 30; F15-77, F15-107), com os anexos.
/// </para>
/// </summary>
public sealed partial class ExpurgoEmailEntrada
{
    private readonly IServiceScopeFactory _escopos;
    private readonly TimeProvider _relogio;
    private readonly OpcoesEmailEntrada _opcoes;

    public ExpurgoEmailEntrada(IServiceScopeFactory escopos, TimeProvider relogio, OpcoesEmailEntrada opcoes)
    {
        ArgumentNullException.ThrowIfNull(escopos);
        ArgumentNullException.ThrowIfNull(relogio);
        ArgumentNullException.ThrowIfNull(opcoes);
        _escopos = escopos;
        _relogio = relogio;
        _opcoes = opcoes;
    }

    /// <summary>Quantos registros de entrada apagou (<c>emailsRecebidosRemovidos</c> no diário).</summary>
    public async Task<int> ExecutarAsync(CancellationToken cancellationToken = default)
    {
        var limite = _relogio.GetUtcNow().AddDays(-_opcoes.DiasRegistro);
        await using var escopo = _escopos.CreateAsyncScope();
        return await escopo.ServiceProvider.GetRequiredService<AcorduDbContext>().EmailsRecebidos
            .IgnoreQueryFilters([FiltrosGlobais.Tenant, FiltrosGlobais.Cliente])
            .Where(e => e.RecebidoEm < limite)
            .ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>
    /// Quantos itens da triagem apagou (<c>triagemRemovida</c> no diário): os recebidos há mais de
    /// <see cref="OpcoesEmailEntrada.DiasTriagem"/> dias, de todas as empresas, inclusive as só leitura (F15-77, F15-107;
    /// D10 e D16). Os anexos saem do banco em cascata; os arquivos, lidos antes, saem do storage depois do <c>DELETE</c>, em
    /// melhor esforço (a falha fica no log, só com a contagem). O expurgo não vai à trilha, como os outros.
    /// </summary>
    public async Task<int> ExpurgarTriagemAsync(CancellationToken cancellationToken = default)
    {
        var limite = _relogio.GetUtcNow().AddDays(-_opcoes.DiasTriagem);
        await using var escopo = _escopos.CreateAsyncScope();
        var db = escopo.ServiceProvider.GetRequiredService<AcorduDbContext>();
        var vencidos = await db.ItensTriagemEmail
            .IgnoreQueryFilters([FiltrosGlobais.Tenant, FiltrosGlobais.Cliente])
            .AsNoTracking()
            .Where(i => i.RecebidoEm < limite)
            .Select(i => new { i.Id, Chaves = i.Anexos.Select(a => a.ChaveArmazenamento).ToList() })
            .ToListAsync(cancellationToken);
        if (vencidos.Count == 0)
            return 0;

        var ids = vencidos.Select(v => v.Id).ToList();
        var removidos = await db.ItensTriagemEmail
            .IgnoreQueryFilters([FiltrosGlobais.Tenant, FiltrosGlobais.Cliente])
            .Where(i => ids.Contains(i.Id))
            .ExecuteDeleteAsync(cancellationToken);

        var logger = escopo.ServiceProvider.GetService<ILogger<ExpurgoEmailEntrada>>() ?? NullLogger<ExpurgoEmailEntrada>.Instance;
        await RemoverArquivosAsync(
            escopo.ServiceProvider.GetService<IArmazenamentoArquivos>(), vencidos.SelectMany(v => v.Chaves).ToList(), logger, cancellationToken);
        return removidos;
    }

    private static async Task RemoverArquivosAsync(
        IArmazenamentoArquivos? armazenamento, List<string> chaves, ILogger logger, CancellationToken cancellationToken)
    {
        if (armazenamento is null || chaves.Count == 0)
            return;
        var ficaram = 0;
        foreach (var chave in chaves)
        {
            try
            {
                await armazenamento.RemoverAsync(chave, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                ficaram++;
            }
        }

        if (ficaram > 0)
            ArquivosFicaram(logger, ficaram);
    }

    [LoggerMessage(EventId = 412, Level = LogLevel.Warning, Message = "Expurgo da triagem: {Ficaram} arquivo(s) ficaram no storage.")]
    private static partial void ArquivosFicaram(ILogger logger, int ficaram);
}
