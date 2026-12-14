using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// F18a (design D1 e D2): a recorrência por etiqueta é gravada sem cliente, o <c>CHECK</c> <c>ck_recorrencias_alvo</c>
/// repete no banco as invariantes do alvo, e o índice único (recorrencia_id, data_referencia, cliente_id) dá uma tarefa
/// por recorrência, data e cliente.
/// </summary>
[Collection(ColecaoBanco.Nome)]
public sealed class RecorrenciaPorEtiquetaTests(BancoFixture banco)
{
    private const string Check = "ck_recorrencias_alvo";
    private const string Indice = "ix_tarefas_recorrencia_id_data_referencia_cliente_id";
    private static readonly DateOnly Outubro = new(2026, 10, 31);

    private readonly Guid _tenant = Guid.NewGuid();

    private async Task GravarAsync(params object[] entidades)
    {
        await using var db = banco.DaEquipe(_tenant);
        db.AddRange(entidades);
        await db.SaveChangesAsync();
    }

    private async Task<PostgresException> RecusaAsync(Func<Persistence.AcorduDbContext, Task> acao)
    {
        await using var db = banco.DaEquipe(_tenant);
        var excecao = await ((Func<Task>)(() => acao(db))).Should().ThrowAsync<Exception>();
        return excecao.Which as PostgresException
            ?? excecao.Which.InnerException.Should().BeOfType<PostgresException>().Subject;
    }

    [Fact]
    public async Task Gravar_PorEtiqueta_RelidaSemClienteComEtiquetaETipoEmTexto()
    {
        var recorrencia = Dados.RecorrenciaPorEtiqueta(_tenant, "  condomínio   residencial ", TipoContrato.MensalFixo);
        await GravarAsync(recorrencia);

        await using var db = banco.DaEquipe(_tenant);
        var lida = await db.Recorrencias.SingleAsync(r => r.Id == recorrencia.Id);
        lida.ClienteId.Should().BeNull();
        lida.ContratoId.Should().BeNull();
        lida.Etiqueta.Should().Be("condomínio residencial");
        lida.TipoContrato.Should().Be(TipoContrato.MensalFixo);
        lida.Modelo.Should().Be(recorrencia.Modelo);
        lida.ProximaData.Should().Be(Outubro);
        var tipo = await db.Database
            .SqlQuery<string>($"SELECT tipo_contrato AS \"Value\" FROM recorrencias WHERE id = {recorrencia.Id}")
            .SingleAsync();
        tipo.Should().Be("MENSAL_FIXO", "enum como texto em SCREAMING_SNAKE (convenções §1)");
    }

    [Fact]
    public async Task Gravar_PorEtiquetaSemTipo_RelidaSemContrato()
    {
        var recorrencia = Dados.RecorrenciaPorEtiqueta(_tenant, tipoContrato: null);
        await GravarAsync(recorrencia);

        await using var db = banco.DaEquipe(_tenant);
        (await db.Recorrencias.SingleAsync(r => r.Id == recorrencia.Id)).TipoContrato.Should().BeNull();
    }

    [Fact] // F18-17: a por cliente continua gravada como antes, sem etiqueta nem tipo
    public async Task Gravar_PorCliente_SemEtiquetaNemTipo()
    {
        var cliente = Dados.Cliente(_tenant);
        var recorrencia = Dados.Recorrencia(_tenant, cliente.Id);
        await GravarAsync(cliente, recorrencia);

        await using var db = banco.DaEquipe(_tenant);
        var lida = await db.Recorrencias.SingleAsync(r => r.Id == recorrencia.Id);
        lida.ClienteId.Should().Be(cliente.Id);
        lida.Etiqueta.Should().BeNull();
        lida.TipoContrato.Should().BeNull();
    }

    [Fact]
    public async Task Check_PorClienteComEtiqueta_Recusa()
    {
        var cliente = Dados.Cliente(_tenant);
        var recorrencia = Dados.Recorrencia(_tenant, cliente.Id);
        await GravarAsync(cliente, recorrencia);

        var erro = await RecusaAsync(db => db.Database.ExecuteSqlAsync(
            $"UPDATE recorrencias SET etiqueta = 'condomínio' WHERE id = {recorrencia.Id}"));

        erro.ConstraintName.Should().Be(Check);
    }

