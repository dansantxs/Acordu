using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Application.Empresas;
using Acordu.Domain.Acesso;
using Acordu.Domain.Entities;
using Acordu.Infrastructure.Persistence.Auditoria;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// As seis listagens trocadas e as suas rotas <c>.csv</c> (F19f; contrato §1, §4.1, §5, §7, §8.2, §10 e §11a; design do F19,
/// D4 e §1.2): o arquivo contra as páginas da lista JSON nos mesmos filtros e ordem (F19-27), os cabeçalhos contra o
/// catálogo (F19-28), as marcas em texto (F19-32), a permissão (F19-41, F19-42), o isolamento entre empresas com uma pessoa
/// nas duas (F19-43) e o portal (F19-45); a auditoria sem IP nem <c>dados</c> (F19-63) e as datas inválidas (F19-64); e as
/// regras do F19e (formato, vazio, só leitura, limite, erros da lista) nas três rotas novas. O relógio dos testes é
/// compartilhado: instantes esperados vêm da lista, no fuso da empresa (São Paulo).
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed partial class ExportacaoSeisListagensTests(ApiFixture api)
{
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    private static readonly string[] EtiquetaDaB = ["etiqueta-da-b"];

    private static readonly string[] Varejo = ["Varejo"];

    private static readonly string[] TodasAsRotas =
    [
        "/api/v1/solicitacoes", "/api/v1/clientes", "/api/v1/contratos", "/api/v1/projetos", "/api/v1/recorrencias", "/api/v1/auditoria",
    ];

    /// <summary>As seis listagens trocadas (spec do F19, §2): rota, permissão de ver e uma ordem que ela aceita.</summary>
    public static TheoryData<string, string, string> Listagens => new()
    {
        { "/api/v1/solicitacoes", Permissoes.SolicitacaoVer, "prioridade" },
        { "/api/v1/clientes", Permissoes.ClienteVer, "-nome" },
        { "/api/v1/contratos", Permissoes.ContratoVer, "inicio" },
        { "/api/v1/projetos", Permissoes.ProjetoVer, "-prazo" },
        { "/api/v1/recorrencias", Permissoes.RecorrenciaVer, "proximaData" },
        { "/api/v1/auditoria", Permissoes.AuditoriaVer, "ocorridoEm" },
    };

    public static TheoryData<string> Rotas => [.. TodasAsRotas];

    /// <summary>As três rotas que o F19f acrescenta, com o nome do arquivo e o cabeçalho com todas as colunas (design §1.2).</summary>
    public static TheoryData<string, string, string> Novas => new()
    {
        { "/api/v1/projetos", "projetos", "Projeto;Cliente;Status;Início;Prazo;Atrasado;Estimativa (min);Estimativa (hh:mm)" },
        {
            "/api/v1/recorrencias", "recorrencias",
            "Tarefa;Alvo;Cliente;Etiqueta;Clientes no alvo;Alvo vazio;Repete;Próxima;Responsável;Status"
        },
        { "/api/v1/auditoria", "auditoria", "Quando;Quem;O que;Item" },
    };

    /// <summary>
    /// Os cabeçalhos do design (§1.2) com todas as colunas, um pedido com colunas escondidas e os cabeçalhos que ele dá: os
    /// campos de cada coluna visível, juntos e na ordem da tela.
    /// </summary>
    public static TheoryData<string, string, string, string> Cabecalhos => new()
    {
        {
            "/api/v1/solicitacoes", "#;Solicitação;Cliente;Origem;Status;Prioridade;Responsável;Prazo;Situação do prazo;Aberta",
            "coluna=titulo&coluna=prioridade&coluna=abertaEm", "Solicitação;Cliente;Origem;Prioridade;Aberta"
        },
        {
            "/api/v1/clientes", "Nome;Razão social;Inativo;Exemplo;Documento;Responsável;Etiquetas",
            "coluna=nome&coluna=etiquetas", "Nome;Razão social;Inativo;Exemplo;Etiquetas"
        },
        {
            "/api/v1/contratos", "Cliente;Tipo;Início da vigência;Fim da vigência;Horas (min);Horas (hh:mm);Horas por mês;Situação",
            "coluna=cliente&coluna=horas", "Cliente;Horas (min);Horas (hh:mm);Horas por mês"
        },
        {
            "/api/v1/projetos", "Projeto;Cliente;Status;Início;Prazo;Atrasado;Estimativa (min);Estimativa (hh:mm)",
            "coluna=nome&coluna=prazo", "Projeto;Cliente;Início;Prazo;Atrasado"
        },
        {
            "/api/v1/recorrencias", "Tarefa;Alvo;Cliente;Etiqueta;Clientes no alvo;Alvo vazio;Repete;Próxima;Responsável;Status",
            "coluna=titulo&coluna=status", "Tarefa;Alvo;Cliente;Etiqueta;Clientes no alvo;Alvo vazio;Status"
        },
        { "/api/v1/auditoria", "Quando;Quem;O que;Item", "coluna=quem&coluna=oQue", "Quem;O que" },
    };

    // ---- F19-27 e F19-28 ----

    [Theory] // F19-27: o arquivo traz a lista inteira nos filtros e na ordem da tela, e não só a página
    [MemberData(nameof(Rotas))]
    public async Task Exportar_ListaComFiltroOrdemEVariasPaginas_TodasAsLinhasNaOrdemDasPaginasDaLista(string rota)
    {
        var equipe = await Equipe.CriarAsync(api);
        var (consulta, colunas, esperado) = await SemearCincoAsync(equipe, rota);

        var dasPaginas = new List<string[]>();
        var total = int.MaxValue;
        for (var pagina = 1; (pagina - 1) * 2 < total; pagina++)
        {
            var json = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{rota}?{consulta}&pagina={pagina}&tamanhoPagina=2");
            total = json.GetProperty("total").GetInt32();
            dasPaginas.AddRange(json.GetProperty("itens").EnumerateArray().Select(esperado));
        }

        var arquivo = Celulas(await BaixarAsync(equipe, $"{rota}.csv?{consulta}&{colunas}"));

        total.Should().Be(5, "{0} tem cinco linhas no filtro, em três páginas de 2", rota);
        arquivo[1..].Select(c => c[..dasPaginas[0].Length]).Should().BeEquivalentTo(dasPaginas, o => o.WithStrictOrdering());
    }

    [Theory] // F19-28: cada coluna visível nos seus campos, juntos e na ordem; cabeçalhos do catálogo, sem repetir; nada das escondidas
    [MemberData(nameof(Cabecalhos))]
    public async Task Exportar_ColunasEscondidas_SoOsCamposDasVisiveisComOsCabecalhosDoCatalogo(
        string rota, string todos, string pedido, string visiveis)
    {
        var equipe = await Equipe.CriarAsync(api);
        await SemearUmaAsync(equipe);

        var completo = Celulas(await BaixarAsync(equipe, rota + ".csv"));
        var escolhido = Celulas(await BaixarAsync(equipe, $"{rota}.csv?{pedido}"));

        completo[0].Should().Equal(todos.Split(';')).And.OnlyHaveUniqueItems();
        completo.Should().HaveCountGreaterThan(1).And.AllSatisfy(l => l.Should().HaveCount(completo[0].Length));
        escolhido[0].Should().Equal(visiveis.Split(';'));
        escolhido[0].Should().NotIntersectWith(todos.Split(';').Except(visiveis.Split(';')), "nenhum campo de coluna escondida sai");
        escolhido.Should().HaveCount(completo.Length).And.AllSatisfy(l => l.Should().HaveCount(escolhido[0].Length));
        for (var i = 1; i < escolhido.Length; i++)
        {
            escolhido[i].Should().Equal(
                visiveis.Split(';').Select(c => completo[i][Array.IndexOf(completo[0], c)]),
                "a linha {0} traz nos campos visíveis os mesmos valores do arquivo completo", i);
        }
    }

    // ---- F19-32 ----

    [Fact] // F19-32: marcas que a tela mostra fora de coluna própria saem em texto num campo da coluna em que ela as mostra
    public async Task Exportar_MarcasDaLinha_EmTextoNoCampoDaColunaSemCorNemIcone()
    {
        var equipe = await Equipe.CriarAsync(api);
        var inativo = await ClienteAsync(equipe, "Oficina Parada");
        var exemplo = await ClienteAsync(equipe, "Cliente de Exemplo");
        var ativo = await ClienteAsync(equipe, "Padaria Bom Grão");
        await ContratoAsync(equipe, ativo);
        var porEmail = await SolicitacaoAsync(equipe, ativo);
        var aguardando = await SolicitacaoAsync(equipe, ativo);
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/projetos", new
        {
            clienteId = ativo, nome = "Site atrasado", inicio = "2020-01-01", prazo = "2020-06-30",
        });
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/projetos", new
        {
            clienteId = ativo, nome = "Site em dia", prazo = "2099-12-31",
        });
        await RecorrenciaAsync(equipe, ativo, "Fechamento mensal", "2030-01-01");
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/recorrencias", new
        {
            etiqueta = "ninguém tem", tipoContrato = (string?)null,
            modelo = new { titulo = "Vistoria", estimativaMinutos = 60, visivelCliente = false, checklist = Array.Empty<string>() },
            regra = new { periodicidade = "TRIMESTRAL", diaReferencia = 10, antecedenciaDias = 3, inicio = "2030-01-01" },
        });
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            // Sem rota para estes estados nos testes: o cliente inativo e o de exemplo, a aberta por e-mail e a aguardando o cliente.
            await db.Database.ExecuteSqlAsync($"UPDATE clientes SET ativo = false WHERE id = {inativo}");
            await db.Database.ExecuteSqlAsync($"UPDATE clientes SET exemplo = true WHERE id = {exemplo}");
            await db.Database.ExecuteSqlAsync($"UPDATE solicitacoes SET origem = 'EMAIL' WHERE id = {porEmail}");
            await db.Database.ExecuteSqlAsync($"UPDATE solicitacoes SET status = 'AGUARDANDO_CLIENTE' WHERE id = {aguardando}");
        }

        var clientes = Celulas(await BaixarAsync(equipe, "/api/v1/clientes.csv?ativo=false&coluna=nome"))
            .Concat(Celulas(await BaixarAsync(equipe, "/api/v1/clientes.csv?coluna=nome"))[1..]).ToArray();
        var fila = Celulas(await BaixarAsync(equipe, "/api/v1/solicitacoes.csv?coluna=numero&coluna=titulo&coluna=prazo&ordem=numero"));
        var projetos = Celulas(await BaixarAsync(equipe, "/api/v1/projetos.csv?coluna=nome&coluna=prazo"));
        var recorrencias = Celulas(await BaixarAsync(equipe, "/api/v1/recorrencias.csv?coluna=titulo&coluna=responsavel"));

        clientes[0].Should().Equal("Nome", "Razão social", "Inativo", "Exemplo");
        clientes.Should().ContainEquivalentOf(L("Oficina Parada", "", "Sim", "Não"));
        clientes.Should().ContainEquivalentOf(L("Cliente de Exemplo", "", "Não", "Sim"));
        clientes.Should().ContainEquivalentOf(L("Padaria Bom Grão", "", "Não", "Não"));

        fila[0].Should().Equal("#", "Solicitação", "Cliente", "Origem", "Prazo", "Situação do prazo");
        fila[1][3].Should().Be("E-mail", "a origem sai por extenso na coluna Solicitação");
        fila[2][3].Should().Be("Equipe");
        fila[2][5].Should().Be("Pausado", "aguardando o cliente, a situação do prazo é \"Pausado\", em texto");

        projetos[0].Should().Equal("Projeto", "Cliente", "Início", "Prazo", "Atrasado");
        projetos.Should().ContainEquivalentOf(L("Site atrasado", "Padaria Bom Grão", "01/01/2020", "30/06/2020", "Sim"));
        projetos.Single(l => l[0] == "Site em dia")[4].Should().Be("Não");

        recorrencias[0].Should().Equal("Tarefa", "Alvo", "Cliente", "Etiqueta", "Clientes no alvo", "Alvo vazio", "Responsável");
        recorrencias.Should().ContainEquivalentOf(L("Vistoria", "Etiqueta", "", "ninguém tem", "0", "Sim", "O de cada cliente"));
        recorrencias.Should().ContainEquivalentOf(L("Fechamento mensal", "Cliente", "Padaria Bom Grão", "", "", "", "Sem responsável"));
    }

    // ---- F19-41, F19-42, F19-43 e F19-45 ----

    [Theory] // F19-41: sem a permissão de ver a listagem → 403 sem-permissao na lista (em qualquer ordem e filtro) e na exportação, sem arquivo
    [MemberData(nameof(Listagens))]
    public async Task ListarEExportar_SemAPermissaoDaListagem_403SemPermissaoSemArquivo(string rota, string permissao, string ordem)
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await SemearUmaAsync(equipe);
        var todas = new[]
        {
            Permissoes.SolicitacaoVer, Permissoes.ClienteVer, Permissoes.ContratoVer, Permissoes.ProjetoVer, Permissoes.RecorrenciaVer,
            Permissoes.AuditoriaVer,
        };
        var semEla = await PapelSoComAsync(equipe, "Sem " + permissao, [.. todas.Where(p => p != permissao)]);
        var filtro = rota.EndsWith("auditoria", StringComparison.Ordinal) ? "acao=contrato.criacao" : $"clienteId={cliente}";

        foreach (var pedido in new[]
        {
            rota, $"{rota}?ordem={ordem}", $"{rota}?{filtro}&ordem={ordem}&pagina=2", $"{rota}.csv", $"{rota}.csv?{filtro}&ordem={ordem}",
        })
        {
            using var resposta = await equipe.GetAsync(pedido, semEla);

            var erro = await RecusaAsync(resposta, HttpStatusCode.Forbidden, pedido);
            erro.GetProperty("type").GetString().Should().EndWith("/sem-permissao");
            erro.GetRawText().Should().NotContain("Padaria Bom Grão");
        }

        foreach (var outra in TodasAsRotas.Where(r => r != rota))
        {
            using var liberada = await equipe.GetAsync(outra + ".csv", semEla);
            liberada.StatusCode.Should().Be(HttpStatusCode.OK, "com {0}, {1} continua liberada", permissao, outra);
        }
    }

    [Theory] // F19-42: Membro e Leitor (sem auditoria.ver) → 403 na auditoria e na exportação dela
    [InlineData(Papel.NomeMembro)]
    [InlineData(Papel.NomeLeitor)]
    public async Task ListarEExportarAuditoria_MembroOuLeitor_403(string papel)
    {
        var equipe = await Equipe.CriarAsync(api);
        await SemearUmaAsync(equipe);
        var token = await equipe.ComPapelAsync(papel);

        foreach (var pedido in new[]
        {
            "/api/v1/auditoria", "/api/v1/auditoria?ordem=ocorridoEm&acao=contrato.criacao", "/api/v1/auditoria.csv",
            "/api/v1/auditoria.csv?coluna=oQue&coluna=item&ordem=ocorridoEm",
        })
        {
            using var resposta = await equipe.GetAsync(pedido, token);

            (await RecusaAsync(resposta, HttpStatusCode.Forbidden, pedido)).GetProperty("type").GetString().Should().EndWith("/sem-permissao");
        }
    }

    [Theory] // F19-43: pessoa com vínculo em A e em B, em A: nada de B na lista nem no arquivo, nem filtrando por Ids de B
    [MemberData(nameof(Rotas))]
    public async Task ListarEExportar_PessoaNasDuasEmpresas_NadaDaOutraEmpresa(string rota)
    {
        var a = await Equipe.CriarAsync(api);
        var b = await Equipe.CriarAsync(api);
        var deA = await SemearUmaAsync(a);
        var membroDeB = await b.ComPapelAsync(Papel.NomeMembro);
        var pessoaDeB = (await b.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu", token: membroDeB)).GetProperty("usuarioId").GetGuid();
        var deB = await SemearDaOutraAsync(b, pessoaDeB);
        var (pessoaNasDuas, tokenEmA) = await VincularEmAAsync(a, b);
        var contratoDeA = Id((await a.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/contratos?clienteId={deA}")).GetProperty("itens")[0]);

        string[] filtrosDeB = rota switch
        {
            "/api/v1/solicitacoes" => [$"clienteId={deB.Cliente}", $"responsavelId={pessoaDeB}"],
            "/api/v1/clientes" => [$"responsavelId={pessoaDeB}", "etiqueta=etiqueta-da-b", "busca=Exclusivo"],
            "/api/v1/auditoria" => [$"alvoId={deB.Contrato}", $"usuarioId={pessoaDeB}", $"usuarioId={pessoaNasDuas}&acao=contrato.criacao"],
            _ => [$"clienteId={deB.Cliente}"],
        };
        var ordem = (string)Listagens.Single(l => (string)l[0] == rota)[2];

        var tudo = new List<string>
        {
            await TextoAsync(a, rota, tokenEmA), await TextoAsync(a, $"{rota}?ordem={ordem}", tokenEmA),
            await TextoAsync(a, rota + ".csv", tokenEmA), await TextoAsync(a, $"{rota}.csv?ordem={ordem}", tokenEmA),
        };
        foreach (var filtro in filtrosDeB)
        {
            var lista = await a.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{rota}?{filtro}", token: tokenEmA);
            var arquivo = await BaixarAsync(a, $"{rota}.csv?{filtro}", tokenEmA);
            lista.GetProperty("itens").GetArrayLength().Should().Be(0, "{0}?{1} em A não traz nada de B", rota, filtro);
            Celulas(arquivo).Should().ContainSingle("só o cabeçalho em {0}.csv?{1}", rota, filtro);
            tudo.Add(lista.GetRawText());
            tudo.Add(arquivo.Texto);
        }

        tudo[0].Should().Contain(rota.EndsWith("auditoria", StringComparison.Ordinal) ? contratoDeA.ToString() : "Padaria Bom Grão", "a pessoa vê A");
        tudo[2].Should().Contain(rota.EndsWith("auditoria", StringComparison.Ordinal) ? $"Contrato {contratoDeA}" : "Padaria Bom Grão");
        foreach (var texto in tudo)
        {
            texto.Should().NotContainAny(["xclusiv", "etiqueta-da-b"]);
            texto.Should().NotContainAny(deB.Ids.Select(i => i.ToString()), "nenhum Id de B em {0}", rota);
        }
    }

    [Theory] // F19-45: contato do portal, com conta ou numa sessão de link → 403 em toda listagem trocada e exportação; nada é lido
    [InlineData("conta")]
    [InlineData("link")]
    public async Task ListarEExportar_ContatoDoPortal_403EmTodasSemArquivo(string sessao)
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await SemearUmaAsync(equipe);
        var token = sessao == "conta"
            ? (await ContatosDoPortal.CriarAsync(api, equipe, cliente)).Token
            : await SessaoDeLinkAsync(equipe, cliente);

        foreach (var rota in TodasAsRotas)
        {
            foreach (var pedido in new[] { rota, $"{rota}?clienteId={cliente}&ordem=-nome", rota + ".csv", $"{rota}.csv?clienteId={cliente}" })
            {
                using var resposta = await equipe.GetAsync(pedido, token);

                var erro = await RecusaAsync(resposta, HttpStatusCode.Forbidden, pedido);
                erro.GetRawText().Should().NotContain("Padaria Bom Grão").And.NotContain("Ajustar banner");
            }
        }
    }

    // ---- F19-63 e F19-64 ----

    [Fact] // F19-63: Quando, Quem, O que e Item das colunas visíveis, sem o IP nem os campos alterados dos Detalhes
    public async Task ExportarAuditoria_RegistrosComIpEDados_QuandoQuemOQueItemSemIpNemDados()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var contrato = await ContratoAsync(equipe, cliente);
        var solicitacao = await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/solicitacoes", new
        {
            clienteId = cliente, titulo = "Ajustar banner da campanha", prioridade = "ALTA",
        });
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/solicitacoes/{Id(solicitacao)}/inicio");
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            // O IP e os campos alterados, como uma edição de contrato vinda de fora; gravados direto para o teste saber os valores.
            db.Add(RegistroAuditoria.Criar(
                equipe.TenantId, null, "contrato.edicao", "contrato", contrato,
                """{"antes":{"franquiaMinutos":600,"observacao":"valor-secreto-antes"},"depois":{"franquiaMinutos":900,"observacao":"valor-secreto-depois"}}""",
                "203.0.113.77", api.Relogio.Agora));
            await db.SaveChangesAsync();
        }

        var lista = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auditoria?acao=contrato.edicao"))
            .GetProperty("itens").EnumerateArray().ToList();
        var status = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auditoria?acao=solicitacao.status"))
            .GetProperty("itens")[0];
        var completo = await BaixarAsync(equipe, "/api/v1/auditoria.csv?acao=contrato.edicao");
        var visiveis = Celulas(await BaixarAsync(equipe, "/api/v1/auditoria.csv?acao=solicitacao.status&coluna=oQue&coluna=item"));
        var tudo = await BaixarAsync(equipe, "/api/v1/auditoria.csv");

        lista.Should().ContainSingle().Which.GetProperty("ip").GetString().Should().Be("203.0.113.77", "a lista JSON continua com o IP");
        Celulas(completo).Should().BeEquivalentTo(
            new[]
            {
                L("Quando", "Quem", "O que", "Item"),
                [NoFuso(lista[0].GetProperty("ocorridoEm")), "Sistema", lista[0].GetProperty("frase").GetString()!, $"Contrato {contrato}"],
            },
            o => o.WithStrictOrdering());
        visiveis.Should().BeEquivalentTo(
            new[]
            {
                L("O que", "Item"),
                [status.GetProperty("frase").GetString()!, $"Solicitação #{solicitacao.GetProperty("numero").GetInt32()}"],
            },
            o => o.WithStrictOrdering());
        foreach (var texto in new[] { completo.Texto, tudo.Texto })
        {
            texto.Should().NotContain("203.0.113.77").And.NotContain("valor-secreto").And.NotContain("franquiaMinutos");
        }
    }

    [Theory] // F19-64: data inválida → a mesma recusa da lista, sem arquivo
    [InlineData("de=2026-13-01")]
    [InlineData("ate=2026-02-30")]
    [InlineData("de=ontem")]
    [InlineData("de=2026-12-01&ate=17/12/2026")]
    public async Task ExportarAuditoria_DataInvalida_MesmaRecusaDaListaSemArquivo(string consulta)
    {
        var equipe = await Equipe.CriarAsync(api);
        await SemearUmaAsync(equipe);

        using var resposta = await equipe.GetAsync($"/api/v1/auditoria.csv?{consulta}");
        var lista = await equipe.EsperarAsync(HttpStatusCode.BadRequest, HttpMethod.Get, $"/api/v1/auditoria?{consulta}");

        var erro = await RecusaAsync(resposta, HttpStatusCode.BadRequest, consulta);
        erro.GetProperty("type").GetString().Should().Be(lista.GetProperty("type").GetString()).And.EndWith("/validacao");
        erro.GetProperty("detail").GetString().Should().Be(lista.GetProperty("detail").GetString());
    }

    [Fact] // F19-64 (decisão de 21/12/2026): `de` depois de `ate` → 400 em errors.ate na lista e na exportação, sem arquivo
    public async Task ListarEExportarAuditoria_DeDepoisDeAte_400EmErrorsAteSemArquivo()
    {
        var equipe = await Equipe.CriarAsync(api);
        await SemearUmaAsync(equipe);
        const string consulta = "de=2026-12-10&ate=2026-12-01";

        var lista = await equipe.EsperarAsync(HttpStatusCode.BadRequest, HttpMethod.Get, $"/api/v1/auditoria?{consulta}");
        using var resposta = await equipe.GetAsync($"/api/v1/auditoria.csv?{consulta}&coluna=oQue");
        using var mesmoDia = await equipe.GetAsync("/api/v1/auditoria.csv?de=2026-12-01&ate=2026-12-01");

        lista.GetProperty("type").GetString().Should().EndWith("/validacao");
        lista.GetProperty("errors").EnumerateObject().Select(p => p.Name).Should().Equal("ate");
        lista.GetProperty("errors").GetProperty("ate")[0].GetString().Should().Be("O fim do período não pode ser anterior ao início.");
        var erro = await RecusaAsync(resposta, HttpStatusCode.BadRequest, consulta);
        erro.GetProperty("errors").GetRawText().Should().Be(lista.GetProperty("errors").GetRawText());
        mesmoDia.StatusCode.Should().Be(HttpStatusCode.OK, "o período de um dia só continua valendo");
    }

    // ---- regras do F19e nas três rotas novas (F19-29, F19-34, F19-38, F19-102, F19-103) ----

    [Theory] // F19-29: UTF-8 com BOM, ";", \r\n, nome com a data no fuso, no-store
    [MemberData(nameof(Novas))]
    public async Task Exportar_RotaNova_Utf8ComBomPontoEVirgulaENomeComAData(string rota, string listagem, string cabecalho)
    {
        var equipe = await Equipe.CriarAsync(api);
        await SemearUmaAsync(equipe, "Açougue São João");

        var arquivo = await BaixarAsync(equipe, rota + ".csv");

        arquivo.Bytes.Take(3).Should().Equal(0xEF, 0xBB, 0xBF);
        arquivo.Tipo!.MediaType.Should().Be("text/csv");
        arquivo.Tipo.CharSet.Should().Be("utf-8");
        var hoje = TimeZoneInfo.ConvertTime(api.Relogio.Agora, SaoPaulo);
        arquivo.Disposicao!.FileName!.Trim('"').Should().Be(string.Create(CultureInfo.InvariantCulture, $"{listagem}-{hoje:yyyy-MM-dd}.csv"));
        arquivo.Cache!.NoStore.Should().BeTrue();
        arquivo.Texto.Should().StartWith(cabecalho + "\r\n").And.EndWith("\r\n");
        Celulas(arquivo).Should().HaveCountGreaterThan(1).And.AllSatisfy(c => c.Should().HaveCount(cabecalho.Split(';').Length));
        arquivo.Texto.Should().NotContain(OpcoesFornecedor.NomePadrao, "o conteúdo não traz o nome do fornecedor (ADR 0017)");
        if (!rota.EndsWith("auditoria", StringComparison.Ordinal))
            arquivo.Texto.Should().Contain("Açougue São João");
    }

    [Theory] // F19-34: nenhuma linha nos filtros → só o cabeçalho
    [InlineData("/api/v1/projetos.csv?status=CANCELADO", "Projeto;Cliente;")]
    [InlineData("/api/v1/recorrencias.csv?status=PAUSADA", "Tarefa;Alvo;")]
    [InlineData("/api/v1/auditoria.csv?acao=triagem.descarte", "Quando;Quem;")]
    public async Task Exportar_RotaNovaVaziaNosFiltros_SoOCabecalho(string rota, string inicio)
    {
        var equipe = await Equipe.CriarAsync(api);
        await SemearUmaAsync(equipe);

        var arquivo = await BaixarAsync(equipe, rota);

        arquivo.Texto.Should().StartWith(inicio);
        arquivo.Texto.Split("\r\n").Should().HaveCount(2, "o cabeçalho e o fim do arquivo, nenhuma linha");
    }

    [Theory] // F19-38: empresa só leitura exporta normalmente (Leitor nas que ele vê; Dono em todas)
    [InlineData("VENCIDA")]
    [InlineData("CANCELADA")]
    public async Task Exportar_RotaNovaEmpresaSoLeitura_ExportaNormalmente(string situacao)
    {
        var equipe = await Equipe.CriarAsync(api);
        var leitor = await equipe.ComPapelAsync(Papel.NomeLeitor);
        await SemearUmaAsync(equipe);
        var rotas = new[] { "/api/v1/projetos.csv", "/api/v1/recorrencias.csv", "/api/v1/auditoria.csv?acao=contrato.criacao" };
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
            (await BaixarAsync(equipe, rotas[i])).Texto.Should().Be(antes[i], "rota {0}", rotas[i]);
            if (i < 2)
                (await BaixarAsync(equipe, rotas[i], leitor)).Texto.Should().Be(antes[i], "rota {0} com o Leitor", rotas[i]);
        }
    }

    [Theory] // F19-102: coluna que a listagem não tem, sozinha ou com válidas → 400 em errors.coluna com as aceitas, sem arquivo
    [InlineData("/api/v1/projetos.csv?coluna=xyz", "nome, status, prazo, estimativa")]
    [InlineData("/api/v1/projetos.csv?coluna=nome&coluna=cliente", "nome, status, prazo, estimativa")]
    [InlineData("/api/v1/recorrencias.csv?coluna=xyz", "titulo, periodicidade, proximaData, responsavel, status")]
    [InlineData("/api/v1/recorrencias.csv?coluna=titulo&coluna=Status", "titulo, periodicidade, proximaData, responsavel, status")]
    [InlineData("/api/v1/auditoria.csv?coluna=ip", "ocorridoEm, quem, oQue, item")]
    [InlineData("/api/v1/auditoria.csv?coluna=oQue&coluna=dados", "ocorridoEm, quem, oQue, item")]
    public async Task Exportar_RotaNovaColunaDesconhecida_400EmErrorsColunaSemArquivo(string rota, string aceitas)
    {
        var equipe = await Equipe.CriarAsync(api);

        using var resposta = await equipe.GetAsync(rota);

        var erro = await RecusaAsync(resposta, HttpStatusCode.BadRequest, rota);
        erro.GetProperty("type").GetString().Should().EndWith("/validacao");
        erro.GetProperty("errors").EnumerateObject().Select(p => p.Name).Should().Equal("coluna");
        erro.GetProperty("errors").GetProperty("coluna")[0].GetString().Should().Contain("Aceitas: " + aceitas);
    }

    [Theory] // F19-103: acima do limite → 422 com o limite, sem arquivo; no limite, o arquivo inteiro (máximo em 2)
    [InlineData("/api/v1/projetos.csv")]
    [InlineData("/api/v1/recorrencias.csv")]
    [InlineData("/api/v1/auditoria.csv?acao=contrato.criacao")]
    public async Task Exportar_RotaNovaAcimaENoLimite_422SemArquivoOuArquivoInteiro(string rota)
    {
        var equipe = await Equipe.CriarAsync(api);
        await SemearUmaAsync(equipe, "Padaria Bom Grão");
        await SemearUmaAsync(equipe, "Contábil Silva");
        await using var limitada = await api.NovaApiAsync(new Dictionary<string, string?> { ["Exportacao:MaximoLinhas"] = "2" });
        using var http = limitada.GetTestClient();
        var noLimite = Celulas(await BaixarAsync(http, rota, equipe.Dono));
        await SemearUmaAsync(equipe, "Mercado Bom");

        using var pedido = new HttpRequestMessage(HttpMethod.Get, new Uri(rota, UriKind.Relative));
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", equipe.Dono);
        using var resposta = await http.SendAsync(pedido);

        noLimite.Should().HaveCount(3, "o cabeçalho e as 2 linhas do limite");
        var erro = await RecusaAsync(resposta, HttpStatusCode.UnprocessableEntity, rota);
        erro.GetProperty("type").GetString().Should().EndWith("/exportacao-grande-demais");
        erro.GetProperty("limite").GetInt32().Should().Be(2);
        erro.GetProperty("detail").GetString().Should().Be("A lista passou de 2 linhas. Filtre para exportar.");
    }

    [Theory] // os erros da lista valem na exportação: filtro e ordem inválidos → o mesmo 400 da lista, sem arquivo
    [InlineData("/api/v1/projetos.csv?ordem=xyz", "ordem")]
    [InlineData("/api/v1/projetos.csv?status=PARADO", null)]
    [InlineData("/api/v1/recorrencias.csv?ordem=-titulo", "ordem")]
    [InlineData("/api/v1/recorrencias.csv?status=ATIVO", null)]
    [InlineData("/api/v1/auditoria.csv?ordem=-quem", "ordem")]
    [InlineData("/api/v1/auditoria.csv?usuarioId=nao-e-id", null)]
    public async Task Exportar_RotaNovaFiltroOuOrdemInvalidos_400DaListaSemArquivo(string rota, string? campo)
    {
        var equipe = await Equipe.CriarAsync(api);

        using var resposta = await equipe.GetAsync(rota);
        var lista = await equipe.EsperarAsync(HttpStatusCode.BadRequest, HttpMethod.Get, rota.Replace(".csv", string.Empty, StringComparison.Ordinal));

        var erro = await RecusaAsync(resposta, HttpStatusCode.BadRequest, rota);
        erro.GetProperty("type").GetString().Should().Be(lista.GetProperty("type").GetString()).And.EndWith("/validacao");
        erro.GetProperty("detail").GetString().Should().Be(lista.GetProperty("detail").GetString());
        if (campo is not null)
            erro.GetProperty("errors").GetRawText().Should().Be(lista.GetProperty("errors").GetRawText());
    }

    // ---- apoio ----

    /// <summary>Uma linha em cada listagem: cliente com contrato (SLA), solicitação, projeto e recorrência; o contrato vai à trilha.</summary>
    private static async Task<Guid> SemearUmaAsync(Equipe equipe, string nome = "Padaria Bom Grão")
    {
        var cliente = await ClienteAsync(equipe, nome);
        var contrato = await ContratoAsync(equipe, cliente);
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/solicitacoes", new
        {
            clienteId = cliente, contratoId = contrato, titulo = "Ajustar banner da campanha", prioridade = "ALTA",
        });
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/projetos", new
        {
            clienteId = cliente, nome = "Site novo", prazo = "2099-03-31", estimativaMinutos = 600,
        });
        await RecorrenciaAsync(equipe, cliente, "Fechamento mensal", "2030-01-01");
        return cliente;
    }

    /// <summary>O mesmo na empresa B, com nomes e etiqueta só dela e a pessoa só de B como responsável; devolve os Ids.</summary>
    private static async Task<DaOutra> SemearDaOutraAsync(Equipe b, Guid pessoaDeB)
    {
        var cliente = Id(await b.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", new
        {
            nome = "Cliente Exclusivo da B", etiquetas = EtiquetaDaB, responsavelId = pessoaDeB,
        }));
        var contrato = await ContratoAsync(b, cliente);
        var solicitacao = Id(await b.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/solicitacoes", new
        {
            clienteId = cliente, contratoId = contrato, titulo = "Pedido exclusivo da B", prioridade = "URGENTE", responsavelId = pessoaDeB,
        }));
        await b.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/inicio");
        var projeto = Id(await b.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/projetos", new
        {
            clienteId = cliente, nome = "Projeto exclusivo da B", prazo = "2099-01-31",
        }));
        var recorrencia = await RecorrenciaAsync(b, cliente, "Rotina exclusiva da B", "2030-01-01");
        var porEtiqueta = Id(await b.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/recorrencias", new
        {
            etiqueta = "etiqueta-da-b", tipoContrato = (string?)null,
            modelo = new { titulo = "Vistoria exclusiva da B", estimativaMinutos = 60, visivelCliente = false, checklist = Array.Empty<string>() },
            regra = new { periodicidade = "MENSAL", diaReferencia = 10, antecedenciaDias = 3, inicio = "2030-01-01" },
        }));
        return new DaOutra(cliente, contrato, [cliente, contrato, solicitacao, projeto, recorrencia, porEtiqueta, pessoaDeB]);
    }

    /// <summary>
    /// O Dono de B ganha vínculo de Dono em A (gravado direto, como o convite aceito) e troca o tenant ativo para A: a pessoa
    /// tem as duas empresas, e o token é o de A.
    /// </summary>
    private async Task<(Guid Pessoa, string Token)> VincularEmAAsync(Equipe a, Equipe b)
    {
        var pessoa = (await b.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu")).GetProperty("usuarioId").GetGuid();
        await using (var db = api.DaEquipe(a.TenantId))
        {
            var dono = (await db.Papeis.ToListAsync()).Single(p => p.Nome == Papel.NomeDono);
            db.Add(Vinculo.Criar(Guid.NewGuid(), pessoa, dono));
            await db.SaveChangesAsync();
        }

        using var http = api.NovoHttp();
        using var troca = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/v1/auth/tenant-ativo", UriKind.Relative))
        {
            Content = JsonContent.Create(new { tenantId = a.TenantId }),
        };
        troca.Headers.Authorization = new AuthenticationHeaderValue("Bearer", b.Dono);
        troca.Headers.Add("Cookie", $"acordu_refresh={b.RefreshDono}");
        using var resposta = await http.SendAsync(troca);
        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        var token = (await Equipe.JsonAsync(resposta)).GetProperty("accessToken").GetString()!;
        (await a.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu", token: token))
            .GetProperty("tenant").GetProperty("id").GetGuid().Should().Be(a.TenantId);
        return (pessoa, token);
    }

    /// <summary>
    /// Cinco linhas no filtro de cada listagem e uma fora dele; a consulta (filtro e ordem), as colunas pedidas no arquivo e
    /// os primeiros campos que cada item da lista JSON deve ter no arquivo.
    /// </summary>
    private async Task<(string Consulta, string Colunas, Func<JsonElement, string[]> Esperado)> SemearCincoAsync(Equipe equipe, string rota)
    {
        var cliente = await ClienteAsync(equipe, "Padaria Bom Grão");
        var outro = await ClienteAsync(equipe, "Oficina do Zé");
        switch (rota)
        {
            case "/api/v1/solicitacoes":
                foreach (var (titulo, prioridade) in new[] { ("Banner", "BAIXA"), ("Vitrine", "URGENTE"), ("Cardápio", "MEDIA"), ("Logo", "ALTA"), ("Site", "URGENTE") })
                    await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/solicitacoes", new { clienteId = cliente, titulo, prioridade });
                await SolicitacaoAsync(equipe, outro);
                return ($"clienteId={cliente}&ordem=-prioridade", "coluna=numero", i =>
                    [$"{i.GetProperty("numero").GetInt32()}", i.GetProperty("titulo").GetString()!, i.GetProperty("cliente").GetProperty("nome").GetString()!]);
            case "/api/v1/clientes":
                foreach (var nome in new[] { "Delta", "Alfa", "Echo", "Charlie", "Bravo" })
                    await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", new { nome, etiquetas = Varejo });
                return ("etiqueta=Varejo&ordem=-nome", "coluna=nome", i => [i.GetProperty("nome").GetString()!]);
            case "/api/v1/contratos":
                foreach (var nome in new[] { "Delta", "Alfa", "Echo", "Charlie", "Bravo" })
                    await ContratoAsync(equipe, await ClienteAsync(equipe, nome));
                var encerrado = await ContratoAsync(equipe, outro);
                await using (var db = api.DaEquipe(equipe.TenantId))
                    await db.Database.ExecuteSqlAsync($"UPDATE contratos SET status = 'ENCERRADO' WHERE id = {encerrado}");
                return ("status=ATIVO&ordem=-clienteNome", "coluna=cliente&coluna=vigencia", i =>
                    [i.GetProperty("clienteNome").GetString()!, Data(i.GetProperty("inicio"))]);
            case "/api/v1/projetos":
                foreach (var (nome, prazo) in new[] { ("P1", "2030-05-01"), ("P2", (string?)null), ("P3", "2030-01-01"), ("P4", "2030-03-01"), ("P5", null) })
                    await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/projetos", new { clienteId = cliente, nome, prazo });
                await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/projetos", new { clienteId = outro, nome = "Fora" });
                return ($"clienteId={cliente}&ordem=prazo", "coluna=nome", i =>
                    [i.GetProperty("nome").GetString()!, i.GetProperty("cliente").GetProperty("nome").GetString()!]);
            case "/api/v1/recorrencias":
                foreach (var (titulo, inicio) in new[] { ("R1", "2030-04-01"), ("R2", "2030-01-01"), ("R3", "2030-05-01"), ("R4", "2030-02-01"), ("R5", "2030-03-01") })
                    await RecorrenciaAsync(equipe, cliente, titulo, inicio);
                await RecorrenciaAsync(equipe, outro, "Fora", "2030-01-01");
                return ($"clienteId={cliente}&ordem=-proximaData", "coluna=titulo", i => [i.GetProperty("titulo").GetString()!]);
            default:
                foreach (var nome in new[] { "Delta", "Alfa", "Echo", "Charlie", "Bravo" })
                    await ContratoAsync(equipe, await ClienteAsync(equipe, nome));
                await SolicitacaoAsync(equipe, cliente);
                return ("acao=contrato.criacao&ordem=ocorridoEm", "coluna=item", i =>
                    [i.GetProperty("frase").GetString()!, $"Contrato {i.GetProperty("alvoId").GetGuid()}"]);
        }
    }

    private static async Task<Guid> RecorrenciaAsync(Equipe equipe, Guid cliente, string titulo, string inicio) =>
        Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/recorrencias", new
        {
            clienteId = cliente,
            modelo = new { titulo, estimativaMinutos = 60, visivelCliente = false, checklist = Array.Empty<string>() },
            regra = new { periodicidade = "MENSAL", diaReferencia = 15, antecedenciaDias = 3, inicio },
        }));

    private async Task<string> SessaoDeLinkAsync(Equipe equipe, Guid cliente)
    {
        var solicitacao = await SolicitacaoAsync(equipe, cliente);
        var contato = Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos", new
        {
            nome = "Carlos Prado", email = $"contato-{Guid.NewGuid():N}@bomgrao.com.br",
        }));
        var link = (await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/acessos-portal", new { contatoId = contato }))
            .GetProperty("link").GetString()!;
        using var http = api.NovoHttp();
        using var troca = await http.PostAsJsonAsync(
            new Uri("/api/v1/auth/portal/link", UriKind.Relative), new { token = TokenDoLink().Match(link).Groups[1].Value });
        troca.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await Equipe.JsonAsync(troca)).GetProperty("accessToken").GetString()!;
    }

    private static async Task<string> PapelSoComAsync(Equipe equipe, string nome, params string[] permissoes)
    {
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/papeis", new { nome, permissoes });
        return await equipe.ComPapelAsync(nome);
    }

    private static async Task<string> TextoAsync(Equipe equipe, string rota, string token)
    {
        using var resposta = await equipe.GetAsync(rota, token);
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, "{0}: {1}", rota, texto);
        return texto;
    }

    private static async Task<Arquivo> BaixarAsync(HttpClient http, string rota, string token)
    {
        using var pedido = new HttpRequestMessage(HttpMethod.Get, new Uri(rota, UriKind.Relative));
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var resposta = await http.SendAsync(pedido);
        var bytes = await resposta.Content.ReadAsByteArrayAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, "{0}: {1}", rota, Encoding.UTF8.GetString(bytes));
        return new Arquivo(resposta.Content.Headers.ContentType, resposta.Content.Headers.ContentDisposition, resposta.Headers.CacheControl, bytes);
    }

    private async Task<Arquivo> BaixarAsync(Equipe equipe, string rota, string? token = null)
    {
        using var http = api.NovoHttp();
        return await BaixarAsync(http, rota, token ?? equipe.Dono);
    }

    /// <summary>Linhas do arquivo, sem o BOM e sem a quebra final (os textos destes testes não têm ";", aspas nem quebra).</summary>
    private static string[][] Celulas(Arquivo arquivo) => [.. arquivo.Texto.Split("\r\n")[..^1].Select(l => l.Split(';'))];

    /// <summary>Recusa sem arquivo: Problem Details, sem <c>Content-Disposition</c>.</summary>
    private static async Task<JsonElement> RecusaAsync(HttpResponseMessage resposta, HttpStatusCode status, string pedido)
    {
        var corpo = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(status, "{0}: {1}", pedido, corpo);
        resposta.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json", pedido);
        resposta.Content.Headers.ContentDisposition.Should().BeNull(pedido);
        return JsonDocument.Parse(corpo).RootElement.Clone();
    }

    private static string[] L(params string[] campos) => campos;

    private static string Data(JsonElement data) =>
        DateOnly.Parse(data.GetString()!, CultureInfo.InvariantCulture).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static string NoFuso(JsonElement instante) =>
        TimeZoneInfo.ConvertTime(instante.GetDateTimeOffset(), SaoPaulo).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    [GeneratedRegex(@"/portal/l/([A-Za-z0-9_-]{43})$")]
    private static partial Regex TokenDoLink();

    private sealed record DaOutra(Guid Cliente, Guid Contrato, IReadOnlyList<Guid> Ids);

    private sealed record Arquivo(MediaTypeHeaderValue? Tipo, ContentDispositionHeaderValue? Disposicao, CacheControlHeaderValue? Cache, byte[] Bytes)
    {
        public string Texto => Encoding.UTF8.GetString(Bytes, 3, Bytes.Length - 3);
    }
}
