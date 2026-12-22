using Acordu.Application.Relatorios;
using Acordu.Domain.Entities;
using Acordu.Domain.ValueObjects;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Persistence.Consultas;
using Acordu.Infrastructure.Seguranca;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>Somas do relatório de horas (read side §6b) no Postgres: período, agrupamentos, ordem, filtros e isolamento (F16a, F16b).</summary>
[Collection(ColecaoBanco.Nome)]
public sealed class ConsultasRelatorioHorasTests(BancoFixture banco)
{
    private static readonly DateOnly De = new(2026, 10, 10);
    private static readonly DateOnly Ate = new(2026, 10, 20);

    private readonly Guid _tenant = Guid.NewGuid();

    private static ConsultasRelatorioHoras Consultas(AcorduDbContext db, Quem quem) => new(new ConsultaSql(db, quem));

    private async Task<IReadOnlyList<SomaHorasGrupo>> SomarAsync(
        AgrupamentoHoras agrupamento, Guid? tenant = null, DateOnly? de = null, DateOnly? ate = null)
    {
        var alvo = tenant ?? _tenant;
        await using var db = banco.DaEquipe(alvo);
        return await Consultas(db, Quem.Equipe(alvo)).SomarAsync(agrupamento, de ?? De, ate ?? Ate);
    }

    private async Task<IReadOnlyList<SomaHorasGrupo>> FiltrarAsync(
        AgrupamentoHoras agrupamento, FiltroRelatorioHoras filtro, Guid? tenant = null)
    {
        var alvo = tenant ?? _tenant;
        await using var db = banco.DaEquipe(alvo);
        return await Consultas(db, Quem.Equipe(alvo)).SomarAsync(agrupamento, De, Ate, filtro);
    }

    private async Task<bool> ExisteAsync(Guid cliente, Guid? tenant = null)
    {
        var alvo = tenant ?? _tenant;
        await using var db = banco.DaEquipe(alvo);
        return await Consultas(db, Quem.Equipe(alvo)).ClienteExisteAsync(cliente);
    }

    private async Task<Cliente> ClienteComAsync(string nome, Guid? responsavel, Guid? tenant = null, params string[] etiquetas)
    {
        var cliente = Dados.Cliente(tenant ?? _tenant, nome);
        cliente.DefinirResponsavel(responsavel);
        cliente.DefinirEtiquetas(etiquetas);
        await using var db = banco.DaEquipe(tenant ?? _tenant);
        db.Add(cliente);
        await db.SaveChangesAsync();
        return cliente;
    }

    private static int Total(IEnumerable<SomaHorasGrupo> somas) => somas.Sum(s => s.FaturavelMinutos + s.NaoFaturavelMinutos);

    private async Task<Guid> PessoaAsync(string nome)
    {
        var usuario = new Usuario($"pessoa-{Guid.NewGuid():N}@exemplo.com", nome);
        await using var db = banco.Contexto(Quem.Sistema());
        db.Users.Add(usuario);
        await db.SaveChangesAsync();
        return usuario.Id;
    }

    private async Task<Cliente> ClienteAsync(string nome, Guid? tenant = null, bool inativo = false)
    {
        var cliente = Dados.Cliente(tenant ?? _tenant, nome);
        if (inativo)
            cliente.Inativar();
        await using var db = banco.DaEquipe(tenant ?? _tenant);
        db.Add(cliente);
        await db.SaveChangesAsync();
        return cliente;
    }

    private async Task ApontarAsync(
        Guid usuario, Guid? cliente, params (DateOnly Data, int Minutos, bool Faturavel)[] apontamentos) =>
        await ApontarNoTenantAsync(_tenant, usuario, cliente, apontamentos);

