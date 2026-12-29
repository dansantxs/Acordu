using System.Net;
using System.Text;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Api.Operacao;
using Acordu.Application.Common.Csv;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;

namespace Acordu.Api.FunctionalTests;

/// <summary>Testes de aceite do testador para a confirmação da importação de clientes (F21c).</summary>
public sealed partial class ImportacaoClientesTests
{
    /// <summary>Cada cliente como o banco o guarda, todas as colunas menos o Id, para comparar campo a campo.</summary>
    private async Task<List<string>> LinhasNoBancoAsync(Equipe equipe)
    {
        await using var db = api.DaEquipe(equipe.TenantId);
        return await db.Database
            .SqlQuery<string>($"SELECT (to_jsonb(c) - 'id')::text AS \"Value\" FROM clientes c WHERE tenant_id = {equipe.TenantId} ORDER BY c.nome, c.id")
            .ToListAsync();
    }

    private static string Campo(string valor) =>
        valor.IndexOfAny([';', '"', '\r', '\n', ',']) >= 0 ? $"\"{valor.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : valor;

    private static List<IReadOnlyList<string>> Registros(byte[] arquivo)
    {
        var leitor = new LeitorCsv(Encoding.UTF8.GetString(arquivo).TrimStart('\uFEFF'), ';');
        var registros = new List<IReadOnlyList<string>>();
        while (leitor.Ler() is { } registro)
            registros.Add(registro.Campos);
        return registros;
    }

    [Fact] // F21-38, F21-26: o importado é igual, campo a campo no banco, ao criado por POST /clientes com os mesmos dados
    public async Task Confirmar_MesmosDadosDoCadastroUmAUm_MesmasColunasNoBanco()
    {
        var equipe = await Equipe.CriarAsync(api);
        var dono = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu")).GetProperty("usuarioId").GetGuid();
        await RenomearAsync(equipe, equipe.Dono, "Ana Souza");
        string[] colunas =
        [
            "Nome", "Razão social", "Documento", "Inscrição estadual", "E-mail", "Telefone", "CEP", "Logradouro", "Número",
            "Complemento", "Bairro", "Cidade", "UF", "Observações", "Responsável", "Etiquetas",
        ];
        string[][] clientes =
        [
            [
                "  Alfa  e  Filhos ", "  Alfa Ltda  ", " 11.222.333/0001-81 ", " 123.456-7 ", " Contato@Alfa.COM ", " (11) 9  ", " 01001-000 ",
                " Rua  A ", " s/n ", " sala 2 ", " Centro ", " São  Paulo ", " sp ", "  duas\nlinhas  ", " ana  SOUZA ",
                " a  b , A B,c,,  ,C ",
            ],
            ["Beta", "", "", "", "", "", "", "", "", "", "", "", "", "", "", ""],
            ["Gama", "   ", "  ", " ", "  ", "  ", " ", " ", "  ", " ", " ", " ", " ", "   ", "  ", " , ,"],
            ["Delta", "", "529.982.247-25", "Isento", "", "", "20040002", "Rua B", "   ", "", "", "Rio", "RJ", "", "", "Única"],
        ];
        var arquivo = string.Join("\r\n", clientes.Prepend(colunas).Select(l => string.Join(';', l.Select(Campo))));

        Contagem(await ImportarAsync(equipe, arquivo)).Should().Equal(4, 0, 0);
        var importados = await LinhasNoBancoAsync(equipe);

        await using (var db = api.DaEquipe(equipe.TenantId))
            await db.Database.ExecuteSqlAsync($"DELETE FROM clientes WHERE tenant_id = {equipe.TenantId}");
        foreach (var l in clientes)
        {
            var temEndereco = l[6..13].Any(v => !string.IsNullOrWhiteSpace(v));
            await CadastrarAsync(equipe, new
            {
                nome = l[0],
                razaoSocial = l[1],
                documento = l[2],
                inscricaoEstadual = l[3],
                email = l[4],
                telefone = l[5],
                endereco = temEndereco
                    ? new { cep = l[6], logradouro = l[7], numero = l[8], complemento = l[9], bairro = l[10], cidade = l[11], uf = l[12] }
                    : null,
                observacoes = l[13],
                responsavelId = string.IsNullOrWhiteSpace(l[14]) ? (Guid?)null : dono,
                etiquetas = l[15].Split(','),
            });
        }

        var cadastrados = await LinhasNoBancoAsync(equipe);
        importados.Should().HaveCount(4).And.Equal(cadastrados);
        importados[0].Should().Contain("\"ativo\": true").And.Contain("\"exemplo\": false").And.Contain(dono.ToString());
    }

