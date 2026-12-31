using Acordu.Application.Abstractions;
using Acordu.Application.Anexos;
using Acordu.Application.Auditoria;
using Acordu.Application.Common;
using Acordu.Application.Entregas;
using Acordu.Application.Portal;
using Acordu.Domain.Acesso;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.Events;
using Acordu.Domain.Exceptions;
using Acordu.Infrastructure.MultiTenancy;
using Acordu.Infrastructure.Persistence.Auditoria;
using Acordu.Infrastructure.Persistence.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// Spec do F17, F17d (design D2 e D3; convenções §1, "Regra entre uma raiz da empresa e uma de rastro"): o download do
/// portal (<see cref="DownloadPortal"/>) e a desmarcação (<see cref="ComandosEntrega"/>), os dois caminhos reais, correndo
/// com duas transações de verdade, nas duas ordens (F17-14); e a trava filtrada pelo cliente do contato (F17-23).
/// Para segurar uma transação no meio, a unidade de trabalho de um dos lados espera um sinal antes do commit: a trava já
/// foi tomada e a gravação já está no change tracker.
/// </summary>
[Collection(ColecaoBanco.Nome)]
public sealed class LeituraPeloPortalTests(BancoFixture banco)
{
    /// <summary>Tempo para a outra transação chegar à trava e ficar esperando.</summary>
    private static readonly TimeSpan Espera = TimeSpan.FromMilliseconds(500);

    private readonly Guid _pessoa = Guid.NewGuid();
    private readonly Guid _contato = Guid.NewGuid();

    private async Task<(Guid Tenant, Guid Cliente, Interacao Mensagem)> ConversaAsync()
    {
        var tenant = Guid.NewGuid();
        var cliente = Dados.Cliente(tenant);
        var solicitacao = Dados.Solicitacao(tenant, cliente.Id);
        var mensagem = Dados.Interacao(tenant, cliente.Id, solicitacao.Id);
        await using var db = banco.DaEquipe(tenant);
        db.Add(Tenant.Criar(tenant, "Estúdio Traço", Dados.Agora, Guid.NewGuid(), TimeSpan.FromDays(30)));
        db.AddRange(cliente, solicitacao, mensagem, Dados.Entrega(mensagem));
        await db.SaveChangesAsync();
        return (tenant, cliente.Id, mensagem);
    }

    private AsyncServiceScope DaEquipe(Servicos servicos, Guid tenant)
    {
        var escopo = servicos.Raiz.CreateAsyncScope();
        escopo.ServiceProvider.GetRequiredService<ContextoTenant>().DefinirUsuario(
            tenant, _pessoa, "Dono", [Permissoes.SolicitacaoVer, Permissoes.SolicitacaoComentar], null, null);
        return escopo;
    }

    private static AsyncServiceScope DoContato(Servicos servicos, Guid tenant, Guid cliente)
    {
        var escopo = servicos.Raiz.CreateAsyncScope();
        escopo.ServiceProvider.GetRequiredService<ContextoTenant>().DefinirUsuario(
            tenant, Guid.NewGuid(), "Cliente", [Permissoes.PortalSolicitacaoVer], cliente, EscopoPortal.TodasDoCliente);
        return escopo;
    }

    private static IUnitOfWork Unidade(AsyncServiceScope escopo) => escopo.ServiceProvider.GetRequiredService<IUnitOfWork>();

    private static ComandosEntrega Comandos(AsyncServiceScope escopo, Servicos servicos, IUnitOfWork unidade)
    {
        var sp = escopo.ServiceProvider;
        return new ComandosEntrega(
            sp.GetRequiredService<ITenantContext>(), sp.GetRequiredService<IEntregasFormais>(),
            sp.GetRequiredService<IRepositorio<Solicitacao>>(), sp.GetRequiredService<IAuditoria>(), unidade, servicos.Relogio);
    }

