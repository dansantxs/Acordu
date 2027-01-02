using Acordu.Domain.Entities;
using Acordu.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>Spec do F23, F23b (design §1.4): desfazer o acerto dos links que falhou, para o mesmo contexto continuar.</summary>
[Collection(ColecaoBanco.Nome)]
public sealed class AcessosDoPortalTests(BancoFixture banco)
{
    [Fact]
    public async Task Desfazer_TransacaoAbortada_ContextoSegueESoAMudancaDosLinksSePerde()
    {
        var tenant = Guid.NewGuid();
        var cliente = Dados.Cliente(tenant);
        var solicitacao = Dados.Solicitacao(tenant, cliente.Id);
        var (link, _) = Dados.Acesso(tenant, cliente.Id, solicitacao.Id);
        var (deOutro, _) = Dados.Acesso(tenant, cliente.Id, solicitacao.Id);
        await using (var preparo = banco.DaEquipe(tenant))
        {
            preparo.Add(Tenant.Criar(tenant, "Estúdio Traço", Dados.Agora, Guid.NewGuid(), TimeSpan.FromDays(30)));
            preparo.AddRange(cliente, solicitacao, link, deOutro);
            await preparo.SaveChangesAsync();
        }

        await using var db = banco.DaEquipe(tenant);
        var acessos = new AcessosDoPortal(db);
        await db.Database.BeginTransactionAsync();
        (await acessos.LinksNaoRevogadosAsync(solicitacao.Id, link.ContatoId)).Should().ContainSingle().Which.Substituir(Dados.Agora);
        (await acessos.LinksNaoRevogadosAsync(solicitacao.Id, deOutro.ContatoId)).Should().ContainSingle().Which.Revogar(Dados.Agora);
        var falha = () => db.Database.ExecuteSqlAsync($"SELECT 1 / 0");
        await falha.Should().ThrowAsync<PostgresException>();
        var abortada = () => db.Solicitacoes.CountAsync();
        (await abortada.Should().ThrowAsync<Exception>()).Which.GetBaseException()
            .Should().BeOfType<PostgresException>().Which.SqlState.Should().Be(PostgresErrorCodes.InFailedSqlTransaction);

        await acessos.DesfazerAsync(solicitacao.Id, link.ContatoId);

        db.Database.CurrentTransaction.Should().BeNull();
        await db.SaveChangesAsync();
        await using var leitura = banco.DaEquipe(tenant);
        var gravados = await leitura.AcessosPortal.AsNoTracking().ToListAsync();
        gravados.Single(a => a.Id == link.Id).Substituido.Should().BeFalse("a mudança desfeita não vai num save alheio");
        gravados.Single(a => a.Id == deOutro.Id).Revogado.Should().BeTrue("o que não é do acerto continua pendente e é gravado");
    }

    [Theory] // o acerto "nunca lança": a conexão morre sem o Npgsql saber, e só o rollback do descarte descobre
    [InlineData(false)]
    [InlineData(true)]
    public async Task Desfazer_ConexaoDerrubadaAntesDoRollback_NaoLancaEContextoSegue(bool abortada)
    {
        await using var db = banco.DaEquipe(Guid.NewGuid());
        await db.Database.BeginTransactionAsync();
        var processo = await db.Database.SqlQuery<int>($"SELECT pg_backend_pid() AS \"Value\"").SingleAsync();
        if (abortada)
        {
            var falha = () => db.Database.ExecuteSqlAsync($"SELECT 1 / 0");
            await falha.Should().ThrowAsync<PostgresException>();
        }

        await using (var outra = banco.DaEquipe(Guid.NewGuid()))
        {
            (await outra.Database.SqlQuery<bool>($"SELECT pg_terminate_backend({processo}, 5000) AS \"Value\"").SingleAsync())
                .Should().BeTrue();
        }

        var desfazer = () => new AcessosDoPortal(db).DesfazerAsync(Guid.NewGuid(), Guid.NewGuid());

        await desfazer.Should().NotThrowAsync();
        db.Database.CurrentTransaction.Should().BeNull();
        var depois = () => db.Solicitacoes.CountAsync();
        await depois.Should().NotThrowAsync("a segunda tentativa abre outra conexão");
    }

    [Fact]
    public async Task Desfazer_SemTransacao_NaoFalha()
    {
        await using var db = banco.DaEquipe(Guid.NewGuid());

        var desfazer = () => new AcessosDoPortal(db).DesfazerAsync(Guid.NewGuid(), Guid.NewGuid());

        await desfazer.Should().NotThrowAsync();
    }
}