    [Fact] // F21-44, F21-45, F21-54, F21-55: ida e volta a partir de um arquivo em Windows-1252 com vírgula
    public async Task Confirmar_RecusadasDeArquivoWindows1252ComVirgula_IdaEVoltaSemPerderValor()
    {
        var equipe = await Equipe.CriarAsync(api);
        // Na ordem do modelo; a UF inválida recusa a linha.
        string[] valores =
        [
            "=Nome \"aspas\"", "+Razão; ponto", "", "", "", "-55 11", "01001-000", "@Rua, A", "'=10", "\tfundos", "Sé",
            "São Paulo", "XX", "linha um\r\nlinha dois; \"fim\"", "", "@vip,ação",
        ];
        var colunas = Encoding.UTF8.GetString((await ModeloAsync(equipe)).AsSpan(3)).TrimEnd('\r', '\n').Split(';');
        var invertidas = colunas.Reverse().Append("Ignorada").ToArray();
        var texto = string.Join(',', invertidas.Select(Campo)) + "\r\n"
            + string.Join(',', valores.Reverse().Append("sumir").Select(Campo)) + ",a mais,=outra\r\n";

        var resultado = await ImportarAsync(equipe, Windows1252.GetBytes(texto));

        Contagem(resultado).Should().Equal(0, 0, 1);
        var bytes = Recusadas(resultado);
        bytes.Should().StartWith(Encoding.UTF8.GetPreamble());
        var registros = Registros(bytes);
        registros.Should().HaveCount(2);
        registros[0].Should().Equal([.. colunas, "Linha", "Erros"]);
        // O LeitorCsv tira o apóstrofo da proteção; "'=10" foi enviado como o valor =10 protegido.
        string[] originais = [.. valores.Select(v => v == "'=10" ? "=10" : v)];
        registros[1].Take(16).Should().Equal(originais);
        registros[1][16].Should().Be("2");
        registros[1][17].Should().Contain("UF: UF inválida.");
        registros[1].Skip(18).Should().Equal("a mais", "=outra");
        var cru = Encoding.UTF8.GetString(bytes);
        cru.Should().Contain("'=Nome").And.Contain("'+Razão").And.Contain(";'-55 11;").And.Contain(";'@Rua, A;")
            .And.Contain(";'=10;").And.Contain(";'\tfundos;").And.Contain(";'@vip,ação;").And.Contain(";'=outra")
            .And.NotContain("sumir").And.NotContain("Ignorada").And.NotContain("''");

        var semCorrigir = await ImportarAsync(equipe, bytes);

        Contagem(semCorrigir).Should().Equal(0, 0, 1);
        Recusadas(semCorrigir).Should().Equal(bytes, "o arquivo não cresce a cada reenvio");

        // Corrige a UF e tira os campos a mais; as colunas "Linha" e "Erros" ficam.
        var corrigido = cru.Replace(";XX;", ";RJ;", StringComparison.Ordinal);
        corrigido = corrigido[..corrigido.LastIndexOf(";a mais;", StringComparison.Ordinal)] + "\r\n";
        Contagem(await ImportarAsync(equipe, corrigido)).Should().Equal(1, 0, 0);

        var cliente = (await ClientesDaAsync(equipe)).Should().ContainSingle().Subject;
        (cliente.Nome, cliente.RazaoSocial, cliente.Telefone, cliente.Observacoes)
            .Should().Be(("=Nome \"aspas\"", "+Razão; ponto", "-55 11", "linha um\r\nlinha dois; \"fim\""));
        (cliente.Endereco!.Logradouro, cliente.Endereco.Numero, cliente.Endereco.Complemento)
            .Should().Be(("@Rua, A", "=10", "fundos"));
        cliente.Etiquetas.Should().Equal("@vip", "ação");
    }

    private static async Task<byte[]> ModeloAsync(Equipe equipe)
    {
        using var resposta = await equipe.GetAsync(Modelos[0]);
        return await resposta.Content.ReadAsByteArrayAsync();
    }

    [Fact] // F21-38: gravadas + puladas + recusadas = linhas, sem contar as em branco
    public async Task Confirmar_ComLinhasEmBrancoECamposAMais_SomaIgualAsLinhas()
    {
        var equipe = await Equipe.CriarAsync(api);
        await CadastrarAsync(equipe, new { nome = "Oficina" });

        var resultado = await ImportarAsync(equipe, "Nome;UF\r\nPadaria;\r\n\r\nOficina;\r\n ; \r\nBar;XX\r\nPADARIA;\r\nMercado;;sobra\r\n\r\n");

        Contagem(resultado).Should().Equal(1, 1, 3);
        Linhas(resultado).Select(l => l.Item1).Should().Equal(2, 4, 6, 7, 8);
    }

    // A troca de papel só vale no próximo token (ADR 0020); já quem sai da equipe perde a sessão na requisição seguinte.
    [Fact] // F21-42: quem ia confirmar saiu da equipe depois da prévia
    public async Task Confirmar_QuemImportaRemovidoDepoisDaPrevia_401SemGravar()
    {
        var equipe = await Equipe.CriarAsync(api);
        var membro = await equipe.ComPapelAsync("Membro");
        using var formulario = Formulario("Nome\r\nPadaria"u8.ToArray());
        (await PreverAsync(membro, formulario)).Status.Should().Be(HttpStatusCode.OK);
        var usuario = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu", token: membro))
            .GetProperty("usuarioId").GetGuid();
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/usuarios/{usuario}");

        var (status, _) = await ConfirmarAsync(membro, "Nome\r\nPadaria"u8.ToArray());

        status.Should().Be(HttpStatusCode.Unauthorized);
        (await ClientesDaAsync(equipe)).Should().BeEmpty();
    }

