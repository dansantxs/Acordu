using System.Text.Json;
using Acordu.Application.Auditoria;
using Acordu.Application.Common;
using Acordu.Application.Common.Csv;

namespace Acordu.Application.UnitTests.Auditoria;

/// <summary>
/// Colunas da trilha no CSV (design do F19, §1.2 e D5): Quando no fuso da empresa, Quem, O que (a frase) e Item; nenhum
/// campo leva o IP nem os campos alterados dos Detalhes (F19-63); cabeçalhos do catálogo sem repetir (F19-28).
/// </summary>
public sealed class CsvAuditoriaTests
{
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    private static readonly ContextoCsv Contexto = new(SaoPaulo, new DateOnly(2026, 12, 17));

    private static readonly JsonElement Dados = JsonDocument.Parse("""{"campos":{"titulo":{"antes":"Segredo antigo","depois":"Banner"}}}""").RootElement;

    private static RegistroAuditoriaDto Registro(
        string? alvoTipo = "solicitacao", Guid? alvoId = null, Referencia? usuario = null, string frase = "editou a solicitação") =>
        new(Guid.NewGuid(), new DateTimeOffset(2026, 12, 18, 1, 30, 0, TimeSpan.Zero), "solicitacao.edicao", frase, usuario,
            alvoTipo, alvoId ?? Guid.NewGuid(), Dados, "203.0.113.7");

    private static string Arquivo(params LinhaAuditoriaCsv[] linhas) =>
        CsvAuditoria.Catalogo.Escrever(CsvAuditoria.Catalogo.Colunas, linhas, Contexto).ToString();

    [Fact] // F19-28 (catálogo)
    public void Catalogo_TodasAsColunas_CabecalhosDoDesignSemRepetir()
    {
        CsvAuditoria.Catalogo.Ids.Should().Equal("ocorridoEm", "quem", "oQue", "item");
        CsvAuditoria.Catalogo.Fixa.Should().Be("oQue");
        var cabecalhos = CsvAuditoria.Catalogo.Colunas.SelectMany(c => c.Cabecalhos).ToList();
        cabecalhos.Should().Equal("Quando", "Quem", "O que", "Item");
        cabecalhos.Should().OnlyHaveUniqueItems();
    }

    [Fact] // F19-63: Quando no fuso, Quem, a frase e o Item; sem o IP nem os campos alterados
    public void Escrever_RegistroComIpEDados_SemIpNemDadosNoArquivo()
    {
        var arquivo = Arquivo(new LinhaAuditoriaCsv(Registro(usuario: new Referencia(Guid.NewGuid(), "Ana Lima")), 42));

        arquivo.Should().Be("Quando;Quem;O que;Item\r\n17/12/2026 22:30;Ana Lima;editou a solicitação;Solicitação #42\r\n");
        arquivo.Should().NotContain("203.0.113.7").And.NotContain("Segredo antigo").And.NotContain("campos");
    }

    [Fact] // a tela diz "Sistema" quando não há pessoa (job ou link do portal)
    public void Escrever_SemUsuario_QuemSistema() =>
        Arquivo(new LinhaAuditoriaCsv(Registro(), 7)).Split("\r\n")[1].Split(';')[1].Should().Be("Sistema");

    [Fact] // F19-30: a frase e o nome vão como texto de quem usa (apóstrofo contra fórmula)
    public void Escrever_NomeEFraseComFormula_ApostrofoNaFrente() =>
        Arquivo(new LinhaAuditoriaCsv(Registro(usuario: new Referencia(Guid.NewGuid(), "=Ana"), frase: "@editou"), 7))
            .Split("\r\n")[1].Should().Be("17/12/2026 22:30;'=Ana;'@editou;Solicitação #7");

    [Fact] // notas do arquiteto, premissa 7: tipo e número na solicitação; tipo e Id nos demais; sem alvo, vazio
    public void Item_CadaAlvo_TipoENumeroOuId()
    {
        var id = Guid.NewGuid();

        CsvAuditoria.Item(new LinhaAuditoriaCsv(Registro("solicitacao", id), 42)).Should().Be("Solicitação #42");
        CsvAuditoria.Item(new LinhaAuditoriaCsv(Registro("solicitacao", id), null)).Should().Be($"Solicitação {id}");
        CsvAuditoria.Item(new LinhaAuditoriaCsv(Registro("contrato", id), null)).Should().Be($"Contrato {id}");
        CsvAuditoria.Item(new LinhaAuditoriaCsv(Registro("usuario", id), null)).Should().Be($"Pessoa {id}");
        CsvAuditoria.Item(new LinhaAuditoriaCsv(Registro("tipo-novo", id), null)).Should().Be($"tipo-novo {id}");
        CsvAuditoria.Item(new LinhaAuditoriaCsv(Registro(null) with { AlvoId = null }, null)).Should().BeNull();
    }

    [Fact] // a mesma leitura da lista; os números só das solicitações citadas, numa leitura, e só se houver
    public async Task LerAsync_RegistrosDeSolicitacaoEOutros_NumerosNumaLeituraSoDasSolicitacoes()
    {
        var solicitacao = Guid.NewGuid();
        var contrato = Guid.NewGuid();
        var consultas = new Consultas([Registro("solicitacao", solicitacao), Registro("contrato", contrato), Registro("solicitacao", solicitacao)])
        {
            Numeros = { [solicitacao] = 42, [contrato] = 99 },
        };
        var filtro = new FiltroAuditoria(new DateOnly(2026, 12, 1), null, null, null, null, "ocorridoEm");

        var lidas = await CsvAuditoria.LerAsync(consultas, filtro, Paginacao.Exportacao(11));
        consultas.Itens = [Registro("contrato", contrato)];
        var semSolicitacao = await CsvAuditoria.LerAsync(consultas, filtro, Paginacao.Exportacao(11));

        consultas.Filtro.Should().BeSameAs(filtro);
        lidas.Itens.Select(l => l.NumeroSolicitacao).Should().Equal(42, null, 42);
        consultas.Pedidos.Should().ContainSingle().Which.Should().Equal(solicitacao);
        semSolicitacao.Itens.Should().ContainSingle().Which.NumeroSolicitacao.Should().BeNull();
    }

    private sealed class Consultas(RegistroAuditoriaDto[] itens) : IConsultasAuditoria
    {
        public RegistroAuditoriaDto[] Itens { get; set; } = itens;

        public Dictionary<Guid, int> Numeros { get; } = [];

        public List<IReadOnlyCollection<Guid>> Pedidos { get; } = [];

        public FiltroAuditoria? Filtro { get; private set; }

        public Task<ResultadoPaginado<RegistroAuditoriaDto>> ListarAsync(
            FiltroAuditoria filtro, Paginacao paginacao, CancellationToken cancellationToken = default)
        {
            Filtro = filtro;
            return Task.FromResult(new ResultadoPaginado<RegistroAuditoriaDto>(Itens, 1, paginacao.TamanhoPagina, Itens.Length));
        }

        public Task<IReadOnlyDictionary<Guid, int>> NumerosDasSolicitacoesAsync(
            IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default)
        {
            Pedidos.Add(ids);
            return Task.FromResult<IReadOnlyDictionary<Guid, int>>(ids.Where(Numeros.ContainsKey).ToDictionary(i => i, i => Numeros[i]));
        }
    }
}
