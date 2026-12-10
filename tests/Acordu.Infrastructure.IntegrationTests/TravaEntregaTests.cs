using Acordu.Application.Abstractions;
using Acordu.Application.Auditoria;
using Acordu.Application.Entregas;
using Acordu.Domain.Acesso;
using Acordu.Domain.Entities;
using Acordu.Domain.Exceptions;
using Acordu.Infrastructure.MultiTenancy;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Persistence.Auditoria;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// Spec do F17, F17b (design D2 e §1.2 "Marcar duas vezes ao mesmo tempo"; convenções §1, "Regra entre uma raiz da empresa
/// e uma de rastro"): a trava da linha da entrega, com duas transações de verdade, nas duas ordens. A leitura pelo portal
/// é do F17d; aqui o outro lado grava a leitura pelo mesmo caminho (trava e depois a leitura), como o F17d vai fazer.
/// </summary>
[Collection(ColecaoBanco.Nome)]
public sealed class TravaEntregaTests(BancoFixture banco)
{
    /// <summary>Tempo para a outra transação chegar à trava e ficar esperando.</summary>
    private static readonly TimeSpan Espera = TimeSpan.FromMilliseconds(500);

    private readonly Guid _pessoa = Guid.NewGuid();

    private async Task<(Guid Tenant, Interacao Mensagem)> ConversaAsync(bool marcada = true)
    {
        var tenant = Guid.NewGuid();
        var cliente = Dados.Cliente(tenant);
        var solicitacao = Dados.Solicitacao(tenant, cliente.Id);
        var mensagem = Dados.Interacao(tenant, cliente.Id, solicitacao.Id);
        await using var db = banco.DaEquipe(tenant);
        db.Add(Tenant.Criar(tenant, "Estúdio Traço", Dados.Agora, Guid.NewGuid(), TimeSpan.FromDays(30)));
        db.AddRange(cliente, solicitacao, mensagem);
        if (marcada)
            db.Add(Dados.Entrega(mensagem));
        await db.SaveChangesAsync();
        return (tenant, mensagem);
    }

    /// <summary>Escopo da pessoa da equipe com <c>solicitacao.comentar</c>.</summary>
    private AsyncServiceScope Escopo(Servicos servicos, Guid tenant)
    {
        var escopo = servicos.Raiz.CreateAsyncScope();
        escopo.ServiceProvider.GetRequiredService<ContextoTenant>().DefinirUsuario(
            tenant, _pessoa, "Dono", [Permissoes.SolicitacaoVer, Permissoes.SolicitacaoComentar], null, null);
        return escopo;
    }

    private static ComandosEntrega Comandos(AsyncServiceScope escopo, Servicos servicos)
    {
        var sp = escopo.ServiceProvider;
        return new ComandosEntrega(
            sp.GetRequiredService<ITenantContext>(), sp.GetRequiredService<IEntregasFormais>(),
            sp.GetRequiredService<IRepositorio<Solicitacao>>(), sp.GetRequiredService<IAuditoria>(),
            sp.GetRequiredService<IUnitOfWork>(), servicos.Relogio);
    }

    /// <summary>O caminho da leitura (F17d): trava e, achando a entrega, grava a leitura do contato.</summary>
    private static async Task<bool> RegistrarLeituraAsync(AsyncServiceScope escopo, Guid anexoId, Guid contatoId)
    {
        var sp = escopo.ServiceProvider;
        var entrega = await sp.GetRequiredService<IEntregasFormais>().TravarAsync(anexoId);
        if (entrega is null)
            return false;
        sp.GetRequiredService<AcorduDbContext>().Add(Dados.Leitura(entrega, contatoId));
        await sp.GetRequiredService<IUnitOfWork>().SalvarAsync();
        return true;
    }

    private async Task<int> TrilhaAsync(Guid tenant, string acao)
    {
        await using var db = banco.DaEquipe(tenant);
        return await db.Set<RegistroAuditoria>().CountAsync(r => r.Acao == acao);
    }

    [Fact] // F17-04 com a leitura gravada antes: a desmarcação espera a trava e vê a leitura (design D2)
    public async Task DesmarcarAsync_LeituraComATravaAntes_EsperaERecusaComEntregaLida()
    {
        await using var servicos = new Servicos(banco);
        var (tenant, mensagem) = await ConversaAsync();
        var anexo = mensagem.Anexos[0].Id;
        var contato = Guid.NewGuid();

        await using var leitura = Escopo(servicos, tenant);
        var entrega = await leitura.ServiceProvider.GetRequiredService<IEntregasFormais>().TravarAsync(anexo);
        leitura.ServiceProvider.GetRequiredService<AcorduDbContext>().Add(Dados.Leitura(entrega!, contato));

        await using var desmarcacao = Escopo(servicos, tenant);
        var desmarcar = Comandos(desmarcacao, servicos).DesmarcarAsync(anexo);
        await Task.Delay(Espera);
        desmarcar.IsCompleted.Should().BeFalse("a desmarcação espera a trava da leitura");

        await leitura.ServiceProvider.GetRequiredService<IUnitOfWork>().SalvarAsync();

        await ((Func<Task>)(() => desmarcar)).Should().ThrowAsync<EntregaLidaException>();
        await using var db = banco.DaEquipe(tenant);
        (await db.EntregasFormais.CountAsync(e => e.AnexoId == anexo)).Should().Be(1);
        (await db.LeiturasEntrega.CountAsync(l => l.EntregaId == entrega!.Id && l.ContatoId == contato)).Should().Be(1);
        (await TrilhaAsync(tenant, AcoesAuditoria.EntregaDesmarcacao)).Should().Be(0);
    }