    [Fact] // F21-47: sem sessão
    public async Task Confirmar_SemSessao_401SemGravar()
    {
        var equipe = await Equipe.CriarAsync(api);
        using var http = api.NovoHttp();
        using var formulario = Formulario("Nome\r\nPadaria"u8.ToArray());

        using var resposta = await http.PostAsync(new Uri(Confirmacao, UriKind.Relative), formulario);

        resposta.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ClientesDaAsync(equipe)).Should().BeEmpty();
    }

    private static readonly string[] DuasEtiquetas = ["a", "b"];

    /// <summary>Duas colunas sem título no fim de cada linha, como a planilha completa (nenhum valor tem quebra de linha).</summary>
    private static byte[] Completado(byte[] arquivo) => Encoding.UTF8.GetBytes(string.Concat(
        Encoding.UTF8.GetString(arquivo).Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Select(l => l + ";;\r\n")));

    [Fact] // F21-10, F21-27: o CSV exportado e o modelo, salvos pela planilha com colunas vazias, continuam aceitos
    public async Task Confirmar_ExportadoEModeloCompletadosPelaPlanilha_Aceitos()
    {
        var equipe = await Equipe.CriarAsync(api);
        await CadastrarAsync(equipe, new { nome = "Padaria; a \"boa\"", documento = "11222333000181", etiquetas = DuasEtiquetas });

        var exportado = await ImportarAsync(equipe, Completado(await ExportarAsync(equipe)));
        var modelo = Encoding.UTF8.GetString(await ModeloAsync(equipe)) + "Bar" + new string(';', 15) + "\r\n;\r\n";
        var doModelo = await ImportarAsync(equipe, Completado(Encoding.UTF8.GetBytes(modelo)));

        Contagem(exportado).Should().Equal(0, 1, 0);
        Contagem(doModelo).Should().Equal(1, 0, 0);
    }

    [Fact] // F21-57: o valor sem título só volta no CSV das recusadas, nunca no resto da resposta nem no log
    public async Task Confirmar_ValorSemTitulo_SoNoArquivoDasRecusadas()
    {
        var equipe = await Equipe.CriarAsync(api);
        var logs = new LogsCapturados(LogLevel.Debug);
        await using var app = await api.NovaApiAsync(
            new Dictionary<string, string?> { ["Logs:Formato"] = "json" }, servicos: s => s.AddSingleton<ILoggerProvider>(logs));
        logs.Formatador = app.Services.GetServices<ConsoleFormatter>().OfType<FormatadorLogJson>().Single();
        using var http = app.GetTestClient();
        using var formulario = Formulario("Nome;;\r\nPadaria;valor-secreto;\r\nBar;;\r\n"u8.ToArray());

        var (status, corpo) = await ConfirmarAsync(http, equipe.Dono, formulario);

        status.Should().Be(HttpStatusCode.OK);
        Contagem(corpo).Should().Equal(1, 0, 1);
        corpo.GetProperty("linhas").GetRawText().Should().NotContain("secret");
        Encoding.UTF8.GetString(Recusadas(corpo)).Should().Contain("valor-secreto");
        logs.Linhas.Should().NotBeEmpty();
        logs.Linhas.Select(l => l.GetRawText()).Should().NotContain(l => l.Contains("secret", StringComparison.OrdinalIgnoreCase));
    }

    [Theory] // F21-52: o modelo e a prévia são leitura
    [InlineData("VENCIDA")]
    [InlineData("CANCELADA")]
    public async Task ModeloEPrevia_EmpresaSoLeitura_Funcionam(string situacao)
    {
        var equipe = await Equipe.CriarAsync(api);
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            var desde = api.Relogio.Agora.ToUniversalTime();
            DateTimeOffset? cancelada = situacao == "CANCELADA" ? desde : null;
            await db.Database.ExecuteSqlAsync(
                $"UPDATE tenants SET situacao = {situacao}, somente_leitura_desde = {desde}, cancelada_em = {cancelada} WHERE id = {equipe.TenantId}");
        }

        using var modelo = await equipe.GetAsync(Modelos[0]);
        var previa = await PreviaAsync(equipe, "Nome\r\nPadaria");

        modelo.StatusCode.Should().Be(HttpStatusCode.OK);
        previa.GetProperty("novas").GetInt32().Should().Be(1);
    }

    [Fact] // F21-53: a trilha é da empresa que importou
    public async Task Confirmar_TrilhaDeOutraEmpresa_NaoAparece()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        await ImportarAsync(equipe, "Nome\r\nPadaria");

        var daOutra = await outra.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auditoria?acao=cliente.importacao");

        daOutra.GetProperty("itens").GetArrayLength().Should().Be(0);
        (await TrilhasDaImportacaoAsync(equipe)).Should().Be(1);
    }
}