    private async Task ApontarNoTenantAsync(
        Guid tenant, Guid usuario, Guid? cliente, params (DateOnly Data, int Minutos, bool Faturavel)[] apontamentos)
    {
        var tarefa = Dados.Tarefa(tenant, cliente);
        await using var db = banco.DaEquipe(tenant);
        db.Add(tarefa);
        foreach (var (data, minutos, faturavel) in apontamentos)
        {
            db.Add(Apontamento.Registrar(
                Guid.NewGuid(), tenant, tarefa.Id, cliente, usuario, null, data, Duracao.FromMinutos(minutos), "Trabalho", null,
                faturavel, null, tarefaVisivelCliente: true, []));
        }

        await db.SaveChangesAsync();
    }

    [Fact] // F16-02
    public async Task SomarAsync_BordasDoPeriodo_EntramDeEAteEFicamForaVesperaEDiaSeguinte()
    {
        var ana = await PessoaAsync("Ana Lima");
        await ApontarAsync(
            ana, null, (De.AddDays(-1), 1, true), (De, 10, true), (new DateOnly(2026, 10, 15), 100, true), (Ate, 1000, true),
            (Ate.AddDays(1), 2, true));

        var somas = await SomarAsync(AgrupamentoHoras.Pessoa);

        somas.Should().ContainSingle().Which.FaturavelMinutos.Should().Be(1110);
    }

    [Fact] // F16-03
    public async Task SomarAsync_FaturavelENaoFaturavel_SeparadosPorLinha()
    {
        var ana = await PessoaAsync("Ana Lima");
        await ApontarAsync(ana, null, (De, 90, true), (De, 30, false), (Ate, 45, false));

        var soma = (await SomarAsync(AgrupamentoHoras.Pessoa)).Single();

        soma.FaturavelMinutos.Should().Be(90);
        soma.NaoFaturavelMinutos.Should().Be(75);
    }

    [Theory] // F16-04
    [InlineData(AgrupamentoHoras.Pessoa)]
    [InlineData(AgrupamentoHoras.Cliente)]
    public async Task SomarAsync_QualquerAgrupamento_SomaDasLinhasIgualASomaDiretaDosApontamentos(AgrupamentoHoras agrupamento)
    {
        var ana = await PessoaAsync("Ana Lima");
        var rafael = await PessoaAsync("Rafael Moura");
        var padaria = await ClienteAsync("Padaria Bom Grão");
        var contabil = await ClienteAsync("Contábil Silva");
        await ApontarAsync(ana, padaria.Id, (De, 90, true), (Ate, 30, false), (Ate.AddDays(1), 500, true));
        await ApontarAsync(ana, null, (De, 15, false));
        await ApontarAsync(rafael, contabil.Id, (De.AddDays(2), 240, true), (De.AddDays(3), 60, true));
        await ApontarAsync(rafael, padaria.Id, (De.AddDays(4), 25, false));
        // Outra empresa, com a mesma pessoa e dentro do período: não entra em nenhuma soma nem na soma direta.
        var outra = Guid.NewGuid();
        var deLa = await ClienteAsync("Padaria Bom Grão", outra);
        await ApontarNoTenantAsync(outra, ana, deLa.Id, (De, 900, true), (Ate, 800, false));
        await ApontarNoTenantAsync(outra, rafael, null, (De, 70, true));

        var somas = await SomarAsync(agrupamento);

        int direta;
        await using (var db = banco.DaEquipe(_tenant))
        {
            direta = (await db.Apontamentos.AsNoTracking().Where(a => a.Data >= De && a.Data <= Ate).ToListAsync())
                .Sum(a => a.Duracao.Minutos);
        }

        somas.Sum(s => s.FaturavelMinutos + s.NaoFaturavelMinutos).Should().Be(direta).And.Be(460);
        somas.Sum(s => s.FaturavelMinutos).Should().Be(390);
    }

    [Fact] // F16-12
    public async Task SomarAsync_PorPessoa_MaiorTotalPrimeiroEEmpatePeloNome()
    {
        var carla = await PessoaAsync("Carla Dias");
        var bruno = await PessoaAsync("Bruno Reis");
        var ana = await PessoaAsync("Ana Lima");
        await ApontarAsync(carla, null, (De, 60, true));
        await ApontarAsync(bruno, null, (De, 30, true), (Ate, 30, false));
        await ApontarAsync(ana, null, (De, 120, false));

        var somas = await SomarAsync(AgrupamentoHoras.Pessoa);

        somas.Select(s => s.Nome).Should().Equal("Ana Lima", "Bruno Reis", "Carla Dias");
        somas.Select(s => s.Id).Should().Equal(ana, bruno, carla);
    }

