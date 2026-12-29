using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Api.Operacao;
using Acordu.Application.Auditoria;
using Acordu.Domain.Entities;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Persistence.Auditoria;
using Acordu.Infrastructure.Persistence.Notificacoes;
using Acordu.Infrastructure.Persistence.Outbox;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;

namespace Acordu.Api.FunctionalTests;

/// <summary>A confirmação de contatos, e o que vale para todas as rotas da importação (contrato §4.4; F21e).</summary>
public sealed partial class ImportacaoClientesTests
{
    private const string ConfirmacaoDeContatos = "/api/v1/importacoes/contatos";

    private const string DadosMudaram = "Os dados mudaram durante a importação. Nada foi gravado; tente de novo.";

    private static byte[] Contatos(params string[] linhas) =>
        Encoding.UTF8.GetBytes(CabecalhoDeContatos + string.Join("\r\n", linhas));

    private static async Task<(HttpStatusCode Status, JsonElement Corpo)> ConfirmarContatosAsync(HttpClient http, string token, byte[] arquivo)
    {
        using var formulario = Formulario(arquivo, "nome-secreto.csv");
        using var resposta = await EnviarAsync(http, token, formulario, ConfirmacaoDeContatos);
        return (resposta.StatusCode, await Equipe.JsonAsync(resposta));
    }

    private async Task<JsonElement> ImportarContatosAsync(Equipe equipe, byte[] arquivo)
    {
        using var http = api.NovoHttp();
        var (status, corpo) = await ConfirmarContatosAsync(http, equipe.Dono, arquivo);
        status.Should().Be(HttpStatusCode.OK, "corpo: {0}", corpo);
        return corpo;
    }

    private Task<JsonElement> ImportarContatosAsync(Equipe equipe, params string[] linhas) =>
        ImportarContatosAsync(equipe, Contatos(linhas));

    private async Task<List<Contato>> ContatosDaAsync(Equipe equipe, Guid? cliente = null) =>
        [.. (await ClientesDaAsync(equipe)).Where(c => cliente is null || c.Id == cliente).SelectMany(c => c.Contatos).OrderBy(c => c.Email).ThenBy(c => c.Id)];

    private async Task MudarSituacaoAsync(Equipe equipe, string situacao)
    {
        await using var db = api.DaEquipe(equipe.TenantId);
        var desde = api.Relogio.Agora.ToUniversalTime();
        DateTimeOffset? cancelada = situacao == "CANCELADA" ? desde : null;
        await db.Database.ExecuteSqlAsync(
            $"UPDATE tenants SET situacao = {situacao}, somente_leitura_desde = {desde}, cancelada_em = {cancelada} WHERE id = {equipe.TenantId}");
    }

    /// <summary>Outra Api sobre o mesmo banco, em que algo acontece quando a importação vai gravar os contatos.</summary>
    private Task<WebApplication> ApiComAsync(Func<DbContext, Task> aoGravar, LogsCapturados? logs = null) => api.NovaApiAsync(
        new Dictionary<string, string?> { ["Logs:Formato"] = "json" },
        servicos: s =>
        {
            if (logs is not null)
                s.AddSingleton<ILoggerProvider>(logs);
            s.ConfigureDbContext<AcorduDbContext>((_, opcoes) => opcoes.AddInterceptors(new AoGravarContatos(aoGravar)));
        });

