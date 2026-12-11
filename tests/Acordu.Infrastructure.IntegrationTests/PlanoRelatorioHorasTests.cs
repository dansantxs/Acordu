using Acordu.Application.Relatorios;
using Acordu.Infrastructure.Persistence.Consultas;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// Plano da consulta do relatório de horas (F16-59; design do F16, D6 e D7; convenções §6): no <c>dotnet test</c> de todo
/// PR, sem medir tempo, confere pelo <c>EXPLAIN (FORMAT JSON)</c> da consulta de verdade de cada agrupamento que o
/// Postgres usa o índice <c>(tenant_id, data)</c> e não lê <c>apontamentos</c> inteira (<i>seq scan</i>). Pega a
/// regressão de um PR que muda a forma da consulta ou some com o índice; o tempo real fica na categoria
/// <c>Desempenho</c> (<see cref="DesempenhoRelatorioHorasTests"/>). Se falhar, corrija a consulta, não o teste.
/// </summary>
[Collection(ColecaoBanco.Nome)]
public sealed class PlanoRelatorioHorasTests(BancoFixture banco)
{
    private const string IndiceDoRelatorio = "ix_apontamentos_tenant_id_data";

    private static readonly SemeaduraRelatorioHoras.Volume Volume = new(
        Apontamentos: 4000, Pessoas: 8, Clientes: 40, Contratos: 12, Inicio: new DateOnly(2025, 10, 1), Dias: 396);

    [Theory] // F16-59
    [InlineData(AgrupamentoHoras.Pessoa)]
    [InlineData(AgrupamentoHoras.Cliente)]
    [InlineData(AgrupamentoHoras.Contrato)]
    public async Task SomarAsync_UmMesDaEmpresa_UsaOIndiceDoPeriodoSemLerAApontamentosInteira(AgrupamentoHoras agrupamento)
    {
        var tenant = Guid.NewGuid();
        await SemeaduraRelatorioHoras.SemearAsync(banco.ConnectionString, tenant, Volume);
        await SemeaduraRelatorioHoras.SemearAsync(banco.ConnectionString, Guid.NewGuid(), Volume);
        await SemeaduraRelatorioHoras.AnalisarAsync(banco.ConnectionString);
        var captura = new PlanoDeConsulta.Captura();

        await using (var db = PlanoDeConsulta.Contexto(banco.ConnectionString, Quem.Equipe(tenant), captura))
            await new ConsultasRelatorioHoras(new ConsultaSql(db, Quem.Equipe(tenant)))
                .SomarAsync(agrupamento, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31));

        var nos = PlanoDeConsulta.Nos(await PlanoDeConsulta.ExplicarAsync(banco.ConnectionString, captura.Ultima!)).ToList();
        nos.Where(n => PlanoDeConsulta.Texto(n, "Relation Name") == "apontamentos").Select(n => PlanoDeConsulta.Texto(n, "Node Type"))
            .Should().NotContain("Seq Scan", "o relatório não lê a tabela inteira de apontamentos");
        nos.Select(n => PlanoDeConsulta.Texto(n, "Index Name")).Should().Contain(IndiceDoRelatorio, "o período da empresa vem do índice do D6");
    }
}
