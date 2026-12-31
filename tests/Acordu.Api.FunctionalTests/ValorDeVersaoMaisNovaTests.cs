using System.Net;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F23, F23-124 (design D9; convenções §1, "Valor novo lido por versão anterior"): depois de um rollback, o banco
/// tem uma categoria do sino e um tipo do feed que esta versão não conhece. As telas abrem, sem eles, e eles voltam com a
/// versão que os conhece.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class ValorDeVersaoMaisNovaTests(ApiFixture api)
{
    private const string Sino = "/api/v1/notificacoes";
    private const string Desconhecida = "CATEGORIA_DO_FUTURO";

    private async Task ExecutarAsync(Guid tenant, FormattableString sql)
    {
        await using var db = api.DaEquipe(tenant);
        (await db.Database.ExecuteSqlAsync(sql)).Should().Be(1);
    }

    private static async Task<Guid> ComTituloAsync(Equipe equipe, Guid cliente, string titulo) =>
        Id(await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, "/api/v1/solicitacoes", new { clienteId = cliente, titulo, prioridade = "MEDIA" }));

    [Fact]
    public async Task Sino_CategoriaDesconhecida_AbreSemElaNaoAMarcaComoLidaEEstaVoltaDepois()
    {
        var equipe = await Equipe.CriarAsync(api);
        var membro = await equipe.ComPapelAsync(Papel.NomeMembro);
        var cliente = await ClienteAsync(equipe);
        await ComTituloAsync(equipe, cliente, "Conhecida");
        await ComTituloAsync(equipe, cliente, "Do futuro");
        Task<JsonElement> SinoAsync(string filtro = "") => equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Sino + filtro, token: membro);
        var doFuturo = Id((await SinoAsync()).GetProperty("itens").EnumerateArray()
            .Single(n => n.GetProperty("titulo").GetString()!.Contains("Do futuro", StringComparison.Ordinal)));
        await ExecutarAsync(equipe.TenantId, $"UPDATE notificacoes SET categoria = {Desconhecida} WHERE id = {doFuturo}");

        foreach (var filtro in new[] { "", "?naoLidas=true" })
        {
            var sino = await SinoAsync(filtro);
            sino.GetProperty("total").GetInt32().Should().Be(1);
            sino.GetProperty("naoLidas").GetInt32().Should().Be(1);
            sino.GetProperty("itens").EnumerateArray().Select(Id).Should().NotContain(doFuturo).And.HaveCount(1);
        }

        await equipe.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Post, $"{Sino}/{doFuturo}/leitura", token: membro);
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Post, $"{Sino}/leitura", token: membro);

        await ExecutarAsync(equipe.TenantId, $"UPDATE notificacoes SET categoria = 'NOVA_SOLICITACAO' WHERE id = {doFuturo}");
        var depois = await SinoAsync();
        depois.GetProperty("total").GetInt32().Should().Be(2);
        depois.GetProperty("naoLidas").GetInt32().Should().Be(1, "a pessoa nunca a viu");
    }

    [Fact]
    public async Task Preferencias_CategoriaDesconhecidaGravada_AbremComAsOutrasEAvisosSaem()
    {
        var equipe = await Equipe.CriarAsync(api);
        var membro = await equipe.ComPapelAsync(Papel.NomeMembro);
        var eu = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu", token: membro);
        var usuario = eu.GetProperty("usuarioId").GetGuid();
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Put, $"{Sino}/preferencias", new
        {
            categorias = new[] { new { categoria = "SLA", email = false } },
        }, membro);
        await ExecutarAsync(equipe.TenantId, $"""
            UPDATE preferencias_notificacao SET email_desligado = array_append(email_desligado, {Desconhecida}) WHERE usuario_id = {usuario}
            """);

        var preferencias = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Sino}/preferencias", token: membro);
        await SolicitacaoAsync(equipe, await ClienteAsync(equipe));

        var categorias = preferencias.GetProperty("categorias").EnumerateArray()
            .ToDictionary(c => c.GetProperty("categoria").GetString()!, c => c.GetProperty("email").GetBoolean());
        categorias.Should().NotContainKey(Desconhecida);
        categorias["SLA"].Should().BeFalse();
        categorias["NOVA_SOLICITACAO"].Should().BeTrue();
        api.Emails.Para(eu.GetProperty("email").GetString()!).Should().Contain(
            m => m.Categoria == "aviso-nova-solicitacao", "quem decide se o e-mail sai lê a mesma linha");
    }

    [Fact]
    public async Task Feed_TipoDesconhecido_AbreSemEleEEsteVoltaDepois()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var primeira = await ComTituloAsync(equipe, cliente, "Primeira");
        var doFuturo = await ComTituloAsync(equipe, cliente, "Do futuro");
        var ultima = await ComTituloAsync(equipe, cliente, "Última");
        await ExecutarAsync(equipe.TenantId, $"UPDATE atividades SET tipo = {Desconhecida} WHERE alvo_id = {doFuturo}");
        async Task<Guid[]> FeedAsync(string filtro) =>
            [.. (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/atividades{filtro}"))
                .GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("alvo").GetProperty("id").GetGuid())];

        (await FeedAsync("")).Should().Equal(ultima, primeira);
        (await FeedAsync($"?clienteId={cliente}")).Should().Equal(ultima, primeira);
        (await FeedAsync($"?solicitacaoId={doFuturo}")).Should().BeEmpty();

        await ExecutarAsync(equipe.TenantId, $"UPDATE atividades SET tipo = 'SOLICITACAO_ABERTA' WHERE alvo_id = {doFuturo}");
        (await FeedAsync("")).Should().Equal(ultima, doFuturo, primeira);
    }
}