    /// <summary>O caso de uso da rota do portal, com o contato da sessão fixo (a sessão em si é coberta nos funcionais).</summary>
    private DownloadPortal Download(AsyncServiceScope escopo, Servicos servicos, Guid cliente, IUnitOfWork unidade, Guid? contato = null)
    {
        var sp = escopo.ServiceProvider;
        return new DownloadPortal(
            sp.GetRequiredService<ITenantContext>(),
            new PortalFixo(new ContatoDoPortal(contato ?? _contato, cliente, EscopoPortal.TodasDoCliente)),
            sp.GetRequiredService<IConsultasPortal>(),
            new RegistroDeLeitura(sp.GetRequiredService<IEntregasFormais>(), unidade, servicos.Relogio),
            new RecebimentoAnexos(new ArmazenamentoDeUrl()));
    }

    private async Task<int> TrilhaAsync(Guid tenant, string acao)
    {
        await using var db = banco.DaEquipe(tenant);
        return await db.Set<RegistroAuditoria>().CountAsync(r => r.Acao == acao);
    }

    [Fact] // F17-14, ordem 1: a leitura trava antes; a desmarcação espera, vê a leitura e é recusada (F17-04)
    public async Task UrlAsync_LeituraComATravaAntes_DesmarcacaoEsperaERecusaComEntregaLida()
    {
        await using var servicos = new Servicos(banco);
        var (tenant, cliente, mensagem) = await ConversaAsync();
        var anexo = mensagem.Anexos[0].Id;

        await using var portal = DoContato(servicos, tenant, cliente);
        var segura = new UnidadeComPortao(Unidade(portal));
        var baixar = Download(portal, servicos, cliente, segura).UrlAsync(anexo);
        await segura.Chegou.Task.WaitAsync(TimeSpan.FromSeconds(15));

        await using var equipe = DaEquipe(servicos, tenant);
        var desmarcar = Comandos(equipe, servicos, Unidade(equipe)).DesmarcarAsync(anexo);
        await Task.Delay(Espera);
        desmarcar.IsCompleted.Should().BeFalse("a desmarcação espera a trava da leitura");

        segura.Soltar();

        (await baixar).Should().NotBeNull();
        await ((Func<Task>)(() => desmarcar)).Should().ThrowAsync<EntregaLidaException>();
        await using var db = banco.DaEquipe(tenant);
        var entrega = await db.EntregasFormais.SingleAsync(e => e.AnexoId == anexo);
        (await db.LeiturasEntrega.Where(l => l.EntregaId == entrega.Id).Select(l => l.ContatoId).ToListAsync()).Should().Equal(_contato);
        (await TrilhaAsync(tenant, AcoesAuditoria.EntregaDesmarcacao)).Should().Be(0);
    }

    [Fact] // F17-14, ordem 2: a desmarcação trava antes; o download espera, não acha a entrega e sai como anexo comum
    public async Task UrlAsync_DesmarcacaoComATravaAntes_DownloadEsperaESaiComUrlSemLeitura()
    {
        await using var servicos = new Servicos(banco);
        var (tenant, cliente, mensagem) = await ConversaAsync();
        var anexo = mensagem.Anexos[0].Id;

        await using var equipe = DaEquipe(servicos, tenant);
        var segura = new UnidadeComPortao(Unidade(equipe));
        var desmarcar = Comandos(equipe, servicos, segura).DesmarcarAsync(anexo);
        await segura.Chegou.Task.WaitAsync(TimeSpan.FromSeconds(15));

        await using var portal = DoContato(servicos, tenant, cliente);
        var baixar = Download(portal, servicos, cliente, Unidade(portal)).UrlAsync(anexo);
        await Task.Delay(Espera);
        baixar.IsCompleted.Should().BeFalse("o download espera a trava da desmarcação");

        segura.Soltar();

        await desmarcar;
        (await baixar).Should().NotBeNull("o arquivo sai como anexo comum");
        await using var db = banco.DaEquipe(tenant);
        (await db.EntregasFormais.AnyAsync(e => e.AnexoId == anexo)).Should().BeFalse();
        (await db.LeiturasEntrega.AnyAsync()).Should().BeFalse("nunca fica leitura de entrega desmarcada");
        (await TrilhaAsync(tenant, AcoesAuditoria.EntregaDesmarcacao)).Should().Be(1);
    }