    [Fact] // F16-12: empate no total e no nome desempata pelo Id
    public async Task SomarAsync_PorPessoa_EmpateNoTotalEntreMesmoNomeEPeloNome_DepoisPeloId()
    {
        var homonimo1 = await PessoaAsync("Bia Costa");
        var homonimo2 = await PessoaAsync("Bia Costa");
        var antes = await PessoaAsync("Aline Prado");
        var maior = await PessoaAsync("Zeca Alves");
        await ApontarAsync(homonimo1, null, (De, 60, true));
        await ApontarAsync(homonimo2, null, (De, 30, true), (Ate, 30, false));
        await ApontarAsync(antes, null, (De, 60, false));
        await ApontarAsync(maior, null, (De, 61, true));

        var somas = await SomarAsync(AgrupamentoHoras.Pessoa);

        var homonimos = new[] { homonimo1, homonimo2 }.OrderBy(g => g.ToString(), StringComparer.Ordinal).ToArray();
        somas.Select(s => s.Id).Should().Equal(maior, antes, homonimos[0], homonimos[1]);
    }

    [Fact] // F16-14: empate no total e no nome entre clientes desempata pelo Id; Sem cliente entra na mesma ordem
    public async Task SomarAsync_PorCliente_EmpateNoTotalEntreMesmoNome_DesempataPeloId()
    {
        var pessoa = await PessoaAsync("Ana Lima");
        var um = await ClienteAsync("Loja Sol");
        var dois = await ClienteAsync("Loja Sol");
        await ApontarAsync(pessoa, um.Id, (De, 45, true));
        await ApontarAsync(pessoa, dois.Id, (De, 45, false));

        var somas = await SomarAsync(AgrupamentoHoras.Cliente);

        var esperado = new[] { um.Id, dois.Id }.OrderBy(g => g.ToString(), StringComparer.Ordinal).Select(g => (Guid?)g);
        somas.Select(s => s.Id).Should().Equal(esperado);
    }

    [Fact] // F16-13
    public async Task SomarAsync_PessoaSemVinculoNaEmpresa_ApareceComONomeEConta()
    {
        var saiu = await PessoaAsync("Dora Antiga");
        await ApontarAsync(saiu, null, (De, 45, true));

        var soma = (await SomarAsync(AgrupamentoHoras.Pessoa)).Single();

        soma.Id.Should().Be(saiu);
        soma.Nome.Should().Be("Dora Antiga");
        soma.FaturavelMinutos.Should().Be(45);
    }

    [Fact] // F16-14
    public async Task SomarAsync_PorCliente_ClienteInativoComoOsDemaisNaMesmaOrdem()
    {
        var pessoa = await PessoaAsync("Ana Lima");
        var ativo = await ClienteAsync("Padaria Bom Grão");
        var inativo = await ClienteAsync("Contábil Silva", inativo: true);
        var empate = await ClienteAsync("Academia Forma");
        await ApontarAsync(pessoa, ativo.Id, (De, 60, true));
        await ApontarAsync(pessoa, inativo.Id, (De, 200, false));
        await ApontarAsync(pessoa, empate.Id, (De, 60, true));

        var somas = await SomarAsync(AgrupamentoHoras.Cliente);

        somas.Select(s => s.Nome).Should().Equal("Contábil Silva", "Academia Forma", "Padaria Bom Grão");
        somas[0].Id.Should().Be(inativo.Id);
        somas[0].NaoFaturavelMinutos.Should().Be(200);
    }

