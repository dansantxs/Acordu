using Acordu.Application.Common;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;
using Acordu.Infrastructure.MultiTenancy;
using Acordu.Infrastructure.Persistence.Atividades;
using Acordu.Infrastructure.Persistence.Auditoria;
using Acordu.Infrastructure.Persistence.Cadastros;
using Acordu.Infrastructure.Persistence.Notificacoes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// Spec do F17, F17a (design D1, D4; §1.2 "Migration", "Classificações" e "Isolamento"): as duas tabelas da entrega
/// formal, os índices únicos, os filtros de tenant e cliente, a guarda de só leitura (a marca é da empresa, a leitura é
/// rastro), a retenção das leituras (F17-48) e o expurgo da empresa (F17-49).
/// </summary>
[Collection(ColecaoBanco.Nome)]
public sealed class EntregasFormaisTests(BancoFixture banco)
{
    /// <summary>Empresa com cliente, solicitação e uma resposta EXTERNA da equipe com um anexo, gravados pela equipe.</summary>
    private async Task<(Guid Tenant, Cliente Cliente, Solicitacao Solicitacao, Interacao Mensagem)> ConversaAsync()
    {
        var tenant = Guid.NewGuid();
        var cliente = Dados.Cliente(tenant);
        var solicitacao = Dados.Solicitacao(tenant, cliente.Id);
        var mensagem = Dados.Interacao(tenant, cliente.Id, solicitacao.Id);
        await using var db = banco.DaEquipe(tenant);
        db.Add(Tenant.Criar(tenant, "Estúdio Traço", Dados.Agora, Guid.NewGuid(), TimeSpan.FromDays(30)));
        db.AddRange(cliente, solicitacao, mensagem);
        await db.SaveChangesAsync();
        return (tenant, cliente, solicitacao, mensagem);
    }

    private async Task GravarAsync(Guid tenant, params object[] entidades)
    {
        await using var db = banco.DaEquipe(tenant);
        db.AddRange(entidades);
        await db.SaveChangesAsync();
    }

    [Fact] // design D1 e D4
    public async Task SaveChanges_EntregaELeitura_GravaELeComOsCampos()
    {
        var (tenant, cliente, solicitacao, mensagem) = await ConversaAsync();
        var entrega = Dados.Entrega(mensagem);
        var contato = Guid.NewGuid();
        var leitura = Dados.Leitura(entrega, contato, ViaLeitura.Link, Dados.Agora.AddHours(2));
        leitura.RegistrarDeNovo(Dados.Agora.AddHours(5));
        await GravarAsync(tenant, entrega, leitura);

        await using var db = banco.DaEquipe(tenant);
        var lida = await db.EntregasFormais.AsNoTracking().SingleAsync(e => e.Id == entrega.Id);
        lida.ClienteId.Should().Be(cliente.Id);
        lida.SolicitacaoId.Should().Be(solicitacao.Id);
        lida.InteracaoId.Should().Be(mensagem.Id);
        lida.AnexoId.Should().Be(mensagem.Anexos[0].Id);
        lida.EnviadaEm.Should().Be(mensagem.RegistradaEm);
        lida.MarcadaPorId.Should().Be(entrega.MarcadaPorId);
        lida.MarcadaEm.Should().Be(entrega.MarcadaEm);
        var leituraLida = await db.LeiturasEntrega.AsNoTracking().SingleAsync(l => l.EntregaId == entrega.Id);
        leituraLida.ContatoId.Should().Be(contato);
        leituraLida.SolicitacaoId.Should().Be(solicitacao.Id);
        leituraLida.Via.Should().Be(ViaLeitura.Link);
        leituraLida.PrimeiraEm.Should().Be(Dados.Agora.AddHours(2));
        leituraLida.UltimaEm.Should().Be(Dados.Agora.AddHours(5));

        var via = await db.Database
            .SqlQuery<string>($"SELECT via AS \"Value\" FROM leituras_entrega WHERE id = {leitura.Id}")
            .SingleAsync();
        via.Should().Be("LINK", "enum como texto em SCREAMING_SNAKE (convenções §1)");
    }