    [Fact] // F17-03 com a desmarcação antes: a leitura espera a trava e não acha a entrega (F17-14 no F17d)
    public async Task TravarAsync_DesmarcacaoComATravaAntes_LeituraEsperaENaoGrava()
    {
        await using var servicos = new Servicos(banco);
        var (tenant, mensagem) = await ConversaAsync();
        var anexo = mensagem.Anexos[0].Id;

        await using var desmarcacao = Escopo(servicos, tenant);
        var entregas = desmarcacao.ServiceProvider.GetRequiredService<IEntregasFormais>();
        var entrega = await entregas.TravarAsync(anexo);
        (await entregas.LidaAsync(entrega!.Id)).Should().BeFalse();
        entregas.Remover(entrega);

        await using var leitura = Escopo(servicos, tenant);
        var ler = RegistrarLeituraAsync(leitura, anexo, Guid.NewGuid());
        await Task.Delay(Espera);
        ler.IsCompleted.Should().BeFalse("a leitura espera a trava da desmarcação");

        await desmarcacao.ServiceProvider.GetRequiredService<IUnitOfWork>().SalvarAsync();

        (await ler).Should().BeFalse("a desmarcação venceu: o pedido é de anexo comum");
        await using var db = banco.DaEquipe(tenant);
        (await db.EntregasFormais.AnyAsync(e => e.AnexoId == anexo)).Should().BeFalse();
        (await db.LeiturasEntrega.AnyAsync(l => l.EntregaId == entrega.Id)).Should().BeFalse();
    }

    [Fact] // F17-05: duas desmarcações ao mesmo tempo; a segunda espera e acha o anexo já desmarcado
    public async Task DesmarcarAsync_OutraDesmarcacaoComATrava_EsperaESaiSemGravarNemTrilha()
    {
        await using var servicos = new Servicos(banco);
        var (tenant, mensagem) = await ConversaAsync();
        var anexo = mensagem.Anexos[0].Id;

        await using var primeira = Escopo(servicos, tenant);
        var entregas = primeira.ServiceProvider.GetRequiredService<IEntregasFormais>();
        entregas.Remover((await entregas.TravarAsync(anexo))!);

        await using var segunda = Escopo(servicos, tenant);
        var desmarcar = Comandos(segunda, servicos).DesmarcarAsync(anexo);
        await Task.Delay(Espera);
        desmarcar.IsCompleted.Should().BeFalse();

        await primeira.ServiceProvider.GetRequiredService<IUnitOfWork>().SalvarAsync();

        await ((Func<Task>)(() => desmarcar)).Should().NotThrowAsync();
        (await TrilhaAsync(tenant, AcoesAuditoria.EntregaDesmarcacao)).Should().Be(0, "a segunda não mudou nada");
    }

    [Fact] // F17-05, design §1.2: a segunda marcação esbarra no índice único e vira "já marcada", sem segunda linha na trilha
    public async Task MarcarAsync_OutraMarcacaoGravandoAoMesmoTempo_SucessoComUmaEntregaSoESemTrilha()
    {
        await using var servicos = new Servicos(banco);
        var (tenant, mensagem) = await ConversaAsync(marcada: false);
        var anexo = mensagem.Anexos[0].Id;

        // A primeira grava a entrega e segura a transação aberta: a segunda não a vê e esbarra no índice.
        await using var primeira = Escopo(servicos, tenant);
        var db = primeira.ServiceProvider.GetRequiredService<AcorduDbContext>();
        await using var transacao = await db.Database.BeginTransactionAsync();
        db.Add(EntregaFormal.Marcar(Guid.NewGuid(), mensagem, anexo, _pessoa, Dados.Agora));
        await db.SaveChangesAsync();

        await using var segunda = Escopo(servicos, tenant);
        var marcar = Comandos(segunda, servicos).MarcarAsync(anexo);
        await Task.Delay(Espera);
        marcar.IsCompleted.Should().BeFalse("o índice único espera a primeira transação");

        await transacao.CommitAsync();

        await ((Func<Task>)(() => marcar)).Should().NotThrowAsync();
        await using var conferencia = banco.DaEquipe(tenant);
        (await conferencia.EntregasFormais.CountAsync(e => e.AnexoId == anexo)).Should().Be(1);
        (await TrilhaAsync(tenant, AcoesAuditoria.EntregaMarcacao)).Should().Be(0, "a trilha da segunda saiu com o rollback");
    }

    [Fact] // ADR 0002: a trava só acha a entrega do próprio tenant
    public async Task TravarAsync_EntregaDeOutraEmpresa_Nula()
    {
        await using var servicos = new Servicos(banco);
        var (_, mensagem) = await ConversaAsync();

        await using var outra = Escopo(servicos, Guid.NewGuid());
        var entrega = await outra.ServiceProvider.GetRequiredService<IEntregasFormais>().TravarAsync(mensagem.Anexos[0].Id);

        entrega.Should().BeNull();
    }
}
