using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Api.Manutencao;
using Acordu.Domain.Entities;
using Acordu.Infrastructure.Persistence.Auditoria;
using Acordu.Infrastructure.Persistence.Clientes;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static Acordu.Api.FunctionalTests.Apoio.Anonimizacao;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F22, F22c, F22-68 a F22-74 (design D2): o comando que refaz as anonimizações num banco restaurado. O banco dos testes
/// faz o papel do restaurado, e a linha do log é escrita à mão com autor, número e instante de antes; em
/// <see cref="Refazer_CopiaRestauradaDeAntesDaAnonimizacao_IgualAPrimeiraVez"/> a cópia e a linha são de verdade.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class RefazerAnonimizacoesTests(ApiFixture api)
{
    private const string Nome = "Marina Souza";
    private const string Portal = "/api/v1/portal";
    private const string Operadores = "operacao@fornecedor.test";
    private static readonly DateTimeOffset Original = new(2026, 10, 1, 9, 30, 15, 123, TimeSpan.Zero);

    private static async Task<Guid> ContaAsync(Equipe equipe, string token) =>
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu", token: token)).GetProperty("usuarioId").GetGuid();

    private static async Task<Guid> ContatoAsync(Equipe equipe, Guid cliente, string nome = Nome) =>
        Id(await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos",
            new { nome, email = $"contato-{Guid.NewGuid():N}@bomgrao.com.br" }));

    private static string Linha(Guid empresa, Guid cliente, Guid contato, Guid autor, int numero = 1, DateTimeOffset? em = null) =>
        $"Contato anonimizado: empresa={empresa} cliente={cliente} contato={contato} autor={autor} numero={numero} em={em ?? Original:O}";

    /// <summary>O comando no processo dos testes, com as duas variáveis dadas.</summary>
    private async Task<(int Codigo, string Saida, string Erros)> RodarAsync(
        IEnumerable<string> linhas, string? operadores = Operadores, string? conexao = null, params string[] opcoes)
    {
        var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Acordu"] = conexao ?? api.Conexao,
            ["Operacao:Operadores"] = operadores,
        }).Build();
        using var entrada = new StringReader(string.Join('\n', linhas));
        using var saida = new StringWriter();
        using var erros = new StringWriter();
        var codigo = await ComandoRefazerAnonimizacoes.ExecutarAsync(
            [ComandoRefazerAnonimizacoes.Nome, .. opcoes], configuracao, entrada, saida, erros);
        return (codigo, saida.ToString(), erros.ToString());
    }

    private async Task<List<RegistroAuditoria>> TrilhaAsync(Guid tenantId, string? conexao = null)
    {
        await using var db = api.DaEquipe(tenantId, conexao);
        return await db.Set<RegistroAuditoria>().AsNoTracking().Where(r => r.Acao == "contato.anonimizacao").OrderBy(r => r.OcorridoEm).ToListAsync();
    }

    [Fact] // F22-68, F22-69, F22-70: pg_dump, anonimização pela rota, pg_restore e a linha que o log da Api escreveu
    public async Task Refazer_CopiaRestauradaDeAntesDaAnonimizacao_IgualAPrimeiraVez()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: Nome);
        var conta = await ContaAsync(equipe, contato.Token);
        await EncherContaAsync(api, conta);
        await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/solicitacoes/{await SolicitacaoAsync(equipe, cliente)}/acessos-portal",
            new { contatoId = contato.Id });
        var copia = await api.CopiarBancoAsync();
        api.Relogio.Agora = api.Relogio.Agora.AddMinutes(7);
        var (app, logs) = await ApiQueParaAoGravarAsync(api, _ => false, _ => Task.CompletedTask);
        await using (app)
        {
            using var resposta = await PedirAsync(app.GetTestClient(), equipe.Dono, cliente, contato.Id);
            resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        (await FotoAsync(api, copia, equipe.TenantId, conta)).Should().Contain(Nome).And.Contain(contato.Email, "a cópia é de antes");

        var feita = await RodarAsync(Linhas(logs), conexao: copia);

        feita.Codigo.Should().Be(0, feita.Saida + feita.Erros);
        feita.Saida.Should().Contain($"refeita: empresa={equipe.TenantId} cliente={cliente} contato={contato.Id} numero=1");
        var refeito = await FotoAsync(api, copia, equipe.TenantId, conta);
        SemVersao(refeito, "contato ").Should().Be(SemVersao(await FotoAsync(api, equipe.TenantId, conta), "contato "));
        refeito.Should().NotContain(Nome).And.NotContain(contato.Email);
        refeito.Split('\n').Should().NotContain(l => l.StartsWith("vinculo ", StringComparison.Ordinal) && l.Contains(cliente.ToString(), StringComparison.Ordinal))
            .And.NotContain(l => l.StartsWith("link ", StringComparison.Ordinal) && l.Contains("\"revogado_em\": null", StringComparison.Ordinal));
        (await FotoDaContaAsync(api, conta, copia)).Should().BeEmpty();
        var (daCopia, daPrimeira) = ((await TrilhaAsync(equipe.TenantId, copia)).Single(), (await TrilhaAsync(equipe.TenantId)).Single());
        daCopia.Should().BeEquivalentTo(daPrimeira, o => o.Excluding(r => r.Id).Excluding(r => r.Ip));
        daCopia.Ip.Should().BeNull();

        var deNovo = await RodarAsync(Linhas(logs), conexao: copia);
        deNovo.Codigo.Should().Be(0);
        deNovo.Saida.Should().Contain("já estava: ").And.NotContain("refeita: ");
        (await FotoAsync(api, copia, equipe.TenantId, conta)).Should().Be(refeito);

        static string SemVersao(string foto, string tipo) => string.Join('\n', foto.Split('\n')
            .Where(l => l.StartsWith(tipo, StringComparison.Ordinal)).Select(l => l[..(l.LastIndexOf('}') + 1)]));
    }

    [Fact] // F22-69 (F22-25): a conta com uso em outra empresa fica, e o comando não diz
    public async Task Refazer_ContaComUsoEmOutraEmpresa_FicaECortaSoOAcessoDaqui()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: Nome);
        var outra = await Equipe.CriarAsync(api);
        var la = await ContatosDoPortal.CriarAsync(api, outra, await ClienteAsync(outra), nome: Nome, email: contato.Email);
        var antes = await FotoAsync(api, outra.TenantId);
        var linha = Linha(equipe.TenantId, cliente, contato.Id, Guid.NewGuid());

        var feita = await RodarAsync([linha]);

        feita.Should().Be((0, $"refeita: empresa={equipe.TenantId} cliente={cliente} contato={contato.Id} numero=1{Environment.NewLine}"
            + $"Total: 1. Refeitas: 1. Já estavam: 0. Não existem: 0. Falharam: 0.{Environment.NewLine}", string.Empty));
        await equipe.EsperarAsync(HttpStatusCode.Unauthorized, HttpMethod.Get, $"{Portal}/eu", token: contato.Token);
        await outra.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Portal}/eu", token: la.Token);
        (await FotoAsync(api, outra.TenantId)).Should().Be(antes);
    }

    [Theory] // F22-83, F22-69: a conta de contatos de duas empresas, os dois no log, em qualquer ordem
    [InlineData(false)]
    [InlineData(true)]
    public async Task Refazer_DoisContatosDaMesmaContaEmEmpresasDiferentes_ContaApagadaNaUltimaLinha(bool aoContrario)
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: Nome);
        var conta = await ContaAsync(equipe, contato.Token);
        var outra = await Equipe.CriarAsync(api);
        var deLa = await ClienteAsync(outra);
        var la = await ContatosDoPortal.CriarAsync(api, outra, deLa, nome: Nome, email: contato.Email);
        string[] linhas =
        [
            Linha(equipe.TenantId, cliente, contato.Id, Guid.NewGuid()),
            Linha(outra.TenantId, deLa, la.Id, Guid.NewGuid(), em: Original.AddDays(1)),
        ];
        if (aoContrario)
            Array.Reverse(linhas);

        (await RodarAsync(linhas[..1])).Codigo.Should().Be(0);
        (await FotoDaContaAsync(api, conta)).Should().Contain("conta {", "o outro contato ainda está vivo");
        var feita = await RodarAsync(linhas);

        feita.Codigo.Should().Be(0, feita.Saida + feita.Erros);
        feita.Saida.Should().Contain("Total: 2. Refeitas: 1. Já estavam: 1.");
        (await FotoDaContaAsync(api, conta)).Should().BeEmpty();
        foreach (var (dona, id, qual) in new[] { (equipe, cliente, contato.Id), (outra, deLa, la.Id) })
            (await Anonimizacao.ContatoAsync(api, dona, id, qual)).Nome.Should().Be("Contato removido 1");
    }

    [Theory] // F22-69 com a lista de operadores: a conta do operador que também é contato fica; sem ela, sairia
    [InlineData(true)]
    [InlineData(false)]
    public async Task Refazer_ContaDeOperador_SoFicaPelaLista(bool naLista)
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: Nome);
        var conta = await ContaAsync(equipe, contato.Token);
        var linha = Linha(equipe.TenantId, cliente, contato.Id, Guid.NewGuid());

        var feita = naLista
            ? await RodarAsync([linha], operadores: $"{Operadores}; {contato.Email.ToUpperInvariant()}")
            : await RodarAsync([linha], operadores: null, opcoes: ComandoRefazerAnonimizacoes.SemOperadores);

        feita.Codigo.Should().Be(0, feita.Saida + feita.Erros);
        (await FotoDaContaAsync(api, conta)).Contains("conta {", StringComparison.Ordinal).Should().Be(naLista);
    }

    [Fact] // F22-68, F22-71
    public async Task Refazer_InexistentesEMalformadasNoMeio_AsOutrasSaoRefeitasEASaidaNaoTemDadoPessoal()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        var (cliente, daOutra) = (await ClienteAsync(equipe), await ClienteAsync(outra));
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: Nome);
        var ultimo = await ContatoAsync(equipe, cliente, "Rita Alves");
        var (autor, sumiu) = (Guid.NewGuid(), Guid.NewGuid());
        var fotoDaOutra = await FotoAsync(api, outra.TenantId);
        string[] linhas =
        [
            "\uFEFF" + Linha(sumiu, cliente, contato.Id, autor) + "\r",
            Linha(equipe.TenantId, sumiu, contato.Id, autor),
            Linha(equipe.TenantId, daOutra, contato.Id, autor),
            Linha(equipe.TenantId, cliente, sumiu, autor),
            "",
            $"Pedido de {Nome}, {contato.Email}",
            // Um trecho no formato dentro de outro texto não vale: pode ter sido escrito por alguém.
            "Falha: " + Linha(equipe.TenantId, cliente, ultimo, autor),
            Linha(equipe.TenantId, cliente, contato.Id, autor) + "\r",
            Linha(equipe.TenantId, cliente, ultimo, autor, 2, Original.AddMinutes(1)),
        ];

        var feita = await RodarAsync(linhas);

        feita.Codigo.Should().Be(1, "as malformadas contam como falha");
        feita.Saida.ReplaceLineEndings("\n").TrimEnd().Split('\n').Should().BeEquivalentTo(
            $"não existe a empresa: empresa={sumiu} cliente={cliente} contato={contato.Id}",
            $"não existe o cliente: empresa={equipe.TenantId} cliente={sumiu} contato={contato.Id}",
            $"não existe o cliente: empresa={equipe.TenantId} cliente={daOutra} contato={contato.Id}",
            $"não existe o contato: empresa={equipe.TenantId} cliente={cliente} contato={sumiu}",
            "falhou: a linha 6 da entrada não está no formato do registro",
            "falhou: a linha 7 da entrada não está no formato do registro",
            $"refeita: empresa={equipe.TenantId} cliente={cliente} contato={contato.Id} numero=1",
            $"refeita: empresa={equipe.TenantId} cliente={cliente} contato={ultimo} numero=2",
            "Total: 8. Refeitas: 2. Já estavam: 0. Não existem: 4. Falharam: 2.");
        (feita.Saida + feita.Erros).Should().NotContain(Nome).And.NotContain(contato.Email).And.NotContain("Rita").And.NotContain(autor.ToString());
        (await FotoAsync(api, outra.TenantId)).Should().Be(fotoDaOutra);
        (await TrilhaAsync(equipe.TenantId)).Select(r => (r.UsuarioId, r.AlvoId, r.OcorridoEm)).Should().Equal(
            (autor, contato.Id, Original), (autor, ultimo, Original.AddMinutes(1)));
        // O autor pode ter entrado depois da cópia: a trilha abre mesmo sem a conta dele.
        (await TrilhasAsync(equipe)).Should().Be(2);
        (await RodarAsync(linhas.Where((_, i) => i is not (5 or 6)))).Codigo.Should().Be(0, "o que não existe não é falha");
    }

    [Fact] // F22-70: feita pela rota, o comando não muda nada
    public async Task Refazer_JaEstavaNaCopia_NadaMudaNemNaTrilha()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var contato = await ContatoAsync(equipe, cliente);
        await AnonimizarAsync(equipe, cliente, contato);
        var antes = await FotoAsync(api, equipe.TenantId);

        var feita = await RodarAsync([Linha(equipe.TenantId, cliente, contato, Guid.NewGuid(), 7)]);

        feita.Codigo.Should().Be(0);
        feita.Saida.Should().StartWith($"já estava: empresa={equipe.TenantId} cliente={cliente} contato={contato}");
        (await FotoAsync(api, equipe.TenantId)).Should().Be(antes);
    }

    [Fact] // F22-68, F22-70: o log pode trazer linhas repetidas e fora de ordem
    public async Task Refazer_MuitasLinhasRepetidasEForaDeOrdem_CadaUmaRefeitaUmaVezComOSeuNumero()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var contatos = new List<Guid>();
        for (var i = 0; i < 25; i++)
            contatos.Add(await ContatoAsync(equipe, cliente));
        var linhas = contatos
            .Select((id, i) => Linha(equipe.TenantId, cliente, id, Guid.NewGuid(), i + 1, Original.AddMinutes(i)))
            .Reverse()
            .ToList();

        var feita = await RodarAsync([.. linhas, .. linhas]);

        feita.Codigo.Should().Be(0, feita.Saida + feita.Erros);
        feita.Saida.Should().Contain("Total: 50. Refeitas: 25. Já estavam: 25. Não existem: 0. Falharam: 0.")
            .And.NotContain("outro número");
        for (var i = 0; i < contatos.Count; i++)
            (await Anonimizacao.ContatoAsync(api, equipe, cliente, contatos[i])).Nome.Should().Be($"Contato removido {i + 1}");
        (await TrilhaAsync(equipe.TenantId)).Should().HaveCount(25);
    }

    [Theory] // F22-73, com a conta, o convite, o link e o vínculo na mesma empresa
    [InlineData("VENCIDA")]
    [InlineData("CANCELADA")]
    public async Task Refazer_EmpresaSoLeitura_RefeitaEAEmpresaContinuaSoLeituraParaAEquipe(string situacao)
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: Nome);
        var conta = await ContaAsync(equipe, contato.Token);
        await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/solicitacoes/{await SolicitacaoAsync(equipe, cliente)}/acessos-portal",
            new { contatoId = contato.Id });
        var convidado = await ContatoAsync(equipe, cliente, "Rita Alves");
        await equipe.EsperarAsync(
            HttpStatusCode.Accepted, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos/{convidado}/acesso-portal", new { escopoPortal = "PROPRIAS" });
        var colega = await ContatoAsync(equipe, cliente, "João Prado");
        var desde = api.Relogio.Agora.ToUniversalTime();
        await using (var db = api.DaEquipe(equipe.TenantId))
            await db.Database.ExecuteSqlAsync(
                $"UPDATE tenants SET situacao = {situacao}, somente_leitura_desde = {desde} WHERE id = {equipe.TenantId}");

        var feita = await RodarAsync(
            [Linha(equipe.TenantId, cliente, contato.Id, Guid.NewGuid()), Linha(equipe.TenantId, cliente, convidado, Guid.NewGuid(), 2)]);

        feita.Codigo.Should().Be(0, feita.Saida + feita.Erros);
        (await FotoAsync(api, equipe.TenantId, conta)).Should().NotContain(Nome).And.NotContain(contato.Email).And.NotContain("Rita Alves");
        (await FotoDaContaAsync(api, conta)).Should().BeEmpty();
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            (await db.ConvitesPortal.AnyAsync(c => c.AceitoEm == null && c.RevogadoEm == null)).Should().BeFalse();
            (await db.AcessosPortal.AnyAsync(a => a.RevogadoEm == null)).Should().BeFalse();
            (await db.Tenants.SingleAsync()).SomenteLeitura.Should().BeTrue();
        }

        var recusa = await equipe.EsperarAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Post, Rota(cliente, colega));
        recusa.GetProperty("type").GetString().Should().EndWith("/empresa-somente-leitura", "F22-43 continua valendo");
    }

    [Fact] // F22-74: o primeiro, cadastrado depois da cópia, não existe nela
    public async Task Refazer_OPrimeiroNaoExisteNaCopia_OSegundoVoltaComONumeroDele()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var (segundo, terceiro) = (await ContatoAsync(equipe, cliente), await ContatoAsync(equipe, cliente));

        var feita = await RodarAsync(
        [
            Linha(equipe.TenantId, cliente, Guid.NewGuid(), Guid.NewGuid(), 1),
            Linha(equipe.TenantId, cliente, segundo, Guid.NewGuid(), 2),
        ]);

        feita.Codigo.Should().Be(0);
        (await Anonimizacao.ContatoAsync(api, equipe, cliente, segundo)).Nome.Should().Be("Contato removido 2");
        // A próxima pela rota segue do maior, sem ocupar o que falta.
        (await AnonimizarAsync(equipe, cliente, terceiro)).GetProperty("nome").GetString().Should().Be("Contato removido 3");
    }

    [Fact] // Design D2, "Número já usado": alguém anonimizou no banco restaurado antes do comando
    public async Task Refazer_NumeroJaUsado_RecebeOProximoSemTomarODeOutraLinha()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var (antes, um, dois) = (await ContatoAsync(equipe, cliente), await ContatoAsync(equipe, cliente), await ContatoAsync(equipe, cliente));
        await AnonimizarAsync(equipe, cliente, antes);

        var feita = await RodarAsync(
            [Linha(equipe.TenantId, cliente, um, Guid.NewGuid(), 1), Linha(equipe.TenantId, cliente, dois, Guid.NewGuid(), 2)]);

        feita.Codigo.Should().Be(0);
        feita.Saida.Should().Contain($"refeita com outro número: empresa={equipe.TenantId} cliente={cliente} contato={um} numero=3 (o 1 já era de outro contato)");
        (await Anonimizacao.ContatoAsync(api, equipe, cliente, dois)).Nome.Should().Be("Contato removido 2");
        var refeito = await Anonimizacao.ContatoAsync(api, equipe, cliente, um);
        (refeito.Nome, refeito.AnonimizadoEm).Should().Be(("Contato removido 3", Original));
    }

    [Fact] // F22-71: uma transação por linha; a que falha fica como estava e não para as outras
    public async Task Refazer_FalhaNoBancoNumaLinha_AsOutrasSaoRefeitasECodigoUm()
    {
        var equipe = await Equipe.CriarAsync(api);
        var (preso, livre) = (await ClienteAsync(equipe), await ClienteAsync(equipe, "Oficina do Zé"));
        var (primeiro, segundo) = (await ContatosDoPortal.CriarAsync(api, equipe, preso, nome: Nome), await ContatoAsync(equipe, livre));
        var conexao = new NpgsqlConnectionStringBuilder(api.Conexao) { Options = "-c lock_timeout=500" }.ConnectionString;
        string[] linhas = [Linha(equipe.TenantId, preso, primeiro.Id, Guid.NewGuid()), Linha(equipe.TenantId, livre, segundo, Guid.NewGuid())];
        var antes = await Anonimizacao.ContatoAsync(api, equipe, preso, primeiro.Id);

        (int Codigo, string Saida, string Erros) feita;
        await using (var db = api.DaEquipe(equipe.TenantId))
        await using (await db.Database.BeginTransactionAsync())
        {
            await db.Database.ExecuteSqlAsync($"SELECT 1 FROM clientes WHERE id = {preso} FOR UPDATE");
            feita = await RodarAsync(linhas, conexao: conexao);
        }

        feita.Codigo.Should().Be(1);
        feita.Saida.Should().MatchRegex($"falhou: empresa={equipe.TenantId} cliente={preso} contato={primeiro.Id} \\(\\w+ 55P03\\)")
            .And.Contain($"refeita: empresa={equipe.TenantId} cliente={livre}").And.NotContain(Nome).And.NotContain(primeiro.Email);
        (await Anonimizacao.ContatoAsync(api, equipe, preso, primeiro.Id)).Should().BeEquivalentTo(antes);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Portal}/eu", token: primeiro.Token);
        (await RodarAsync(linhas)).Codigo.Should().Be(0, "repetir refaz a que faltou");
        (await TrilhaAsync(equipe.TenantId)).Should().HaveCount(2);
    }

    [Theory] // F22-72: sem o que precisa, termina com erro e não muda nada
    [InlineData("sem conexão", "ConnectionStrings__Acordu")]
    [InlineData("conexão que não abre", "Não deu para ler o banco")]
    [InlineData("conexão malformada", "inválida")]
    [InlineData("sem operadores", "--sem-operadores")]
    [InlineData("operadores inválidos", "Operacao__Operadores")]
    [InlineData("operadores e a opção", "não combina")]
    [InlineData("opção desconhecida", "Uso:")]
    [InlineData("sem entrada", "Nenhuma linha")]
    [InlineData("banco sem as migrations", "migration")]
    public async Task Refazer_UsoOuConfiguracaoErrados_CodigoDoisSemMudarNada(string caso, string motivo)
    {
        const string Segredo = "senha-que-nao-sai";
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var contato = await ContatoAsync(equipe, cliente);
        var antes = await FotoAsync(api, equipe.TenantId);
        string[] linhas = [Linha(equipe.TenantId, cliente, contato, Guid.NewGuid())];

        var feita = caso switch
        {
            "sem conexão" => await RodarAsync(linhas, conexao: " "),
            "conexão que não abre" => await RodarAsync(linhas, conexao: $"Host=127.0.0.1;Port=1;Database=x;Username=x;Password={Segredo}"),
            "conexão malformada" => await RodarAsync(linhas, conexao: $"postgresql://x:{Segredo}@host/acordu"),
            "sem operadores" => await RodarAsync(linhas, operadores: " "),
            "operadores inválidos" => await RodarAsync(linhas, operadores: Segredo),
            "operadores e a opção" => await RodarAsync(linhas, opcoes: ComandoRefazerAnonimizacoes.SemOperadores),
            "opção desconhecida" => await RodarAsync(linhas, opcoes: "--" + Segredo),
            "sem entrada" => await RodarAsync(["", " "]),
            _ => await RodarAsync(linhas, conexao: new NpgsqlConnectionStringBuilder(api.Conexao) { Database = "template1", Pooling = false }.ConnectionString),
        };

        feita.Codigo.Should().Be(2);
        feita.Saida.Should().BeEmpty();
        feita.Erros.Should().Contain(motivo).And.Contain("Nada foi mudado.").And.NotContain(Segredo);
        (await FotoAsync(api, equipe.TenantId)).Should().Be(antes);
    }

    [Fact] // F22-68, F22-72: o binário da Api, só com as duas variáveis; sem elas, erro
    public async Task Refazer_PeloBinarioSoComAsDuasVariaveis_RefazETermina()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: Nome);
        var emails = api.Emails.Para(contato.Email).Count;
        var linha = Linha(equipe.TenantId, cliente, contato.Id, Guid.NewGuid());

        var semNada = await ProcessoAsync(linha, []);
        var feita = await ProcessoAsync(linha, new() { ["ConnectionStrings__Acordu"] = api.Conexao, ["Operacao__Operadores"] = Operadores });

        semNada.Codigo.Should().Be(2);
        semNada.Erros.Should().Contain("ConnectionStrings__Acordu");
        feita.Codigo.Should().Be(0, feita.Saida + feita.Erros);
        feita.Erros.Should().BeEmpty();
        feita.Saida.ReplaceLineEndings("\n").TrimEnd().Split('\n').Should().Equal(
            $"refeita: empresa={equipe.TenantId} cliente={cliente} contato={contato.Id} numero=1",
            "Total: 1. Refeitas: 1. Já estavam: 0. Não existem: 0. Falharam: 0.");
        (await Anonimizacao.ContatoAsync(api, equipe, cliente, contato.Id)).Nome.Should().Be(Rotulo);
        api.Emails.Para(contato.Email).Should().HaveCount(emails);
    }

    [Fact] // F22-68: nada vai à outbox, de onde a Api enviaria e-mail ao reabrir
    public async Task Refazer_ContatoComAcesso_NadaNaOutboxNemNoFeed()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: Nome);
        var antes = await ContagensAsync();

        (await RodarAsync([Linha(equipe.TenantId, cliente, contato.Id, Guid.NewGuid())])).Codigo.Should().Be(0);

        (await ContagensAsync()).Should().Be(antes);

        async Task<(int, int, int)> ContagensAsync()
        {
            await using var db = api.DaEquipe(equipe.TenantId);
            return (
                await db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM outbox_mensagens WHERE tenant_id = {equipe.TenantId}").SingleAsync(),
                await db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM atividades WHERE tenant_id = {equipe.TenantId}").SingleAsync(),
                await db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM notificacoes WHERE tenant_id = {equipe.TenantId}").SingleAsync());
        }
    }

    [Fact] // F22-72
    public async Task Rotas_QualquerPessoaOuOTokenDosJobs_NenhumaRefaz()
    {
        var rotas = api.App.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Select(e => e.RoutePattern.RawText ?? string.Empty).ToList();
        rotas.Should().NotBeEmpty();
        rotas.Where(r => r.Contains("anonimiza", StringComparison.OrdinalIgnoreCase) || r.Contains("refazer", StringComparison.OrdinalIgnoreCase))
            .Should().OnlyContain(r => r.EndsWith("/contatos/{contatoId:guid}/anonimizacao", StringComparison.Ordinal));

        var equipe = await Equipe.CriarAsync(api);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, await ClienteAsync(equipe));
        string?[] quem = [null, equipe.Dono, contato.Token, await OperadorDaOperacao.TokenAsync(api), "jobs"];
        foreach (var caminho in new[]
                 {
                     "/refazer-anonimizacoes", "/internal/refazer-anonimizacoes", "/internal/jobs/refazer-anonimizacoes",
                     "/api/v1/refazer-anonimizacoes", "/api/v1/operacao/refazer-anonimizacoes",
                 })
        {
            foreach (var token in quem)
            {
                foreach (var metodo in new[] { HttpMethod.Get, HttpMethod.Post })
                {
                    using var http = api.NovoHttp();
                    using var pedido = new HttpRequestMessage(metodo, new Uri(caminho, UriKind.Relative));
                    if (token == "jobs")
                        pedido.Headers.Add("X-Job-Token", ApiFixture.TokenJobs);
                    else if (token is not null)
                        pedido.Headers.Authorization = new("Bearer", token);
                    using var resposta = await http.SendAsync(pedido);
                    resposta.StatusCode.Should().Be(HttpStatusCode.NotFound, "{0} {1}", metodo, caminho);
                }
            }
        }
    }

    /// <summary>O binário da Api num processo com o ambiente limpo: só o que o .NET precisa e as variáveis dadas.</summary>
    private static async Task<(int Codigo, string Saida, string Erros)> ProcessoAsync(string entrada, Dictionary<string, string> variaveis)
    {
        var inicio = new ProcessStartInfo(Environment.ProcessPath!.EndsWith("dotnet", StringComparison.Ordinal) ? Environment.ProcessPath : "dotnet")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = AppContext.BaseDirectory,
        };
        inicio.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "Acordu.Api.dll"));
        inicio.ArgumentList.Add(ComandoRefazerAnonimizacoes.Nome);
        foreach (var chave in inicio.Environment.Keys.Where(k => k is not ("PATH" or "HOME" or "DOTNET_ROOT" or "TMPDIR")).ToList())
            inicio.Environment.Remove(chave);
        foreach (var (chave, valor) in variaveis)
            inicio.Environment[chave] = valor;
        using var processo = Process.Start(inicio)!;
        var (saida, erros) = (processo.StandardOutput.ReadToEndAsync(), processo.StandardError.ReadToEndAsync());
        await processo.StandardInput.WriteLineAsync(entrada);
        processo.StandardInput.Close();
        using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try
        {
            await processo.WaitForExitAsync(limite.Token);
        }
        catch (OperationCanceledException)
        {
            processo.Kill(entireProcessTree: true);
            throw new TimeoutException("O comando não terminou.");
        }

        return (processo.ExitCode, await saida, await erros);
    }
}
