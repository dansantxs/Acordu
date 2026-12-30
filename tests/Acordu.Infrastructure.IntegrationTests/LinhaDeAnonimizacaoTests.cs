using Acordu.Application.Clientes;
using Acordu.Infrastructure.Persistence.Clientes;
using Microsoft.Extensions.Logging;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>Spec do F22, F22-67 e F22-68 (design D2): a linha de log que a anonimização escreve é a que o comando lê.</summary>
public sealed class LinhaDeAnonimizacaoTests
{
    private const string Certa =
        "Contato anonimizado: empresa=11111111-1111-1111-1111-111111111111 cliente=22222222-2222-2222-2222-222222222222 "
        + "contato=33333333-3333-3333-3333-333333333333 autor=44444444-4444-4444-4444-444444444444 numero=2 em=2026-12-30T12:34:56.1234567+00:00";

    [Fact] // F22-67, F22-68
    public void Ler_OQueORegistroEscreve_VoltaIgual()
    {
        var feita = new AnonimizacaoFeita(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 12, new DateTimeOffset(2026, 12, 30, 12, 34, 56, TimeSpan.Zero).AddTicks(1234567));
        var escrita = new Escrita();

        new RegistroDeAnonimizacao(escrita).Registrar(feita);

        LinhaDeAnonimizacao.Ler(escrita.Mensagem).Should().Be(feita);
    }

    [Fact] // F22-68: o arquivo pode ter passado por um Windows
    public void Ler_ComBomEspacosOuCr_Aceita() =>
        LinhaDeAnonimizacao.Ler("\uFEFF " + Certa + " \r").Should().Be(LinhaDeAnonimizacao.Ler(Certa)).And.NotBeNull();

    [Theory] // F22-71
    [InlineData("numero=2", "numero=0")]
    [InlineData("numero=2", "numero=-1")]
    [InlineData("numero=2", "numero=99999999999")]
    [InlineData("numero=2", "numero=")]
    [InlineData("11111111-1111", "1111")]
    [InlineData("em=2026-12-30T12:34:56.1234567+00:00", "em=30/12/2026")]
    [InlineData("+00:00", "+00:00 e mais")]
    [InlineData("Contato anonimizado", "x Contato anonimizado")]
    [InlineData(" autor=44444444-4444-4444-4444-444444444444", "")]
    public void Ler_ForaDoFormato_Nulo(string trecho, string trocado) =>
        LinhaDeAnonimizacao.Ler(Certa.Replace(trecho, trocado, StringComparison.Ordinal)).Should().BeNull();

    private sealed class Escrita : ILogger<RegistroDeAnonimizacao>
    {
        public string? Mensagem { get; private set; }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Mensagem = formatter(state, exception);
    }
}
