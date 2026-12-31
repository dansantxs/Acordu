using Acordu.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Acordu.Api.FunctionalTests.Apoio;

/// <summary>
/// Uma corrida de verdade entre dois pedidos à Api, cada um na sua conexão (F23): o primeiro para depois de gravar e antes
/// do commit, numa outra Api sobre o mesmo banco; o segundo roda na Api principal; e só então o primeiro termina. Nada
/// espera por tempo: a condição vem do Postgres, e o limite só protege a suíte.
/// </summary>
internal sealed class PausaAntesDoCommit : SaveChangesInterceptor, IAsyncDisposable
{
    private static readonly TimeSpan Limite = TimeSpan.FromSeconds(30);

    private readonly ApiFixture _api;
    private readonly Func<DbContext, bool> _quando;
    private readonly TaskCompletionSource<int> _parou = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _solta = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private WebApplication? _app;
    private DbContext? _alvo;

    private PausaAntesDoCommit(ApiFixture api, Func<DbContext, bool> quando) => (_api, _quando) = (api, quando);

    /// <param name="quando">O que está para ser gravado pelo primeiro pedido; só a primeira gravação que atende para.</param>
    public static async Task<PausaAntesDoCommit> CriarAsync(ApiFixture api, Func<DbContext, bool> quando)
    {
        var pausa = new PausaAntesDoCommit(api, quando);
        pausa._app = await api.NovaApiAsync(
            new Dictionary<string, string?>(),
            servicos: s => s.ConfigureDbContext<AcorduDbContext>((_, opcoes) => opcoes.AddInterceptors(pausa)));
        return pausa;
    }

    /// <summary>
    /// Os dois pedidos, na ordem em que gravam. <paramref name="espera"/>: o segundo tem de ficar preso no banco pelo
    /// primeiro; falso: tem de terminar sem esperar por ele.
    /// </summary>
    public async Task<(TPrimeiro Primeiro, TSegundo Segundo)> CorrerAsync<TPrimeiro, TSegundo>(
        Func<HttpClient, Task<TPrimeiro>> primeiro, Func<HttpClient, Task<TSegundo>> segundo, bool espera = true)
    {
        using var httpPrimeiro = _app!.GetTestClient();
        using var httpSegundo = _api.NovoHttp();
        var emPausa = primeiro(httpPrimeiro);
        await await Task.WhenAny(_parou.Task, emPausa).WaitAsync(Limite);
        _parou.Task.IsCompleted.Should().BeTrue("o primeiro pedido chegou à gravação");
        var pid = await _parou.Task;
        try
        {
            var outro = segundo(httpSegundo);
            if (espera)
                await PresoPorAsync(pid, outro);
            else
                await outro.WaitAsync(Limite);
            _solta.TrySetResult();
            return (await emPausa.WaitAsync(Limite), await outro.WaitAsync(Limite));
        }
        finally
        {
            _solta.TrySetResult();
        }
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (_quando(eventData.Context!))
            Interlocked.CompareExchange(ref _alvo, eventData.Context, null);
        return ValueTask.FromResult(result);
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (ReferenceEquals(eventData.Context, _alvo) && !_parou.Task.IsCompleted)
        {
            _parou.TrySetResult(await eventData.Context!.Database
                .SqlQuery<int>($"SELECT pg_backend_pid() AS \"Value\"").SingleAsync(cancellationToken));
            await _solta.Task.WaitAsync(Limite, cancellationToken);
        }

        return result;
    }

    public async ValueTask DisposeAsync()
    {
        _solta.TrySetResult();
        if (_app is not null)
            await _app.DisposeAsync();
    }

    private async Task PresoPorAsync(int pid, Task pedido)
    {
        var limite = DateTimeOffset.UtcNow + Limite;
        await using var db = _api.DaEquipe(Guid.NewGuid());
        while (!await db.Database.SqlQuery<bool>(
            $"SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE {pid} = ANY(pg_blocking_pids(pid))) AS \"Value\"").SingleAsync())
        {
            pedido.IsCompleted.Should().BeFalse("o segundo pedido espera o primeiro no banco");
            if (DateTimeOffset.UtcNow > limite)
                throw new TimeoutException("O segundo pedido não esperou o primeiro.");
            await Task.Yield();
        }
    }
}