    [Fact] // F16-15
    public async Task SomarAsync_PorCliente_TarefaAvulsaNaLinhaSemCliente()
    {
        var pessoa = await PessoaAsync("Ana Lima");
        var padaria = await ClienteAsync("Padaria Bom Grão");
        await ApontarAsync(pessoa, padaria.Id, (De, 30, true));
        await ApontarAsync(pessoa, null, (De, 50, true), (Ate, 40, false));

        var somas = await SomarAsync(AgrupamentoHoras.Cliente);

        somas.Should().HaveCount(2);
        somas[0].Id.Should().BeNull();
        somas[0].Nome.Should().BeNull();
        somas[0].FaturavelMinutos.Should().Be(50);
        somas[0].NaoFaturavelMinutos.Should().Be(40);
        somas[1].Id.Should().Be(padaria.Id);
    }

    [Fact] // F16-15: "Sem cliente" entra na ordem pelo total e, no empate, pelo rótulo
    public async Task SomarAsync_SemClienteEmpatado_OrdenaPeloRotulo()
    {
        var pessoa = await PessoaAsync("Ana Lima");
        var antes = await ClienteAsync("Padaria Bom Grão");
        var depois = await ClienteAsync("Vidraçaria Luz");
        await ApontarAsync(pessoa, antes.Id, (De, 30, true));
        await ApontarAsync(pessoa, depois.Id, (De, 30, true));
        await ApontarAsync(pessoa, null, (De, 30, true));

        var somas = await SomarAsync(AgrupamentoHoras.Cliente);

        somas.Select(s => s.Id).Should().Equal(antes.Id, null, depois.Id);
    }

    [Theory] // F16-38
    [InlineData(AgrupamentoHoras.Pessoa)]
    [InlineData(AgrupamentoHoras.Cliente)]
    public async Task SomarAsync_PessoaNasDuasEmpresas_CadaEmpresaSoSomaOQueEDela(AgrupamentoHoras agrupamento)
    {
        var outra = Guid.NewGuid();
        var ana = await PessoaAsync("Ana Lima");
        var daqui = await ClienteAsync("Padaria Bom Grão");
        var dali = await ClienteAsync("Padaria Bom Grão", outra);
        await ApontarAsync(ana, daqui.Id, (De, 60, true));
        await ApontarAsync(ana, null, (De, 5, false));
        await ApontarNoTenantAsync(outra, ana, dali.Id, (De, 600, true), (Ate, 300, false));
        await ApontarNoTenantAsync(outra, ana, null, (De, 7, true));

        var aqui = await SomarAsync(agrupamento);
        var ali = await SomarAsync(agrupamento, outra);

        aqui.Sum(s => s.FaturavelMinutos).Should().Be(60);
        aqui.Sum(s => s.NaoFaturavelMinutos).Should().Be(5);
        ali.Sum(s => s.FaturavelMinutos).Should().Be(607);
        ali.Sum(s => s.NaoFaturavelMinutos).Should().Be(300);
        if (agrupamento == AgrupamentoHoras.Cliente)
        {
            aqui.Select(s => s.Id).Should().BeEquivalentTo([daqui.Id, (Guid?)null]);
            ali.Select(s => s.Id).Should().BeEquivalentTo([dali.Id, (Guid?)null]);
        }
    }

    [Fact] // F16-38 (defesa): o SQL do contexto de contato também restringe ao cliente dele
    public async Task SomarAsync_ContextoDeContato_SoOClienteDoContato()
    {
        var ana = await PessoaAsync("Ana Lima");
        var dele = await ClienteAsync("Padaria Bom Grão");
        var outro = await ClienteAsync("Contábil Silva");
        await ApontarAsync(ana, dele.Id, (De, 60, true));
        await ApontarAsync(ana, outro.Id, (De, 600, true));
        await ApontarAsync(ana, null, (De, 6, true));

        await using var db = banco.DoCliente(_tenant, dele.Id);
        var somas = await Consultas(db, Quem.DoCliente(_tenant, dele.Id)).SomarAsync(AgrupamentoHoras.Cliente, De, Ate);

        somas.Should().ContainSingle().Which.Id.Should().Be(dele.Id);
    }

