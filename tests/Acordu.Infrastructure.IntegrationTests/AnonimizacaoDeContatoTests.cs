using Acordu.Application.Common;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Persistence.Clientes;
using Acordu.Infrastructure.Persistence.Consultas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// Spec do F22, F22a (design D1, D3, D5 e D6): a migration sobre um banco em uso, a versão e o número do contato, os períodos da
/// conta (com o plano das consultas) e o título do aviso "Entrega lida" quando a entrega já não existe.
/// </summary>
[Collection(ColecaoBanco.Nome)]
public sealed class AnonimizacaoDeContatoTests(BancoFixture banco)
{
    private static readonly DateTimeOffset Agora = Dados.Agora.ToUniversalTime();

    [Fact] // F22-79, F22-80; design D6 e riscos da migration
    public async Task Migration_BancoComAvisosAntigos_TituloSemONomeEBancoServeAVersaoAnterior()
    {
        var nome = $"migracao_{Guid.NewGuid():N}";
        await using (var admin = new NpgsqlConnection(banco.ConnectionString))
        {
            await admin.OpenAsync();
            await using var criar = new NpgsqlCommand("CREATE DATABASE " + nome, admin);
            await criar.ExecuteNonQueryAsync();
        }

        var opcoes = new DbContextOptionsBuilder<AcorduDbContext>();
        AcorduDbContextOptions.Configurar(
            opcoes, new NpgsqlConnectionStringBuilder(banco.ConnectionString) { Database = nome }.ConnectionString);
        await using var db = new AcorduDbContext(opcoes.Options, Quem.Sistema());
        var todas = db.Database.GetMigrations().ToList();
        var indice = todas.FindIndex(m => m.EndsWith("_AnonimizacaoDeContato", StringComparison.Ordinal));
        await db.GetService<IMigrator>().MigrateAsync(todas[indice - 1]);
        var (tenant, cliente, usuario) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await db.Database.ExecuteSqlAsync($"INSERT INTO clientes (id, nome, ativo, tenant_id) VALUES ({cliente}, 'Padaria', true, {tenant})");
        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO contatos (id, nome, email, ativo, cliente_id) VALUES ({Guid.NewGuid()}, 'Marta', 'marta@bomgrao.com', true, {cliente})");
        var longo = new string('a', 255);
        await AvisoAsync("proposta.pdf", "Entrega lida em #1: proposta.pdf, por Marta", 1);
        await AvisoAsync("orçamento, por Marta, por hora.pdf", "Entrega lida em #2: orçamento, por Marta, por hora.pdf, por Marta", 2);
        await AvisoAsync(longo, $"Entrega lida em #3: {longo}, por Mart", 3);
        await AvisoAsync(null, "Entrega lida em #4: sumiu.pdf, por Marta", 4);
        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO notificacoes (id, tenant_id, usuario_id, categoria, chave, titulo, criada_em) VALUES ({Guid.NewGuid()}, {tenant}, {usuario}, 'SLA', 'sla:5', 'Prazo da #5, por vencer', now())");

        await db.Database.MigrateAsync();

        string[] esperados =
        [
            "Entrega lida em #1: proposta.pdf", "Entrega lida em #2: orçamento, por Marta, por hora.pdf", $"Entrega lida em #3: {longo}",
            "Entrega lida", "Prazo da #5, por vencer",
        ];
        (await TitulosAsync()).Should().BeEquivalentTo(esperados);
        await db.Database.ExecuteSqlRawAsync(ScriptsDeDados.TirarContatoDoAvisoDeEntrega);
        (await TitulosAsync()).Should().BeEquivalentTo(esperados, "rodar de novo dá o mesmo resultado");
        // A versão anterior continua no ar: grava o contato sem as colunas novas e o aviso com o título dela.
        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO contatos (id, nome, email, ativo, cliente_id) VALUES ({Guid.NewGuid()}, 'João', 'joao@bomgrao.com', true, {cliente})");
        await using var daEquipe = new AcorduDbContext(opcoes.Options, Quem.Equipe(tenant));
        (await daEquipe.Clientes.AsNoTracking().SelectMany(c => c.Contatos).ToListAsync())
            .Should().HaveCount(2).And.OnlyContain(c => c.AnonimizadoEm == null && c.NumeroAnonimizacao == null);

        Task<List<string>> TitulosAsync() => db.Database.SqlQuery<string>($"SELECT titulo AS \"Value\" FROM notificacoes").ToListAsync();

        async Task AvisoAsync(string? arquivo, string titulo, int numero)
        {
            var (solicitacao, mensagem, anexo, entrega) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            if (arquivo is not null)
            {
                await db.Database.ExecuteSqlAsync($"""
                    INSERT INTO solicitacoes (id, numero, titulo, cliente_id, prioridade, status, origem, aberta_em, tenant_id)
                    VALUES ({solicitacao}, {numero}, 'Logo', {cliente}, 'MEDIA', 'ABERTA', 'INTERNA', now(), {tenant})
                    """);
                await db.Database.ExecuteSqlAsync($"""
                    INSERT INTO interacoes (id, solicitacao_id, autor_id, autor_eh_cliente, visibilidade, registrada_em, canal, tenant_id, cliente_id)
                    VALUES ({mensagem}, {solicitacao}, {usuario}, false, 'EXTERNA', now(), 'ACORDU', {tenant}, {cliente})
                    """);
                await db.Database.ExecuteSqlAsync($"""
                    INSERT INTO anexos (id, nome_arquivo, tipo_conteudo, tamanho_bytes, chave_armazenamento, interacao_id)
                    VALUES ({anexo}, {arquivo}, 'application/pdf', 1, {anexo.ToString()}, {mensagem})
                    """);
                await db.Database.ExecuteSqlAsync($"""
                    INSERT INTO entregas_formais (id, solicitacao_id, interacao_id, anexo_id, enviada_em, marcada_por_id, marcada_em, tenant_id, cliente_id)
                    VALUES ({entrega}, {solicitacao}, {mensagem}, {anexo}, now(), {usuario}, now(), {tenant}, {cliente})
                    """);
            }

            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO notificacoes (id, tenant_id, usuario_id, categoria, chave, titulo, criada_em)
                VALUES ({Guid.NewGuid()}, {tenant}, {usuario}, 'ENTREGAS', {"entrega-lida:" + entrega}, {titulo}, now())
                """);
        }
    }

    [Fact] // design D5: gravar o mesmo contato em dois contextos
    public async Task SaveChanges_MesmoContatoEmDoisContextos_OSegundoEDisputa_OColegaPassa()
    {
        var (tenant, cliente, contatos) = await ClienteAsync("Marta", "João");
        await using var um = banco.DaEquipe(tenant);
        await using var outro = banco.DaEquipe(tenant);
        await using var doColega = banco.DaEquipe(tenant);
        var noUm = await um.Clientes.SingleAsync(c => c.Id == cliente);
        var noOutro = await outro.Clientes.SingleAsync(c => c.Id == cliente);
        var noDoColega = await doColega.Clientes.SingleAsync(c => c.Id == cliente);
        noUm.AnonimizarContato(contatos[0], Agora);
        await um.SaveChangesAsync();

        noOutro.AtualizarContato(contatos[0], "Marta de volta", "marta@bomgrao.com", null, null);
        noDoColega.AtualizarContato(contatos[1], "João Prado", "joao@bomgrao.com", null, null);

        await outro.Invoking(d => d.SaveChangesAsync()).Should().ThrowAsync<DbUpdateConcurrencyException>();
        await doColega.SaveChangesAsync();
        await using var db = banco.DaEquipe(tenant);
        (await db.Clientes.AsNoTracking().SelectMany(c => c.Contatos).Select(c => c.Nome).ToListAsync())
            .Should().BeEquivalentTo("Contato removido 1", "João Prado");
    }

    [Fact] // design D3: dois contatos do cliente ao mesmo tempo não ficam com o mesmo rótulo
    public async Task SaveChanges_DoisContatosDoClienteAoMesmoTempo_NumeroUnicoRecusaOSegundo()
    {
        var (tenant, cliente, contatos) = await ClienteAsync("Marta", "João");
        await using var um = banco.DaEquipe(tenant);
        await using var outro = banco.DaEquipe(tenant);
        (await um.Clientes.SingleAsync(c => c.Id == cliente)).AnonimizarContato(contatos[0], Agora);
        (await outro.Clientes.SingleAsync(c => c.Id == cliente)).AnonimizarContato(contatos[1], Agora);
        await um.SaveChangesAsync();

        var recusa = (await outro.Invoking(d => d.SaveChangesAsync()).Should().ThrowAsync<DbUpdateException>()).Which;

        recusa.InnerException.Should().BeOfType<PostgresException>().Which.ConstraintName.Should().Be("ix_contatos_cliente_id_numero_anonimizacao");
        var simultaneos = new ContatosSimultaneos();
        simultaneos.NumeroGravadoNoMeio(recusa).Should().BeTrue();
        simultaneos.EmailGravadoNoMeio(recusa).Should().BeFalse("cada índice tem a sua resposta");
    }

    [Fact] // F22-12, F22-14, F22-81: as fronteiras do período, com os instantes gravados no banco
    public async Task DeAutoresAsync_FronteirasDoPeriodo_ContatoOuContaConformeOUltimoAceite()
    {
        var (tenant, cliente, contatos) = await ClienteAsync("Marta", "Marta de novo");
        var conta = Guid.NewGuid();
        await using (var db = banco.DaEquipe(tenant))
        {
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO usuarios (id, nome, email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled, access_failed_count)
                VALUES ({conta}, 'Marta da Conta', true, false, false, false, 0)
                """);
            // Contato 1 às 10h, equipe às 12h, contato 2 às 14h.
            await PortalAsync(db, tenant, cliente, contatos[0], conta, Agora.AddHours(1));
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO convites_equipe (id, email, papel_id, convidado_por, criado_em, aceito_em, usuario_id, tenant_id)
                VALUES ({Guid.CreateVersion7()}, 'marta@bomgrao.com', {Guid.NewGuid()}, {Guid.NewGuid()}, now(), {Agora.AddHours(3)}, {conta}, {tenant})
                """);
            await PortalAsync(db, tenant, cliente, contatos[1], conta, Agora.AddHours(5));
            (await db.Clientes.SingleAsync(c => c.Id == cliente)).AnonimizarContato(contatos[0], Agora.AddHours(9));
            await db.SaveChangesAsync();
        }

        await using var leitura = banco.DaEquipe(tenant);
        var instante = TimeSpan.FromMicroseconds(1);
        (TimeSpan Em, PapelDoAutor Papel, bool Contato)[] casos =
        [
            (TimeSpan.FromHours(1) - instante, PapelDoAutor.Desconhecido, false),
            (TimeSpan.FromHours(1), PapelDoAutor.Desconhecido, true),
            (TimeSpan.FromHours(1), PapelDoAutor.Cliente, true),
            (TimeSpan.FromHours(1), PapelDoAutor.Equipe, false),
            (TimeSpan.FromHours(3) - instante, PapelDoAutor.Desconhecido, true),
            (TimeSpan.FromHours(3), PapelDoAutor.Desconhecido, false),
            (TimeSpan.FromHours(4), PapelDoAutor.Cliente, true), // quem falou como cliente não falou pela equipe
            (TimeSpan.FromHours(5), PapelDoAutor.Cliente, false),
            (TimeSpan.FromHours(8), PapelDoAutor.Desconhecido, false),
        ];
        var autorias = casos.Select(c => new Autoria(conta, Agora + c.Em, c.Papel)).ToList();

        var autores = await Nomes.DeAutoresAsync(leitura, autorias, CancellationToken.None);

        autorias.Select(autores.De).Should().Equal(casos.Select(c =>
            c.Contato ? new Referencia(contatos[0], "Contato removido 1") : new Referencia(conta, "Marta da Conta")));
        var periodo = new PeriodoAnonimizado(conta, contatos[0], Agora.AddHours(1), Agora.AddHours(3));
        (await Nomes.PeriodosDoFiltroAsync(leitura, conta, CancellationToken.None)).Should().Equal(periodo);
        (await Nomes.PeriodosDoFiltroAsync(leitura, contatos[0], CancellationToken.None)).Should().Equal(periodo);
        (await Nomes.PeriodosDoFiltroAsync(leitura, contatos[1], CancellationToken.None)).Should().BeEmpty();
        await using var outraEmpresa = banco.DaEquipe(Guid.NewGuid());
        (await Nomes.DeAutoresAsync(outraEmpresa, autorias, CancellationToken.None)).De(autorias[1]).Id.Should().Be(conta, "o período é da empresa");
    }

    [Fact] // design D1: dois aceites no mesmo instante, sempre a mesma resposta
    public void Contato_AceitesNoMesmoInstante_VenceOConviteMaisNovoEmQualquerOrdem()
    {
        var (conta, contato) = (Guid.NewGuid(), Guid.NewGuid());
        var antigo = new Aceite(Guid.CreateVersion7(Agora), conta, Agora, true, contato, "Contato removido 1");
        var novo = new Aceite(Guid.CreateVersion7(Agora.AddSeconds(1)), conta, Agora, true, null, null);
        var autoria = new Autoria(conta, Agora, PapelDoAutor.Cliente);

        new PeriodosDasContas([antigo, novo]).Contato(autoria).Should().BeNull();
        new PeriodosDasContas([novo, antigo]).Contato(autoria).Should().BeNull();
    }

    [Fact] // RNF-DES-01: nada de consulta por linha
    public async Task DeAutoresAsync_CemAutores_NoMaximoQuatroConsultas()
    {
        var (tenant, cliente, contatos) = await ClienteAsync("Marta", "João");
        var contas = Enumerable.Range(0, 100).Select(_ => Guid.NewGuid()).ToList();
        await using (var db = banco.DaEquipe(tenant))
        {
            foreach (var conta in contas)
                await PortalAsync(db, tenant, cliente, contatos[contas.IndexOf(conta) % 2], conta, Agora);
            (await db.Clientes.SingleAsync(c => c.Id == cliente)).AnonimizarContato(contatos[0], Agora);
            await db.SaveChangesAsync();
        }

        var captura = new PlanoDeConsulta.Captura();
        await using var leitura = PlanoDeConsulta.Contexto(banco.ConnectionString, Quem.Equipe(tenant), captura);

        await Nomes.DeAutoresAsync(leitura, contas.Select(c => new Autoria(c, Agora, PapelDoAutor.Desconhecido)), CancellationToken.None);

        captura.Consultas.Should().HaveCount(4);
    }

    [Fact] // F22-79: a entrega sumiu (retenção, dado de exemplo apagado) e a versão anterior ainda gravou o nome
    public async Task ListarAsync_AvisoDeEntregaQueSumiu_SoEntregaLida()
    {
        var (tenant, usuario) = (Guid.NewGuid(), Guid.NewGuid());
        await using var db = banco.DaEquipe(tenant);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO notificacoes (id, tenant_id, usuario_id, categoria, chave, titulo, criada_em)
            VALUES ({Guid.NewGuid()}, {tenant}, {usuario}, 'ENTREGAS', {"entrega-lida:" + Guid.NewGuid()}, 'Entrega lida em #7: a.pdf, por Marta', now())
            """);

