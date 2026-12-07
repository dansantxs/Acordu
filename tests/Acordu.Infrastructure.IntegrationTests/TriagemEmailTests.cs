using Acordu.Application.Abstractions;
using Acordu.Application.Common;
using Acordu.Application.EntradaEmail;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;
using Acordu.Infrastructure.Persistence.Consultas;
using Acordu.Infrastructure.Persistence.EntradaEmail;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// Spec do F15, F15k (F15-71, F15-76, F15-77, F15-107; design D10 e D16; ADR 0015, itens 3 e 4): os itens da triagem no
/// banco de verdade. A corrida de dois tratamentos falha na versão (<c>xmin</c>) e é reconhecida como "saiu no meio"; a
/// leitura fica na empresa do contexto; o expurgo de 30 dias apaga em todas as empresas, inclusive as só leitura, e tira
/// os anexos do storage.
/// </summary>
[Collection(ColecaoBanco.Nome)]
public sealed class TriagemEmailTests(BancoFixture banco)
{
    private async Task<Tenant> EmpresaAsync()
    {
        var tenant = Tenant.Criar(Guid.NewGuid(), "Estúdio Traço", Dados.Agora, Guid.NewGuid(), TimeSpan.FromDays(30));
        await using var db = banco.DaEquipe(tenant.Id);
        db.Add(tenant);
        await db.SaveChangesAsync();
        return tenant;
    }

    private async Task SituacaoAsync(Guid tenantId, string situacao)
    {
        await using var db = banco.DaEquipe(tenantId);
        var desde = Dados.Agora.ToUniversalTime();
        await db.Database.ExecuteSqlAsync(
            $"UPDATE tenants SET situacao = {situacao}, somente_leitura_desde = {desde} WHERE id = {tenantId}");
    }

    private static ItemTriagemEmail Item(Guid tenant, DateTimeOffset recebidoEm)
    {
        var id = Guid.NewGuid();
        return ItemTriagemEmail.Receber(
            id, tenant, "pedro@outro.com.br", "Pedro", "Orçamento", "Quanto custa?", MotivoTriagem.Desconhecido, [],
            [new NovoAnexo("foto.png", "image/png", 1024, $"{tenant}/triagem/{id}/{Guid.NewGuid()}")],
            null, new PoliticaAnexos(20L * 1024 * 1024, ["image/png"], 5), recebidoEm);
    }

    private async Task<ItemTriagemEmail> GravarAsync(Guid tenant, DateTimeOffset recebidoEm)
    {
        var item = Item(tenant, recebidoEm);
        await using var db = banco.DaEquipe(tenant);
        db.Add(item);
        await db.SaveChangesAsync();
        return item;
    }

    [Fact] // F15-81 no descarte (design D10): o segundo DELETE não acha a linha e falha na versão
    public async Task SaiuNoMeio_DoisTratamentosDoMesmoItem_OSegundoFalhaNaVersaoEEReconhecido()
    {
        var tenant = await EmpresaAsync();
        var item = await GravarAsync(tenant.Id, Dados.Agora);
        await using var primeiro = banco.DaEquipe(tenant.Id);
        await using var segundo = banco.DaEquipe(tenant.Id);
        var triagemPrimeiro = new TriagemEmail(primeiro);
        var triagemSegundo = new TriagemEmail(segundo);
        var lidoPrimeiro = (await triagemPrimeiro.ObterAsync(item.Id))!;
        var lidoSegundo = (await triagemSegundo.ObterAsync(item.Id))!;
        lidoSegundo.Anexos.Should().ContainSingle("o item vem com os anexos");

        triagemPrimeiro.Remover(lidoPrimeiro);
        await primeiro.SaveChangesAsync();
        triagemSegundo.Remover(lidoSegundo);
        var acao = () => segundo.SaveChangesAsync();

        var falha = (await acao.Should().ThrowAsync<DbUpdateConcurrencyException>()).Which;
        triagemSegundo.SaiuNoMeio(falha).Should().BeTrue();
    }

