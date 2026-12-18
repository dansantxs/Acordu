using Acordu.Application.Common;
using Acordu.Application.Recorrencias;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Persistence.Consultas;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// F18b (design D3, passos 3 e 4): os clientes no alvo de uma etiqueta agora (ativos, grafia exata, só do tenant) e os que já
/// têm a tarefa de uma ocorrência. F18f (design D5): os clientes no alvo pelo nome, os contratos do tipo, a quantidade no
/// detalhe e na lista, o filtro da lista por cliente e o histórico das ocorrências.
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

    private static Contrato Contrato(
        Guid tenant, Guid cliente, TipoContrato tipo = TipoContrato.MensalFixo, DateOnly? inicio = null, DateOnly? fim = null) =>
        Domain.Entities.Contrato.Criar(
            Guid.NewGuid(), tenant, cliente, tipo, new Periodo(inicio ?? new DateOnly(2026, 1, 1), fim),
            tipo == TipoContrato.Avulso ? null : Duracao.FromHoras(20), Dados.Politica());

    [Fact] // F18-18, F18-19, F18-20, F18-22
    public async Task ClientesDoAlvoAsync_PorEtiqueta_AtivosComAGrafiaExataDoTenantPeloNome()
    {
        var responsavel = Guid.NewGuid();
        var verde = ComEtiquetas(_tenant, "Condomínio Verde", null, "condomínio");
        var azul = ComEtiquetas(_tenant, "Condomínio Azul", responsavel, "varejo", "condomínio");
        var inativo = ComEtiquetas(_tenant, "Condomínio Inativo", null, "condomínio");
        inativo.Inativar();
        var maiuscula = ComEtiquetas(_tenant, "Condomínio Maiúscula", null, "Condomínio");
        var outroTenant = Guid.NewGuid();
        await GravarAsync(_tenant, verde, azul, inativo, maiuscula);
        await GravarAsync(outroTenant, ComEtiquetas(outroTenant, "Condomínio de Outra Empresa", null, "condomínio"));

        await using var db = banco.DaEquipe(_tenant);
        var alvo = await Consultas(db, Quem.Equipe(_tenant)).ClientesDoAlvoAsync("condomínio", null);

        alvo.Should().Equal(
            new ClienteDoAlvo(azul.Id, "Condomínio Azul", responsavel), new ClienteDoAlvo(verde.Id, "Condomínio Verde", null));
    }

    [Fact] // D5: na por cliente, o cliente dela se ativo
    public async Task ClientesDoAlvoAsync_PorCliente_OClienteSeAtivo()
    {
        var ativo = Dados.Cliente(_tenant, "Padaria Bom Grão");
        var inativo = Dados.Cliente(_tenant, "Padaria Fechada");
        inativo.Inativar();
        await GravarAsync(_tenant, ativo, inativo);

        await using var db = banco.DaEquipe(_tenant);
        var consultas = Consultas(db, Quem.Equipe(_tenant));

        (await consultas.ClientesDoAlvoAsync(null, ativo.Id)).Select(c => c.Id).Should().Equal(ativo.Id);
        (await consultas.ClientesDoAlvoAsync(null, inativo.Id)).Should().BeEmpty();
    }

    [Fact] // F18-18, F18-21 (D4): os candidatos de cada cliente, do tipo, vigentes na data e não SUSPENSOS, numa consulta
    public async Task ContratosDoTipoAsync_VariosClientes_DoTipoVigentesNaDataNaoSuspensosDoTenant()
    {
        var azul = Dados.Cliente(_tenant, "Condomínio Azul");
        var verde = Dados.Cliente(_tenant, "Condomínio Verde");
        var vigente = Contrato(_tenant, azul.Id);
        var encerradoQueCobre = Contrato(_tenant, verde.Id, inicio: new DateOnly(2026, 1, 1), fim: new DateOnly(2026, 12, 31));
        encerradoQueCobre.Encerrar(new DateOnly(2026, 10, 31));
        var suspenso = Contrato(_tenant, verde.Id, inicio: new DateOnly(2026, 2, 1));
        suspenso.Suspender();
        var outroTipo = Contrato(_tenant, azul.Id, TipoContrato.BancoHoras);
        var futuro = Contrato(_tenant, verde.Id, inicio: new DateOnly(2027, 1, 1));
        var outroTenant = Guid.NewGuid();
        var deFora = Dados.Cliente(outroTenant, "De fora");
        await GravarAsync(_tenant, azul, verde, vigente, encerradoQueCobre, suspenso, outroTipo, futuro);
        await GravarAsync(outroTenant, deFora, Contrato(outroTenant, deFora.Id));

        await using var db = banco.DaEquipe(_tenant);
        var contratos = await Consultas(db, Quem.Equipe(_tenant)).ContratosDoTipoAsync(
            [azul.Id, verde.Id, deFora.Id], TipoContrato.MensalFixo, new DateOnly(2026, 10, 6));

        contratos.Select(c => (c.Id, c.ClienteId)).Should().BeEquivalentTo([(vigente.Id, azul.Id), (encerradoQueCobre.Id, verde.Id)]);
        contratos.Single(c => c.Id == encerradoQueCobre.Id).Status.Should().Be(StatusContrato.Encerrado);
    }

    [Fact] // F18-05: o detalhe da por etiqueta traz os clientes ativos no alvo hoje; zero quando ninguém tem a etiqueta
    public async Task DetalharAsync_PorEtiqueta_QuantidadeDeClientesAtivosNoAlvo()
    {
        var inativo = ComEtiquetas(_tenant, "Condomínio Inativo", null, "condomínio");
        inativo.Inativar();
        var condominio = Dados.RecorrenciaPorEtiqueta(_tenant);
        var academia = Dados.RecorrenciaPorEtiqueta(_tenant, "academia");
        var cliente = Dados.Cliente(_tenant);
        var porCliente = Dados.Recorrencia(_tenant, cliente.Id);
        await GravarAsync(
            _tenant, ComEtiquetas(_tenant, "Condomínio Azul", null, "condomínio"), ComEtiquetas(_tenant, "Condomínio Verde", null, "condomínio"),
            inativo, cliente, condominio, academia, porCliente);

        await using var db = banco.DaEquipe(_tenant);
        var consultas = Consultas(db, Quem.Equipe(_tenant));

        (await consultas.DetalharAsync(condominio.Id))!.QuantidadeClientes.Should().Be(2);
        (await consultas.DetalharAsync(academia.Id))!.QuantidadeClientes.Should().Be(0);
        (await consultas.DetalharAsync(porCliente.Id))!.QuantidadeClientes.Should().BeNull("a quantidade é só da por etiqueta");
    }

    [Fact] // F18-55: a lista traz a por etiqueta com a etiqueta e a quantidade; o filtro por cliente acha a que o alcança hoje
    public async Task ListarAsync_PorEtiquetaEFiltroPorCliente_EtiquetaQuantidadeEAsQueOAlcancam()
    {
        var azul = ComEtiquetas(_tenant, "Condomínio Azul", null, "condomínio");
        var verde = ComEtiquetas(_tenant, "Condomínio Verde", null, "condomínio", "academia");
        var inativo = ComEtiquetas(_tenant, "Condomínio Inativo", null, "condomínio");
        inativo.Inativar();
        var condominio = Dados.RecorrenciaPorEtiqueta(_tenant);
        var academia = Dados.RecorrenciaPorEtiqueta(_tenant, "academia");
        var vazia = Dados.RecorrenciaPorEtiqueta(_tenant, "prédio");
        var doAzul = Dados.Recorrencia(_tenant, azul.Id);
        await GravarAsync(_tenant, azul, verde, inativo, condominio, academia, vazia, doAzul);
        var outroTenant = Guid.NewGuid();
        await GravarAsync(outroTenant, ComEtiquetas(outroTenant, "De fora", null, "condomínio"), Dados.RecorrenciaPorEtiqueta(outroTenant));

        await using var db = banco.DaEquipe(_tenant);
        var consultas = Consultas(db, Quem.Equipe(_tenant));
        var todas = await consultas.ListarAsync(null, null, null, new Paginacao(null, null));

        todas.Total.Should().Be(4);
        var porEtiqueta = todas.Itens.Single(r => r.Id == condominio.Id);
        porEtiqueta.TipoAlvo.Should().Be(TipoAlvoRecorrencia.Etiqueta);
        porEtiqueta.Etiqueta.Should().Be("condomínio");
        porEtiqueta.QuantidadeClientes.Should().Be(2, "o inativo e o de outra empresa não contam");
        porEtiqueta.TipoContrato.Should().Be(TipoContrato.MensalFixo);
        porEtiqueta.ClienteId.Should().BeNull();
        porEtiqueta.ClienteNome.Should().BeNull();
        todas.Itens.Single(r => r.Id == academia.Id).QuantidadeClientes.Should().Be(1);
        todas.Itens.Single(r => r.Id == vazia.Id).QuantidadeClientes.Should().Be(0);
        var daAzul = todas.Itens.Single(r => r.Id == doAzul.Id);
        daAzul.TipoAlvo.Should().Be(TipoAlvoRecorrencia.Cliente);
        daAzul.ClienteNome.Should().Be("Condomínio Azul");
        daAzul.QuantidadeClientes.Should().BeNull();

        (await consultas.ListarAsync(azul.Id, null, null, new Paginacao(null, null))).Itens.Select(r => r.Id)
            .Should().BeEquivalentTo([doAzul.Id, condominio.Id]);
        (await consultas.ListarAsync(verde.Id, null, null, new Paginacao(null, null))).Itens.Select(r => r.Id)
            .Should().BeEquivalentTo([condominio.Id, academia.Id]);
        (await consultas.ListarAsync(inativo.Id, null, null, new Paginacao(null, null))).Itens
            .Should().BeEmpty("o cliente inativo não está no alvo hoje");
        (await consultas.ListarAsync(azul.Id, StatusRecorrencia.Pausada, null, new Paginacao(null, null))).Total.Should().Be(0);
    }

    [Fact] // F18-52: o histórico da data mais recente, pelo nome do cliente dentro da data, e o filtro por cliente
    public async Task TarefasAsync_HistoricoDaRecorrencia_DaDataMaisRecentePeloNomeEFiltroPorCliente()
    {
        var verde = Dados.Cliente(_tenant, "Condomínio Verde");
        var azul = Dados.Cliente(_tenant, "Condomínio Azul");
        var recorrencia = Dados.RecorrenciaPorEtiqueta(_tenant);
        var outra = Dados.RecorrenciaPorEtiqueta(_tenant);
        var novembro = new DateOnly(2026, 11, 30);
        var verdeOutubro = Tarefa.CriarDeRecorrencia(Guid.NewGuid(), recorrencia, Outubro, verde.Id, null);
        var azulOutubro = Tarefa.CriarDeRecorrencia(Guid.NewGuid(), recorrencia, Outubro, azul.Id, null);
        var verdeNovembro = Tarefa.CriarDeRecorrencia(Guid.NewGuid(), recorrencia, novembro, verde.Id, null);
        azulOutubro.Iniciar();
        await GravarAsync(
            _tenant, verde, azul, recorrencia, outra, verdeOutubro, azulOutubro, verdeNovembro,
            Tarefa.CriarDeRecorrencia(Guid.NewGuid(), outra, Outubro, azul.Id, null), Dados.Tarefa(_tenant, azul.Id));

        await using var db = banco.DaEquipe(_tenant);
        var consultas = Consultas(db, Quem.Equipe(_tenant));
        var todas = await consultas.TarefasAsync(recorrencia.Id, null, new Paginacao(null, null));

        todas.Total.Should().Be(3);
        todas.Itens.Select(t => t.TarefaId).Should().Equal(verdeNovembro.Id, azulOutubro.Id, verdeOutubro.Id);
        todas.Itens[1].Should().Be(new TarefaDaRecorrenciaDto(
            azulOutubro.Id, Outubro, "Fechamento mensal", StatusTarefa.Fazendo, new Referencia(azul.Id, "Condomínio Azul")));
        var doVerde = await consultas.TarefasAsync(recorrencia.Id, verde.Id, new Paginacao(null, null));
        doVerde.Itens.Select(t => t.TarefaId).Should().Equal(verdeNovembro.Id, verdeOutubro.Id);
        doVerde.Total.Should().Be(2);
        var pagina = await consultas.TarefasAsync(recorrencia.Id, null, new Paginacao(2, 2));
        pagina.Itens.Select(t => t.TarefaId).Should().Equal(verdeOutubro.Id);
        pagina.Total.Should().Be(3);
    }

    [Fact] // F18-70, RNF-SEG-01: o contexto de outra empresa não vê a recorrência, o cliente nem as tarefas dela
    public async Task ExisteClienteExisteETarefasAsync_ContextoDeOutraEmpresa_NadaVisivel()
    {
        var azul = Dados.Cliente(_tenant, "Condomínio Azul");
        var recorrencia = Dados.RecorrenciaPorEtiqueta(_tenant);
        await GravarAsync(_tenant, azul, recorrencia, Tarefa.CriarDeRecorrencia(Guid.NewGuid(), recorrencia, Outubro, azul.Id, null));
        var outroTenant = Guid.NewGuid();

        await using var db = banco.DaEquipe(outroTenant);
        var consultas = Consultas(db, Quem.Equipe(outroTenant));

        (await consultas.ExisteAsync(recorrencia.Id)).Should().BeFalse();
        (await consultas.ClienteExisteAsync(azul.Id)).Should().BeFalse();
        (await consultas.TarefasAsync(recorrencia.Id, null, new Paginacao(null, null))).Total.Should().Be(0);
        (await consultas.ContratoAsync(Guid.NewGuid())).Should().BeNull();
    }
}
