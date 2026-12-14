using Acordu.Application.Common;
using Acordu.Infrastructure.Persistence.Consultas;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// Plano das consultas da geração por etiqueta (F18-46; design do F18, D7; convenções §6): no <c>dotnet test</c> de todo
/// PR, sem medir tempo, confere pelo <c>EXPLAIN (FORMAT JSON)</c> das consultas de verdade que os clientes ativos com a
/// etiqueta vêm por um índice de <c>clientes</c> que começa por <c>tenant_id</c> (o <c>(tenant_id, nome)</c> ou o
/// <c>(tenant_id, responsavel_id)</c>: o teste não fixa qual) e que os clientes que já têm a tarefa da ocorrência vêm pelo
/// índice único do D2, sem ler nenhuma das duas tabelas inteira (<i>seq scan</i>). Sete empresas no banco, para a que gera
/// ter uma fração pequena das linhas, como em produção. O tempo real fica na categoria <c>Desempenho</c>
/// (<see cref="DesempenhoGeracaoRecorrenciasTests"/>). O histórico da recorrência (a terceira consulta do D7, F18f): o total
/// e a página, com e sem o filtro por cliente, pelo índice do D2 em <c>tarefas</c> e sem ler <c>clientes</c> inteira. Se
/// falhar, corrija a consulta, não o teste.
/// </summary>
[Collection(ColecaoBanco.Nome)]
public sealed class PlanoRecorrenciaEtiquetaTests(BancoFixture banco)
{
    private const int OutrasEmpresas = 6;
    private const string IndiceDaOcorrencia = "ix_tarefas_recorrencia_id_data_referencia_cliente_id";
    private const string IndiceDoCliente = "ix_tarefas_tenant_id_cliente_id_status";

    private static readonly SemeaduraRecorrencias.Volume Volume = new(
        Clientes: 600, NaEtiqueta: 500, Etiquetas: 5, PorCliente: 10, Primeira: new DateOnly(2026, 10, 6),
        SemanasDeHistorico: 8, TarefasAvulsas: 3000);

    [Fact] // F18-46 (D7)
    public async Task ClientesNoAlvoEComTarefa_EmpresaEntreOutras_UsamIndicesQueComecamPelaEmpresaSemLerAsTabelasInteiras()
    {
        var tenant = Guid.NewGuid();
        var recorrencias = await SemeaduraRecorrencias.SemearAsync(banco.ConnectionString, tenant, Volume);
        for (var i = 0; i < OutrasEmpresas; i++)
            await SemeaduraRecorrencias.SemearAsync(banco.ConnectionString, Guid.NewGuid(), Volume);
        await SemeaduraRecorrencias.AnalisarAsync(banco.ConnectionString);
        var porEtiqueta = recorrencias.First(r => r.PorEtiqueta);
        var captura = new PlanoDeConsulta.Captura();

        await using (var db = PlanoDeConsulta.Contexto(banco.ConnectionString, Quem.Equipe(tenant), captura))
        {
            var consultas = new ConsultasRecorrencia(db, new ConsultaSql(db, Quem.Equipe(tenant)));
            (await consultas.ClientesNoAlvoAsync(porEtiqueta.Etiqueta!)).Should().NotBeEmpty();
            (await consultas.ClientesComTarefaAsync(porEtiqueta.Id, Volume.Primeira.AddDays(-7))).Should().NotBeEmpty();
        }

        captura.Consultas.Should().HaveCount(2);
        var (noAlvo, comTarefa) = (await NosAsync(captura.Consultas[0]), await NosAsync(captura.Consultas[1]));

        SeqScans(noAlvo, "clientes").Should().BeEmpty("os clientes no alvo não leem a tabela inteira (plano: {0})", Texto(noAlvo));
        Indices(noAlvo).Should().Contain(i => i.StartsWith("ix_clientes_tenant_id_", StringComparison.Ordinal),
            "os clientes vêm de um índice que começa pela empresa (plano: {0})", Texto(noAlvo));
        SeqScans(comTarefa, "tarefas").Should().BeEmpty("o que falta não lê a tabela inteira (plano: {0})", Texto(comTarefa));
        Indices(comTarefa).Should().Contain(IndiceDaOcorrencia, "as tarefas da ocorrência vêm do índice do D2 (plano: {0})", Texto(comTarefa));
    }

