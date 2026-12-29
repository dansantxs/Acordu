using Acordu.Application.Clientes.Importacao;
using Acordu.Domain.Entities;
using Acordu.Infrastructure.MultiTenancy;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Persistence.Consultas;
using Acordu.Infrastructure.Persistence.Importacao;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>As leituras e a trava da importação de clientes (design do F21, D6 e D8; read side §6d).</summary>
[Collection(ColecaoBanco.Nome)]
public sealed class ImportacaoClientesTests(BancoFixture banco)
{
    private static ImportacaoClientes Importacao(AcorduDbContext db, Guid tenant) => new(db, new ConsultaSql(db, Quem.Equipe(tenant)));

    /// <summary>Trava já esperando, vista pelo próprio Postgres: sem pausa fixa no teste.</summary>
    private async Task EsperarNaFilaAsync(Task trava)
    {
        await using var db = banco.DaEquipe(Guid.NewGuid());
        for (var i = 0; i < 100; i++)
        {
            trava.IsCompleted.Should().BeFalse("a trava está com a outra transação");
            var esperando = await db.Database
                .SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM pg_locks WHERE locktype = 'advisory' AND NOT granted")
                .SingleAsync();
            if (esperando > 0)
                return;
            await Task.Delay(50);
        }

        throw new TimeoutException("Ninguém ficou esperando a trava.");
    }

    [Theory] // F21-43 (design D8): a segunda espera a primeira terminar e só então lê
    [InlineData(true)]
    [InlineData(false)]
    public async Task TravarAsync_DuasDaMesmaEmpresa_ASegundaEsperaELeOQueAPrimeiraDeixou(bool gravou)
    {
        var tenant = Guid.NewGuid();
        await using var primeira = banco.DaEquipe(tenant);
        await using var segunda = banco.DaEquipe(tenant);
        await Importacao(primeira, tenant).TravarAsync();
        primeira.Add(Dados.Cliente(tenant, "Padaria"));
        await primeira.SaveChangesAsync();

        var fila = Importacao(segunda, tenant).TravarAsync();
        await EsperarNaFilaAsync(fila);
        if (gravou)
            await primeira.Database.CommitTransactionAsync();
        else
            await primeira.Database.RollbackTransactionAsync();
        await fila.WaitAsync(TimeSpan.FromSeconds(15));

        (await Importacao(segunda, tenant).ClientesAsync()).Select(c => c.Nome).Should().Equal(gravou ? ["Padaria"] : []);
    }

    [Fact] // design D8: só a mesma empresa espera, e o cadastro um a um não entra na trava
    public async Task TravarAsync_OutraEmpresaECadastroUmAUm_NaoEsperam()
    {
        var (tenant, outro) = (Guid.NewGuid(), Guid.NewGuid());
        await using var primeira = banco.DaEquipe(tenant);
        await Importacao(primeira, tenant).TravarAsync();

        await using var daOutra = banco.DaEquipe(outro);
        await Importacao(daOutra, outro).TravarAsync().WaitAsync(TimeSpan.FromSeconds(15));
        await using var cadastro = banco.DaEquipe(tenant);
        cadastro.Add(Dados.Cliente(tenant));
        (await cadastro.SaveChangesAsync().WaitAsync(TimeSpan.FromSeconds(15))).Should().BePositive();
    }

    [Fact] // F21-41 (design D8): quem desiste na fila não fica com a trava, e quem cai sem commit a solta
    public async Task TravarAsync_CanceladaNaFilaEAbandonadaSemCommit_ATravaESolta()
    {
        var tenant = Guid.NewGuid();
        var primeira = banco.DaEquipe(tenant);
        await Importacao(primeira, tenant).TravarAsync();
        using var desistencia = new CancellationTokenSource();
        await using (var segunda = banco.DaEquipe(tenant))
        {
            var fila = Importacao(segunda, tenant).TravarAsync(desistencia.Token);
            await EsperarNaFilaAsync(fila);
            await desistencia.CancelAsync();
            await FluentActions.Awaiting(() => fila).Should().ThrowAsync<Exception>();
        }

        await primeira.DisposeAsync();

        await using var terceira = banco.DaEquipe(tenant);
        await Importacao(terceira, tenant).TravarAsync().WaitAsync(TimeSpan.FromSeconds(15));
    }

    [Fact]
    public async Task TravarAsync_SemTenant_Recusa()
    {
        await using var db = banco.Contexto(Quem.Sistema());

        await FluentActions.Awaiting(() => new ImportacaoClientes(db, new ConsultaSql(db, Quem.Sistema())).TravarAsync())
            .Should().ThrowAsync<IsolamentoVioladoException>();
    }

    [Fact] // F21-49, F21-74, F21-20
    public async Task ClientesAsync_ExemploInativoEOutraEmpresa_SoOsDaEmpresaAtivosPrimeiroNumaConsulta()
    {
        var (tenant, outro) = (Guid.NewGuid(), Guid.NewGuid());
        var inativo = Cliente.Criar(Guid.NewGuid(), tenant, "Bar", null, null);
        inativo.Inativar();
        var ativo = Dados.Cliente(tenant, "Padaria");
        var exemplo = Dados.Cliente(tenant, "Exemplo");
        exemplo.MarcarComoExemplo();
        await using (var db = banco.DaEquipe(tenant))
        {
            db.AddRange(inativo, ativo, exemplo);
            await db.SaveChangesAsync();
        }

        await using (var db = banco.DaEquipe(outro))
        {
            db.Add(Dados.Cliente(outro));
            await db.SaveChangesAsync();
        }

        var captura = new PlanoDeConsulta.Captura();
        await using var leitura = PlanoDeConsulta.Contexto(banco.ConnectionString, Quem.Equipe(tenant), captura);
        var clientes = await Importacao(leitura, tenant).ClientesAsync();

        clientes.Select(c => (c.Id, c.Nome, c.Documento, c.Ativo)).Should().Equal(
            (ativo.Id, "Padaria", "11222333000181", true), (inativo.Id, "Bar", null, false));
        captura.Consultas.Should().ContainSingle();
    }

