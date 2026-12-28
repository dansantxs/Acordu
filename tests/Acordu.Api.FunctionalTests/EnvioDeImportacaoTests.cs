using System.IO.Pipelines;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Acordu.Api.Endpoints;
using Acordu.Api.Erros;
using Acordu.Application.Clientes.Importacao;
using Acordu.Application.Common.Csv;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// O corpo do envio da importação (design do F21, §1.4): o teto do Kestrel, que o <c>TestServer</c> não aplica, e o arquivo
/// só em memória. Na mesma coleção da Api para nenhum outro envio de arquivo rodar junto e criar temporários.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class EnvioDeImportacaoTests
{
    private static MultipartFormDataContent Formulario(int tamanho) =>
        new() { { new ByteArrayContent(new byte[tamanho]), LeituraDoArquivo.Campo, "carteira.csv" } };

    [Fact] // F21-14
    public async Task Ler_CorpoAcimaDoTetoNoKestrel_413ArquivoGrandeDemais()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddProblemDetails();
        await using var app = builder.Build();
        app.UseExceptionHandler(new ExceptionHandlerOptions { ExceptionHandler = ManipuladorExcecoes.TratarAsync });
        app.MapPost("/envio", async (HttpRequest requisicao, CancellationToken cancellationToken) =>
            Results.Ok((await EnvioDeImportacao.LerAsync(requisicao, cancellationToken)).Single().TamanhoBytes));
        await app.StartAsync();
        using var http = new HttpClient();
        var rota = new Uri(app.Urls.Single() + "/envio");

        using var noLimite = Formulario(LeituraDoArquivo.TamanhoMaximoBytes);
        using var aceito = await http.PostAsync(rota, noLimite);
        using var acima = Formulario(EnvioDeImportacao.TamanhoMaximoCorpo + 1);
        using var recusado = await http.PostAsync(rota, acima);

        aceito.StatusCode.Should().Be(HttpStatusCode.OK, "o arquivo no limite cabe com o envelope");
        recusado.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        var problema = await recusado.Content.ReadFromJsonAsync<JsonElement>();
        problema.GetProperty("type").GetString().Should().Be(ManipuladorExcecoes.BaseTipos + "arquivo-grande-demais");
        problema.GetProperty("detail").GetString().Should().Contain("2 MB").And.NotContain("anexo");
    }

    [Fact] // F21-14: o 413 que o Kestrel lança no meio da leitura vira a recusa da importação
    public async Task Ler_413DoServidor_CsvGrandeDemais()
    {
        var http = new DefaultHttpContext();
        http.Request.ContentType = "multipart/form-data; boundary=x";
        http.Request.Body = new CorpoRecusado();

        await FluentActions.Awaiting(() => EnvioDeImportacao.LerAsync(http.Request, CancellationToken.None))
            .Should().ThrowAsync<CsvGrandeDemaisException>();
    }

    [Fact] // §1.4: nada do arquivo vai para o disco (o padrão do ASP.NET, das outras rotas, vai a partir de 64 KB)
    public async Task Ler_ArquivoNoLimite_SemArquivoTemporario()
    {
        (await TemporariosAsync(r => EnvioDeImportacao.LerAsync(r, CancellationToken.None))).Should().BeEmpty();
        (await TemporariosAsync(r => FormularioComAnexos.LerAsync(r, LeituraDoArquivo.Campo, 1, CancellationToken.None)))
            .Should().NotBeEmpty("sem o limite de memória, o teste tem de enxergar o temporário");
    }

    private static async Task<IReadOnlyList<string>> TemporariosAsync(Func<HttpRequest, Task> ler)
    {
        using var formulario = Formulario(LeituraDoArquivo.TamanhoMaximoBytes);
        var http = new DefaultHttpContext();
        http.Request.ContentType = formulario.Headers.ContentType!.ToString();
        // Sem reposicionamento, como o corpo de uma requisição de verdade: num fluxo reposicionável o ASP.NET não copia nada.
        http.Request.Body = PipeReader.Create(await formulario.ReadAsStreamAsync()).AsStream();
        var antes = Temporarios();
        await ler(http.Request);
        var novos = Temporarios().Except(antes).ToList();
        foreach (var arquivo in http.Request.Form.Files)
            await arquivo.OpenReadStream().DisposeAsync();
        return novos;
    }

    private static string[] Temporarios() => Directory.GetFiles(Path.GetTempPath(), "ASPNETCORE_*");

    private sealed class CorpoRecusado : MemoryStream
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            throw new BadHttpRequestException("Request body too large.", StatusCodes.Status413PayloadTooLarge);
    }
}
