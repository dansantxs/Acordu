using Acordu.Application.Abstractions;
using Acordu.Application.Common;
using Acordu.Application.Solicitacoes;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Infrastructure.Persistence.Consultas;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// Plano do filtro "entrega não lida" da lista de solicitações (F17-43; design do F17, D8; convenções §6): no
/// <c>dotnet test</c> de todo PR, sem medir tempo, confere pelo <c>EXPLAIN (FORMAT JSON)</c> das consultas de verdade
/// da lista (o total e a página) que o Postgres lê <c>entregas_formais</c> e <c>leituras_entrega</c> pelos índices do
/// F17a, que começam pela empresa, e nunca as tabelas inteiras (<i>seq scan</i>). Qual índice de cada tabela o
/// planejador escolhe varia com o volume e os outros filtros (por solicitação e por entrega num laço aninhado, ou as
/// entregas e as leituras da empresa num <i>hash join</i>), então o teste não fixa o nome. O tempo real fica na
/// categoria <c>Desempenho</c> (<see cref="DesempenhoFiltroEntregaNaoLidaTests"/>). Se falhar, corrija a consulta, não
/// o teste.
/// </summary>
[Collection(ColecaoBanco.Nome)]
public sealed class PlanoFiltroEntregaNaoLidaTests(BancoFixture banco)
{
    /// <summary>
    /// Outras empresas no mesmo banco, cada uma com o mesmo volume: a empresa que filtra fica com uma fração pequena das
    /// linhas, como em produção. Com só duas empresas do mesmo tamanho, ler metade da tabela inteira sai mais barato para
    /// o planejador, e o plano não diria nada sobre a produção.
    /// </summary>
    private const int OutrasEmpresas = 6;

    private static readonly SemeaduraEntregas.Volume Volume = new(Solicitacoes: 4000, Clientes: 40, Entregas: 800);

    private static readonly StatusSolicitacao[] EmAberto =
    [
        StatusSolicitacao.Aberta, StatusSolicitacao.EmAndamento, StatusSolicitacao.AguardandoCliente, StatusSolicitacao.AguardandoTerceiro,
    ];

    public static TheoryData<string> Casos => ["só o filtro", "com os status em aberto", "com um cliente"];

    [Theory] // F17-43
    [MemberData(nameof(Casos))]
    public async Task ListarAsync_EntregaNaoLida_UsaOsIndicesDasEntregasEDasLeiturasSemLerAsTabelasInteiras(string caso)
    {
        var tenant = Guid.NewGuid();
        await SemeaduraEntregas.SemearAsync(banco.ConnectionString, tenant, Volume);
        for (var i = 0; i < OutrasEmpresas; i++)
            await SemeaduraEntregas.SemearAsync(banco.ConnectionString, Guid.NewGuid(), Volume);
        await SemeaduraEntregas.AnalisarAsync(banco.ConnectionString);
        var captura = new PlanoDeConsulta.Captura();

        await using (var db = PlanoDeConsulta.Contexto(banco.ConnectionString, Quem.Equipe(tenant), captura))
        {
            var filtro = caso switch
            {
                "com os status em aberto" => new FiltroSolicitacoes(Status: EmAberto, EntregaNaoLida: true),
                "com um cliente" => new FiltroSolicitacoes(
                    ClienteId: await db.Clientes.Where(c => c.Nome == "Cliente 1").Select(c => c.Id).SingleAsync(), EntregaNaoLida: true),
                _ => new FiltroSolicitacoes(EntregaNaoLida: true),
            };
            var consultas = new ConsultasSolicitacao(db, new ConsultaSql(db, Quem.Equipe(tenant)), new Calendarios(tenant), TimeProvider.System);
            var pagina = await consultas.ListarAsync(filtro, new Paginacao(1, 25));
            pagina.Total.Should().BePositive("a semeadura deixa metade das entregas sem leitura ({0})", caso);
        }

        var doFiltro = captura.Consultas.Where(c => c.Texto.Contains("entregas_formais", StringComparison.Ordinal)).ToList();
        doFiltro.Should().HaveCount(2, "o total e a página passam pelo filtro ({0})", caso);
        foreach (var consulta in doFiltro)
        {
            var nos = PlanoDeConsulta.Nos(await PlanoDeConsulta.ExplicarAsync(banco.ConnectionString, consulta)).ToList();
            var plano = string.Join(" | ", nos.Select(n =>
                $"{PlanoDeConsulta.Texto(n, "Node Type")} {PlanoDeConsulta.Texto(n, "Relation Name")} {PlanoDeConsulta.Texto(n, "Index Name")}"));
            nos.Where(n => PlanoDeConsulta.Texto(n, "Relation Name") is "entregas_formais" or "leituras_entrega")
                .Select(n => PlanoDeConsulta.Texto(n, "Node Type"))
                .Should().NotContain("Seq Scan", "o filtro não lê as entregas nem as leituras inteiras ({0}; plano: {1})", caso, plano);
            var indices = nos.Select(n => PlanoDeConsulta.Texto(n, "Index Name")).OfType<string>().ToList();
            indices.Should().Contain(i => i.StartsWith("ix_entregas_formais_tenant_id_", StringComparison.Ordinal),
                "as entregas vêm de um índice do F17a, que começa pela empresa ({0}; plano: {1})", caso, plano);
            indices.Should().Contain(i => i.StartsWith("ix_leituras_entrega_tenant_id_", StringComparison.Ordinal),
                "as leituras vêm de um índice do F17a, que começa pela empresa ({0}; plano: {1})", caso, plano);
        }
    }

    private sealed class Calendarios(Guid tenant) : ICalendarios
    {
        public Task<CalendarioUtil> DoTenantAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CalendarioUtil.Padrao(tenant));

        public Task<CalendarioUtil> ParaEdicaoAsync(CancellationToken cancellationToken = default) => DoTenantAsync(cancellationToken);
    }
}
