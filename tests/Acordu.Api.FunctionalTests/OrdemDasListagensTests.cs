using System.Net;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Infrastructure.Persistence.Auditoria;
using Microsoft.EntityFrameworkCore;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// <c>?ordem=</c> nas listagens trocadas (F19c; contrato §1, Ordenação; design do F19, §1.2): cada ordem aceita, nos dois
/// sentidos, percorre a lista inteira sem repetir nem perder linha entre páginas (F19-06); ordem desconhecida → <c>400</c>
/// em <c>errors.ordem</c> (F19-08); a ordem por texto só considera as linhas da empresa (F19-44).
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class OrdemDasListagensTests(ApiFixture api)
{
    private const int Empatadas = 7;
    private const int PorPagina = 2;

    /// <summary>As listagens trocadas (spec do F19, §2), com as ordens que cada uma aceita.</summary>
    public static TheoryData<string, string[]> Listagens => new()
    {
        { "/api/v1/solicitacoes", ["abertaEm", "numero", "prioridade", "prazoResolucao"] },
        { "/api/v1/clientes", ["nome"] },
        { "/api/v1/contratos", ["clienteNome", "inicio"] },
        { "/api/v1/projetos", ["nome", "prazo"] },
        { "/api/v1/recorrencias", ["proximaData"] },
        { "/api/v1/auditoria", ["ocorridoEm"] },
    };

    public static TheoryData<string> Rotas => new()
    {
        "/api/v1/solicitacoes", "/api/v1/clientes", "/api/v1/contratos", "/api/v1/projetos", "/api/v1/recorrencias", "/api/v1/auditoria",
    };

    [Theory] // F19-06
    [MemberData(nameof(Listagens))]
    public async Task Listar_LinhasEmpatadasEmTodasAsOrdens_CadaLinhaUmaVezEntreAsPaginas(string rota, string[] aceitas)
    {
        var equipe = await Equipe.CriarAsync(api);
        await SemearEmpatadasAsync(equipe, rota);

        foreach (var ordem in aceitas.SelectMany(a => new[] { a, "-" + a }).Select(o => (string?)o).Prepend(null))
        {
            var inteira = await PaginaAsync(equipe, rota, ordem, pagina: 1, tamanho: 200);
            var total = inteira.GetProperty("total").GetInt32();
            var porPaginas = new List<JsonElement>();
            for (var pagina = 1; (pagina - 1) * PorPagina < total; pagina++)
                porPaginas.AddRange(Itens(await PaginaAsync(equipe, rota, ordem, pagina, PorPagina)));

            var ids = porPaginas.Select(Id).ToList();
            total.Should().BeGreaterThanOrEqualTo(Empatadas, "{0} com ordem {1}", rota, ordem);
            ids.Should().OnlyHaveUniqueItems("nenhuma linha repete entre as páginas de {0} com ordem {1}", rota, ordem);
            ids.Should().Equal(Itens(inteira).Select(Id), "as páginas de {0} com ordem {1} juntas são a lista inteira", rota, ordem);
            if (Empate(rota) is { } chave)
                DesempatadasPeloId(porPaginas, chave).Should().BeTrue("o empate em {0} com ordem {1} vai pelo Id", rota, ordem);
        }
    }

    [Theory] // F19-08
    [MemberData(nameof(Rotas))]
    public async Task Listar_OrdemQueAListaNaoAceita_400ValidacaoEmErrorsOrdem(string rota)
    {
        var equipe = await Equipe.CriarAsync(api);

        foreach (var ordem in new[] { "xyz", "-xyz", "titulo" })
        {
            var erro = await equipe.EsperarAsync(HttpStatusCode.BadRequest, HttpMethod.Get, $"{rota}?ordem={ordem}");

            erro.GetProperty("type").GetString().Should().EndWith("/validacao");
            erro.GetProperty("errors").GetProperty("ordem")[0].GetString().Should().StartWith("A ordem aceita ");
        }
    }

    [Fact]
    public async Task Listar_ProjetosPorPrazo_SemPrazoNoFimNosDoisSentidos()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        foreach (var (nome, prazo) in new[] { ("A", (string?)null), ("B", "2030-03-01"), ("C", null), ("D", "2030-01-01") })
            await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/projetos", new { clienteId = cliente, nome, prazo });

        var crescente = Itens(await PaginaAsync(equipe, "/api/v1/projetos", "prazo", 1, 50)).Select(Nome);
        var decrescente = Itens(await PaginaAsync(equipe, "/api/v1/projetos", "-prazo", 1, 50)).Select(Nome);

        crescente.Should().Equal("D", "B", "A", "C");
        decrescente.Should().Equal("B", "D", "A", "C");
    }

    [Fact]
    public async Task Listar_RecorrenciasPorProximaData_SemProximaNoFimNosDoisSentidos()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        // Fim no passado: a regra não gera mais data, então a recorrência nasce encerrada e sem próxima data.
        var semProxima = await RecorrenciaAsync(equipe, cliente, "2020-01-01", "2020-12-31");
        var depois = await RecorrenciaAsync(equipe, cliente, "2030-03-01", null);
        var antes = await RecorrenciaAsync(equipe, cliente, "2030-01-01", null);

        var crescente = Itens(await PaginaAsync(equipe, "/api/v1/recorrencias", "proximaData", 1, 50)).Select(Id);
        var decrescente = Itens(await PaginaAsync(equipe, "/api/v1/recorrencias", "-proximaData", 1, 50)).Select(Id);

        crescente.Should().Equal(antes, depois, semProxima);
        decrescente.Should().Equal(depois, antes, semProxima);
    }

    [Theory] // issue #300
    [InlineData("-prioridade")]
    [InlineData("prioridade")]
    public async Task Listar_FilaPelaPrioridade_PelaGravidadeComODesempateDaAberturaEDoNumero(string ordem)
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var numeros = new Dictionary<string, int>();
        foreach (var (chave, prioridade) in new[]
        {
            ("baixa", "BAIXA"), ("urgente antiga", "URGENTE"), ("media", "MEDIA"), ("alta", "ALTA"), ("urgente nova", "URGENTE"),
            ("outra alta", "ALTA"),
        })
        {
            var criada = await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/solicitacoes", new
            {
                clienteId = cliente, titulo = "Pedido " + chave, prioridade,
            });
            numeros[chave] = criada.GetProperty("numero").GetInt32();
        }

        // O relógio dos testes está parado: a "urgente antiga" recua duas horas; as duas ALTA empatam na abertura.
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            await db.Database.ExecuteSqlAsync(
                $"UPDATE solicitacoes SET aberta_em = aberta_em - interval '2 hours' WHERE numero = {numeros["urgente antiga"]}");
        }

        var lidos = Itens(await PaginaAsync(equipe, "/api/v1/solicitacoes", ordem, 1, 50)).Select(i => i.GetProperty("numero").GetInt32());

        string[] esperado = ordem.StartsWith('-')
            ? ["urgente nova", "urgente antiga", "outra alta", "alta", "media", "baixa"]
            : ["baixa", "media", "outra alta", "alta", "urgente nova", "urgente antiga"];
        lidos.Should().Equal(esperado.Select(c => numeros[c]), "na mesma prioridade, a abertura mais recente e o maior número primeiro");
    }

    /// <summary>
    /// Caracterização da fila (F19-05, do F19g): as oito ordens que o <c>GET /solicitacoes</c> já aceitava antes do F19c
    /// continuam aceitas e dão a mesma ordem, para os endereços salvos não mudarem de resultado; a exceção é a ordem pela
    /// prioridade, que passou a seguir a gravidade (issue #300).
    /// </summary>
    [Fact]
    public async Task Listar_FilaComAsOrdensDeAntesDoF19c_ContinuaAceitaEnaMesmaOrdem()
    {
        var equipe = await Equipe.CriarAsync(api);
        var comSla = await ClienteAsync(equipe);
        await ContratoAsync(equipe, comSla);
        var semSla = await ClienteAsync(equipe, "Oficina do Zé");
        var numeros = new Dictionary<string, int>();
        foreach (var (chave, cliente, prioridade) in new[]
        {
            ("1", comSla, "BAIXA"), ("2", comSla, "URGENTE"), ("3", comSla, "MEDIA"), ("4", semSla, "URGENTE"), ("5", semSla, "ALTA"),
        })
        {
            var criada = await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/solicitacoes", new
            {
                clienteId = cliente, titulo = "Pedido " + chave, prioridade,
            });
            numeros[chave] = criada.GetProperty("numero").GetInt32();
        }

        async Task<int[]> NumerosAsync(string? ordem) =>
            [.. Itens(await PaginaAsync(equipe, "/api/v1/solicitacoes", ordem, 1, 50)).Select(i => i.GetProperty("numero").GetInt32())];
        int[] N(params string[] chaves) => [.. chaves.Select(c => numeros[c])];

        // A abertura empata (relógio parado): decidem a prioridade, o prazo (nulo sem SLA) e, no fim, o número.
        (await NumerosAsync(null)).Should().Equal(N("5", "4", "3", "2", "1"), "a ordem padrão é -abertaEm");
        (await NumerosAsync("-abertaEm")).Should().Equal(N("5", "4", "3", "2", "1"));
        (await NumerosAsync("abertaEm")).Should().Equal(N("1", "2", "3", "4", "5"));
        (await NumerosAsync("numero")).Should().Equal(N("1", "2", "3", "4", "5"));
        (await NumerosAsync("-numero")).Should().Equal(N("5", "4", "3", "2", "1"));
        // A prioridade segue a gravidade desde a issue #300 (antes ia pelo texto gravado: ALTA, BAIXA, MEDIA, URGENTE): os
        // endereços salvos com ordem por prioridade mudam de resultado de propósito.
        (await NumerosAsync("prioridade")).Should().Equal(N("1", "3", "5", "4", "2"), "da BAIXA à URGENTE, empate pelo número");
        (await NumerosAsync("-prioridade")).Should().Equal(N("4", "2", "5", "3", "1"), "da URGENTE à BAIXA, empate pelo número");
        (await NumerosAsync("prazoResolucao")).Should().Equal(N("1", "2", "3", "4", "5"), "sem SLA no fim");
        (await NumerosAsync("-prazoResolucao")).Should().Equal(N("4", "5", "1", "2", "3"), "sem SLA no começo, como antes");
    }

    private static async Task<Guid> RecorrenciaAsync(Equipe equipe, Guid cliente, string inicio, string? fim) =>
        Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/recorrencias", new
        {
            clienteId = cliente,
            modelo = new { titulo = "Fechamento mensal", estimativaMinutos = 60, visivelCliente = false, checklist = Array.Empty<string>() },
            regra = new { periodicidade = "MENSAL", diaReferencia = 15, antecedenciaDias = 3, inicio, fim },
        }));

    [Theory] // F19-44
    [InlineData("/api/v1/clientes", "nome")]
    [InlineData("/api/v1/clientes", "-nome")]
    [InlineData("/api/v1/contratos", "clienteNome")]
    [InlineData("/api/v1/contratos", "-clienteNome")]
    [InlineData("/api/v1/projetos", "nome")]
    [InlineData("/api/v1/projetos", "-nome")]
    public async Task Listar_OrdemPorTextoComOutraEmpresa_SoAsLinhasDaEmpresaNaMesmaPosicao(string rota, string ordem)
    {
        var a = await Equipe.CriarAsync(api);
        var b = await Equipe.CriarAsync(api);
        var deA = new List<Guid>();
        foreach (var nome in new[] { "Bravo", "Delta", "Foxtrot" })
            deA.Add(await LinhaComNomeAsync(a, rota, nome));
        var antes = await PaginasAsync(a, rota, ordem);

        // Nomes de B entre os de A, antes e depois deles: se B entrasse na ordem, a posição das linhas de A mudaria.
        var deB = new List<Guid>();
        foreach (var nome in new[] { "Alfa", "Charlie", "Echo", "Golf" })
            deB.Add(await LinhaComNomeAsync(b, rota, nome));
        var depois = await PaginasAsync(a, rota, ordem);

        depois.Should().Equal(antes, "a posição de uma linha de A não depende do que existe em B");
        depois.Should().NotIntersectWith(deB);
        depois.Where(deA.Contains).Should().Equal(ordem.StartsWith('-') ? deA.AsEnumerable().Reverse() : deA);
    }

    private static async Task<JsonElement> PaginaAsync(Equipe equipe, string rota, string? ordem, int pagina, int tamanho)
    {
        var query = $"pagina={pagina}&tamanhoPagina={tamanho}" + (ordem is null ? string.Empty : $"&ordem={Uri.EscapeDataString(ordem)}");
        return await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{rota}?{query}");
    }

    /// <summary>Todas as páginas de uma em uma (cada página com uma linha), para a posição de cada linha contar.</summary>
    private static async Task<List<Guid>> PaginasAsync(Equipe equipe, string rota, string ordem)
    {
        var ids = new List<Guid>();
        var total = (await PaginaAsync(equipe, rota, ordem, 1, 1)).GetProperty("total").GetInt32();
        for (var pagina = 1; pagina <= total; pagina++)
            ids.AddRange(Itens(await PaginaAsync(equipe, rota, ordem, pagina, 1)).Select(Id));
        return ids;
    }

    private static JsonElement[] Itens(JsonElement pagina) => [.. pagina.GetProperty("itens").EnumerateArray()];

    private static string Nome(JsonElement item) => item.GetProperty("nome").GetString()!;

    /// <summary>Uma linha da listagem com o texto da ordem: o cliente, o contrato (pelo nome do cliente) ou o projeto.</summary>
    private static async Task<Guid> LinhaComNomeAsync(Equipe equipe, string rota, string nome)
    {
        var cliente = await ClienteAsync(equipe, nome);
        return rota switch
        {
            "/api/v1/clientes" => cliente,
            "/api/v1/contratos" => await ContratoAsync(equipe, cliente),
            _ => Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/projetos", new { clienteId = cliente, nome })),
        };
    }

    /// <summary>
    /// Linhas com o mesmo valor em todas as colunas da ordem: só o Id (ou o número, na fila) as separa. A fila tem metade
    /// com SLA e metade sem, para o prazo ter valores e nulos; o relógio dos testes está parado, então a abertura empata.
    /// </summary>
    private async Task SemearEmpatadasAsync(Equipe equipe, string rota)
    {
        switch (rota)
        {
            case "/api/v1/solicitacoes":
                var comSla = await ClienteAsync(equipe);
                await ContratoAsync(equipe, comSla);
                var semSla = await ClienteAsync(equipe, "Oficina do Zé");
                for (var i = 0; i < Empatadas; i++)
                    await SolicitacaoAsync(equipe, i % 2 == 0 ? comSla : semSla);
                break;
            case "/api/v1/clientes":
                for (var i = 0; i < Empatadas; i++)
                    await ClienteAsync(equipe, "Mesmo nome");
                break;
            case "/api/v1/contratos":
                for (var i = 0; i < Empatadas; i++)
                    await ContratoAsync(equipe, await ClienteAsync(equipe, "Mesmo nome"));
                break;
            case "/api/v1/projetos":
                var doProjeto = await ClienteAsync(equipe);
                for (var i = 0; i < Empatadas; i++)
                {
                    await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/projetos", new
                    {
                        clienteId = doProjeto, nome = "Mesmo projeto", prazo = i % 2 == 0 ? "2030-01-31" : null,
                    });
                }

                break;
            case "/api/v1/recorrencias":
                var daRecorrencia = await ClienteAsync(equipe);
                for (var i = 0; i < Empatadas; i++)
                {
                    await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/recorrencias", new
                    {
                        clienteId = daRecorrencia,
                        modelo = new { titulo = "Fechamento mensal", estimativaMinutos = 60, visivelCliente = false, checklist = Array.Empty<string>() },
                        regra = new { periodicidade = "MENSAL", diaReferencia = 31, antecedenciaDias = 3, inicio = "2030-01-01" },
                    });
                }

                break;
            default:
                // Registros no mesmo instante, gravados direto: as ações que entram na trilha não empatam sozinhas.
                var instante = new DateTimeOffset(2026, 10, 1, 12, 0, 0, TimeSpan.Zero);
                await using (var db = api.DaEquipe(equipe.TenantId))
                {
                    for (var i = 0; i < Empatadas; i++)
                        db.Add(RegistroAuditoria.Criar(equipe.TenantId, null, "cliente.criacao", "cliente", Guid.NewGuid(), null, null, instante));
                    await db.SaveChangesAsync();
                }

                break;
        }
    }

    /// <summary>Colunas da ordem de cada listagem cujo empate total cai no Id crescente (a fila desempata pelo número, e a auditoria, pelo Id no sentido da data).</summary>
    private static Func<JsonElement, string>? Empate(string rota) => rota switch
    {
        "/api/v1/clientes" => i => Nome(i),
        "/api/v1/contratos" => i => $"{i.GetProperty("clienteNome").GetString()}|{i.GetProperty("inicio").GetString()}",
        "/api/v1/projetos" => i => $"{Nome(i)}|{Texto(i, "prazo")}",
        "/api/v1/recorrencias" => i => $"{i.GetProperty("status").GetString()}|{Texto(i, "proximaData")}",
        _ => null,
    };

    private static string? Texto(JsonElement item, string campo) =>
        item.TryGetProperty(campo, out var valor) && valor.ValueKind == JsonValueKind.String ? valor.GetString() : null;

    /// <summary>Linhas vizinhas com a mesma chave vêm pelo Id crescente (a ordem do <c>uuid</c> no Postgres é a do texto).</summary>
    private static bool DesempatadasPeloId(List<JsonElement> linhas, Func<JsonElement, string> chave) =>
        linhas.Zip(linhas.Skip(1)).All(par =>
            chave(par.First) != chave(par.Second)
            || string.CompareOrdinal(Id(par.First).ToString(), Id(par.Second).ToString()) < 0);
}