    [Fact] // design §1.2: marcar duas vezes ao mesmo tempo esbarra no índice único, reconhecido pelo nome (F17b)
    public async Task SaveChanges_SegundaEntregaDoMesmoAnexo_IndiceUnicoRecusa()
    {
        var (tenant, _, _, mensagem) = await ConversaAsync();
        await GravarAsync(tenant, Dados.Entrega(mensagem));

        await using var db = banco.DaEquipe(tenant);
        db.Add(Dados.Entrega(mensagem));
        var excecao = (await ((Func<Task>)(() => db.SaveChangesAsync())).Should().ThrowAsync<DbUpdateException>()).Which;

        excecao.InnerException.Should().BeOfType<PostgresException>()
            .Which.ConstraintName.Should().Be("ix_entregas_formais_tenant_id_anexo_id");
    }

    [Fact] // design D4: uma leitura por (entrega, contato, via); outra via é outra linha
    public async Task SaveChanges_LeituraRepetidaDoMesmoContatoEVia_IndiceUnicoRecusa_OutraViaGrava()
    {
        var (tenant, _, _, mensagem) = await ConversaAsync();
        var entrega = Dados.Entrega(mensagem);
        var contato = Guid.NewGuid();
        await GravarAsync(tenant, entrega, Dados.Leitura(entrega, contato), Dados.Leitura(entrega, contato, ViaLeitura.Link));

        await using var db = banco.DaEquipe(tenant);
        db.Add(Dados.Leitura(entrega, contato));
        var excecao = (await ((Func<Task>)(() => db.SaveChangesAsync())).Should().ThrowAsync<DbUpdateException>()).Which;

        excecao.InnerException.Should().BeOfType<PostgresException>()
            .Which.ConstraintName.Should().Be("ix_leituras_entrega_tenant_id_entrega_id_contato_id_via");
    }

    [Fact] // ADR 0002: filtro de tenant nas duas raízes
    public async Task Consulta_DeOutraEmpresa_NaoVeEntregaNemLeitura()
    {
        var (tenant, _, _, mensagem) = await ConversaAsync();
        var entrega = Dados.Entrega(mensagem);
        await GravarAsync(tenant, entrega, Dados.Leitura(entrega));

        await using var outra = banco.DaEquipe(Guid.NewGuid());

        (await outra.EntregasFormais.AnyAsync(e => e.Id == entrega.Id)).Should().BeFalse();
        (await outra.LeiturasEntrega.AnyAsync(l => l.EntregaId == entrega.Id)).Should().BeFalse();
    }

    [Fact] // ADR 0002: filtro de cliente nas duas raízes (contexto do contato)
    public async Task Consulta_ContatoDeOutroCliente_NaoVe_ODoProprioClienteVe()
    {
        var (tenant, cliente, _, mensagem) = await ConversaAsync();
        var entrega = Dados.Entrega(mensagem);
        await GravarAsync(tenant, entrega, Dados.Leitura(entrega));
        var outroCliente = Dados.Cliente(tenant, "Mercado Central");
        await GravarAsync(tenant, outroCliente);

        await using (var deOutro = banco.DoCliente(tenant, outroCliente.Id))
        {
            (await deOutro.EntregasFormais.AnyAsync()).Should().BeFalse();
            (await deOutro.LeiturasEntrega.AnyAsync()).Should().BeFalse();
        }

        await using var doCliente = banco.DoCliente(tenant, cliente.Id);
        (await doCliente.EntregasFormais.Select(e => e.Id).ToListAsync()).Should().Equal(entrega.Id);
        (await doCliente.LeiturasEntrega.CountAsync()).Should().Be(1);
    }

    [Fact] // convenções §1: a guarda de gravação recusa a raiz de outro cliente no contexto do contato
    public async Task SaveChanges_LeituraDeOutroClienteNoContextoDoContato_RecusaPorIsolamento()
    {
        var (tenant, _, _, mensagem) = await ConversaAsync();
        var entrega = Dados.Entrega(mensagem);
        await GravarAsync(tenant, entrega);

        await using var deOutro = banco.DoCliente(tenant, Guid.NewGuid());
        deOutro.Add(Dados.Leitura(entrega));

        await ((Func<Task>)(() => deOutro.SaveChangesAsync())).Should().ThrowAsync<IsolamentoVioladoException>();
    }

    public static TheoryData<SituacaoEmpresa> SoLeitura => new() { SituacaoEmpresa.Vencida, SituacaoEmpresa.Cancelada };

