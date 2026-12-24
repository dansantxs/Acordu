using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Domain.Acesso;
using Acordu.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F20, F20-35 a F20-38 (design §3: o teste nasce no F20a e cada PR de API acrescenta as rotas dele; os cenários
/// contam no F20e, com a lista completa): as rotas da conta não pedem permissão de papel, só a sessão da própria conta;
/// sessão de link → <c>403</c>; sessão de operação → <c>404</c> (ADR 0014); sem sessão → <c>401</c>.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class RotasDaContaTests(ApiFixture api)
{
    /// <summary>
    /// As rotas da conta que pedem sessão e servem à equipe e ao contato do portal, com o status de quem pode usá-las e não
    /// manda corpo. O encerramento leva o id de uma sessão que não existe: <c>404</c> é a resposta de quem pode (a rota
    /// funcionou e não achou nada); a troca de senha sem corpo, <c>400</c> (F20c); as quatro do segundo fator sem corpo,
    /// <c>400</c> (F20e). Com elas, a lista das rotas da conta com sessão está completa (design §3: os quatro cenários contam
    /// no F20e; o login em duas etapas do F20f é público).
    /// </summary>
    public static TheoryData<string, string, int> RotasDeQuemTemConta => new()
    {
        { "GET", "/api/v1/auth/conta", 200 },
        { "POST", "/api/v1/auth/conta/senha", 400 },
        { "GET", "/api/v1/auth/conta/sessoes", 200 },
        { "POST", $"/api/v1/auth/conta/sessoes/{Guid.Empty}/encerramento", 404 },
        { "POST", "/api/v1/auth/conta/sessoes/encerramento", 204 },
        { "POST", "/api/v1/auth/conta/segundo-fator/ativacao", 400 },
        { "POST", "/api/v1/auth/conta/segundo-fator/confirmacao", 400 },
        { "POST", "/api/v1/auth/conta/segundo-fator/desligamento", 400 },
        { "POST", "/api/v1/auth/conta/segundo-fator/codigos", 400 },
    };

    /// <summary>
    /// As rotas da conta só da equipe (a troca de e-mail, F20d; pergunta 6 da spec: o contato do portal recebe <c>403</c>): o
    /// pedido sem corpo, <c>400</c>; o cancelamento sem troca pendente, <c>404</c>.
    /// </summary>
    public static TheoryData<string, string, int> RotasDaEquipe => new()
    {
        { "POST", "/api/v1/auth/conta/email", 400 },
        { "POST", "/api/v1/auth/conta/email/cancelamento", 404 },
    };

    /// <summary>Todas as rotas da conta que pedem sessão.</summary>
    public static TheoryData<string, string, int> Rotas
    {
        get
        {
            var todas = new TheoryData<string, string, int>();
            foreach (var rotas in new[] { RotasDeQuemTemConta, RotasDaEquipe })
            {
                foreach (var linha in rotas)
                    todas.Add((string)linha[0], (string)linha[1], (int)linha[2]);
            }

            return todas;
        }
    }

    [Theory] // F20-35 (Leitor)
    [MemberData(nameof(Rotas))]
    public async Task RotaDaConta_PapelLeitor_Funciona(string metodo, string rota, int esperado)
    {
        var equipe = await Equipe.CriarAsync(api);
        var leitor = await equipe.ComPapelAsync(Papel.NomeLeitor);

        (await StatusAsync(metodo, rota, leitor)).Should().Be(esperado);
    }

    [Theory] // F20-35 (papel sob medida sem permissão nenhuma)
    [MemberData(nameof(Rotas))]
    public async Task RotaDaConta_PapelSemPermissaoNenhuma_Funciona(string metodo, string rota, int esperado)
    {
        var equipe = await Equipe.CriarAsync(api);
        var papel = $"Sem nada {Guid.NewGuid():N}"[..20];
        var criado = await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, "/api/v1/papeis", new { nome = papel, permissoes = new[] { Permissoes.ClienteVer } });
        // A API exige ao menos uma permissão no papel sob medida; aqui ele fica sem nenhuma, direto no banco.
        await using (var db = api.DaEquipe(equipe.TenantId))
            await db.Database.ExecuteSqlAsync($"UPDATE papeis SET permissoes = ARRAY[]::text[] WHERE id = {Cenarios.Id(criado)}");
        var semPermissao = await equipe.ComPapelAsync(papel);

        (await StatusAsync(metodo, rota, semPermissao)).Should().Be(esperado);
    }

    [Theory] // F20-35 (o contato do portal com conta usa a mesma conta)
    [MemberData(nameof(RotasDeQuemTemConta))]
    public async Task RotaDaConta_ContatoDoPortalComConta_Funciona(string metodo, string rota, int esperado)
    {
        var equipe = await Equipe.CriarAsync(api);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, await Cenarios.ClienteAsync(equipe));

        (await StatusAsync(metodo, rota, contato.Token)).Should().Be(esperado);
    }

    [Theory] // F20-39 e pergunta 6 (sem troca de e-mail no portal; D4: política Equipe)
    [MemberData(nameof(RotasDaEquipe))]
    public async Task RotaDaEquipe_ContatoDoPortalComConta_403(string metodo, string rota, int esperado)
    {
        _ = esperado;
        var equipe = await Equipe.CriarAsync(api);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, await Cenarios.ClienteAsync(equipe));

        (await StatusAsync(metodo, rota, contato.Token)).Should().Be(403);
    }

    [Theory] // F20-36 (API)
    [MemberData(nameof(Rotas))]
    public async Task RotaDaConta_SessaoDeLink_403(string metodo, string rota, int esperado)
    {
        _ = esperado;
        var link = await SessaoDeLinkAsync();

        (await StatusAsync(metodo, rota, link)).Should().Be(403);
    }

    [Theory] // F20-37
    [MemberData(nameof(Rotas))]
    public async Task RotaDaConta_SessaoDeOperacao_404(string metodo, string rota, int esperado)
    {
        _ = esperado;
        var operacao = await OperadorDaOperacao.TokenAsync(api);

        (await StatusAsync(metodo, rota, operacao)).Should().Be(404);
    }

    [Theory] // F20-38
    [MemberData(nameof(Rotas))]
    public async Task RotaDaConta_SemSessao_401(string metodo, string rota, int esperado)
    {
        _ = esperado;

        (await StatusAsync(metodo, rota, null)).Should().Be(401);
    }

    private async Task<int> StatusAsync(string metodo, string rota, string? token)
    {
        using var http = api.NovoHttp();
        using var requisicao = new HttpRequestMessage(new HttpMethod(metodo), new Uri(rota, UriKind.Relative));
        if (token is not null)
            requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var resposta = await http.SendAsync(requisicao);
        return (int)resposta.StatusCode;
    }

    private async Task<string> SessaoDeLinkAsync()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var contato = Cenarios.Id(await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos",
            new { nome = "Marta", email = $"link-{Guid.NewGuid():N}@exemplo.com" }));
        var solicitacao = await Cenarios.SolicitacaoAsync(equipe, cliente);
        var emitido = await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/acessos-portal", new { contatoId = contato });
        using var http = api.NovoHttp();
        using var troca = await http.PostAsJsonAsync(
            new Uri("/api/v1/auth/portal/link", UriKind.Relative), new { token = emitido.GetProperty("link").GetString()!.Split('/')[^1] });
        troca.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await troca.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
    }
}
