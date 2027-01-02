using System.Threading.Channels;
using Acordu.Application.Abstractions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Acordu.Api.FunctionalTests.Apoio;

/// <summary>
/// Outra Api sobre o mesmo banco em que o envio de e-mail obedece ao teste (F23b): falha com <see cref="Erro"/>, ou para até
/// o teste soltar cada mensagem. O que sai vai para a <see cref="CaixaDeEmails"/> de sempre.
/// </summary>
internal sealed class EnvioControlado : IEnviadorEmail, IAsyncDisposable
{
    private static readonly TimeSpan Limite = TimeSpan.FromSeconds(30);

    private readonly CaixaDeEmails _caixa;
    private readonly bool _parar;
    private readonly Channel<Parado> _parados = Channel.CreateUnbounded<Parado>();
    private readonly List<MensagemEmail> _falhadas = [];
    private WebApplication? _app;

    private EnvioControlado(CaixaDeEmails caixa, bool parar) => (_caixa, _parar) = (caixa, parar);

    /// <summary>O que todo envio lança; nulo, sai.</summary>
    public Exception? Erro { get; set; }

    /// <summary>As mensagens cujo envio lançou.</summary>
    public IReadOnlyList<MensagemEmail> Falhadas => _falhadas;

    public IServiceProvider Servicos => _app!.Services;

    /// <param name="servicos">O que mais esta Api troca (um interceptador do banco, por exemplo).</param>
    public static async Task<EnvioControlado> CriarAsync(
        ApiFixture api, bool parar = false, Action<IServiceCollection>? servicos = null)
    {
        var envio = new EnvioControlado(api.Emails, parar);
        envio._app = await api.NovaApiAsync(
            new Dictionary<string, string?>(),
            servicos: s =>
            {
                s.AddSingleton<IEnviadorEmail>(envio);
                servicos?.Invoke(s);
            });
        return envio;
    }

    public HttpClient NovoHttp() => _app!.GetTestClient();

    /// <summary>A próxima mensagem que chegou ao envio, com o link dela já gravado, à espera de <see cref="Parado.Soltar"/>.</summary>
    public async Task<Parado> ProximaAsync() => await _parados.Reader.ReadAsync().AsTask().WaitAsync(Limite);

    public async Task EnviarAsync(MensagemEmail mensagem, CancellationToken cancellationToken = default)
    {
        if (_parar)
        {
            var parado = new Parado(mensagem);
            _parados.Writer.TryWrite(parado);
            await parado.Solto.WaitAsync(Limite, cancellationToken);
        }

        if (Erro is { } erro)
        {
            _falhadas.Add(mensagem);
            throw erro;
        }

        await _caixa.EnviarAsync(mensagem, cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
            await _app.DisposeAsync();
    }

    public sealed class Parado(MensagemEmail mensagem)
    {
        private readonly TaskCompletionSource _solto = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public MensagemEmail Mensagem => mensagem;

        public Task Solto => _solto.Task;

        public void Soltar() => _solto.TrySetResult();
    }
}