    [Fact] // F17-14 e design D4: dois pedidos juntos do mesmo contato, na primeira leitura, deixam uma linha só e nenhum erro
    public async Task UrlAsync_DoisPedidosJuntosDoMesmoContato_UmaLeituraSemViolarOIndice()
    {
        await using var servicos = new Servicos(banco);
        var (tenant, cliente, mensagem) = await ConversaAsync();
        var anexo = mensagem.Anexos[0].Id;
        await using var um = DoContato(servicos, tenant, cliente);
        await using var outro = DoContato(servicos, tenant, cliente);

        var urls = await Task.WhenAll(
            Download(um, servicos, cliente, Unidade(um)).UrlAsync(anexo),
            Download(outro, servicos, cliente, Unidade(outro)).UrlAsync(anexo));

        urls.Should().AllSatisfy(u => u.Should().NotBeNull());
        await using var db = banco.DaEquipe(tenant);
        var leitura = (await db.LeiturasEntrega.ToListAsync()).Should().ContainSingle().Subject;
        leitura.ContatoId.Should().Be(_contato);
        leitura.UltimaEm.Should().BeOnOrAfter(leitura.PrimeiraEm);
    }

    [Fact] // F17-36: dois contatos leem juntos; a trava põe em fila e só a primeira leitura gravada emite o aviso
    public async Task UrlAsync_DoisContatosJuntosNaPrimeiraLeitura_UmEventoEntregaLidaSoDoPrimeiro()
    {
        await using var servicos = new Servicos(banco);
        var (tenant, cliente, mensagem) = await ConversaAsync();
        var anexo = mensagem.Anexos[0].Id;
        var colega = Guid.NewGuid();

        await using var primeiro = DoContato(servicos, tenant, cliente);
        var segura = new UnidadeComPortao(Unidade(primeiro));
        var baixarPrimeiro = Download(primeiro, servicos, cliente, segura).UrlAsync(anexo);
        await segura.Chegou.Task.WaitAsync(TimeSpan.FromSeconds(15));

        await using var segundo = DoContato(servicos, tenant, cliente);
        var baixarSegundo = Download(segundo, servicos, cliente, Unidade(segundo), colega).UrlAsync(anexo);
        await Task.Delay(Espera);
        baixarSegundo.IsCompleted.Should().BeFalse("a segunda leitura espera a trava da primeira");

        segura.Soltar();

        (await baixarPrimeiro).Should().NotBeNull();
        (await baixarSegundo).Should().NotBeNull();
        await using var db = banco.DaEquipe(tenant);
        (await db.LeiturasEntrega.Select(l => l.ContatoId).ToListAsync()).Should().BeEquivalentTo([_contato, colega]);
        var eventos = await db.Set<MensagemOutbox>().Where(m => m.TenantId == tenant && m.Tipo == nameof(EntregaLida)).ToListAsync();
        var evento = (EntregaLida)SerializadorEventos.Desserializar(eventos.Should().ContainSingle().Subject.Tipo, eventos[0].Conteudo);
        evento.ContatoId.Should().Be(_contato, "o aviso é da primeira leitura gravada");
    }

