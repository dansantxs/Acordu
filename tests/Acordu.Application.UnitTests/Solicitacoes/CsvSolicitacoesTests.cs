using Acordu.Application.Common;
using Acordu.Application.Common.Csv;
using Acordu.Application.Solicitacoes;
using Acordu.Domain.Enums;

namespace Acordu.Application.UnitTests.Solicitacoes;

/// <summary>Colunas da fila no CSV (design do F19, §1.2): os cabeçalhos do catálogo, os rótulos e os instantes no fuso (F19-31).</summary>
public sealed class CsvSolicitacoesTests
{
    private static readonly ContextoCsv Contexto = new(TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo"));

    private static SolicitacaoResumoDto Linha(
        StatusSolicitacao status = StatusSolicitacao.EmAndamento,
        SituacaoSla situacao = SituacaoSla.EmRisco,
        DateTimeOffset? prazo = null,
        Referencia? responsavel = null,
        OrigemSolicitacao origem = OrigemSolicitacao.Email) =>
        new(
            Guid.NewGuid(), 1042, "Banner com data errada", new Referencia(Guid.NewGuid(), "Padaria Bom Grão"), Prioridade.Media, status,
            StatusExterno.EmAndamento, origem, responsavel, new DateTimeOffset(2026, 10, 6, 13, 5, 0, TimeSpan.Zero),
            prazo ?? new DateTimeOffset(2026, 10, 8, 2, 0, 0, TimeSpan.Zero), situacao);

    private static string[] Campos(SolicitacaoResumoDto linha) =>
        CsvSolicitacoes.Catalogo.Escrever(CsvSolicitacoes.Catalogo.Colunas, [linha], Contexto).ToString().Split("\r\n")[1].Split(';');

    [Fact] // F19-28 (catálogo): os cabeçalhos do design, juntos por coluna, sem repetir
    public void Catalogo_TodasAsColunas_CabecalhosDoDesignSemRepetir()
    {
        CsvSolicitacoes.Catalogo.Ids.Should().Equal("numero", "titulo", "status", "prioridade", "responsavel", "prazo", "abertaEm");
        CsvSolicitacoes.Catalogo.Fixa.Should().Be("titulo");
        var cabecalhos = CsvSolicitacoes.Catalogo.Colunas.SelectMany(c => c.Cabecalhos).ToList();
        cabecalhos.Should().Equal(
            "#", "Solicitação", "Cliente", "Origem", "Status", "Prioridade", "Responsável", "Prazo", "Situação do prazo", "Aberta");
        cabecalhos.Should().OnlyHaveUniqueItems();
    }

    [Fact] // F19-31: rótulos em texto, instantes no fuso da empresa
    public void Escrever_LinhaComSla_RotulosEInstantesNoFuso() =>
        Campos(Linha(responsavel: new Referencia(Guid.NewGuid(), "Ana Lima"))).Should().Equal(
            "1042", "Banner com data errada", "Padaria Bom Grão", "E-mail", "Em andamento", "Média", "Ana Lima", "07/10/2026 23:00",
            "Em risco", "06/10/2026 10:05");

    [Fact] // a tela: sem responsável e prazo pausado
    public void Escrever_AguardandoClienteSemResponsavel_PausadoESemResponsavel()
    {
        var campos = Campos(Linha(StatusSolicitacao.AguardandoCliente, SituacaoSla.NoPrazo, origem: OrigemSolicitacao.Interna));

        campos[3].Should().Be("Equipe");
        campos[6].Should().Be("Sem responsável");
        campos[8].Should().Be("Pausado");
    }

    [Fact] // a tela mostra "—" sem SLA: os dois campos do prazo saem vazios
    public void Escrever_SemSla_PrazoESituacaoVazios() =>
        Campos(Linha(situacao: SituacaoSla.SemSla))[7..9].Should().Equal("", "");

    [Fact] // cada coluna escreve um campo por cabeçalho
    public void Escrever_CadaColuna_UmCampoPorCabecalho()
    {
        foreach (var coluna in CsvSolicitacoes.Catalogo.Colunas)
        {
            var texto = CsvSolicitacoes.Catalogo.Escrever([coluna], [Linha()], Contexto).ToString().Split("\r\n");
            texto[1].Split(';').Should().HaveCount(coluna.Cabecalhos.Count, "coluna {0}", coluna.Id);
        }
    }
}
