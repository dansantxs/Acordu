using System.Net;
using System.Text;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Regressão da issue #300 no que a tela usa junto com a ordem pela prioridade: páginas, filtros da aba, a exportação
/// CSV e o isolamento entre empresas.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class OrdemFilaPorGravidadeTests(ApiFixture api)
{
    // Ordem de criação (o número cresce); o relógio dos testes está parado, então na mesma prioridade vale o maior número.
    private static readonly string[] Criadas = ["URGENTE", "BAIXA", "ALTA", "MEDIA", "URGENTE", "BAIXA", "ALTA", "MEDIA"];

    private static readonly int[] DaUrgente = [4, 0, 6, 2, 7, 3, 5, 1];
    private static readonly int[] DaBaixa = [5, 1, 7, 3, 6, 2, 4, 0];

    [Theory] // issue #300
    [InlineData("-prioridade")]
    [InlineData("prioridade")]
    public async Task Listar_PelaPrioridadeEmPaginas_GravidadeContinuaDeUmaPaginaParaAOutra(string ordem)
    {
        var (equipe, numeros, _) = await SemearAsync();
        var esperado = (ordem[0] == '-' ? DaUrgente : DaBaixa).Select(i => numeros[i]).ToList();

        var lidos = new List<int>();
        for (var pagina = 1; pagina <= 3; pagina++)
        {
            var resposta = await ListaAsync(equipe, $"?ordem={ordem}&pagina={pagina}&tamanhoPagina=3");
            resposta.GetProperty("total").GetInt32().Should().Be(Criadas.Length);
            lidos.AddRange(Numeros(resposta));
        }

        lidos.Should().Equal(esperado);
    }

    [Theory] // issue #300: a aba filtra o status, e o funil da coluna, a prioridade
    [InlineData("-prioridade")]
    [InlineData("prioridade")]
    public async Task Listar_PelaPrioridadeComFiltrosDaAba_SoAsFiltradasNaOrdemDaGravidade(string ordem)
    {
        var (equipe, numeros, ids) = await SemearAsync();
        foreach (var i in new[] { 4, 6 })
        {
            await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/solicitacoes/{ids[i]}/resolucao", new
            {
                solucao = new { problema = "Problema.", causa = "Causa.", texto = "Feito." },
            });
        }

        var posicoes = ordem[0] == '-' ? DaUrgente : DaBaixa;
        var abertas = await ListaAsync(equipe, $"?status=ABERTA,EM_ANDAMENTO&ordem={ordem}");
        var resolvidas = await ListaAsync(equipe, $"?status=RESOLVIDA,FECHADA&ordem={ordem}");
        var urgentes = await ListaAsync(equipe, $"?prioridade=URGENTE&ordem={ordem}");

        Numeros(abertas).Should().Equal(posicoes.Where(i => i is not (4 or 6)).Select(i => numeros[i]));
        Numeros(resolvidas).Should().Equal(ordem[0] == '-' ? [numeros[4], numeros[6]] : [numeros[6], numeros[4]]);
        Numeros(urgentes).Should().Equal([numeros[4], numeros[0]], "só uma prioridade: decide o desempate nos dois sentidos");
    }

    [Theory] // issue #300: o arquivo sai na mesma ordem da fila
    [InlineData("-prioridade")]
    [InlineData("prioridade")]
    public async Task Exportar_PelaPrioridade_ArquivoNaOrdemDaGravidade(string ordem)
    {
        var (equipe, numeros, _) = await SemearAsync();

        var linhas = await CsvAsync(equipe, $"?ordem={ordem}&coluna=numero&coluna=prioridade");

        var posicoes = ordem[0] == '-' ? DaUrgente : DaBaixa;
        string[] rotulos = ordem[0] == '-'
            ? ["Urgente", "Urgente", "Alta", "Alta", "Média", "Média", "Baixa", "Baixa"]
            : ["Baixa", "Baixa", "Média", "Média", "Alta", "Alta", "Urgente", "Urgente"];
        linhas[0].Should().Equal("#", "Solicitação", "Cliente", "Origem", "Prioridade");
        linhas[1..].Select(l => l[4]).Should().Equal(rotulos);
        linhas[1..].Select(l => l[0]).Should().Equal(posicoes.Select(i => $"{numeros[i]}"));
    }

    [Theory] // isolamento (RNF-SEG-01): a ordem nova não traz linha de outra empresa, na fila nem no arquivo
    [InlineData("-prioridade")]
    [InlineData("prioridade")]
    public async Task Listar_PelaPrioridadeComOutraEmpresa_SoAsDaEmpresa(string ordem)
    {
        var (equipe, numeros, ids) = await SemearAsync();
        var (_, _, idsDaOutra) = await SemearAsync();

        var lista = await ListaAsync(equipe, $"?ordem={ordem}");
        var linhas = await CsvAsync(equipe, $"?ordem={ordem}&coluna=numero");

        lista.GetProperty("total").GetInt32().Should().Be(Criadas.Length);
        var lidos = lista.GetProperty("itens").EnumerateArray().Select(Id).ToList();
        lidos.Should().BeEquivalentTo(ids).And.NotIntersectWith(idsDaOutra);
        linhas[1..].Select(l => l[0]).Should().Equal((ordem[0] == '-' ? DaUrgente : DaBaixa).Select(i => $"{numeros[i]}"));
    }

    private async Task<(Equipe Equipe, List<int> Numeros, List<Guid> Ids)> SemearAsync()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var numeros = new List<int>();
        var ids = new List<Guid>();
        foreach (var prioridade in Criadas)
        {
            var criada = await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/solicitacoes", new
            {
                clienteId = cliente, titulo = "Pedido", prioridade,
            });
            numeros.Add(criada.GetProperty("numero").GetInt32());
            ids.Add(Id(criada));
        }

        return (equipe, numeros, ids);
    }

    private static Task<JsonElement> ListaAsync(Equipe equipe, string consulta) =>
        equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/solicitacoes" + consulta);

    private static IEnumerable<int> Numeros(JsonElement pagina) =>
        pagina.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("numero").GetInt32());

    /// <summary>Linhas do arquivo, sem o BOM e sem a quebra final.</summary>
    private static async Task<string[][]> CsvAsync(Equipe equipe, string consulta)
    {
        using var resposta = await equipe.GetAsync("/api/v1/solicitacoes.csv" + consulta);
        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        var bytes = await resposta.Content.ReadAsByteArrayAsync();
        return [.. Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3).Split("\r\n")[..^1].Select(l => l.Split(';'))];
    }
}