    [Fact] // F18-46 (D7), F18-52: a terceira consulta, o histórico da recorrência
    public async Task Historico_EmpresaEntreOutras_TarefasPeloIndiceDaOcorrenciaSemLerAsTabelasInteiras()
    {
        var tenant = Guid.NewGuid();
        var recorrencias = await SemeaduraRecorrencias.SemearAsync(banco.ConnectionString, tenant, Volume);
        for (var i = 0; i < OutrasEmpresas; i++)
            await SemeaduraRecorrencias.SemearAsync(banco.ConnectionString, Guid.NewGuid(), Volume);
        await SemeaduraRecorrencias.AnalisarAsync(banco.ConnectionString);
        var porEtiqueta = recorrencias.First(r => r.PorEtiqueta);
        var captura = new PlanoDeConsulta.Captura();
        Guid cliente;

        await using (var db = PlanoDeConsulta.Contexto(banco.ConnectionString, Quem.Equipe(tenant), captura))
        {
            var consultas = new ConsultasRecorrencia(db, new ConsultaSql(db, Quem.Equipe(tenant)));
            var historico = await consultas.TarefasAsync(porEtiqueta.Id, null, new Paginacao(null, null));
            historico.Total.Should().BeGreaterThan(historico.TamanhoPagina, "a recorrência tem mais de uma página de histórico");
            cliente = historico.Itens[0].Cliente.Id;
            (await consultas.TarefasAsync(porEtiqueta.Id, cliente, new Paginacao(null, null))).Itens.Should().NotBeEmpty();
        }

        captura.Consultas.Should().HaveCount(4, "o total e a página, sem e com o filtro por cliente");
        for (var i = 0; i < captura.Consultas.Count; i++)
        {
            var nos = await NosAsync(captura.Consultas[i]);
            SeqScans(nos, "tarefas").Should().BeEmpty("o histórico não lê a tabela inteira (plano: {0})", Texto(nos));
            SeqScans(nos, "clientes").Should().BeEmpty("os nomes não leem a tabela inteira (plano: {0})", Texto(nos));
            if (i < 2)
            {
                Indices(nos).Should().Contain(IndiceDaOcorrencia, "as tarefas da recorrência vêm do índice do D2 (plano: {0})", Texto(nos));
            }
            else
            {
                // Com o cliente, dois índices servem (o do D2 e o (tenant_id, cliente_id, status)): o teste não fixa qual.
                Indices(nos).Should().Contain(
                    ix => ix == IndiceDaOcorrencia || ix == IndiceDoCliente,
                    "as tarefas do cliente vêm de um índice de tarefas (plano: {0})", Texto(nos));
            }
        }
    }

    private async Task<List<System.Text.Json.JsonElement>> NosAsync(PlanoDeConsulta.Consulta consulta) =>
        [.. PlanoDeConsulta.Nos(await PlanoDeConsulta.ExplicarAsync(banco.ConnectionString, consulta))];

    private static IEnumerable<string?> SeqScans(List<System.Text.Json.JsonElement> nos, string tabela) =>
        nos.Where(n => PlanoDeConsulta.Texto(n, "Relation Name") == tabela && PlanoDeConsulta.Texto(n, "Node Type") == "Seq Scan")
            .Select(n => PlanoDeConsulta.Texto(n, "Relation Name"));

    private static List<string> Indices(List<System.Text.Json.JsonElement> nos) =>
        [.. nos.Select(n => PlanoDeConsulta.Texto(n, "Index Name")).OfType<string>()];

    private static string Texto(List<System.Text.Json.JsonElement> nos) =>
        string.Join(" | ", nos.Select(n =>
            $"{PlanoDeConsulta.Texto(n, "Node Type")} {PlanoDeConsulta.Texto(n, "Relation Name")} {PlanoDeConsulta.Texto(n, "Index Name")}"));
}
