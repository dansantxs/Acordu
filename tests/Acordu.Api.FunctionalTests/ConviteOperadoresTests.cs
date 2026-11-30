using System.Net;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Api.Jobs;
using Acordu.Api.Seguranca;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// ADR 0017: depois de zerar o banco, a rota interna <c>POST /internal/jobs/convite-operadores</c> manda o convite de
/// empresa a cada operador sem conta, uma vez só, com a trilha do sistema; sem o token do job, 404.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class ConviteOperadoresTests(ApiFixture api)
{
    [Fact]
    public async Task Convidar_OperadorSemConta_RecebeOConviteEOComContaNao()
    {
        var semConta = $"operador-{Guid.NewGuid():N}@fornecedor.test";
        var comConta = $"operador-{Guid.NewGuid():N}@fornecedor.test";
        await using var app = await ApiComOperadoresAsync($"{semConta}, {comConta}");
        await OperadorDaOperacao.ContaAsync(app, comConta);

        var corpo = await ConvidarAsync(app);

        corpo.GetProperty("convidados").GetInt32().Should().Be(1);
        corpo.GetProperty("comConviteEmAberto").GetInt32().Should().Be(0);
        corpo.GetProperty("emailNaoEnviado").GetInt32().Should().Be(0);
        corpo.GetRawText().Should().NotContain(semConta, "a resposta traz só as contagens");
        api.Emails.Para(semConta).Should().ContainSingle();
        api.Emails.TokenDe(semConta, "convite-empresa").Should().HaveLength(43, "o e-mail leva o link do cadastro");
        api.Emails.Para(comConta).Should().BeEmpty();

        // A trilha é do sistema: sem tenant e sem operador.
        await using var db = api.DaEquipe(Guid.NewGuid());
        var usuarios = await db.Database.SqlQuery<Guid?>($"""
            SELECT a.usuario_id AS "Value" FROM auditoria a JOIN convites_empresa c ON c.id = a.alvo_id
            WHERE a.tenant_id IS NULL AND a.acao = 'operacao.convite.emissao' AND c.email = {semConta}
            """).ToListAsync();
        usuarios.Should().ContainSingle().Which.Should().BeNull();
    }

    [Fact]
    public async Task Convidar_UmOperadorRecusado_ContaESegueComOsOutros()
    {
        var descartavel = $"operador-{Guid.NewGuid():N}@mailinator.com";
        var valido = $"operador-{Guid.NewGuid():N}@fornecedor.test";
        await using var app = await ApiComOperadoresAsync($"{descartavel}, {valido}");

        var corpo = await ConvidarAsync(app);

        corpo.GetProperty("convidados").GetInt32().Should().Be(1);
        corpo.GetProperty("recusados").GetInt32().Should().Be(1);
        api.Emails.Para(valido).Should().ContainSingle();
        api.Emails.Para(descartavel).Should().BeEmpty();
    }

    [Fact]
    public void OperadorDaRequisicao_SistemaEOperador_NaoConvivem()
    {
        var sistema = new OperadorDaRequisicao();
        sistema.DefinirSistema();
        ((Action)(() => sistema.Definir(Guid.NewGuid()))).Should().Throw<InvalidOperationException>();
        ((Func<Guid>)(() => sistema.Id)).Should().Throw<InvalidOperationException>("a ação do sistema não tem operador");

        var operador = new OperadorDaRequisicao();
        operador.Definir(Guid.NewGuid());
        ((Action)operador.DefinirSistema).Should().Throw<InvalidOperationException>();
        operador.Sistema.Should().BeFalse();

        var vazio = new OperadorDaRequisicao();
        vazio.Sistema.Should().BeFalse("sem marcar, a trilha exige o operador");
        ((Func<Guid>)(() => vazio.Id)).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public async Task Convidar_DeNovo_NaoRepeteOConvite()
    {
        var email = $"operador-{Guid.NewGuid():N}@fornecedor.test";
        await using var app = await ApiComOperadoresAsync(email);
        await ConvidarAsync(app);

        var corpo = await ConvidarAsync(app);

        corpo.GetProperty("convidados").GetInt32().Should().Be(0);
        corpo.GetProperty("comConviteEmAberto").GetInt32().Should().Be(1);
        api.Emails.Para(email).Should().ContainSingle();
    }

    [Fact]
    public async Task Convidar_SemOperadorConfigurado_NadaAcontece()
    {
        await using var app = await ApiComOperadoresAsync(null);

        var corpo = await ConvidarAsync(app);

        corpo.GetProperty("convidados").GetInt32().Should().Be(0);
        corpo.GetProperty("comConviteEmAberto").GetInt32().Should().Be(0);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("token-errado")]
    public async Task Convidar_SemTokenDoJob_404ENadaSai(string? token)
    {
        var email = $"operador-{Guid.NewGuid():N}@fornecedor.test";
        await using var app = await ApiComOperadoresAsync(email);
        using var http = app.GetTestClient();
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, new Uri("/internal/jobs/convite-operadores", UriKind.Relative));
        if (token is not null)
            requisicao.Headers.Add(JobsEndpoints.CabecalhoToken, token);

        using var resposta = await http.SendAsync(requisicao);

        resposta.StatusCode.Should().Be(HttpStatusCode.NotFound);
        api.Emails.Para(email).Should().BeEmpty();
    }

    private Task<WebApplication> ApiComOperadoresAsync(string? operadores) =>
        api.NovaApiAsync(new Dictionary<string, string?> { ["Operacao:Operadores"] = operadores });

    private static async Task<JsonElement> ConvidarAsync(WebApplication app)
    {
        using var http = app.GetTestClient();
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, new Uri("/internal/jobs/convite-operadores", UriKind.Relative));
        requisicao.Headers.Add(JobsEndpoints.CabecalhoToken, ApiFixture.TokenJobs);
        using var resposta = await http.SendAsync(requisicao);
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, texto);
        return JsonDocument.Parse(texto).RootElement.Clone();
    }
}