    [Theory] // ADR 0015, item 2; design D1 e §1.2 "Classificações": a marca é da empresa (F17-15)
    [MemberData(nameof(SoLeitura))]
    public async Task SaveChanges_MarcarOuDesmarcarNaEmpresaSoLeitura_Recusa(SituacaoEmpresa situacao)
    {
        var (tenant, _, _, mensagem) = await ConversaAsync();
        var marcada = Dados.Entrega(mensagem);
        await GravarAsync(tenant, marcada);
        var outra = Dados.Interacao(tenant, mensagem.ClienteId, mensagem.SolicitacaoId);
        await GravarAsync(tenant, outra);
        await PorNaSituacaoAsync(tenant, situacao);

        await using (var db = banco.DaEquipe(tenant))
        {
            db.Add(Dados.Entrega(outra));
            await ((Func<Task>)(() => db.SaveChangesAsync())).Should().ThrowAsync<EmpresaSomenteLeituraException>();
        }

        await using (var db = banco.DaEquipe(tenant))
        {
            db.Remove(await db.EntregasFormais.SingleAsync(e => e.Id == marcada.Id));
            await ((Func<Task>)(() => db.SaveChangesAsync())).Should().ThrowAsync<EmpresaSomenteLeituraException>();
        }

        await using var leitura = banco.DaEquipe(tenant);
        (await leitura.EntregasFormais.Select(e => e.Id).ToListAsync()).Should().Equal(marcada.Id);
    }

    [Theory] // ADR 0015, item 2; design D1 e D3: a leitura é rastro e grava no só leitura (F17-28)
    [MemberData(nameof(SoLeitura))]
    public async Task SaveChanges_LeituraNaEmpresaSoLeitura_GravaERegistraDeNovo(SituacaoEmpresa situacao)
    {
        var (tenant, cliente, _, mensagem) = await ConversaAsync();
        var entrega = Dados.Entrega(mensagem);
        await GravarAsync(tenant, entrega);
        await PorNaSituacaoAsync(tenant, situacao);
        var leitura = Dados.Leitura(entrega);

        await using (var portal = banco.DoCliente(tenant, cliente.Id))
        {
            portal.Add(leitura);
            await portal.SaveChangesAsync();
        }

        await using (var portal = banco.DoCliente(tenant, cliente.Id))
        {
            (await portal.LeiturasEntrega.SingleAsync(l => l.Id == leitura.Id)).RegistrarDeNovo(Dados.Agora.AddDays(1));
            await portal.SaveChangesAsync();
        }

        await using var db = banco.DaEquipe(tenant);
        (await db.LeiturasEntrega.AsNoTracking().SingleAsync(l => l.Id == leitura.Id)).UltimaEm.Should().Be(Dados.Agora.AddDays(1));
    }

    [Fact] // F17-48
    public async Task ExpurgosDoDiario_LeiturasDeMaisDeDozeMesesEmSolicitacaoFechada_Ficam()
    {
        await using var servicos = new Servicos(banco);
        var hoje = servicos.Relogio.Agora;
        var haTrezeMeses = hoje.AddMonths(-13);
        var tenant = Guid.NewGuid();
        var cliente = Dados.Cliente(tenant);
        var solicitacao = Dados.Solicitacao(tenant, cliente.Id);
        var mensagem = Dados.Interacao(tenant, cliente.Id, solicitacao.Id);
        var entrega = Dados.Entrega(mensagem);
        var primeira = Dados.Leitura(entrega, em: haTrezeMeses);
        var link = Dados.Leitura(entrega, primeira.ContatoId, ViaLeitura.Link, haTrezeMeses.AddDays(1));
        solicitacao.Resolver(new Solucao("Contrato entregue", "Pedido de proposta", null), haTrezeMeses.AddDays(2), CalendarioUtil.Padrao(tenant));
        solicitacao.Fechar(haTrezeMeses.AddDays(10));
        var registroAntigo = Guid.NewGuid();
        await using (var db = banco.DaEquipe(tenant))
        {
            db.Add(Tenant.Criar(tenant, "Estúdio Traço", haTrezeMeses, Guid.NewGuid(), TimeSpan.FromDays(30)));
            db.AddRange(cliente, solicitacao, mensagem, entrega, primeira, link);
            db.Add(RegistroAuditoria.Criar(tenant, null, "entrega.marcacao", "solicitacao", registroAntigo, null, null, haTrezeMeses.ToUniversalTime()));
            await db.SaveChangesAsync();
        }

        await servicos.Raiz.GetRequiredService<ExpurgoAuditoria>().ExecutarAsync();
        await servicos.Raiz.GetRequiredService<ExpurgoNotificacoes>().ExecutarAsync();
        await servicos.Raiz.GetRequiredService<ExpurgoAtividades>().ExecutarAsync();

        await using var leitura = banco.DaEquipe(tenant);
        (await leitura.Set<RegistroAuditoria>().AnyAsync(r => r.AlvoId == registroAntigo))
            .Should().BeFalse("o expurgo da trilha rodou e levou o registro de 13 meses");
        (await leitura.Solicitacoes.SingleAsync(s => s.Id == solicitacao.Id)).Status.Should().Be(StatusSolicitacao.Fechada);
        (await leitura.EntregasFormais.Select(e => e.Id).ToListAsync()).Should().Equal(entrega.Id);
        var leituras = await leitura.LeiturasEntrega.AsNoTracking().Where(l => l.EntregaId == entrega.Id)
            .OrderBy(l => l.PrimeiraEm).ToListAsync();
        leituras.Select(l => l.Id).Should().Equal(primeira.Id, link.Id);
        leituras[0].PrimeiraEm.Should().Be(haTrezeMeses, "as leituras duram enquanto a solicitação existir (ADR 0008)");
    }

