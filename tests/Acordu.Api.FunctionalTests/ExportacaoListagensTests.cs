using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Application.Empresas;
using Acordu.Domain.Acesso;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Exportação CSV das listagens (F19e; contrato §4.1, §5 e §7; design do F19, D4 e §1.2): <c>GET /solicitacoes.csv</c>,
/// <c>/clientes.csv</c> e <c>/contratos.csv</c>, com os filtros, a ordem, a permissão e os erros da lista, e o
/// <c>coluna</c> repetido. O relógio dos testes é compartilhado (outros testes o avançam): datas e instantes esperados vêm dele ou da lista, no fuso da empresa (São Paulo).
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class ExportacaoListagensTests(ApiFixture api)
{
    private static readonly string[] Formula = ["@Varejo"];

    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    /// <summary>As listagens com exportação neste PR: rota, nome do arquivo, permissão e o cabeçalho com todas as colunas.</summary>
    public static TheoryData<string, string, string, string> Listagens => new()
    {
        {
            "/api/v1/solicitacoes", "solicitacoes", Permissoes.SolicitacaoVer,
            "#;Solicitação;Cliente;Origem;Status;Prioridade;Responsável;Prazo;Situação do prazo;Aberta"
        },
        { "/api/v1/clientes", "clientes", Permissoes.ClienteVer, "Nome;Razão social;Inativo;Exemplo;Documento;Responsável;Etiquetas" },
        {
            "/api/v1/contratos", "contratos", Permissoes.ContratoVer,
            "Cliente;Tipo;Início da vigência;Fim da vigência;Horas (min);Horas (hh:mm);Horas por mês;Situação"
        },
    };

    public static TheoryData<string> Rotas => new() { "/api/v1/solicitacoes", "/api/v1/clientes", "/api/v1/contratos" };

    /// <summary>Uma linha em cada listagem: cliente com contrato (SLA) e uma solicitação nele.</summary>
    private static async Task SemearAsync(Equipe equipe, string nome = "Padaria Bom Grão")
    {
        var cliente = await ClienteAsync(equipe, nome);
        var contrato = await ContratoAsync(equipe, cliente);
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/solicitacoes", new
        {
            clienteId = cliente, contratoId = contrato, titulo = "Ajustar banner da campanha", prioridade = "ALTA",
        });
    }

    private static async Task<Arquivo> BaixarAsync(HttpClient http, string rota, string token)
    {
        using var pedido = new HttpRequestMessage(HttpMethod.Get, new Uri(rota, UriKind.Relative));
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var resposta = await http.SendAsync(pedido);
        var bytes = await resposta.Content.ReadAsByteArrayAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, "corpo: {0}", Encoding.UTF8.GetString(bytes));
        return new Arquivo(resposta.Content.Headers.ContentType, resposta.Content.Headers.ContentDisposition, resposta.Headers.CacheControl, bytes);
    }

    private async Task<Arquivo> BaixarAsync(Equipe equipe, string rota, string? token = null)
    {
        using var http = api.NovoHttp();
        return await BaixarAsync(http, rota, token ?? equipe.Dono);
    }

    /// <summary>Linhas do arquivo, sem o BOM e sem a quebra final (só para arquivos sem quebra de linha dentro de campo).</summary>
    private static string[][] Celulas(Arquivo arquivo) => [.. arquivo.Texto.Split("\r\n")[..^1].Select(l => l.Split(';'))];

    private static async Task<string> PapelSoComAsync(Equipe equipe, string nome, params string[] permissoes)
    {
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/papeis", new { nome, permissoes });
        return await equipe.ComPapelAsync(nome);
    }

    /// <summary>Recusa sem arquivo: Problem Details, sem <c>Content-Disposition</c>.</summary>
    private static async Task<JsonElement> RecusaAsync(HttpResponseMessage resposta, HttpStatusCode status)
    {
        var corpo = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(status, "corpo: {0}", corpo);
        resposta.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        resposta.Content.Headers.ContentDisposition.Should().BeNull();
        return JsonDocument.Parse(corpo).RootElement.Clone();
    }

    [Theory] // F19-29: UTF-8 com BOM, ";", \r\n, cabeçalho em português, como o CSV do relatório de horas; nome e cabeçalhos
    [MemberData(nameof(Listagens))]
    public async Task Exportar_CadaListagem_Utf8ComBomPontoEVirgulaENomeComAData(string rota, string listagem, string _, string cabecalho)
    {
        var equipe = await Equipe.CriarAsync(api);
        await SemearAsync(equipe, "Açougue São João & Conceição");

        var arquivo = await BaixarAsync(equipe, rota + ".csv");

        arquivo.Bytes.Take(3).Should().Equal(0xEF, 0xBB, 0xBF);
        arquivo.Tipo!.MediaType.Should().Be("text/csv");
        arquivo.Tipo.CharSet.Should().Be("utf-8");
        arquivo.Disposicao!.DispositionType.Should().Be("attachment");
        var hoje = TimeZoneInfo.ConvertTime(api.Relogio.Agora, SaoPaulo);
        arquivo.Disposicao.FileName!.Trim('"').Should().Be(
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{listagem}-{hoje:yyyy-MM-dd}.csv"));
        arquivo.Cache!.NoStore.Should().BeTrue();
        arquivo.Texto.Should().StartWith(cabecalho + "\r\n").And.EndWith("\r\n").And.Contain("Açougue São João & Conceição");
        Celulas(arquivo).Should().HaveCount(2).And.AllSatisfy(c => c.Should().HaveCount(cabecalho.Split(';').Length));
        arquivo.Texto.Should().NotContain(OpcoesFornecedor.NomePadrao, "o conteúdo não traz o nome do fornecedor (ADR 0017)");
        arquivo.Disposicao.ToString().Should().NotContain(OpcoesFornecedor.NomePadrao);
    }

    [Fact] // F19-30: fórmula neutralizada; ";", aspas e quebra de linha citados, sem deslocar as colunas seguintes
    public async Task Exportar_TextosComFormulaSeparadorAspasEQuebra_NeutralizadosECitados()
    {
        var equipe = await Equipe.CriarAsync(api);
        var eu = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu")).GetProperty("usuarioId").GetGuid();
        var formula = Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", new
        {
            nome = "=SOMA(1+1)", razaoSocial = "Silva; \"Souza\" Ltda", etiquetas = Formula, responsavelId = eu,
        }));
        var quebra = await ClienteAsync(equipe, "Loja Lua");
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/contratos", new
        {
            clienteId = formula, tipo = "AVULSO", inicio = "2026-09-01", sla = Sla(),
        });
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/solicitacoes", new
        {
            clienteId = formula, titulo = "+Banner; \"urgente\"", prioridade = "MEDIA", responsavelId = eu,
        });
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            // Quebra de linha no nome e a pessoa com "-" não passam pelas telas; vão direto no banco.
            await db.Database.ExecuteSqlAsync($"UPDATE clientes SET nome = {"Loja\nLua"} WHERE id = {quebra}");
            await db.Database.ExecuteSqlAsync($"UPDATE usuarios SET nome = {"-Ana"} WHERE id = {eu}");
        }

        var fila = (await BaixarAsync(equipe, "/api/v1/solicitacoes.csv?coluna=titulo&coluna=responsavel&coluna=status")).Texto;
        var clientes = (await BaixarAsync(equipe, "/api/v1/clientes.csv?coluna=nome&coluna=responsavel&coluna=etiquetas")).Texto;
        var contratos = (await BaixarAsync(equipe, "/api/v1/contratos.csv?coluna=cliente&coluna=tipo")).Texto;

        fila.Should().Be(
            "Solicitação;Cliente;Origem;Responsável;Status\r\n"
            + "\"'+Banner; \"\"urgente\"\"\";'=SOMA(1+1);Equipe;'-Ana;Aberta\r\n");
        clientes.Should().StartWith("Nome;Razão social;Inativo;Exemplo;Responsável;Etiquetas\r\n")
            .And.Contain("\r\n'=SOMA(1+1);\"Silva; \"\"Souza\"\" Ltda\";Não;Não;'-Ana;'@Varejo\r\n")
            .And.Contain("\r\n\"Loja\nLua\";;Não;Não;;\r\n");
        clientes.Split("\r\n").Should().HaveCount(4, "a quebra dentro do nome não abre linha: cabeçalho, dois clientes e o fim");
        contratos.Should().Be("Cliente;Tipo\r\n'=SOMA(1+1);Avulso\r\n");
    }

    [Fact] // F19-31: instantes no fuso da empresa; franquia em minutos e hh:mm; status, prioridade, tipo e situação em texto
    public async Task Exportar_DatasInstantesTemposERotulos_NoFusoEmMinutosEHorasEEmTexto()
    {
        var equipe = await Equipe.CriarAsync(api);
        var documento = DocumentosDeTeste.NovoCpf();
        var cliente = Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", new
        {
            nome = "Padaria Bom Grão", documento,
        }));
        var mensal = Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/contratos", new
        {
            clienteId = cliente, tipo = "MENSAL_FIXO", inicio = "2026-01-01", fim = "2027-12-31", franquiaMinutos = 1290, sla = Sla(),
        }));
        var solicitacao = Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/solicitacoes", new
        {
            clienteId = cliente, contratoId = mensal, titulo = "Ajustar banner da campanha", prioridade = "URGENTE",
        }));
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/inicio");
        var naTela = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/solicitacoes"))
            .GetProperty("itens")[0];
        // O relógio dos testes é compartilhado e outros testes o avançam: os instantes esperados vêm da lista, no fuso da empresa.
        string NoFuso(string campo) => TimeZoneInfo.ConvertTime(naTela.GetProperty(campo).GetDateTimeOffset(), SaoPaulo)
            .ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture);

        var fila = Celulas(await BaixarAsync(equipe, "/api/v1/solicitacoes.csv"));
        var contratos = Celulas(await BaixarAsync(equipe, "/api/v1/contratos.csv"));
        var clientes = Celulas(await BaixarAsync(equipe, "/api/v1/clientes.csv?coluna=nome&coluna=documento"));

        fila[1].Should().Equal(
            $"{naTela.GetProperty("numero").GetInt32()}", "Ajustar banner da campanha", "Padaria Bom Grão", "Equipe", "Em andamento",
            "Urgente", "Sem responsável", NoFuso("prazoResolucao"), "No prazo", NoFuso("abertaEm"));
        NoFuso("abertaEm").Should().NotBe(
            naTela.GetProperty("abertaEm").GetDateTimeOffset().UtcDateTime.ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture),
            "o instante sai no fuso da empresa, não em UTC");
        contratos[1].Should().Equal("Padaria Bom Grão", "Mensal fixo", "01/01/2026", "31/12/2027", "1290", "21:30", "Sim", "Ativo");
        clientes[1].Should().Equal(
            "Padaria Bom Grão", "", "Não", "Não", $"{documento[..3]}.{documento[3..6]}.{documento[6..9]}-{documento[9..]}");
    }

    [Theory] // F19-34: nenhuma linha nos filtros → só o cabeçalho
    [InlineData("/api/v1/solicitacoes.csv?busca=nada-aqui", "#;Solicitação;")]
    [InlineData("/api/v1/clientes.csv?busca=nada-aqui", "Nome;Razão social;")]
    [InlineData("/api/v1/contratos.csv?status=SUSPENSO", "Cliente;Tipo;")]
    public async Task Exportar_ListaVaziaNosFiltros_SoOCabecalho(string rota, string inicio)
    {
        var equipe = await Equipe.CriarAsync(api);
        await SemearAsync(equipe);

        var arquivo = await BaixarAsync(equipe, rota);

        arquivo.Texto.Should().StartWith(inicio);
        arquivo.Texto.Split("\r\n").Should().HaveCount(2, "o cabeçalho e o fim do arquivo, nenhuma linha");
    }

    [Theory] // F19-38: empresa só leitura exporta normalmente (é leitura, ADR 0015)
    [InlineData("VENCIDA")]
    [InlineData("CANCELADA")]
    public async Task Exportar_EmpresaSoLeitura_ExportaNormalmente(string situacao)
    {
        var equipe = await Equipe.CriarAsync(api);
        var leitor = await equipe.ComPapelAsync("Leitor");
        await SemearAsync(equipe);
        var rotas = new[] { "/api/v1/solicitacoes.csv", "/api/v1/clientes.csv", "/api/v1/contratos.csv" };
        var antes = new List<string>();
        foreach (var rota in rotas)
            antes.Add((await BaixarAsync(equipe, rota)).Texto);
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            var desde = api.Relogio.Agora.ToUniversalTime();
            await db.Database.ExecuteSqlAsync(
                $"UPDATE tenants SET situacao = {situacao}, somente_leitura_desde = {desde} WHERE id = {equipe.TenantId}");
        }

        for (var i = 0; i < rotas.Length; i++)
        {
            (await BaixarAsync(equipe, rotas[i], leitor)).Texto.Should().Be(antes[i], "rota {0}", rotas[i]);
            (await BaixarAsync(equipe, rotas[i])).Texto.Should().Be(antes[i], "rota {0}", rotas[i]);
        }
    }

    [Fact] // F19-39: o arquivo traz o estado do momento da exportação, nos mesmos filtros e ordem
    public async Task Exportar_ListaMudouDepoisDaTela_EstadoDoMomentoNosMesmosFiltrosEOrdem()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var primeira = await SolicitacaoAsync(equipe, cliente);
        await SolicitacaoAsync(equipe, cliente);
        const string consulta = "?status=ABERTA,EM_ANDAMENTO&ordem=-numero";
        var tela = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/solicitacoes" + consulta);

        // Outra pessoa cria uma e resolve outra entre a tela e a exportação.
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/solicitacoes", new
        {
            clienteId = cliente, titulo = "Trocar a foto da vitrine", prioridade = "BAIXA",
        });
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/solicitacoes/{primeira}/resolucao", new
        {
            solucao = new { problema = "Banner com data errada.", causa = "Arte antiga.", texto = "Arte trocada." },
        });
        var agora = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/solicitacoes" + consulta);

        var arquivo = Celulas(await BaixarAsync(equipe, "/api/v1/solicitacoes.csv" + consulta + "&coluna=numero&coluna=titulo"));

        var numeros = arquivo[1..].Select(c => c[0]).ToList();
        numeros.Should().Equal(agora.GetProperty("itens").EnumerateArray().Select(i => $"{i.GetProperty("numero").GetInt32()}"));
        numeros.Should().NotEqual(tela.GetProperty("itens").EnumerateArray().Select(i => $"{i.GetProperty("numero").GetInt32()}"));
        arquivo[1][1].Should().Be("Trocar a foto da vitrine", "a criada depois da tela vem primeiro na ordem -numero");
        numeros.Select(n => int.Parse(n, System.Globalization.CultureInfo.InvariantCulture)).Should().HaveCount(2).And.BeInDescendingOrder();
    }

    [Fact] // F19-47: com solicitacao.ver e sem cliente.ver, o arquivo traz o que a lista já devolve a ela, nada além
    public async Task Exportar_FilaSemClienteVer_MesmasColunasEDadosDaLista()
    {
        var equipe = await Equipe.CriarAsync(api);
        await SemearAsync(equipe);
        await SolicitacaoAsync(equipe, await ClienteAsync(equipe, "Contábil Silva"));
        var fila = await PapelSoComAsync(equipe, "Só a fila", Permissoes.SolicitacaoVer);
        using (var semCliente = await equipe.GetAsync("/api/v1/clientes", fila))
            semCliente.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var lista = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/solicitacoes", token: fila);
        var arquivo = Celulas(await BaixarAsync(equipe, "/api/v1/solicitacoes.csv", fila));

        arquivo[0].Should().Equal(
            "#", "Solicitação", "Cliente", "Origem", "Status", "Prioridade", "Responsável", "Prazo", "Situação do prazo", "Aberta");
        arquivo[1..].Select(c => new[] { c[0], c[1], c[2] }).Should().BeEquivalentTo(
            lista.GetProperty("itens").EnumerateArray().Select(i => new[]
            {
                $"{i.GetProperty("numero").GetInt32()}", i.GetProperty("titulo").GetString()!,
                i.GetProperty("cliente").GetProperty("nome").GetString()!,
            }),
            o => o.WithStrictOrdering());
    }

    [Theory] // F19-102: coluna que a listagem não tem, sozinha ou com válidas → 400 em errors.coluna com as aceitas, sem arquivo
    [InlineData("/api/v1/solicitacoes.csv?coluna=xyz", "numero, titulo, status, prioridade, responsavel, prazo, abertaEm")]
    [InlineData("/api/v1/solicitacoes.csv?coluna=numero&coluna=xyz&coluna=titulo", "numero, titulo, status")]
    [InlineData("/api/v1/clientes.csv?coluna=xyz", "nome, documento, responsavel, etiquetas")]
    [InlineData("/api/v1/clientes.csv?coluna=nome&coluna=Documento", "nome, documento, responsavel, etiquetas")]
    [InlineData("/api/v1/contratos.csv?coluna=xyz", "cliente, tipo, vigencia, horas, situacao")]
    [InlineData("/api/v1/contratos.csv?coluna=cliente&coluna=titulo", "cliente, tipo, vigencia, horas, situacao")]
    public async Task Exportar_ColunaDesconhecida_400EmErrorsColunaComAsAceitasSemArquivo(string rota, string aceitas)
    {
        var equipe = await Equipe.CriarAsync(api);
        await SemearAsync(equipe);

        using var resposta = await equipe.GetAsync(rota);

        var erro = await RecusaAsync(resposta, HttpStatusCode.BadRequest);
        erro.GetProperty("type").GetString().Should().EndWith("/validacao");
        erro.GetProperty("errors").EnumerateObject().Select(p => p.Name).Should().Equal("coluna");
        erro.GetProperty("errors").GetProperty("coluna")[0].GetString().Should().Contain("Aceitas: ").And.Contain(aceitas);
    }

    [Theory] // F19-103: lista inteira acima do limite → 422 com o limite e o pedido de filtrar, sem arquivo; no limite, o arquivo
    [MemberData(nameof(Rotas))]
    public async Task Exportar_ListaAcimaDoLimite_422ComOLimiteSemArquivo(string rota)
    {
        var equipe = await Equipe.CriarAsync(api);
        foreach (var nome in new[] { "Padaria Bom Grão", "Contábil Silva", "Mercado Bom" })
            await SemearAsync(equipe, nome);
        await using var limitada = await api.NovaApiAsync(new Dictionary<string, string?> { ["Exportacao:MaximoLinhas"] = "2" });
        using var http = limitada.GetTestClient();

        using var pedido = new HttpRequestMessage(HttpMethod.Get, new Uri(rota + ".csv", UriKind.Relative));
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", equipe.Dono);
        using var resposta = await http.SendAsync(pedido);

        var erro = await RecusaAsync(resposta, HttpStatusCode.UnprocessableEntity);
        erro.GetProperty("type").GetString().Should().EndWith("/exportacao-grande-demais");
        erro.GetProperty("limite").GetInt32().Should().Be(2);
        erro.GetProperty("detail").GetString().Should().Be("A lista passou de 2 linhas. Filtre para exportar.");
    }

    [Theory] // F19-103 no limite: exatamente o máximo de linhas sai inteiro
    [MemberData(nameof(Rotas))]
    public async Task Exportar_ListaNoLimite_ArquivoComTodasAsLinhas(string rota)
    {
        var equipe = await Equipe.CriarAsync(api);
        foreach (var nome in new[] { "Padaria Bom Grão", "Contábil Silva" })
            await SemearAsync(equipe, nome);
        await using var limitada = await api.NovaApiAsync(new Dictionary<string, string?> { ["Exportacao:MaximoLinhas"] = "2" });
        using var http = limitada.GetTestClient();

        var arquivo = await BaixarAsync(http, rota + ".csv", equipe.Dono);

        Celulas(arquivo).Should().HaveCount(3, "o cabeçalho e as 2 linhas do limite");
    }

    [Theory] // os erros da lista valem na exportação: filtro e ordem inválidos → o mesmo 400 da lista, sem arquivo
    [InlineData("/api/v1/solicitacoes.csv?ordem=xyz", "ordem")]
    [InlineData("/api/v1/solicitacoes.csv?prioridade=ALTISSIMA", null)]
    [InlineData("/api/v1/solicitacoes.csv?entregaNaoLida=talvez", "entregaNaoLida")]
    [InlineData("/api/v1/clientes.csv?ordem=-documento", "ordem")]
    [InlineData("/api/v1/contratos.csv?ordem=titulo", "ordem")]
    [InlineData("/api/v1/contratos.csv?status=VIGENTE", null)]
    public async Task Exportar_FiltroOuOrdemInvalidos_400DaListaSemArquivo(string rota, string? campo)
    {
        var equipe = await Equipe.CriarAsync(api);

        using var resposta = await equipe.GetAsync(rota);
        var lista = await equipe.EsperarAsync(HttpStatusCode.BadRequest, HttpMethod.Get, rota.Replace(".csv", string.Empty, StringComparison.Ordinal));

        var erro = await RecusaAsync(resposta, HttpStatusCode.BadRequest);
        erro.GetProperty("type").GetString().Should().Be(lista.GetProperty("type").GetString()).And.EndWith("/validacao");
        erro.GetProperty("detail").GetString().Should().Be(lista.GetProperty("detail").GetString());
        if (campo is null)
            return;
        erro.GetProperty("errors").EnumerateObject().Select(p => p.Name).Should().Equal(campo);
        erro.GetProperty("errors").GetRawText().Should().Be(lista.GetProperty("errors").GetRawText());
    }

    [Theory] // permissão: sem a permissão de ver a listagem → 403 e nenhum arquivo
    [MemberData(nameof(Listagens))]
    public async Task Exportar_SemAPermissaoDaListagem_403SemArquivo(string rota, string listagem, string permissao, string cabecalho)
    {
        var equipe = await Equipe.CriarAsync(api);
        await SemearAsync(equipe);
        var todas = new[] { Permissoes.SolicitacaoVer, Permissoes.ClienteVer, Permissoes.ContratoVer, Permissoes.DashboardVer };
        var semEla = await PapelSoComAsync(equipe, "Sem " + listagem, [.. todas.Where(p => p != permissao)]);

        using var resposta = await equipe.GetAsync(rota + ".csv", semEla);

        var erro = await RecusaAsync(resposta, HttpStatusCode.Forbidden);
        erro.GetProperty("type").GetString().Should().EndWith("/sem-permissao");
        erro.GetRawText().Should().NotContain(cabecalho.Split(';')[0] + ";");
    }

    [Theory] // isolamento (RNF-SEG-01): nada de outra empresa no arquivo, nem filtrando pelo Id de um cliente dela
    [InlineData("/api/v1/solicitacoes.csv")]
    [InlineData("/api/v1/contratos.csv")]
    [InlineData("/api/v1/clientes.csv")]
    public async Task Exportar_OutraEmpresa_NadaDelaNoArquivo(string rota)
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        await SemearAsync(equipe, "Padaria Bom Grão");
        await SemearAsync(outra, "Cliente da Outra Empresa");
        var daOutra = Id((await outra.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/clientes")).GetProperty("itens")[0]);

        var arquivo = await BaixarAsync(equipe, rota);
        var filtrado = rota.EndsWith("clientes.csv", StringComparison.Ordinal)
            ? await BaixarAsync(equipe, $"{rota}?busca=Outra")
            : await BaixarAsync(equipe, $"{rota}?clienteId={daOutra}");

        arquivo.Texto.Should().Contain("Padaria Bom Grão").And.NotContain("Cliente da Outra Empresa");
        Celulas(arquivo).Should().HaveCount(2);
        filtrado.Texto.Should().NotContain("Cliente da Outra Empresa");
        Celulas(filtrado).Should().ContainSingle("só o cabeçalho");
    }

    [Theory] // contato do portal (conta) → 403 como em toda rota interna; nada é lido
    [MemberData(nameof(Rotas))]
    public async Task Exportar_ContatoDoPortal_403SemArquivo(string rota)
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        await SolicitacaoAsync(equipe, cliente);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente);

        using var resposta = await equipe.GetAsync(rota + ".csv", contato.Token);

        var erro = await RecusaAsync(resposta, HttpStatusCode.Forbidden);
        erro.GetRawText().Should().NotContain("Padaria Bom Grão").And.NotContain("Ajustar banner");
    }

    private sealed record Arquivo(MediaTypeHeaderValue? Tipo, ContentDispositionHeaderValue? Disposicao, CacheControlHeaderValue? Cache, byte[] Bytes)
    {
        public string Texto => Encoding.UTF8.GetString(Bytes, 3, Bytes.Length - 3);
    }
}
