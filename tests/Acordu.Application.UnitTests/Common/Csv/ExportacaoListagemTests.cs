using Acordu.Application.Abstractions;
using Acordu.Application.Common;
using Acordu.Application.Common.Csv;
using Acordu.Domain.Entities;

namespace Acordu.Application.UnitTests.Common.Csv;

/// <summary>
/// A exportação de uma listagem (design do F19, D4): colunas conferidas antes da leitura (F19-102), uma leitura só com o
/// máximo + 1 e sem contar (F19-39), recusa acima do máximo sem arquivo (F19-103), nome com a data no fuso da empresa.
/// </summary>
public sealed class ExportacaoListagemTests
{
    private sealed record Linha(string Nome);

    private static readonly CatalogoCsv<Linha> Catalogo = new("teste", "nome", [new("nome", ["Nome"], (csv, l, _) => csv.Texto(l.Nome))]);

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

    // 18/12/2026 01:30 UTC é 17/12 às 22:30 em São Paulo.
    private static ExportacaoListagem Exportacao(int maximo) =>
        new(new Calendarios(), new Relogio(new DateTimeOffset(2026, 12, 18, 1, 30, 0, TimeSpan.Zero)), new OpcoesExportacao(maximo));

    private static Func<Paginacao, CancellationToken, Task<ResultadoPaginado<Linha>>> Lista(int linhas, List<Paginacao> pedidas) =>
        (paginacao, _) =>
        {
            pedidas.Add(paginacao);
            var itens = Enumerable.Range(1, Math.Min(linhas, paginacao.TamanhoPagina)).Select(i => new Linha($"Linha {i}")).ToList();
            return Task.FromResult(new ResultadoPaginado<Linha>(itens, paginacao.Pagina, paginacao.TamanhoPagina, itens.Count));
        };

    [Fact] // F19-39: uma leitura, a lista inteira até o máximo + 1, sem o teto da página e sem contar
    public async Task ExportarAsync_NoLimite_UmaLeituraDoMaximoMaisUmSemTotalETodasAsLinhas()
    {
        var pedidas = new List<Paginacao>();

        var arquivo = await Exportacao(300).ExportarAsync(Catalogo, null, Lista(300, pedidas));

        pedidas.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Pagina = 1, TamanhoPagina = 301, Pular = 0, SemTotal = true });
        System.Text.Encoding.UTF8.GetString(arquivo.Conteudo).Split("\r\n").Should().HaveCount(302, "cabeçalho, 300 linhas e o fim");
    }

    [Fact] // F19-103
    public async Task ExportarAsync_AcimaDoLimite_RecusaComOLimiteSemArquivo()
    {
        var acao = () => Exportacao(3).ExportarAsync(Catalogo, null, Lista(4, []));

        (await acao.Should().ThrowAsync<ExportacaoGrandeDemaisException>()).Which.Limite.Should().Be(3);
    }

    [Fact] // F19-102: a coluna é conferida antes de ler a lista
    public async Task ExportarAsync_ColunaDesconhecida_RecusaSemLer()
    {
        var pedidas = new List<Paginacao>();

        var acao = () => Exportacao(10).ExportarAsync(Catalogo, ["xyz"], Lista(1, pedidas));

        (await acao.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("coluna");
        pedidas.Should().BeEmpty();
    }

    [Fact] // F19-29, F19-34: BOM, só o cabeçalho sem linhas, nome com a data de hoje no fuso da empresa
    public async Task ExportarAsync_ListaVazia_SoOCabecalhoComBomENomeComADataNoFuso()
    {
        var arquivo = await Exportacao(10).ExportarAsync(Catalogo, null, Lista(0, []));

        arquivo.Nome.Should().Be("teste-2026-12-17.csv");
        arquivo.Conteudo.Take(3).Should().Equal(0xEF, 0xBB, 0xBF);
        System.Text.Encoding.UTF8.GetString(arquivo.Conteudo, 3, arquivo.Conteudo.Length - 3).Should().Be("Nome\r\n");
    }
}
