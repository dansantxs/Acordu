using System.Text;
using Acordu.Application.Abstractions;
using Acordu.Application.Common;
using Acordu.Application.Common.Csv;
using Acordu.Application.Projetos;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;

namespace Acordu.Application.UnitTests.Projetos;

/// <summary>
/// Colunas da lista de projetos no CSV (design do F19, §1.2): cabeçalhos do catálogo sem repetir (F19-28), o "atrasado" da
/// tela em Sim ou Não num campo da coluna Prazo (F19-32), datas e estimativa em minutos e hh:mm (F19-31).
/// </summary>
public sealed class CsvProjetosTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 17);

    private static readonly ContextoCsv Contexto = new(TimeZoneInfo.Utc, Hoje);

    private static ProjetoResumoDto Projeto(StatusProjeto status = StatusProjeto.EmAndamento, DateOnly? prazo = null, int? estimativa = 90) =>
        new(Guid.NewGuid(), "Site novo", new Referencia(Guid.NewGuid(), "Padaria Bom Grão"), null, new DateOnly(2026, 9, 1), prazo, estimativa, status);

    private static string Linha(ProjetoResumoDto projeto) =>
        CsvProjetos.Catalogo.Escrever(CsvProjetos.Catalogo.Colunas, [projeto], Contexto).ToString().Split("\r\n")[1];

    [Fact] // F19-28 (catálogo)
    public void Catalogo_TodasAsColunas_CabecalhosDoDesignSemRepetir()
    {
        CsvProjetos.Catalogo.Ids.Should().Equal("nome", "status", "prazo", "estimativa");
        CsvProjetos.Catalogo.Fixa.Should().Be("nome");
        var cabecalhos = CsvProjetos.Catalogo.Colunas.SelectMany(c => c.Cabecalhos).ToList();
        cabecalhos.Should().Equal("Projeto", "Cliente", "Status", "Início", "Prazo", "Atrasado", "Estimativa (min)", "Estimativa (hh:mm)");
        cabecalhos.Should().OnlyHaveUniqueItems();
    }

    [Theory] // F19-32: atrasado = em andamento com o prazo antes de hoje, como a tela
    [InlineData(StatusProjeto.EmAndamento, "2026-12-16", "Sim")]
    [InlineData(StatusProjeto.EmAndamento, "2026-12-17", "Não")]
    [InlineData(StatusProjeto.EmAndamento, null, "Não")]
    [InlineData(StatusProjeto.Concluido, "2026-12-01", "Não")]
    [InlineData(StatusProjeto.Cancelado, "2026-12-01", "Não")]
    public void Escrever_PrazoESituacao_AtrasadoEmSimOuNao(StatusProjeto status, string? prazo, string atrasado) =>
        Linha(Projeto(status, prazo is null ? null : DateOnly.Parse(prazo, System.Globalization.CultureInfo.InvariantCulture)))
            .Split(';')[5].Should().Be(atrasado);

    [Fact] // F19-31
    public void Escrever_ProjetoCompleto_DatasEstimativaEmMinutosEHorasEStatusEmTexto() =>
        Linha(Projeto(prazo: new DateOnly(2027, 1, 31))).Should().Be(
            "Site novo;Padaria Bom Grão;Em andamento;01/09/2026;31/01/2027;Não;90;01:30");

    [Fact]
    public void Escrever_SemPrazoNemEstimativa_CamposVazios() =>
        Linha(Projeto(estimativa: null)).Should().Be("Site novo;Padaria Bom Grão;Em andamento;01/09/2026;;Não;;");

    [Fact] // F19-32: o "hoje" do atrasado é o dia no fuso da empresa, dado pela exportação
    public async Task ExportarAsync_PrazoOntemNoFusoMasHojeEmUtc_AtrasadoPeloDiaDaEmpresa()
    {
        // 18/12/2026 01:30 UTC é 17/12 às 22:30 em São Paulo: prazo 17/12 ainda não passou; 16/12 passou.
        var exportacao = new ExportacaoListagem(
            new Calendarios(), new Relogio(new DateTimeOffset(2026, 12, 18, 1, 30, 0, TimeSpan.Zero)), new OpcoesExportacao());
        ProjetoResumoDto[] projetos = [Projeto(prazo: new DateOnly(2026, 12, 17)), Projeto(prazo: new DateOnly(2026, 12, 16))];

        var arquivo = await exportacao.ExportarAsync(
            CsvProjetos.Catalogo,
            ["nome", "prazo"],
            (p, _) => Task.FromResult(new ResultadoPaginado<ProjetoResumoDto>(projetos, p.Pagina, p.TamanhoPagina, projetos.Length)));

        Encoding.UTF8.GetString(arquivo.Conteudo, 3, arquivo.Conteudo.Length - 3).Should().Be(
            "Projeto;Cliente;Início;Prazo;Atrasado\r\n"
            + "Site novo;Padaria Bom Grão;01/09/2026;17/12/2026;Não\r\n"
            + "Site novo;Padaria Bom Grão;01/09/2026;16/12/2026;Sim\r\n");
    }

    private sealed class Calendarios : ICalendarios
    {
        public Task<CalendarioUtil> DoTenantAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CalendarioUtil.Padrao(Guid.NewGuid()));

        public Task<CalendarioUtil> ParaEdicaoAsync(CancellationToken cancellationToken = default) => DoTenantAsync(cancellationToken);
    }

    private sealed class Relogio(DateTimeOffset agora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => agora;
    }
}