    [Theory] // F16-29
    [InlineData(AgrupamentoHoras.Pessoa)]
    [InlineData(AgrupamentoHoras.Cliente)]
    public async Task SomarAsync_FiltroPorCliente_SoOsApontamentosDele(AgrupamentoHoras agrupamento)
    {
        var ana = await PessoaAsync("Ana Lima");
        var rafael = await PessoaAsync("Rafael Moura");
        var padaria = await ClienteAsync("Padaria Bom Grão");
        var contabil = await ClienteAsync("Contábil Silva");
        await ApontarAsync(ana, padaria.Id, (De, 60, true), (Ate, 15, false), (Ate.AddDays(1), 500, true));
        await ApontarAsync(rafael, padaria.Id, (De, 30, true));
        await ApontarAsync(ana, contabil.Id, (De, 200, true));
        await ApontarAsync(rafael, null, (De, 40, true));

        var somas = await FiltrarAsync(agrupamento, new FiltroRelatorioHoras(padaria.Id, null, null));

        Total(somas).Should().Be(105);
        somas.Sum(s => s.NaoFaturavelMinutos).Should().Be(15);
        if (agrupamento == AgrupamentoHoras.Cliente)
            somas.Should().ContainSingle().Which.Id.Should().Be(padaria.Id);
        else
            somas.Select(s => s.Id).Should().Equal(ana, rafael);
    }

    [Fact] // F16-30
    public async Task ClienteExisteAsync_DaEmpresaInativoDeOutraOuInexistente_SoOsDaEmpresa()
    {
        var outra = Guid.NewGuid();
        var daqui = await ClienteAsync("Padaria Bom Grão");
        var inativo = await ClienteAsync("Contábil Silva", inativo: true);
        var dali = await ClienteAsync("Padaria Bom Grão", outra);

        (await ExisteAsync(daqui.Id)).Should().BeTrue();
        (await ExisteAsync(inativo.Id)).Should().BeTrue("o cliente inativo continua filtrável, como aparece no agrupamento");
        (await ExisteAsync(dali.Id)).Should().BeFalse("o de outra empresa é como o que não existe");
        (await ExisteAsync(Guid.NewGuid())).Should().BeFalse();
        (await ExisteAsync(dali.Id, outra)).Should().BeTrue();
    }

    [Fact] // F16-30 (defesa): o cliente de outra empresa no filtro não soma nada, mesmo se a consulta fosse chamada
    public async Task SomarAsync_FiltroPorClienteDeOutraEmpresa_NaoSomaNada()
    {
        var outra = Guid.NewGuid();
        var ana = await PessoaAsync("Ana Lima");
        var dali = await ClienteAsync("Padaria Bom Grão", outra);
        await ApontarNoTenantAsync(outra, ana, dali.Id, (De, 600, true));
        await ApontarAsync(ana, null, (De, 30, true));

        var somas = await FiltrarAsync(AgrupamentoHoras.Pessoa, new FiltroRelatorioHoras(dali.Id, null, null));

        somas.Should().BeEmpty();
    }

    [Theory] // F16-31
    [InlineData(AgrupamentoHoras.Pessoa)]
    [InlineData(AgrupamentoHoras.Cliente)]
    public async Task SomarAsync_FiltroPorEtiqueta_SoClientesComAGrafiaExataESemOsSemCliente(AgrupamentoHoras agrupamento)
    {
        var ana = await PessoaAsync("Ana Lima");
        var loja = await ClienteComAsync("Loja Sol", null, null, "Varejo", "Centro");
        var mercado = await ClienteComAsync("Mercado Bom", null, null, "Varejo");
        var minusculo = await ClienteComAsync("Bazar Lua", null, null, "varejo");
        var outra = await ClienteComAsync("Condomínio Azul", null, null, "Condomínio");
        var sem = await ClienteAsync("Contábil Silva");
        await ApontarAsync(ana, loja.Id, (De, 60, true));
        await ApontarAsync(ana, mercado.Id, (De, 30, false));
        await ApontarAsync(ana, minusculo.Id, (De, 7, true));
        await ApontarAsync(ana, outra.Id, (De, 100, true));
        await ApontarAsync(ana, sem.Id, (De, 200, true));
        await ApontarAsync(ana, null, (De, 400, true));

        var somas = await FiltrarAsync(agrupamento, new FiltroRelatorioHoras(null, "Varejo", null));

        Total(somas).Should().Be(90, "só Loja Sol e Mercado Bom têm \"Varejo\" com essa grafia");
        if (agrupamento == AgrupamentoHoras.Cliente)
            somas.Select(s => s.Id).Should().Equal(loja.Id, mercado.Id);
    }