        var sino = await new ConsultasNotificacoes(db).ListarAsync(usuario, false, new Paginacao(1, 20));

        sino.Itens.Should().ContainSingle().Which.Titulo.Should().Be("Entrega lida");
    }

    private async Task<(Guid Tenant, Guid Cliente, Guid[] Contatos)> ClienteAsync(params string[] nomes)
    {
        var tenant = Guid.NewGuid();
        var cliente = Dados.Cliente(tenant);
        var contatos = nomes.Select((n, i) => cliente.AdicionarContato(n, $"pessoa{i}@bomgrao.com", null, null).Id).ToArray();
        await using var db = banco.DaEquipe(tenant);
        db.Add(cliente);
        await db.SaveChangesAsync();
        return (tenant, cliente.Id, contatos);
    }

    private static Task<int> PortalAsync(AcorduDbContext db, Guid tenant, Guid cliente, Guid contato, Guid conta, DateTimeOffset em) =>
        db.Database.ExecuteSqlAsync($"""
            INSERT INTO convites_portal (id, contato_id, escopo, criado_em, aceito_em, usuario_id, tenant_id, cliente_id)
            VALUES ({Guid.CreateVersion7()}, {contato}, 'PROPRIAS', now(), {em}, {conta}, {tenant}, {cliente})
            """);
}
