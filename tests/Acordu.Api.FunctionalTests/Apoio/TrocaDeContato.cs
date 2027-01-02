using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Acordu.Application.Abstractions;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;

namespace Acordu.Api.FunctionalTests.Apoio;

/// <summary>A troca do contato da solicitação (F23, RF-SOL-16) e o que os testes dela montam e conferem.</summary>
internal static partial class TrocaDeContato
{
    public const string Portal = "/api/v1/portal";
    public static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

    public static string Rota(Guid solicitacao) => $"/api/v1/solicitacoes/{solicitacao}/contato";

    public static Task<JsonElement> TrocarAsync(Equipe equipe, Guid solicitacao, Guid contato) =>
        equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Put, Rota(solicitacao), new { contatoId = contato });

    public static Task<JsonElement> DetalheAsync(Equipe equipe, Guid solicitacao) =>
        equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/solicitacoes/{solicitacao}");

    public static async Task<string> VersaoAsync(Equipe equipe, Guid solicitacao) =>
        (await DetalheAsync(equipe, solicitacao)).GetProperty("versao").GetString()!;

    public static Guid? ContatoDe(JsonElement solicitacao) =>
        solicitacao.GetProperty("contato") is { ValueKind: JsonValueKind.Object } contato ? Id(contato) : null;

    /// <summary>Contato sem conta no portal.</summary>
    public static async Task<(Guid Id, string Email)> ContatoAsync(Equipe equipe, Guid cliente, string nome)
    {
        var email = $"contato-{Guid.NewGuid():N}@bomgrao.com.br";
        return (Id(await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos", new { nome, email })), email);
    }

    public static async Task<Guid> SolicitacaoDeAsync(Equipe equipe, Guid cliente, Guid? contato, Guid? contrato = null) =>
        Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/solicitacoes", new
        {
            clienteId = cliente,
            contatoId = contato,
            contratoId = contrato,
            titulo = "Trocar a logo do site",
            prioridade = "MEDIA",
        }));

    public static async Task PorEmAsync(Equipe equipe, Guid solicitacao, StatusSolicitacao status)
    {
        var rota = $"/api/v1/solicitacoes/{solicitacao}";
        async Task Ir(string acao, object? corpo = null) => await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, rota + acao, corpo);
        switch (status)
        {
            case StatusSolicitacao.Aberta:
                break;
            case StatusSolicitacao.EmAndamento:
                await Ir("/inicio");
                break;
            case StatusSolicitacao.AguardandoCliente:
                await Ir("/aguardando-cliente");
                break;
            case StatusSolicitacao.AguardandoTerceiro:
                await Ir("/aguardando-terceiro");
                break;
            case StatusSolicitacao.Resolvida:
                await Ir("/resolucao", new { solucao = new { texto = "Logo trocada" } });
                break;
            case StatusSolicitacao.Cancelada:
                await Ir("/cancelamento", new { motivo = "Desistiu" });
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(status), status, "Sem rota da equipe para este status.");
        }
    }

    public static Task<JsonElement> ComentarAsync(Equipe equipe, Guid solicitacao, string texto, string visibilidade = "EXTERNA") =>
        equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/interacoes", new { texto, visibilidade });

    /// <summary>Link gerado à mão, sem e-mail: o segredo dele e a sessão aberta por ele.</summary>
    public static async Task<(string Segredo, string Sessao)> LinkAsync(ApiFixture api, Equipe equipe, Guid solicitacao, Guid contato)
    {
        var emitido = await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/acessos-portal",
            new { contatoId = contato, enviarEmail = false });
        var segredo = SegredoDoLink().Match(emitido.GetProperty("link").GetString()!).Groups[1].Value;
        var (status, corpo) = await AbrirLinkAsync(api, segredo);
        status.Should().Be(HttpStatusCode.OK);
        return (segredo, corpo.GetProperty("accessToken").GetString()!);
    }

    /// <summary>O segredo do link sem senha que vai no texto de um aviso.</summary>
    public static string SegredoDe(MensagemEmail aviso) => SegredoDoLink().Match(aviso.Texto).Groups[1].Value;

    public static async Task<(HttpStatusCode Status, JsonElement Corpo)> AbrirLinkAsync(ApiFixture api, string segredo)
    {
        using var http = api.NovoHttp();
        using var resposta = await http.PostAsJsonAsync(new Uri("/api/v1/auth/portal/link", UriKind.Relative), new { token = segredo });
        return (resposta.StatusCode, await resposta.Content.ReadFromJsonAsync<JsonElement>());
    }

    /// <summary>Um pedido por um <see cref="HttpClient"/> dado, com o status e o corpo.</summary>
    public static async Task<Resposta> PedirAsync(
        HttpClient http, HttpMethod metodo, string rota, string token, object? corpo = null, string? ifMatch = null)
    {
        using var pedido = new HttpRequestMessage(metodo, new Uri(rota, UriKind.Relative));
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (corpo is not null)
            pedido.Content = corpo as HttpContent ?? JsonContent.Create(corpo);
        if (ifMatch is not null)
            pedido.Headers.TryAddWithoutValidation("If-Match", $"\"{ifMatch}\"");
        using var resposta = await http.SendAsync(pedido);
        var texto = await resposta.Content.ReadAsStringAsync();
        return new Resposta(resposta.StatusCode, texto.Length == 0 ? default : JsonDocument.Parse(texto).RootElement.Clone());
    }

    /// <summary>Resposta do contato, com um anexo.</summary>
    public static MultipartFormDataContent ComAnexo(string texto)
    {
        var parte = new ByteArrayContent(Png);
        parte.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return new MultipartFormDataContent { { new StringContent(texto), "texto" }, { parte, "anexos", "logo.png" } };
    }

    public static async Task<List<AcessoPortal>> LinksAsync(ApiFixture api, Equipe equipe, Guid solicitacao)
    {
        await using var db = api.DaEquipe(equipe.TenantId);
        return await db.AcessosPortal.AsNoTracking().Where(a => a.SolicitacaoId == solicitacao).OrderBy(a => a.EmitidoEm).ToListAsync();
    }

    /// <summary>Os registros da troca na trilha, do mais recente.</summary>
    public static async Task<List<JsonElement>> TrilhaAsync(Equipe equipe) =>
        [.. (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auditoria?acao=solicitacao.contato"))
            .GetProperty("itens").EnumerateArray()];

    [GeneratedRegex(@"/portal/l/([A-Za-z0-9_\-]+)")]
    private static partial Regex SegredoDoLink();

    public sealed record Resposta(HttpStatusCode Status, JsonElement Corpo)
    {
        public string Tipo => Corpo.GetProperty("type").GetString()!;
    }
}
