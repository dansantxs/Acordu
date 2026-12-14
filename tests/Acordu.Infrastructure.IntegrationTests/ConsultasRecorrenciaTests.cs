using Acordu.Application.Recorrencias;
using Acordu.Domain.Entities;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Persistence.Consultas;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// F18b (design D3, passos 3 e 4): os clientes no alvo de uma etiqueta agora (ativos, grafia exata, só do tenant) e os que já
/// têm a tarefa de uma ocorrência.
/// </summary>
[Collection(ColecaoBanco.Nome)]
public sealed class ConsultasRecorrenciaTests(BancoFixture banco)
{
    private static readonly DateOnly Outubro = new(2026, 10, 31);

    private readonly Guid _tenant = Guid.NewGuid();

    private static ConsultasRecorrencia Consultas(AcorduDbContext db, Quem quem) => new(db, new ConsultaSql(db, quem));

    private async Task GravarAsync(Guid tenant, params object[] entidades)
    {
        await using var db = banco.DaEquipe(tenant);
        db.AddRange(entidades);
        await db.SaveChangesAsync();
    }

    private static Cliente ComEtiquetas(Guid tenant, string nome, Guid? responsavelId, params string[] etiquetas)
    {
        var cliente = Dados.Cliente(tenant, nome);
        cliente.DefinirEtiquetas(etiquetas);
        cliente.DefinirResponsavel(responsavelId);
        return cliente;
    }

    [Fact] // F18-31, F18-33, F18-41: o alvo da geração
    public async Task ClientesNoAlvoAsync_AtivosComAGrafiaExataDoTenant_ComOResponsavel()
    {
        var responsavel = Guid.NewGuid();
        var azul = ComEtiquetas(_tenant, "Condomínio Azul", responsavel, "varejo", "condomínio");
        var verde = ComEtiquetas(_tenant, "Condomínio Verde", null, "condomínio");
        var inativo = ComEtiquetas(_tenant, "Condomínio Inativo", null, "condomínio");
        inativo.Inativar();
        var maiuscula = ComEtiquetas(_tenant, "Condomínio Maiúscula", null, "Condomínio");
        var semAcento = ComEtiquetas(_tenant, "Condomínio Sem Acento", null, "condominio");
        var outroTenant = Guid.NewGuid();
        await GravarAsync(_tenant, azul, verde, inativo, maiuscula, semAcento);
        await GravarAsync(outroTenant, ComEtiquetas(outroTenant, "Condomínio de Outra Empresa", null, "condomínio"));

        await using var db = banco.DaEquipe(_tenant);
        var alvo = await Consultas(db, Quem.Equipe(_tenant)).ClientesNoAlvoAsync("condomínio");

        alvo.Should().BeEquivalentTo([new ClienteNoAlvo(azul.Id, responsavel), new ClienteNoAlvo(verde.Id, null)]);
    }

    [Fact] // F18-26, F18-27: o que falta numa ocorrência sai do índice (recorrencia_id, data_referencia, cliente_id)
    public async Task ClientesComTarefaAsync_SoOsDaOcorrencia()
    {
        var azul = Dados.Cliente(_tenant, "Condomínio Azul");
        var verde = Dados.Cliente(_tenant, "Condomínio Verde");
        var recorrencia = Dados.RecorrenciaPorEtiqueta(_tenant);
        var outra = Dados.RecorrenciaPorEtiqueta(_tenant);
        await GravarAsync(
            _tenant, azul, verde, recorrencia, outra,
            Tarefa.CriarDeRecorrencia(Guid.NewGuid(), recorrencia, Outubro, azul.Id, null),
            Tarefa.CriarDeRecorrencia(Guid.NewGuid(), recorrencia, new DateOnly(2026, 11, 30), verde.Id, null),
            Tarefa.CriarDeRecorrencia(Guid.NewGuid(), outra, Outubro, verde.Id, null));

        await using var db = banco.DaEquipe(_tenant);
        var comTarefa = await Consultas(db, Quem.Equipe(_tenant)).ClientesComTarefaAsync(recorrencia.Id, Outubro);

        comTarefa.Should().BeEquivalentTo([azul.Id]);
    }

    [Fact] // F18-41, RNF-SEG-01: o contexto de outra empresa não enxerga as tarefas da ocorrência
    public async Task ClientesComTarefaAsync_ContextoDeOutraEmpresa_Vazio()
    {
        var azul = Dados.Cliente(_tenant, "Condomínio Azul");
        var recorrencia = Dados.RecorrenciaPorEtiqueta(_tenant);
        await GravarAsync(_tenant, azul, recorrencia, Tarefa.CriarDeRecorrencia(Guid.NewGuid(), recorrencia, Outubro, azul.Id, null));
        var outroTenant = Guid.NewGuid();

        await using var db = banco.DaEquipe(outroTenant);
        var comTarefa = await Consultas(db, Quem.Equipe(outroTenant)).ClientesComTarefaAsync(recorrencia.Id, Outubro);

        comTarefa.Should().BeEmpty();
    }

    [Fact] // F18-33, F18-41: o alvo do contexto de outra empresa não traz cliente desta, e sem ninguém no alvo vem vazio
    public async Task ClientesNoAlvoAsync_ContextoDeOutraEmpresaOuSemNinguem_Vazio()
    {
        await GravarAsync(_tenant, ComEtiquetas(_tenant, "Condomínio Azul", null, "condomínio"));
        var outroTenant = Guid.NewGuid();

        await using var db = banco.DaEquipe(outroTenant);
        var alvo = await Consultas(db, Quem.Equipe(outroTenant)).ClientesNoAlvoAsync("condomínio");

        alvo.Should().BeEmpty();
    }

    [Fact] // D3: a ordem do alvo é pelo Id do cliente, estável entre execuções
    public async Task ClientesNoAlvoAsync_VariosClientes_OrdenadosPeloId()
    {
        Cliente[] clientes = [.. Enumerable.Range(0, 12).Select(i => ComEtiquetas(_tenant, $"Condomínio {i:00}", null, "condomínio"))];
        await GravarAsync(_tenant, [.. clientes]);

        await using var db = banco.DaEquipe(_tenant);
        var alvo = await Consultas(db, Quem.Equipe(_tenant)).ClientesNoAlvoAsync("condomínio");

        alvo.Select(c => c.Id).Should().Equal(clientes.Select(c => c.Id).Order());
    }
}