    [Fact] // F15-81 na conversão e na junção (F15m): lido de novo do banco, mesmo com o item na unidade de trabalho
    public async Task ExisteAsync_ItemTratadoPorOutroContexto_FalsoMesmoComOItemCarregado()
    {
        var tenant = await EmpresaAsync();
        var item = await GravarAsync(tenant.Id, Dados.Agora);
        var deOutra = await GravarAsync((await EmpresaAsync()).Id, Dados.Agora);
        await using var primeiro = banco.DaEquipe(tenant.Id);
        await using var segundo = banco.DaEquipe(tenant.Id);
        var triagemSegundo = new TriagemEmail(segundo);
        (await triagemSegundo.ObterAsync(item.Id)).Should().NotBeNull();
        (await triagemSegundo.ExisteAsync(item.Id)).Should().BeTrue();

        var triagemPrimeiro = new TriagemEmail(primeiro);
        triagemPrimeiro.Remover((await triagemPrimeiro.ObterAsync(item.Id))!);
        await primeiro.SaveChangesAsync();

        (await triagemSegundo.ExisteAsync(item.Id)).Should().BeFalse("o item já saiu, ainda que carregado neste contexto");
        (await triagemSegundo.ExisteAsync(deOutra.Id)).Should().BeFalse("o de outra empresa não existe para esta");
    }

    [Fact]
    public void SaiuNoMeio_OutraFalha_Falso()
    {
        using var db = banco.DaEquipe(Guid.NewGuid());
        var triagem = new TriagemEmail(db);

        triagem.SaiuNoMeio(new EmpresaSomenteLeituraException()).Should().BeFalse();
        triagem.SaiuNoMeio(new DbUpdateException("unicidade")).Should().BeFalse();
    }

    [Fact] // F15-78 nas leituras do F15k
    public async Task Consultas_ItemDeOutraEmpresa_NemNaListaNemPeloId()
    {
        var a = await EmpresaAsync();
        var b = await EmpresaAsync();
        var deA = await GravarAsync(a.Id, Dados.Agora);
        var deB = await GravarAsync(b.Id, Dados.Agora);
        await using var db = banco.DaEquipe(a.Id);
        var consultas = new ConsultasTriagemEmail(db);

        (await consultas.ListarAsync(new Paginacao(1, 50))).Itens.Select(i => i.Id).Should().Equal(deA.Id);
        (await consultas.PendentesAsync()).Should().Be(1);
        (await consultas.DetalharAsync(deB.Id)).Should().BeNull();
        (await consultas.AnexoAsync(deB.Id, deB.Anexos[0].Id)).Should().BeNull();
        (await new TriagemEmail(db).ObterAsync(deB.Id)).Should().BeNull();
    }

    [Fact] // F15-79 na camada de dados: no contexto do contato a triagem não existe
    public async Task Consultas_ContextoDoContato_Vazio()
    {
        var tenant = await EmpresaAsync();
        var item = await GravarAsync(tenant.Id, Dados.Agora);
        await using var db = banco.DoCliente(tenant.Id, Guid.NewGuid());
        var consultas = new ConsultasTriagemEmail(db);

        (await consultas.PendentesAsync()).Should().Be(0);
        (await consultas.DetalharAsync(item.Id)).Should().BeNull();
    }