    [Fact] // F21-35, F21-36, F21-49
    public async Task ContatosAtivosAsync_InativoOutroClienteEOutraEmpresa_SoOsAtivosDosClientesDadosNumaConsulta()
    {
        var (tenant, outro) = (Guid.NewGuid(), Guid.NewGuid());
        var (padaria, oficina, deOutra) = (Dados.Cliente(tenant), Dados.Cliente(tenant, "Oficina"), Dados.Cliente(outro));
        padaria.AdicionarContato("Ana", "ANA@x.com", null, null);
        padaria.InativarContato(padaria.AdicionarContato("Bia", "bia@x.com", null, null).Id);
        oficina.AdicionarContato("Caio", "caio@x.com", null, null);
        deOutra.AdicionarContato("Davi", "davi@x.com", null, null);
        await using (var db = banco.DaEquipe(tenant))
        {
            db.AddRange(padaria, oficina);
            await db.SaveChangesAsync();
        }

        await using (var db = banco.DaEquipe(outro))
        {
            db.Add(deOutra);
            await db.SaveChangesAsync();
        }

        var captura = new PlanoDeConsulta.Captura();
        await using var leitura = PlanoDeConsulta.Contexto(banco.ConnectionString, Quem.Equipe(tenant), captura);
        var contatos = await Importacao(leitura, tenant).ContatosAtivosAsync([padaria.Id, deOutra.Id]);

        contatos.Should().Equal(new ContatoCadastrado(padaria.Id, "ana@x.com"));
        captura.Consultas.Should().ContainSingle();
        (await Importacao(leitura, tenant).ContatosAtivosAsync([])).Should().BeEmpty();
    }

    [Fact] // F21-39, F21-49
    public async Task ClientesComContatosAsync_InativosEOutraEmpresa_SoOsDadosDaEmpresaComTodosOsContatosNumaConsulta()
    {
        var (tenant, outro) = (Guid.NewGuid(), Guid.NewGuid());
        var (padaria, oficina, deOutra) = (Dados.Cliente(tenant), Dados.Cliente(tenant, "Oficina"), Dados.Cliente(outro));
        padaria.AdicionarContato("Ana", "ana@x.com", null, null);
        padaria.InativarContato(padaria.AdicionarContato("Bia", "bia@x.com", null, null).Id);
        await using (var db = banco.DaEquipe(tenant))
        {
            db.AddRange(padaria, oficina);
            await db.SaveChangesAsync();
        }

        await using (var db = banco.DaEquipe(outro))
        {
            db.Add(deOutra);
            await db.SaveChangesAsync();
        }

        var captura = new PlanoDeConsulta.Captura();
        await using var leitura = PlanoDeConsulta.Contexto(banco.ConnectionString, Quem.Equipe(tenant), captura);
        var clientes = await Importacao(leitura, tenant).ClientesComContatosAsync([padaria.Id, deOutra.Id]);

        clientes.Should().ContainSingle().Which.Contatos.Select(c => (c.Email, c.Ativo)).Should()
            .BeEquivalentTo([("ana@x.com", true), ("bia@x.com", false)]);
        captura.Consultas.Should().ContainSingle();
    }

    [Fact] // F21-70 (design D8): com uma segunda conexão, que grava entre a leitura e a gravação
    public async Task ContatoSimultaneo_SoOIndiceDosContatosAtivos()
    {
        var tenant = Guid.NewGuid();
        var padaria = Dados.Cliente(tenant);
        await using (var db = banco.DaEquipe(tenant))
        {
            db.Add(padaria);
            await db.SaveChangesAsync();
        }

        await using var importacao = banco.DaEquipe(tenant);
        var porta = Importacao(importacao, tenant);
        var lido = (await porta.ClientesComContatosAsync([padaria.Id])).Single();
        await using (var ficha = banco.DaEquipe(tenant))
        {
            (await ficha.Clientes.SingleAsync(c => c.Id == padaria.Id)).AdicionarContato("Ana", "ana@x.com", null, null);
            await ficha.SaveChangesAsync();
        }

        lido.AdicionarContato("Ana", "ana@x.com", null, null);
        var corrida = (await FluentActions.Awaiting(() => importacao.SaveChangesAsync()).Should().ThrowAsync<DbUpdateException>()).Which;
        await using var repetido = banco.DaEquipe(tenant);
        repetido.Add(Cliente.Criar(padaria.Id, tenant, "Mesmo Id", null, null));
        var outroIndice = (await FluentActions.Awaiting(() => repetido.SaveChangesAsync()).Should().ThrowAsync<DbUpdateException>()).Which;

        porta.ContatoSimultaneo(corrida).Should().BeTrue();
        porta.ContatoSimultaneo(corrida.InnerException!).Should().BeFalse("só a gravação da unidade de trabalho");
        outroIndice.InnerException.Should().BeOfType<PostgresException>().Which.SqlState.Should().Be(PostgresErrorCodes.UniqueViolation);
        porta.ContatoSimultaneo(outroIndice).Should().BeFalse();
        porta.ContatoSimultaneo(new DbUpdateConcurrencyException("x")).Should().BeFalse();
    }
}
