using Acordu.Application.Abstractions;
using Acordu.Application.Solicitacoes;
using Acordu.Domain.Entities;
using Acordu.Infrastructure.MultiTenancy;
using Acordu.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// Spec do F23, F23a (design D7; convenções §1, "Trava da solicitação"): a trava da linha, com duas transações de verdade.
/// A espera é conferida no Postgres (<c>pg_blocking_pids</c>), não pelo tempo.
/// </summary>
[Collection(ColecaoBanco.Nome)]
public sealed class TravaDaSolicitacaoTests(BancoFixture banco)
{
    private static readonly TimeSpan Limite = TimeSpan.FromSeconds(30);

    private async Task<(Guid Tenant, Guid Cliente, Guid Solicitacao)> SolicitacaoAsync()
    {
        var tenant = Guid.NewGuid();
        var cliente = Dados.Cliente(tenant);
        var solicitacao = Dados.Solicitacao(tenant, cliente.Id);
        await using var db = banco.DaEquipe(tenant);
        db.Add(Tenant.Criar(tenant, "Estúdio Traço", Dados.Agora, Guid.NewGuid(), TimeSpan.FromDays(30)));
        db.AddRange(cliente, solicitacao);
        await db.SaveChangesAsync();
        return (tenant, cliente.Id, solicitacao.Id);
    }

    private static Task<Solicitacao?> TravarAsync(AsyncServiceScope escopo, Guid solicitacao) =>
        escopo.ServiceProvider.GetRequiredService<ITravaDaSolicitacao>().TravarAsync(solicitacao);

    private static AcorduDbContext Db(AsyncServiceScope escopo) => escopo.ServiceProvider.GetRequiredService<AcorduDbContext>();

    private async Task PresoPorAsync(AcorduDbContext dono, Task pedido)
    {
        var pid = await dono.Database.SqlQuery<int>($"SELECT pg_backend_pid() AS \"Value\"").SingleAsync();
        await using var db = banco.DaEquipe(Guid.NewGuid());
        var limite = DateTimeOffset.UtcNow + Limite;
        while (!await db.Database.SqlQuery<bool>(
            $"SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE {pid} = ANY(pg_blocking_pids(pid))) AS \"Value\"").SingleAsync())
        {
            pedido.IsCompleted.Should().BeFalse("quem chega depois espera a trava");
            if (DateTimeOffset.UtcNow > limite)
                throw new TimeoutException("Ninguém esperou a trava.");
            await Task.Yield();
        }
    }

    [Fact] // F23-76: quem esperou lê o que a outra gravou, mesmo já tendo a solicitação no contexto
    public async Task TravarAsync_OutraTrocaComATrava_EsperaELeOContatoNovo()
    {
        await using var servicos = new Servicos(banco);
        var (tenant, _, solicitacao) = await SolicitacaoAsync();
        var novo = Guid.NewGuid();
        await using var primeira = servicos.DaEquipe(tenant);
        (await TravarAsync(primeira, solicitacao))!.TrocarContato(novo, Dados.Agora);
        await using var segunda = servicos.DaEquipe(tenant);
        var antes = await Db(segunda).Solicitacoes.SingleAsync(s => s.Id == solicitacao);

        var espera = TravarAsync(segunda, solicitacao);
        await PresoPorAsync(Db(primeira), espera);
        await primeira.ServiceProvider.GetRequiredService<IUnitOfWork>().SalvarAsync();

        var travada = await espera.WaitAsync(Limite);
        travada.Should().NotBeSameAs(antes);
        travada!.ContatoId.Should().Be(novo);
        travada.Sla.Should().Be(antes.Sla);
        travada.TrocarContato(Guid.NewGuid(), Dados.Agora);
        await segunda.ServiceProvider.GetRequiredService<IUnitOfWork>().SalvarAsync();
    }

    [Fact] // F23-77: a mensagem do contato não espera a troca
    public async Task TravarAsync_MensagemIncluidaDuranteATrava_NaoEspera()
    {
        await using var servicos = new Servicos(banco);
        var (tenant, cliente, solicitacao) = await SolicitacaoAsync();
        await using var trava = servicos.DaEquipe(tenant);
        (await TravarAsync(trava, solicitacao)).Should().NotBeNull();

        await using var db = banco.DaEquipe(tenant);
        db.Add(Dados.Interacao(tenant, cliente, solicitacao));

        (await db.SaveChangesAsync().WaitAsync(Limite)).Should().BePositive();
    }

    [Fact]
    public async Task TravarAsync_SolicitacaoJaAlterada_LancaEmVezDePerderAAlteracao()
    {
        await using var servicos = new Servicos(banco);
        var (tenant, _, solicitacao) = await SolicitacaoAsync();
        await using var escopo = servicos.DaEquipe(tenant);
        (await Db(escopo).Solicitacoes.SingleAsync(s => s.Id == solicitacao)).TrocarContato(Guid.NewGuid(), Dados.Agora);

        var travar = () => TravarAsync(escopo, solicitacao);

        await travar.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact] // F23-73, F23-86 (ADR 0002): a trava não acha, nem segura, a solicitação de outra empresa ou de outro cliente
    public async Task TravarAsync_DeOutraEmpresaOuOutroCliente_Nula()
    {
        await using var servicos = new Servicos(banco);
        var (tenant, cliente, solicitacao) = await SolicitacaoAsync();
        await using var outraEmpresa = servicos.DaEquipe(Guid.NewGuid());
        await using var outroCliente = servicos.Raiz.CreateAsyncScope();
        outroCliente.ServiceProvider.GetRequiredService<ContextoTenant>().DefinirCliente(tenant, Guid.NewGuid());
        await using var doCliente = servicos.Raiz.CreateAsyncScope();
        doCliente.ServiceProvider.GetRequiredService<ContextoTenant>().DefinirCliente(tenant, cliente);

        (await TravarAsync(outraEmpresa, solicitacao)).Should().BeNull();
        (await TravarAsync(outroCliente, solicitacao)).Should().BeNull();
        (await TravarAsync(doCliente, solicitacao).WaitAsync(Limite)).Should().NotBeNull("as outras duas não a seguraram");
    }
}