    [Fact]
    public async Task Check_PorClienteComTipo_Recusa()
    {
        var cliente = Dados.Cliente(_tenant);
        var recorrencia = Dados.Recorrencia(_tenant, cliente.Id);
        await GravarAsync(cliente, recorrencia);

        var erro = await RecusaAsync(db => db.Database.ExecuteSqlAsync(
            $"UPDATE recorrencias SET tipo_contrato = 'AVULSO' WHERE id = {recorrencia.Id}"));

        erro.ConstraintName.Should().Be(Check);
    }

    [Fact]
    public async Task Check_SemClienteNemEtiqueta_Recusa()
    {
        var recorrencia = Dados.RecorrenciaPorEtiqueta(_tenant);
        await GravarAsync(recorrencia);

        var erro = await RecusaAsync(db => db.Database.ExecuteSqlAsync(
            $"UPDATE recorrencias SET etiqueta = NULL WHERE id = {recorrencia.Id}"));

        erro.ConstraintName.Should().Be(Check);
    }

    [Fact]
    public async Task Check_PorEtiquetaComContratoPeloId_Recusa()
    {
        var recorrencia = Dados.RecorrenciaPorEtiqueta(_tenant);
        await GravarAsync(recorrencia);

        var erro = await RecusaAsync(db => db.Database.ExecuteSqlAsync(
            $"UPDATE recorrencias SET contrato_id = {Guid.NewGuid()} WHERE id = {recorrencia.Id}"));

        erro.ConstraintName.Should().Be(Check);
    }

    [Fact]
    public async Task Check_ClienteEEtiquetaJuntos_Recusa()
    {
        var cliente = Dados.Cliente(_tenant);
        var recorrencia = Dados.RecorrenciaPorEtiqueta(_tenant);
        await GravarAsync(cliente, recorrencia);

        var erro = await RecusaAsync(db => db.Database.ExecuteSqlAsync(
            $"UPDATE recorrencias SET cliente_id = {cliente.Id}, tipo_contrato = NULL WHERE id = {recorrencia.Id}"));

        erro.ConstraintName.Should().Be(Check);
    }

    [Fact] // F18-17: na por cliente, o índice novo barra a segunda tarefa da mesma data, como o antigo
    public async Task Indice_PorClienteSegundaTarefaDaMesmaData_Recusa()
    {
        var cliente = Dados.Cliente(_tenant);
        var recorrencia = Dados.Recorrencia(_tenant, cliente.Id);
        await GravarAsync(cliente, recorrencia, Tarefa.CriarDeRecorrencia(Guid.NewGuid(), recorrencia, Outubro, cliente.Id, null));

        var erro = await RecusaAsync(db =>
        {
            db.Add(Tarefa.CriarDeRecorrencia(Guid.NewGuid(), recorrencia, Outubro, cliente.Id, null));
            return db.SaveChangesAsync();
        });

        erro.ConstraintName.Should().Be(Indice);
    }

    [Fact] // design D2: na por etiqueta, uma tarefa por cliente na mesma data; a segunda do mesmo cliente é recusada
    public async Task Indice_PorEtiquetaUmaPorClienteNaMesmaData_GravaESegundaDoMesmoClienteRecusa()
    {
        var a = Dados.Cliente(_tenant, "Condomínio A");
        var b = Dados.Cliente(_tenant, "Condomínio B");
        var recorrencia = Dados.RecorrenciaPorEtiqueta(_tenant);
        await GravarAsync(
            a, b, recorrencia,
            Tarefa.CriarDeRecorrencia(Guid.NewGuid(), recorrencia, Outubro, a.Id, null),
            Tarefa.CriarDeRecorrencia(Guid.NewGuid(), recorrencia, Outubro, b.Id, null),
            Tarefa.CriarDeRecorrencia(Guid.NewGuid(), recorrencia, Outubro.AddDays(30), a.Id, null));

        var erro = await RecusaAsync(db =>
        {
            db.Add(Tarefa.CriarDeRecorrencia(Guid.NewGuid(), recorrencia, Outubro, a.Id, null));
            return db.SaveChangesAsync();
        });

        erro.ConstraintName.Should().Be(Indice);
        await using var leitura = banco.DaEquipe(_tenant);
        (await leitura.Tarefas.CountAsync(t => t.RecorrenciaId == recorrencia.Id)).Should().Be(3);
    }
}