    [Theory] // F15-77, F15-107
    [InlineData(null)]
    [InlineData("VENCIDA")]
    [InlineData("CANCELADA")]
    public async Task ExpurgarTriagemAsync_ItemCom30Dias_ApagaComOsAnexosInclusiveNaSoLeitura(string? situacao)
    {
        var armazenamento = new ArmazenamentoQueAnota();
        await using var servicos = new Servicos(banco, s => s.AddSingleton<IArmazenamentoArquivos>(armazenamento));
        var agora = servicos.Relogio.Agora;
        var tenant = await EmpresaAsync();
        var vencido = await GravarAsync(tenant.Id, agora.AddDays(-30).AddMinutes(-1));
        var recente = await GravarAsync(tenant.Id, agora.AddDays(-30).AddMinutes(1));
        if (situacao is not null)
            await SituacaoAsync(tenant.Id, situacao);
        var expurgo = new ExpurgoEmailEntrada(
            servicos.Raiz.GetRequiredService<IServiceScopeFactory>(), servicos.Relogio, new OpcoesEmailEntrada());

        var removidos = await expurgo.ExpurgarTriagemAsync();

        removidos.Should().BeGreaterThanOrEqualTo(1);
        await using var db = banco.DaEquipe(tenant.Id);
        (await db.ItensTriagemEmail.AsNoTracking().Select(i => i.Id).ToListAsync()).Should().Equal(recente.Id);
        (await db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM anexos_triagem_email WHERE item_triagem_id = {vencido.Id}")
            .SingleAsync()).Should().Be(0, "os anexos saem em cascata");
        armazenamento.Removidas.Should().Contain(vencido.Anexos[0].ChaveArmazenamento)
            .And.NotContain(recente.Anexos[0].ChaveArmazenamento);
    }

    [Fact] // D10: EmailEntrada__DiasTriagem
    public async Task ExpurgarTriagemAsync_RetencaoConfigurada_UsaOsDiasDaConfiguracao()
    {
        await using var servicos = new Servicos(banco, s => s.AddSingleton<IArmazenamentoArquivos>(new ArmazenamentoQueAnota()));
        var agora = servicos.Relogio.Agora;
        var tenant = await EmpresaAsync();
        await GravarAsync(tenant.Id, agora.AddDays(-3));
        var expurgo = new ExpurgoEmailEntrada(
            servicos.Raiz.GetRequiredService<IServiceScopeFactory>(), servicos.Relogio, new OpcoesEmailEntrada(diasTriagem: 2));

        await expurgo.ExpurgarTriagemAsync();

        await using var db = banco.DaEquipe(tenant.Id);
        (await db.ItensTriagemEmail.CountAsync()).Should().Be(0);
    }

    [Fact] // melhor esforço: o storage fora do ar não desfaz o expurgo
    public async Task ExpurgarTriagemAsync_StorageFalha_ItemApagadoMesmoAssim()
    {
        await using var servicos = new Servicos(banco, s => s.AddSingleton<IArmazenamentoArquivos>(new ArmazenamentoQueAnota(falhar: true)));
        var tenant = await EmpresaAsync();
        await GravarAsync(tenant.Id, servicos.Relogio.Agora.AddDays(-40));
        var expurgo = new ExpurgoEmailEntrada(
            servicos.Raiz.GetRequiredService<IServiceScopeFactory>(), servicos.Relogio, new OpcoesEmailEntrada());

        await expurgo.ExpurgarTriagemAsync();

        await using var db = banco.DaEquipe(tenant.Id);
        (await db.ItensTriagemEmail.CountAsync()).Should().Be(0);
    }

    private sealed class ArmazenamentoQueAnota(bool falhar = false) : IArmazenamentoArquivos
    {
        public System.Collections.Concurrent.ConcurrentBag<string> Removidas { get; } = [];

        public Task EnviarAsync(string chave, Stream conteudo, long tamanhoBytes, string tipoConteudo, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task CopiarAsync(string origem, string destino, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task RemoverAsync(string chave, CancellationToken cancellationToken = default)
        {
            if (falhar)
                throw new IOException("storage fora do ar");
            Removidas.Add(chave);
            return Task.CompletedTask;
        }

        public Uri UrlDeDownload(string chave, string nomeArquivo, string tipoConteudo, TimeSpan validade) => new("https://exemplo.invalid/");
    }
}
