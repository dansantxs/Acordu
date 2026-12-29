using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Api.FunctionalTests.Apoio;

/// <summary>
/// A corrida de verdade pelo e-mail de um contato (#401): outra transação grava o contato e só termina quando o pedido à API,
/// que não o viu na leitura, já espera por ela no índice.
/// </summary>
internal static class ContatoEmDisputa
{
    public static async Task<(HttpStatusCode Status, JsonElement? Corpo)> ComOutraTransacaoAsync(
        ApiFixture api, Equipe equipe, Guid cliente, string email, bool gravou, Func<Task<HttpResponseMessage>> pedido)
    {
        await using var outra = api.DaEquipe(equipe.TenantId);
        await outra.Database.BeginTransactionAsync();
        (await outra.Clientes.SingleAsync(c => c.Id == cliente)).AdicionarContato("Da outra pessoa", email, null, null);
        await outra.SaveChangesAsync();
        var pid = await outra.Database.SqlQuery<int>($"SELECT pg_backend_pid() AS \"Value\"").SingleAsync();

        var emAndamento = pedido();
        await using (var olheiro = api.DaEquipe(equipe.TenantId))
        {
            var esperando = false;
            for (var i = 0; i < 200 && !esperando; i++)
            {
                emAndamento.IsCompleted.Should().BeFalse("o índice faz o pedido esperar a outra transação");
                esperando = await olheiro.Database.SqlQuery<bool>(
                    $"SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE {pid} = ANY(pg_blocking_pids(pid))) AS \"Value\"").SingleAsync();
                await Task.Delay(50);
            }

            esperando.Should().BeTrue("o pedido chegou ao índice");
        }

        if (gravou)
            await outra.Database.CommitTransactionAsync();
        else
            await outra.Database.RollbackTransactionAsync();
        using var resposta = await emAndamento;
        var texto = await resposta.Content.ReadAsStringAsync();
        return (resposta.StatusCode, texto.Length == 0 ? null : JsonDocument.Parse(texto).RootElement.Clone());
    }
}