    [Fact] // F16-31, isolamento: a mesma etiqueta num cliente de outra empresa não soma
    public async Task SomarAsync_FiltroPorEtiquetaNasDuasEmpresas_CadaEmpresaSoComOsClientesDela()
    {
        var outra = Guid.NewGuid();
        var ana = await PessoaAsync("Ana Lima");
        var daqui = await ClienteComAsync("Loja Sol", null, null, "Varejo");
        var dali = await ClienteComAsync("Loja Sol", null, outra, "Varejo");
        await ApontarAsync(ana, daqui.Id, (De, 60, true));
        await ApontarNoTenantAsync(outra, ana, dali.Id, (De, 600, true));

        var aqui = await FiltrarAsync(AgrupamentoHoras.Cliente, new FiltroRelatorioHoras(null, "Varejo", null));
        var ali = await FiltrarAsync(AgrupamentoHoras.Cliente, new FiltroRelatorioHoras(null, "Varejo", null), outra);

        aqui.Should().ContainSingle().Which.Id.Should().Be(daqui.Id);
        Total(aqui).Should().Be(60);
        ali.Should().ContainSingle().Which.Id.Should().Be(dali.Id);
        Total(ali).Should().Be(600);
    }

    [Theory] // F16-32
    [InlineData(AgrupamentoHoras.Pessoa)]
    [InlineData(AgrupamentoHoras.Cliente)]
    public async Task SomarAsync_FiltroPorResponsavel_SoClientesDeleMesmoSemVinculoESemOsSemCliente(AgrupamentoHoras agrupamento)
    {
        var ana = await PessoaAsync("Ana Lima");
        var saiu = await PessoaAsync("Dora Antiga"); // sem vínculo na empresa: saiu da equipe
        var outro = await PessoaAsync("Rafael Moura");
        var dela = await ClienteComAsync("Loja Sol", saiu);
        var dele = await ClienteComAsync("Mercado Bom", outro);
        var semResponsavel = await ClienteAsync("Contábil Silva");
        await ApontarAsync(ana, dela.Id, (De, 60, true), (Ate, 20, false));
        await ApontarAsync(saiu, dele.Id, (De, 300, true));
        await ApontarAsync(ana, semResponsavel.Id, (De, 100, true));
        await ApontarAsync(saiu, null, (De, 400, true));

        var somas = await FiltrarAsync(agrupamento, new FiltroRelatorioHoras(null, null, saiu));

        Total(somas).Should().Be(80, "o filtro é pelo responsável do cliente, não por quem apontou");
        somas.Should().ContainSingle().Which.Id.Should().Be(agrupamento == AgrupamentoHoras.Cliente ? dela.Id : ana);
    }

    [Fact] // F16-32, isolamento: responsável de clientes de outra empresa não soma nada aqui
    public async Task SomarAsync_FiltroPorResponsavelDeOutraEmpresa_NaoSomaNada()
    {
        var outra = Guid.NewGuid();
        var ana = await PessoaAsync("Ana Lima");
        var responsavel = await PessoaAsync("Rafael Moura");
        var dali = await ClienteComAsync("Loja Sol", responsavel, outra);
        var daqui = await ClienteAsync("Padaria Bom Grão");
        await ApontarNoTenantAsync(outra, ana, dali.Id, (De, 600, true));
        await ApontarAsync(ana, daqui.Id, (De, 60, true));

        var aqui = await FiltrarAsync(AgrupamentoHoras.Pessoa, new FiltroRelatorioHoras(null, null, responsavel));
        var ali = await FiltrarAsync(AgrupamentoHoras.Pessoa, new FiltroRelatorioHoras(null, null, responsavel), outra);

        aqui.Should().BeEmpty();
        Total(ali).Should().Be(600);
    }