    [Fact] // F17-23 (pendência do F17b): a trava no contexto do contato só acha a entrega do cliente dele
    public async Task TravarAsync_ContatoDeOutroClienteDaMesmaEmpresa_Nula()
    {
        await using var servicos = new Servicos(banco);
        var (tenant, cliente, mensagem) = await ConversaAsync();
        var outroCliente = Dados.Cliente(tenant, "Oficina do Zé");
        await using (var db = banco.DaEquipe(tenant))
        {
            db.Add(outroCliente);
            await db.SaveChangesAsync();
        }

        await using var deOutro = DoContato(servicos, tenant, outroCliente.Id);
        var entregaDeOutro = await deOutro.ServiceProvider.GetRequiredService<IEntregasFormais>().TravarAsync(mensagem.Anexos[0].Id);
        await using var doCliente = DoContato(servicos, tenant, cliente);
        var entregaDoCliente = await doCliente.ServiceProvider.GetRequiredService<IEntregasFormais>().TravarAsync(mensagem.Anexos[0].Id);

        entregaDeOutro.Should().BeNull();
        entregaDoCliente.Should().NotBeNull();
    }

    [Fact] // F17-23: pelo caminho real, o contato de outro cliente recebe 404 e nada é gravado
    public async Task UrlAsync_ContatoDeOutroClienteDaMesmaEmpresa_NaoEncontradoSemLeitura()
    {
        await using var servicos = new Servicos(banco);
        var (tenant, _, mensagem) = await ConversaAsync();
        var outroCliente = Dados.Cliente(tenant, "Oficina do Zé");
        await using (var db = banco.DaEquipe(tenant))
        {
            db.Add(outroCliente);
            await db.SaveChangesAsync();
        }

        await using var portal = DoContato(servicos, tenant, outroCliente.Id);
        var acao = () => Download(portal, servicos, outroCliente.Id, Unidade(portal)).UrlAsync(mensagem.Anexos[0].Id);

        await acao.Should().ThrowAsync<NaoEncontradoException>();
        await using var conferencia = banco.DaEquipe(tenant);
        (await conferencia.LeiturasEntrega.AnyAsync()).Should().BeFalse();
    }

    [Fact] // F17-47: a leitura guarda só a entrega, o contato, a primeira e a última leitura e a via (com as chaves do ADR 0002)
    public async Task Migration_LeiturasEntrega_SoAsColunasDoDesign()
    {
        await using var db = banco.Contexto(Quem.Sistema());

        var colunas = await db.Database
            .SqlQuery<string>($"""
                SELECT column_name AS "Value" FROM information_schema.columns
                WHERE table_schema = 'public' AND table_name = 'leituras_entrega'
                """)
            .ToListAsync();

        colunas.Should().BeEquivalentTo(
            "id", "tenant_id", "cliente_id", "solicitacao_id", "entrega_id", "contato_id", "via", "primeira_em", "ultima_em");
    }

    /// <summary>Unidade que, no <c>SalvarAsync</c>, avisa que chegou e espera o sinal para fazer o commit de verdade.</summary>
    private sealed class UnidadeComPortao(IUnitOfWork real) : IUnitOfWork
    {
        private readonly TaskCompletionSource _solta = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Chegou { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Soltar() => _solta.TrySetResult();

        public async Task SalvarAsync(CancellationToken cancellationToken = default)
        {
            Chegou.TrySetResult();
            await _solta.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
            await real.SalvarAsync(cancellationToken);
        }
    }

    private sealed class PortalFixo(ContatoDoPortal contato) : IPortalAtual
    {
        public Task<ContatoDoPortal?> ObterAsync(CancellationToken cancellationToken = default) => Task.FromResult<ContatoDoPortal?>(contato);

        public Task<ContatoDoPortal?> RelerAsync(CancellationToken cancellationToken = default) => ObterAsync(cancellationToken);
    }

    private sealed class ArmazenamentoDeUrl : IArmazenamentoArquivos
    {
        public Task EnviarAsync(string chave, Stream conteudo, long tamanhoBytes, string tipoConteudo, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task CopiarAsync(string origem, string destino, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task RemoverAsync(string chave, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Uri UrlDeDownload(string chave, string nomeArquivo, string tipoConteudo, TimeSpan validade) => new("https://exemplo.invalid/");
    }
}