    [Fact] // F21-39, F21-40, F21-46, F21-36
    public async Task ConfirmarContatos_TresSituacoes_GravaSoAsNovasNoClienteDelasSemConvidar()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await CadastrarAsync(equipe, new { nome = "Padaria", documento = "11222333000181" });
        var oficina = await CadastrarAsync(equipe, new { nome = "Oficina" });
        var sufixo = $"{Guid.NewGuid():N}.com";
        await ContatoAsync(equipe, padaria, $"ana@{sufixo}");
        var inativo = await ContatoAsync(equipe, padaria, $"bia@{sufixo}");
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"{Clientes}/{padaria}/contatos/{inativo}");
        var antes = await ContatosDaAsync(equipe);
        var clientesAntes = await LinhasNoBancoAsync(equipe);
        var outboxAntes = await OutboxAsync();
        var arquivo = Encoding.UTF8.GetBytes(
            "Documento do cliente;Cliente;Nome do contato;E-mail;Telefone;Cargo\r\n"
            + $"11.222.333/0001-81;;Outra Ana;ANA@{sufixo};2;Mudou\r\n"
            + $";padaria; Bia Nova ;Bia@{sufixo};'+55 11; Sócia \r\n"
            + $";Oficina;Ana da Oficina;ana@{sufixo};;\r\n"
            + ";Oficina;Davi;davi;;\r\n");
        var previa = await PreviaDeContatosAsync(equipe, arquivo);

        var resultado = await ImportarContatosAsync(equipe, arquivo);

        Contagem(resultado).Should().Equal(2, 1, 1);
        Linhas(resultado).Should().Equal(
            (2, "Outra Ana", "JA_EXISTE"), (3, "Bia Nova", "GRAVADA"), (4, "Ana da Oficina", "GRAVADA"), (5, "Davi", "COM_ERRO"));
        resultado.GetProperty("linhas").EnumerateArray().Select(ClienteLigado).Should().Equal("Padaria", "Padaria", "Oficina", "Oficina");
        foreach (var i in new[] { 0, 3 })
            resultado.GetProperty("linhas")[i].GetRawText().Should().Be(previa.GetProperty("linhas")[i].GetRawText());
        Recusadas(resultado).Should().Equal(Recusadas(previa));

        var daPadaria = await ContatosDaAsync(equipe, padaria);
        daPadaria.Take(2).Should().BeEquivalentTo(antes, "quem já existe não muda, nem o inativo (F21-40)");
        var bia = daPadaria.Should().HaveCount(3).And.Subject.Last();
        (bia.Nome, bia.Email, bia.Telefone, bia.Cargo, bia.Ativo, bia.UsuarioId)
            .Should().Be(("Bia Nova", $"bia@{sufixo}", "+55 11", "Sócia", true, null));
        var daOficina = (await ContatosDaAsync(equipe, oficina)).Should().ContainSingle().Subject;
        (daOficina.Nome, daOficina.Email, daOficina.Telefone, daOficina.Cargo, daOficina.Ativo)
            .Should().Be(("Ana da Oficina", $"ana@{sufixo}", null, null, true));
        (await LinhasNoBancoAsync(equipe)).Should().Equal(clientesAntes);

        // F21-46: nem e-mail, nem evento na outbox (de onde saem os avisos), nem convite ou acesso.
        (await OutboxAsync()).Should().Be(outboxAntes);
        foreach (var nome in new[] { "ana", "bia" })
            api.Emails.Para($"{nome}@{sufixo}").Should().BeEmpty();
        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.ConvitesPortal.CountAsync()).Should().Be(0);
        (await db.AcessosPortal.CountAsync()).Should().Be(0);
        (await db.Vinculos.CountAsync(v => v.ClienteId != null)).Should().Be(0);
        (await db.Set<Notificacao>().CountAsync()).Should().Be(0);
        await equipe.EsperarAsync(
            HttpStatusCode.Accepted, HttpMethod.Post, $"{Clientes}/{padaria}/contatos/{bia.Id}/acesso-portal", new { escopoPortal = "PROPRIAS" });
        api.Emails.Para($"bia@{sufixo}").Should().ContainSingle("o convite continua à parte (RF-CLI-03)");

        async Task<int> OutboxAsync()
        {
            await using var daEquipe = api.DaEquipe(equipe.TenantId);
            return await daEquipe.Set<MensagemOutbox>().CountAsync(m => m.TenantId == equipe.TenantId);
        }
    }

    [Fact] // F21-39: o importado é igual, coluna a coluna, ao criado por POST /clientes/{id}/contatos
    public async Task ConfirmarContatos_MesmosDadosDoCadastroUmAUm_MesmasColunasNoBanco()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await CadastrarAsync(equipe, new { nome = "Padaria" });
        await ImportarContatosAsync(equipe, Encoding.UTF8.GetBytes(
            "Cliente;Nome do contato;E-mail;Telefone;Cargo\r\nPadaria;  Ana  Souza ; Ana@X.com ; (11) 9 ; Dona \r\nPadaria;Bia;bia@x.com;  ;\r\n"));
        var importados = await NoBancoAsync();

        await using (var db = api.DaEquipe(equipe.TenantId))
            await db.Database.ExecuteSqlAsync($"DELETE FROM contatos WHERE cliente_id = {padaria}");
        foreach (var corpo in new[]
        {
            new { nome = "  Ana  Souza ", email = " Ana@X.com ", telefone = " (11) 9 ", cargo = " Dona " },
            new { nome = "Bia", email = "bia@x.com", telefone = "  ", cargo = "" },
        })
        {
            await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, $"{Clientes}/{padaria}/contatos", corpo);
        }

        importados.Should().HaveCount(2).And.Equal(await NoBancoAsync());

        async Task<List<string>> NoBancoAsync()
        {
            await using var db = api.DaEquipe(equipe.TenantId);
            return await db.Database
                .SqlQuery<string>($"SELECT (to_jsonb(c) - 'id')::text AS \"Value\" FROM contatos c WHERE cliente_id = {padaria} ORDER BY c.email")
                .ToListAsync();
        }
    }

    [Fact] // F21-41, F21-57, e a parte do F21-70 em que outra falha do banco continua 500
    public async Task ConfirmarContatos_FalhaNoMeioDaGravacao_NadaGravadoNemNoLogEDaParaTentarDeNovo()
    {
        var equipe = await Equipe.CriarAsync(api);
        await CadastrarAsync(equipe, new { nome = "Padaria" });
        var logs = new LogsCapturados(LogLevel.Debug);
        await using var app = await ApiComAsync(
            db =>
            {
                var ultimo = db.ChangeTracker.Entries<Contato>().Where(e => e.State == EntityState.Added).MaxBy(e => e.Entity.Id)!;
                ultimo.Property(c => c.Nome).CurrentValue = "valor-secreto" + new string('x', 300);
                return Task.CompletedTask;
            },
            logs);
        logs.Formatador = app.Services.GetServices<ConsoleFormatter>().OfType<FormatadorLogJson>().Single();
        using var http = app.GetTestClient();
        var arquivo = Contatos([.. Enumerable.Range(1, 200).Select(i => $";Padaria;valor-secreto {i};secreto{i}@x.com")]);

        var (status, erro) = await ConfirmarContatosAsync(http, equipe.Dono, arquivo);

        status.Should().Be(HttpStatusCode.InternalServerError);
        erro.GetProperty("type").GetString().Should().Be(BaseTipos + "erro-interno");
        erro.GetRawText().Should().NotContain("secret");
        logs.Linhas.Select(l => l.GetRawText()).Should()
            .Contain(l => l.Contains("22001", StringComparison.Ordinal), "a falha é do banco, no meio da gravação")
            .And.NotContain(l => l.Contains("secret", StringComparison.OrdinalIgnoreCase));
        (await ContatosDaAsync(equipe)).Should().BeEmpty();
        (await TrilhasDaImportacaoAsync(equipe)).Should().Be(0);

        Contagem(await ImportarContatosAsync(equipe, arquivo)).Should().Equal(200, 0, 0);
        (await ContatosDaAsync(equipe)).Should().HaveCount(200);
    }

    [Fact] // F21-42
    public async Task ConfirmarContatos_MudouDepoisDaPrevia_CadaLinhaConferidaDeNovo()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await CadastrarAsync(equipe, new { nome = "Padaria" });
        var bar = await CadastrarAsync(equipe, new { nome = "Bar" });
        var arquivo = Contatos(";Padaria;Ana;ana@x.com", ";Bar;Bia;bia@x.com", ";Padaria;Caio;caio@x.com");
        (await PreviaDeContatosAsync(equipe, arquivo)).GetProperty("novas").GetInt32().Should().Be(3);
        await ContatoAsync(equipe, padaria, "ana@x.com");
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"{Clientes}/{bar}");

        var resultado = await ImportarContatosAsync(equipe, arquivo);

        Contagem(resultado).Should().Equal(1, 1, 1);
        Linhas(resultado).Should().Equal((2, "Ana", "JA_EXISTE"), (3, "Bia", "COM_ERRO"), (4, "Caio", "GRAVADA"));
        UnicoErro(LinhaDe(resultado, "Bia")).Should().Be(("Cliente", "O cliente está inativo. Reative o cliente antes de importar os contatos dele."));
        (await ContatosDaAsync(equipe)).Select(c => c.Email).Should().Equal("ana@x.com", "caio@x.com");
    }

    [Fact] // F21-43: as duas importações, o mesmo arquivo junto e de novo
    public async Task Confirmar_ClientesEContatosJuntosEDeNovo_NadaDuplicado()
    {
        var equipe = await Equipe.CriarAsync(api);
        await ImportarAsync(equipe, "Nome\r\nPadaria\r\nOficina");
        var clientes = Encoding.UTF8.GetBytes("Nome\r\nPadaria\r\nMercado\r\nBar\r\n");
        var contatos = Contatos([.. Enumerable.Range(1, 100).Select(i => $";{(i % 2 == 0 ? "Padaria" : "Oficina")};Contato {i};c{i}@x.com")]);

        var deClientes = Enumerable.Range(0, 2).Select(_ => ImportarAsync(equipe, clientes)).ToList();
        var deContatos = Enumerable.Range(0, 4).Select(_ => ImportarContatosAsync(equipe, contatos)).ToList();
        await Task.WhenAll(deClientes.Concat(deContatos));

        deClientes.Select(r => string.Join(',', Contagem(r.Result))).Should().BeEquivalentTo("2,1,0", "0,3,0");
        deContatos.Select(r => string.Join(',', Contagem(r.Result))).Should().BeEquivalentTo("100,0,0", "0,100,0", "0,100,0", "0,100,0");
        Contagem(await ImportarContatosAsync(equipe, contatos)).Should().Equal(0, 100, 0);
        (await ClientesDaAsync(equipe)).Select(c => c.Nome).Should().Equal("Bar", "Mercado", "Oficina", "Padaria");
        (await ContatosDaAsync(equipe)).Should().HaveCount(100);
        (await TrilhasDaImportacaoAsync(equipe)).Should().Be(3, "só as que gravaram vão à trilha");
    }

    [Fact] // F21-44, F21-45, F21-54, F21-55
    public async Task ConfirmarContatos_LinhasRecusadas_CsvDoModeloQueSeReenviaCorrigido()
    {
        var equipe = await Equipe.CriarAsync(api);
        await CadastrarAsync(equipe, new { nome = "=Açougue" });
        const string arquivo = "Cargo,E-mail,Cliente,Nome do contato,Telefone\r\n=Dona,ana,=Açougue,'@Ana,+55 11\r\n'-Sócia,bia@x.com,'=Açougue,'=Bia,\r\n";

        var resultado = await ImportarContatosAsync(equipe, Windows1252.GetBytes(arquivo));

        Contagem(resultado).Should().Equal(1, 0, 1);
        var texto = Encoding.UTF8.GetString(Recusadas(resultado));
        texto.Should().Be(
            "\uFEFFDocumento do cliente;Cliente;Nome do contato;E-mail;Telefone;Cargo;Linha;Erros\r\n"
            + ";'=Açougue;'@Ana;ana;'+55 11;'=Dona;2;E-mail: E-mail inválido.\r\n");
        Contagem(await ImportarContatosAsync(equipe, Recusadas(resultado))).Should().Equal(0, 0, 1);

        var corrigido = await ImportarContatosAsync(
            equipe, Encoding.UTF8.GetBytes(texto.Replace(";ana;", ";ana@x.com;", StringComparison.Ordinal)));

        Contagem(corrigido).Should().Equal(1, 0, 0);
        corrigido.GetProperty("arquivoRecusadas").ValueKind.Should().Be(JsonValueKind.Null);
        (await ContatosDaAsync(equipe)).Select(c => (c.Nome, c.Email, c.Telefone, c.Cargo)).Should().Equal(
            ("@Ana", "ana@x.com", "+55 11", "=Dona"), ("=Bia", "bia@x.com", null, "-Sócia"));
    }

    [Theory] // F21-52
    [InlineData("VENCIDA")]
    [InlineData("CANCELADA")]
    public async Task ConfirmarContatos_EmpresaSoLeitura_422DepoisDaPermissaoEDoArquivo(string situacao)
    {
        var equipe = await Equipe.CriarAsync(api);
        var leitor = await equipe.ComPapelAsync("Leitor");
        await ContatoAsync(equipe, await CadastrarAsync(equipe, new { nome = "Padaria" }), "ana@x.com");
        await MudarSituacaoAsync(equipe, situacao);
        using var http = api.NovoHttp();

        foreach (var email in new[] { "bia@x.com", "ana@x.com" })
        {
            var (status, erro) = await ConfirmarContatosAsync(http, equipe.Dono, Contatos($";Padaria;X;{email}"));
            status.Should().Be(HttpStatusCode.UnprocessableEntity, "também sem linha nova");
            erro.GetProperty("type").GetString().Should().Be(BaseTipos + "empresa-somente-leitura");
        }

        (await ConfirmarContatosAsync(http, leitor, Contatos(";Padaria;X;bia@x.com"))).Status.Should().Be(HttpStatusCode.Forbidden);
        (await ConfirmarContatosAsync(http, equipe.Dono, "Nome\r\nA"u8.ToArray())).Status.Should().Be(HttpStatusCode.BadRequest);
        (await ContatosDaAsync(equipe)).Should().ContainSingle();
    }

    [Fact] // F21-53, F21-57
    public async Task ConfirmarContatos_ComESemLinhaNova_UmRegistroNaTrilhaENadaDoArquivoNoLog()
    {
        var equipe = await Equipe.CriarAsync(api);
        await CadastrarAsync(equipe, new { nome = "Padaria" });
        var logs = new LogsCapturados(LogLevel.Debug);
        await using var app = await api.NovaApiAsync(
            new Dictionary<string, string?> { ["Logs:Formato"] = "json" }, servicos: s => s.AddSingleton<ILoggerProvider>(logs));
        logs.Formatador = app.Services.GetServices<ConsoleFormatter>().OfType<FormatadorLogJson>().Single();
        using var http = app.GetTestClient();
        var arquivo = Contatos(";Padaria;Secreta;secreta@x.com", ";Padaria;Secreto;secreto@x.com", ";Secreto;Secreto;secreto");
        Contagem((await ConfirmarContatosAsync(http, equipe.Dono, arquivo)).Corpo).Should().Equal(2, 0, 1);
        Contagem((await ConfirmarContatosAsync(http, equipe.Dono, arquivo)).Corpo).Should().Equal(0, 2, 1);

        var trilha = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auditoria?acao=cliente.importacao");

        var registro = trilha.GetProperty("itens").EnumerateArray().Should().ContainSingle().Subject;
        registro.GetProperty("frase").GetString().Should().Be("importou 2 contatos (1 linha recusada)");
        registro.GetProperty("alvoTipo").GetString().Should().Be("importacao");
        registro.GetProperty("alvoId").ValueKind.Should().Be(JsonValueKind.Null);
        var dados = registro.GetProperty("dados");
        dados.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo("tipo", "gravadas", "puladas", "recusadas");
        dados.GetProperty("tipo").GetString().Should().Be("CONTATOS");
        Contagem(dados).Should().Equal(2, 0, 1);
        logs.Linhas.Should().NotBeEmpty();
        logs.Linhas.Select(l => l.GetRawText()).Should().NotContain(l => l.Contains("secret", StringComparison.OrdinalIgnoreCase));
    }

    [Fact] // F21-71
    public async Task ConfirmarContatos_ArquivoQueAPreviaRecusa_MesmaRespostaENadaGravado()
    {
        var equipe = await Equipe.CriarAsync(api);
        await CadastrarAsync(equipe, new { nome = "Padaria" });
        var bom = Contatos(";Padaria;Ana;ana@x.com");
        byte[][] arquivos =
        [
            "Cliente;E-mail\r\nPadaria;ana@x.com"u8.ToArray(),
            "Nome do contato;E-mail\r\nAna;ana@x.com"u8.ToArray(),
            "Cliente;Nome do contato;E-mail;Cliente\r\nPadaria;Ana;ana@x.com;Padaria"u8.ToArray(),
            "Nome;Documento;E-mail\r\nPadaria;;a@b.com"u8.ToArray(),
            [],
            Contatos(),
            [0x50, 0x4B, 0x03, 0x04, .. bom],
            Contatos([.. Enumerable.Range(1, 1001).Select(i => $";Padaria;Ana;ana{i}@x.com")]),
            new byte[(2 * 1024 * 1024) + 1],
            Contatos(";Padaria;Ana;ana@x.com", ";Padaria;\"Bia;bia@x.com"),
        ];
        var envios = arquivos.Select(a => (Func<HttpContent?>)(() => Formulario(a)))
            .Append(() => null)
            .Append(() => JsonContent.Create(new { arquivo = "x" }))
            .Append(() => Formulario(bom, campo: "anexos"))
            .Append(() => new MultipartFormDataContent
            {
                { new ByteArrayContent(bom), "arquivo", "a.csv" }, { new ByteArrayContent(bom), "arquivo", "b.csv" },
            });

        foreach (var envio in envios)
        {
            using var paraPrevia = envio();
            using var paraConfirmar = envio();
            var (statusDaPrevia, daPrevia) = await PreverAsync(equipe.Dono, paraPrevia, PreviaDeContatos);
            var (status, corpo) = await PreverAsync(equipe.Dono, paraConfirmar, ConfirmacaoDeContatos);

            ((int)status).Should().BeOneOf(400, 413);
            status.Should().Be(statusDaPrevia);
            foreach (var campo in new[] { "type", "title", "detail" })
                corpo.GetProperty(campo).GetString().Should().Be(daPrevia.GetProperty(campo).GetString());
            corpo.TryGetProperty("errors", out var erros).Should().Be(daPrevia.TryGetProperty("errors", out var errosDaPrevia));
            if (erros.ValueKind != JsonValueKind.Undefined)
                erros.GetRawText().Should().Be(errosDaPrevia.GetRawText());
        }

        (await ContatosDaAsync(equipe)).Should().BeEmpty();
    }

    [Theory] // F21-47, F21-48: as seis rotas, com arquivo bom, acima do limite e sem arquivo
    [InlineData("leitor")]
    [InlineData("conta")]
    [InlineData("link")]
    public async Task TodasAsRotas_SemPermissaoOuDoPortal_403AntesDoArquivo(string quem)
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await CadastrarAsync(equipe, new { nome = "Padaria" });
        var token = quem switch
        {
            "leitor" => await equipe.ComPapelAsync("Leitor"),
            "conta" => (await ContatosDoPortal.CriarAsync(api, equipe, padaria)).Token,
            _ => await SessaoDeLinkAsync(equipe, padaria),
        };
        var antes = (await ContatosDaAsync(equipe)).Count;

        foreach (var modelo in Modelos)
        {
            using var resposta = await equipe.GetAsync(modelo, token);
            resposta.StatusCode.Should().Be(HttpStatusCode.Forbidden, modelo);
        }

        var deClientes = "Nome\r\nBar"u8.ToArray();
        var deContatos = Contatos(";Padaria;Ana;ana@x.com");
        foreach (var (rota, bom) in new[]
        {
            (Previa, deClientes), (Confirmacao, deClientes), (PreviaDeContatos, deContatos), (ConfirmacaoDeContatos, deContatos),
        })
        {
            foreach (var arquivo in new[] { bom, new byte[(2 * 1024 * 1024) + 1] })
            {
                using var formulario = Formulario(arquivo);
                (await PreverAsync(token, formulario, rota)).Status.Should().Be(HttpStatusCode.Forbidden, rota);
            }

            (await PreverAsync(token, null, rota)).Status.Should().Be(HttpStatusCode.Forbidden, rota);
        }

        (await ClientesDaAsync(equipe)).Should().ContainSingle();
        (await ContatosDaAsync(equipe)).Should().HaveCount(antes);
        var membro = await equipe.ComPapelAsync("Membro");
        using var doMembro = Formulario(deContatos);
        (await PreverAsync(membro, doMembro, ConfirmacaoDeContatos)).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact] // F21-49, F21-50
    public async Task ConfirmarContatos_ClienteEContatoIguaisEmOutraEmpresa_GravaNaPropriaSemMudarAOutra()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        var padaria = await CadastrarAsync(equipe, new { nome = "Padaria", documento = "11222333000181" });
        await ContatoAsync(outra, await CadastrarAsync(outra, new { nome = "Padaria da Outra", documento = "11222333000181" }), "ana@x.com");
        await CadastrarAsync(outra, new { nome = "Só da Outra", documento = "52998224725" });
        var daOutraAntes = await ContatosDaAsync(outra);

        var resultado = await ImportarContatosAsync(
            equipe, "11222333000181;;Ana;ana@x.com", "52998224725;;Bia;bia@x.com", ";Padaria da Outra;Caio;caio@x.com");

        Contagem(resultado).Should().Equal(1, 0, 2);
        resultado.GetProperty("linhas").EnumerateArray().Skip(1).Select(l => UnicoErro(l).Mensagem).Should()
            .AllBe("Cliente não encontrado. Importe os clientes antes.");
        ClienteLigado(resultado.GetProperty("linhas")[0]).Should().Be("Padaria");
        (await ContatosDaAsync(equipe, padaria)).Select(c => c.Email).Should().Equal("ana@x.com");
        (await ContatosDaAsync(outra)).Should().BeEquivalentTo(daOutraAntes);
    }

    [Theory] // F21-70: a ficha grava o mesmo contato depois da leitura da importação e antes da gravação dela
    [InlineData("cadastra")]
    [InlineData("reativa")]
    [InlineData("troca o e-mail")]
    public async Task ConfirmarContatos_FichaGravaOMesmoContatoNoMeio_409SemGravarEDepoisJaExiste(string naFicha)
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await CadastrarAsync(equipe, new { nome = "Padaria" });
        await CadastrarAsync(equipe, new { nome = "Oficina" });
        var contato = naFicha == "cadastra"
            ? Guid.Empty
            : await ContatoAsync(equipe, padaria, naFicha == "reativa" ? "secreta@x.com" : "outra@x.com");
        if (naFicha == "reativa")
            await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"{Clientes}/{padaria}/contatos/{contato}");
        var logs = new LogsCapturados(LogLevel.Debug);
        await using var app = await ApiComAsync(
            async _ =>
            {
                var rota = $"{Clientes}/{padaria}/contatos";
                using var resposta = naFicha switch
                {
                    "cadastra" => await equipe.EnviarAsync(HttpMethod.Post, rota, new { nome = "Ana", email = "secreta@x.com" }),
                    "reativa" => await equipe.EnviarAsync(HttpMethod.Post, $"{rota}/{contato}/reativacao"),
                    _ => await equipe.EnviarAsync(HttpMethod.Patch, $"{rota}/{contato}", new { nome = "Ana", email = "secreta@x.com" }),
                };
                resposta.IsSuccessStatusCode.Should().BeTrue("a ficha não espera a importação");
            },
            logs);
        logs.Formatador = app.Services.GetServices<ConsoleFormatter>().OfType<FormatadorLogJson>().Single();
        using var http = app.GetTestClient();
        var arquivo = Contatos(";Oficina;Bia;bia@x.com", ";Padaria;Ana Secreta;secreta@x.com", ";Oficina;Caio;caio@x.com");

        var (status, erro) = await ConfirmarContatosAsync(http, equipe.Dono, arquivo);

        status.Should().Be(HttpStatusCode.Conflict, "corpo: {0}", erro);
        erro.GetProperty("type").GetString().Should().Be(BaseTipos + "conflito-versao");
        erro.GetProperty("detail").GetString().Should().Be(DadosMudaram);
        erro.GetRawText().Should().NotContain("secret");
        logs.Linhas.Select(l => l.GetRawText()).Should().NotContain(l => l.Contains("secret", StringComparison.OrdinalIgnoreCase));
        (await ContatosDaAsync(equipe)).Should().ContainSingle().Which.Nome.Should().Be("Ana");
        (await TrilhasDaImportacaoAsync(equipe)).Should().Be(0);

        var deNovo = await ImportarContatosAsync(equipe, arquivo);
        Linhas(deNovo).Select(l => l.Item3).Should().Equal("GRAVADA", "JA_EXISTE", "GRAVADA");
    }

    [Theory] // F21-70: a corrida de verdade, com a outra transação ainda aberta quando a importação insere
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConfirmarContatos_OutraTransacaoAbertaComOMesmoContato_EsperaE409SoSeElaGravou(bool gravou)
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await CadastrarAsync(equipe, new { nome = "Padaria" });
        await using var outra = api.DaEquipe(equipe.TenantId);
        await using var app = await ApiComAsync(async _ =>
        {
            await outra.Database.BeginTransactionAsync();
            (await outra.Clientes.SingleAsync(c => c.Id == padaria)).AdicionarContato("Ana", "ana@x.com", null, null);
            await outra.SaveChangesAsync();
        });
        using var http = app.GetTestClient();
        var pid = 0;

        var importacao = ConfirmarContatosAsync(http, equipe.Dono, Contatos(";Padaria;Importada;ana@x.com", ";Padaria;Bia;bia@x.com"));
        await using (var olheiro = api.DaEquipe(equipe.TenantId))
        {
            for (var i = 0; i < 200 && pid == 0; i++)
            {
                importacao.IsCompleted.Should().BeFalse("o índice faz a importação esperar a outra transação");
                pid = await olheiro.Database.SqlQuery<int>(
                    $"SELECT coalesce(max(pid), 0) AS \"Value\" FROM pg_stat_activity WHERE wait_event = 'transactionid' AND query LIKE '%INSERT INTO contatos%'")
                    .SingleAsync();
                await Task.Delay(50);
            }
        }

        pid.Should().NotBe(0, "a importação chegou ao índice");
        if (gravou)
            await outra.Database.CommitTransactionAsync();
        else
            await outra.Database.RollbackTransactionAsync();
        var (status, _) = await importacao;

        status.Should().Be(gravou ? HttpStatusCode.Conflict : HttpStatusCode.OK);
        (await ContatosDaAsync(equipe)).Select(c => c.Nome).Should().Equal(gravou ? ["Ana"] : ["Importada", "Bia"]);
    }

    [Theory] // design §1.4: a importação não altera a linha do cliente, então a ficha não perde nem conflita
    [InlineData("edita")]
    [InlineData("inativa")]
    public async Task ConfirmarContatos_FichaMudaOClienteNoMeio_AsDuasGravam(string naFicha)
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await CadastrarAsync(equipe, new { nome = "Padaria" });
        await using var app = await ApiComAsync(async _ =>
        {
            using var resposta = naFicha == "edita"
                ? await equipe.EnviarAsync(HttpMethod.Patch, $"{Clientes}/{padaria}", new { nome = "Padaria Nova", telefone = "9" })
                : await equipe.EnviarAsync(HttpMethod.Delete, $"{Clientes}/{padaria}");
            resposta.IsSuccessStatusCode.Should().BeTrue();
        });
        using var http = app.GetTestClient();

        var (status, corpo) = await ConfirmarContatosAsync(http, equipe.Dono, Contatos(";Padaria;Ana;ana@x.com"));

        status.Should().Be(HttpStatusCode.OK, "corpo: {0}", corpo);
        var cliente = (await ClientesDaAsync(equipe)).Should().ContainSingle().Subject;
        (cliente.Nome, cliente.Telefone, cliente.Ativo).Should().Be(naFicha == "edita" ? ("Padaria Nova", "9", true) : ("Padaria", null, false));
        cliente.Contatos.Should().ContainSingle().Which.Email.Should().Be("ana@x.com");
    }

    [Fact] // a ficha aberta antes da importação salva depois dela, com o If-Match que tinha
    public async Task ConfirmarContatos_FichaAbertaAntes_SalvaDepoisComAMesmaVersao()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await CadastrarAsync(equipe, new { nome = "Padaria" });
        var versao = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Clientes}/{padaria}")).GetProperty("versao").GetString();
        await ImportarContatosAsync(equipe, ";Padaria;Ana;ana@x.com");

        using var resposta = await equipe.EnviarAsync(HttpMethod.Patch, $"{Clientes}/{padaria}", new { nome = "Padaria Nova" }, ifMatch: versao);

        resposta.IsSuccessStatusCode.Should().BeTrue();
        (await ContatosDaAsync(equipe, padaria)).Should().ContainSingle();
    }

    [Fact] // design D6: nenhuma consulta por linha, também com mil clientes citados
    public async Task ConfirmarContatos_UmaOuMilLinhas_MesmasLeituras()
    {
        var equipe = await Equipe.CriarAsync(api);
        await ImportarAsync(equipe, "Nome\r\n" + string.Concat(Enumerable.Range(1, 1000).Select(i => $"Cliente {i}\r\n")));
        var comandos = new ComandosDaPrevia();
        await using var app = await api.NovaApiAsync(
            new Dictionary<string, string?>(),
            servicos: s => s.ConfigureDbContext<AcorduDbContext>((_, opcoes) => opcoes.AddInterceptors(comandos)));
        using var http = app.GetTestClient();

        async Task<List<string>> ContarAsync(int linhas)
        {
            comandos.Lidos.Clear();
            var arquivo = Contatos([.. Enumerable.Range(1, linhas).Select(i => $";Cliente {i};Ana;ana{linhas}@x.com")]);
            Contagem((await ConfirmarContatosAsync(http, equipe.Dono, arquivo)).Corpo).Should().Equal(linhas, 0, 0);
            return [.. comandos.Lidos.Where(c => !c.Contains("INSERT", StringComparison.Ordinal))];
        }

        var uma = await ContarAsync(1);
        var mil = await ContarAsync(1000);

        uma.Should().ContainSingle(c => c.Contains("JOIN contatos", StringComparison.Ordinal));
        mil.Should().BeEquivalentTo(uma);
    }

    /// <summary>Roda uma vez, quando a importação já conferiu tudo e vai gravar os contatos.</summary>
    private sealed class AoGravarContatos(Func<DbContext, Task> acao) : SaveChangesInterceptor
    {
        private bool _rodou;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (!_rodou && eventData.Context!.ChangeTracker.Entries<Contato>().Any(e => e.State == EntityState.Added))
            {
                _rodou = true;
                await acao(eventData.Context);
            }

            return result;
        }
    }
}