    [Theory] // F16-33, F16-04: com os três filtros, só o que passa em todos, e a soma das linhas é a soma direta
    [InlineData(AgrupamentoHoras.Pessoa)]
    [InlineData(AgrupamentoHoras.Cliente)]
    public async Task SomarAsync_FiltrosCombinados_SoOQuePassaEmTodos(AgrupamentoHoras agrupamento)
    {
        var ana = await PessoaAsync("Ana Lima");
        var rafael = await PessoaAsync("Rafael Moura");
        var todos = await ClienteComAsync("Loja Sol", ana, null, "Varejo");
        var semEtiqueta = await ClienteComAsync("Mercado Bom", ana, null, "Atacado");
        var outroResponsavel = await ClienteComAsync("Bazar Lua", rafael, null, "Varejo");
        await ApontarAsync(rafael, todos.Id, (De, 45, true), (Ate, 15, false));
        await ApontarAsync(ana, semEtiqueta.Id, (De, 100, true));
        await ApontarAsync(ana, outroResponsavel.Id, (De, 200, true));
        await ApontarAsync(ana, null, (De, 300, true));

        var combinados = await FiltrarAsync(agrupamento, new FiltroRelatorioHoras(todos.Id, "Varejo", ana));
        var clienteDeOutroResponsavel = await FiltrarAsync(agrupamento, new FiltroRelatorioHoras(outroResponsavel.Id, "Varejo", ana));
        var clienteSemEtiqueta = await FiltrarAsync(agrupamento, new FiltroRelatorioHoras(semEtiqueta.Id, "Varejo", ana));

        Total(combinados).Should().Be(60);
        combinados.Sum(s => s.NaoFaturavelMinutos).Should().Be(15);
        clienteDeOutroResponsavel.Should().BeEmpty();
        clienteSemEtiqueta.Should().BeEmpty();
    }

    [Theory] // F16-34
    [InlineData("Ninguém tem", false)]
    [InlineData(null, true)]
    public async Task SomarAsync_EtiquetaOuResponsavelQueNenhumClienteTem_SemLinhas(string? etiqueta, bool comResponsavel)
    {
        var ana = await PessoaAsync("Ana Lima");
        var loja = await ClienteComAsync("Loja Sol", ana, null, "Varejo");
        await ApontarAsync(ana, loja.Id, (De, 60, true));
        await ApontarAsync(ana, null, (De, 30, true));

        var somas = await FiltrarAsync(
            AgrupamentoHoras.Cliente, new FiltroRelatorioHoras(null, etiqueta, comResponsavel ? Guid.NewGuid() : null));

        somas.Should().BeEmpty();
    }

    [Fact] // F16-38 (defesa): no contexto de contato, o filtro não alarga o recorte do cliente dele
    public async Task SomarAsync_ContextoDeContatoComFiltroDeOutroCliente_NaoSomaNada()
    {
        var ana = await PessoaAsync("Ana Lima");
        var dele = await ClienteAsync("Padaria Bom Grão");
        var outro = await ClienteComAsync("Contábil Silva", ana, null, "Varejo");
        await ApontarAsync(ana, dele.Id, (De, 60, true));
        await ApontarAsync(ana, outro.Id, (De, 600, true));

        await using var db = banco.DoCliente(_tenant, dele.Id);
        var consultas = Consultas(db, Quem.DoCliente(_tenant, dele.Id));
        var somas = await consultas.SomarAsync(AgrupamentoHoras.Cliente, De, Ate, new FiltroRelatorioHoras(outro.Id, null, null));

        somas.Should().BeEmpty();
        (await consultas.ClienteExisteAsync(outro.Id)).Should().BeFalse();
        (await consultas.ClienteExisteAsync(dele.Id)).Should().BeTrue();
    }
}