    [Fact] // F17-49: expurgo da empresa (RF-EMP-03) pelo ApagadorDeEmpresa
    public async Task ApagarDados_EmpresaExpurgada_EntregasELeiturasSaem_OutraEmpresaFica()
    {
        var (expurgada, _, _, mensagem) = await ConversaAsync();
        var entrega = Dados.Entrega(mensagem);
        await GravarAsync(expurgada, entrega, Dados.Leitura(entrega), Dados.Leitura(entrega, via: ViaLeitura.Link));
        var (outra, _, _, mensagemDaOutra) = await ConversaAsync();
        var entregaDaOutra = Dados.Entrega(mensagemDaOutra);
        var leituraDaOutra = Dados.Leitura(entregaDaOutra);
        await GravarAsync(outra, entregaDaOutra, leituraDaOutra);

        await using (var db = banco.DaEquipe(expurgada))
        {
            await using var transacao = await db.Database.BeginTransactionAsync();
            var tenant = await db.Tenants.SingleAsync();
            await new ApagadorDeEmpresa(NullLogger<ApagadorDeEmpresa>.Instance).ApagarDadosAsync(db, tenant, CancellationToken.None);
            await transacao.CommitAsync();
        }

        await using (var db = banco.DaEquipe(expurgada))
        {
            (await db.EntregasFormais.AnyAsync()).Should().BeFalse();
            (await db.LeiturasEntrega.AnyAsync()).Should().BeFalse();
        }

        await using var daOutra = banco.DaEquipe(outra);
        (await daOutra.EntregasFormais.Select(e => e.Id).ToListAsync()).Should().Equal(entregaDaOutra.Id);
        (await daOutra.LeiturasEntrega.Select(l => l.Id).ToListAsync()).Should().Equal(leituraDaOutra.Id);
    }

    [Fact] // design D2: nenhuma chave estrangeira entre as raízes (o ApagadorDeEmpresa e os exemplos apagam sem ordem)
    public async Task Migration_TabelasDaEntrega_SemChaveEstrangeira()
    {
        await using var db = banco.Contexto(Quem.Sistema());

        var estrangeiras = await db.Database
            .SqlQuery<int>($"""
                SELECT count(*)::int AS "Value" FROM information_schema.table_constraints
                WHERE constraint_type = 'FOREIGN KEY' AND table_name IN ('entregas_formais', 'leituras_entrega')
                """)
            .SingleAsync();

        estrangeiras.Should().Be(0);
    }

    private async Task PorNaSituacaoAsync(Guid tenant, SituacaoEmpresa situacao)
    {
        await using var db = banco.DaEquipe(tenant);
        var texto = situacao.ToString().ToUpperInvariant();
        await db.Database.ExecuteSqlAsync($"UPDATE tenants SET situacao = {texto} WHERE id = {tenant}");
    }
}
