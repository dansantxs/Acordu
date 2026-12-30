using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Domain.Entities;
using Acordu.Infrastructure.Persistence.Auditoria;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F22, F22a (design D1, D3 e D6; convenções §1, "Nome de autor"): depois da anonimização, tudo o que o contato fez
/// sai com o rótulo, para a equipe e para o colega no portal, e nada liga o rótulo à conta que ele usava. A rota da ação é do
/// F22b: aqui o contato é anonimizado pelo domínio.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class HistoricoDoContatoAnonimizadoTests(ApiFixture api)
{
    private const string NoCadastro = "Marina Souza";
    private const string NaConta = "Mari da Padaria";
    private const string Rotulo = "Contato removido 1";
    private const string SenhaNova = ContatosDoPortal.Senha + "-nova";
    private const string Portal = "/api/v1/portal";
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\nproposta assinada");

    /// <summary>O contato com a conta de nome diferente do cadastro, um colega, e a solicitação que ele abriu pelo portal.</summary>
    private sealed record Cenario(
        Equipe Equipe, Guid Cliente, ContatoComAcesso Contato, Guid Conta, ContatoComAcesso Colega, Guid Solicitacao, int Numero, Guid Entrega);

    /// <summary>
    /// Ele abre a solicitação com anexo e responde pela conta, por link e por e-mail; lê a entrega, aprova a solicitação e troca
    /// a senha. O colega também responde e lê.
    /// </summary>
    private async Task<Cenario> CenarioAsync(string arquivo = "proposta.pdf")
    {
        var equipe = await Equipe.CriarAsync(api);
        await EntradaPorEmail.LigarAsync(equipe);
        var cliente = await ClienteAsync(equipe);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: NoCadastro, nomeDaConta: NaConta);
        var colega = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: "Rita Alves");
        var conta = await ContaAsync(equipe, contato.Token);
        Avancar();
        var aberta = await EnviarArquivoAsync(
            $"{Portal}/solicitacoes", contato.Token, "briefing da Marina Souza.pdf", ("titulo", "Forno parou"), ("descricao", "Não liga"));
        var solicitacao = Id(aberta);
        var numero = aberta.GetProperty("numero").GetInt32();
        Avancar();
        await ResponderAsync(equipe, solicitacao, contato.Token, "Aqui é a Marina Souza, pela conta");
        Avancar();
        var enviada = await EnviarArquivoAsync(
            $"/api/v1/solicitacoes/{solicitacao}/interacoes", equipe.Dono, arquivo, ("texto", "Segue"), ("visibilidade", "EXTERNA"), ("entregas", "0"));
        var entrega = Id(enviada.GetProperty("anexos")[0]);
        Avancar();
        await ResponderAsync(equipe, solicitacao, await LinkAsync(equipe, solicitacao, contato.Id), "Pelo link");
        Avancar();
        await ResponderPorEmailAsync(equipe, solicitacao, numero, contato.Email, "Pelo e-mail");
        Avancar();
        await ResponderAsync(equipe, solicitacao, colega.Token, "Sou a Rita");
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Portal}/anexos/{entrega}/download", token: contato.Token);
        Avancar();
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Portal}/anexos/{entrega}/download", token: colega.Token);
        await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/resolucao", new { solucao = new { texto = "Feito" } });
        Avancar();
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"{Portal}/solicitacoes/{solicitacao}/aprovacao", token: contato.Token);
        await TrocarSenhaAsync(equipe, contato.Token, ContatosDoPortal.Senha, SenhaNova);
        Avancar();
        return new Cenario(equipe, cliente, contato, conta, colega, solicitacao, numero, entrega);
    }

    [Fact] // F22-10
    public async Task Detalhe_ContatoAnonimizado_SoOContatoMudaParaORotulo()
    {
        var c = await CenarioAsync();
        var antes = await SolicitacaoAsync(c);

        await AnonimizarAsync(c.Equipe, c.Cliente, c.Contato.Id);

        var depois = await SolicitacaoAsync(c);
        antes.GetProperty("contato").GetProperty("nome").GetString().Should().Be(NoCadastro);
        depois.GetProperty("contato").GetProperty("nome").GetString().Should().Be(Rotulo);
        depois.GetProperty("contato").GetProperty("id").GetGuid().Should().Be(c.Contato.Id);
        Sem(depois, "contato").Should().Be(Sem(antes, "contato"));
    }

    [Fact] // F22-11, F22-12, F22-19
    public async Task Conversa_PorContaLinkEEmail_RotuloNoAutorEORestoIgual()
    {
        var c = await CenarioAsync();
        var antes = await ConversaAsync(c);

        await AnonimizarAsync(c.Equipe, c.Cliente, c.Contato.Id);

        var depois = await ConversaAsync(c);
        var dele = depois.Where(i => i.GetProperty("autorEhCliente").GetBoolean() && Texto(i) != "Sou a Rita").ToList();
        dele.Select(Texto).Should().Equal(null, "Aqui é a Marina Souza, pela conta", "Pelo link", "Pelo e-mail");
        dele.Select(i => i.GetProperty("canal").GetString()).Should().Equal("PORTAL", "PORTAL", "PORTAL", "EMAIL");
        dele.Should().AllSatisfy(i =>
        {
            i.GetProperty("autor").GetProperty("nome").GetString().Should().Be(Rotulo);
            i.GetProperty("autor").GetProperty("id").GetGuid().Should().Be(c.Contato.Id, "o Id da conta o ligaria ao rótulo");
        });
        antes.Where(i => i.GetProperty("autorEhCliente").GetBoolean()).Select(Autor)
            .Should().Equal(NaConta, NaConta, NoCadastro, NaConta, "Rita Alves");
        dele[0].GetProperty("anexos")[0].GetProperty("nomeArquivo").GetString().Should().Be("briefing da Marina Souza.pdf");
        depois.Select(i => Sem(i, "autor", "anexos")).Should().Equal(antes.Select(i => Sem(i, "autor", "anexos")));
        depois.Where(i => !dele.Contains(i)).Select(Autor).Should().Equal("Pessoa da equipe", "Rita Alves");
        static IEnumerable<string> Anexos(List<JsonElement> conversa) =>
            conversa.SelectMany(i => i.GetProperty("anexos").EnumerateArray()).Select(a => Sem(a, "entrega"));
        Anexos(depois).Should().HaveCount(2).And.Equal(Anexos(antes), "F22-11 e F22-19: os anexos são os de antes");
    }

    [Fact] // F22-13
    public async Task Conversa_AcessoRevogadoAntes_RotuloTambemNasMensagensDaConta()
    {
        var c = await CenarioAsync();
        await c.Equipe.EsperarAsync(
            HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{c.Cliente}/contatos/{c.Contato.Id}/acesso-portal");
        Avancar();

        await AnonimizarAsync(c.Equipe, c.Cliente, c.Contato.Id);

        (await ConversaAsync(c)).Where(i => i.GetProperty("autorEhCliente").GetBoolean()).Select(Autor)
            .Should().Equal(Rotulo, Rotulo, Rotulo, Rotulo, "Rita Alves");
    }

    [Fact] // F22-14
    public async Task Conversa_ContaDeDoisContatosUmDepoisDoOutro_SoOPeriodoDoPrimeiroTemORotulo()
    {
        var c = await CenarioAsync();
        await c.Equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{c.Cliente}/contatos/{c.Contato.Id}");
        Avancar();
        // No mesmo instante do aceite do segundo: já é dele.
        var segundo = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente, nome: "Marina de Volta", email: c.Contato.Email, senha: SenhaNova);
        var outra = Id(await c.Equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"{Portal}/solicitacoes", new { titulo = "Outra" }, segundo.Token));
        await ResponderAsync(c.Equipe, outra, segundo.Token, "No mesmo instante");
        Avancar();
        await ResponderAsync(c.Equipe, outra, segundo.Token, "Depois");

        await AnonimizarAsync(c.Equipe, c.Cliente, c.Contato.Id);

        (await ContaAsync(c.Equipe, segundo.Token)).Should().Be(c.Conta, "a conta é a mesma");
        (await ConversaAsync(c)).Where(i => i.GetProperty("autorEhCliente").GetBoolean()).Select(Autor)
            .Should().Equal(Rotulo, Rotulo, Rotulo, Rotulo, "Rita Alves");
        (await ConversaAsync(c, outra)).Should().HaveCount(2).And.AllSatisfy(i =>
        {
            Autor(i).Should().Be(NaConta);
            i.GetProperty("autor").GetProperty("id").GetGuid().Should().Be(c.Conta);
        });
    }

    [Fact] // F22-15
    public async Task ArquivosEFeed_ContatoAnonimizado_RotuloNoQueEleFez()
    {
        var c = await CenarioAsync();
        await AnonimizarAsync(c.Equipe, c.Cliente, c.Contato.Id);

        var arquivos = (await ObterAsync(c.Equipe, $"/api/v1/clientes/{c.Cliente}/arquivos")).GetProperty("itens").EnumerateArray().ToList();
        var feed = (await ObterAsync(c.Equipe, $"/api/v1/atividades?clienteId={c.Cliente}")).GetProperty("itens").EnumerateArray().ToList();

        arquivos.Select(a => (a.GetProperty("nomeArquivo").GetString(), Autor(a)))
            .Should().Equal(("proposta.pdf", "Pessoa da equipe"), ("briefing da Marina Souza.pdf", Rotulo));
        // O feed: abertura, as respostas dele e a aprovação, que é gravada como mudança de status da equipe.
        var dele = feed.Where(a => a.GetProperty("autor").ValueKind != JsonValueKind.Null && Autor(a) == Rotulo).ToList();
        dele.Select(a => a.GetProperty("tipo").GetString()).Should().Contain(["SOLICITACAO_ABERTA", "RESPOSTA_DO_CLIENTE", "SOLICITACAO_STATUS"]);
        dele.Should().OnlyContain(a => a.GetProperty("autor").GetProperty("id").GetGuid() == c.Contato.Id);
        feed.Where(a => a.GetProperty("tipo").GetString() == "RESPOSTA_DO_CLIENTE").Select(Autor)
            .Should().OnlyContain(n => n == Rotulo || n == "Rita Alves").And.Contain("Rita Alves");
    }

    [Fact] // F22-16
    public async Task Entrega_LidaPorEleEPorUmColega_SoONomeDeleMuda()
    {
        var c = await CenarioAsync();
        var antes = await ObterAsync(c.Equipe, $"/api/v1/anexos/{c.Entrega}/entrega");

        await AnonimizarAsync(c.Equipe, c.Cliente, c.Contato.Id);

        var depois = await ObterAsync(c.Equipe, $"/api/v1/anexos/{c.Entrega}/entrega");
        depois.GetProperty("leituras").EnumerateArray().Select(l => l.GetProperty("contato").GetProperty("nome").GetString())
            .Should().Equal(Rotulo, "Rita Alves");
        depois.GetRawText().Should().Be(antes.GetRawText().Replace(NoCadastro, Rotulo, StringComparison.Ordinal), "datas, via e o colega não mudam");
        var naConversa = (await ConversaAsync(c)).SelectMany(i => i.GetProperty("anexos").EnumerateArray()).Single(a => Id(a) == c.Entrega)
            .GetProperty("entrega").GetProperty("primeiraLeitura");
        naConversa.GetProperty("contato").GetProperty("nome").GetString().Should().Be(Rotulo);
        naConversa.GetProperty("em").GetRawText().Should().Be(antes.GetProperty("primeiraLeitura").GetProperty("em").GetRawText());
    }

    [Fact] // F22-17
    public async Task Sino_EntregaLidaPorEle_RotuloNoTituloEORestoIgual()
    {
        var c = await CenarioAsync();
        var antes = await AvisoAsync(c);
        antes.GetProperty("titulo").GetString().Should().Be($"Entrega lida em #{c.Numero}: proposta.pdf, por {NoCadastro}");
        await c.Equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Post, $"/api/v1/notificacoes/{Id(antes)}/leitura");
        antes = await AvisoAsync(c);

        await AnonimizarAsync(c.Equipe, c.Cliente, c.Contato.Id);

        var depois = await AvisoAsync(c);
        depois.GetProperty("titulo").GetString().Should().Be($"Entrega lida em #{c.Numero}: proposta.pdf, por {Rotulo}");
        depois.GetProperty("lidaEm").ValueKind.Should().Be(JsonValueKind.String);
        Sem(depois, "titulo").Should().Be(Sem(antes, "titulo"));
        await using var db = api.DaEquipe(c.Equipe.TenantId);
        (await db.Set<Infrastructure.Persistence.Notificacoes.Notificacao>().AsNoTracking().Where(n => n.Categoria == "ENTREGAS").ToListAsync())
            .Should().OnlyContain(n => n.Titulo == $"Entrega lida em #{c.Numero}: proposta.pdf", "o nome não fica mais copiado");
    }

    [Theory] // F22-79, F22-80
    [InlineData("proposta.pdf", true, true)]
    [InlineData("orçamento, por Marina Souza, por hora.pdf", true, true)]
    [InlineData("orçamento, por hora.pdf", false, true)]
    [InlineData("orçamento, por hora.pdf", true, false)]
    [InlineData("orçamento, por hora.pdf", false, false)]
    public async Task Sino_ArquivoComPorNoNome_ArquivoInteiroEQuemLeuUmaVez(string arquivo, bool anonimizado, bool avisoAntigo)
    {
        var c = await CenarioAsync(arquivo);
        if (avisoAntigo)
        {
            await using var db = api.DaEquipe(c.Equipe.TenantId);
            var antigo = $"Entrega lida em #{c.Numero}: {arquivo}, por {NoCadastro}";
            (await db.Database.ExecuteSqlAsync(
                $"UPDATE notificacoes SET titulo = {antigo} WHERE tenant_id = {c.Equipe.TenantId} AND chave LIKE 'entrega-lida:%'")).Should().Be(1);
        }

        if (anonimizado)
            await AnonimizarAsync(c.Equipe, c.Cliente, c.Contato.Id);

        (await AvisoAsync(c)).GetProperty("titulo").GetString()
            .Should().Be($"Entrega lida em #{c.Numero}: {arquivo}, por {(anonimizado ? Rotulo : NoCadastro)}");
    }

    [Fact] // F22-18
    public async Task Portal_ColegaAbreAConversa_RotuloSemQuandoNemPorQuemENadaInterno()
    {
        var c = await CenarioAsync();
        await c.Equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/solicitacoes/{c.Solicitacao}/interacoes",
            new { texto = "Nota só da equipe", visibilidade = "INTERNA" });
        var antes = (await ObterAsync(c.Equipe, $"{Portal}/solicitacoes/{c.Solicitacao}/interacoes", c.Colega.Token)).EnumerateArray().ToList();

        await AnonimizarAsync(c.Equipe, c.Cliente, c.Contato.Id);

        var conversa = await ObterAsync(c.Equipe, $"{Portal}/solicitacoes/{c.Solicitacao}/interacoes", c.Colega.Token);
        var depois = conversa.EnumerateArray().ToList();
        depois.Select(i => i.GetProperty("autorNome").GetString())
            .Should().Equal(Rotulo, Rotulo, "Pessoa da equipe", Rotulo, Rotulo, "Rita Alves");
        depois.Select(i => Sem(i, "autorNome")).Should().Equal(antes.Select(i => Sem(i, "autorNome")), "nenhum campo a mais diz o que houve");
        conversa.GetRawText().Should().NotContain("Nota só da equipe").And.NotContain("nonimiz");
    }

    [Fact] // F22-51, F22-81
    public async Task Auditoria_ListaECsv_SemNomeNemIdDaContaNoPeriodoDoContato()
    {
        var c = await CenarioAsync();
        await using (var db = api.DaEquipe(c.Equipe.TenantId))
        {
            // Um login pelo portal com IP, que o servidor de teste não preenche.
            db.Add(RegistroAuditoria.Criar(c.Equipe.TenantId, c.Conta, "login.sucesso", null, null, null, "203.0.113.51", api.Relogio.Agora));
            await db.SaveChangesAsync();
        }

        var antes = await TrilhaAsync(c.Equipe);
        antes.Should().Contain(r => r.GetProperty("ip").GetString() == "203.0.113.51");

        await AnonimizarAsync(c.Equipe, c.Cliente, c.Contato.Id);

        var depois = await TrilhaAsync(c.Equipe);
        depois.Select(r => Sem(r, "usuario", "alvoTipo", "alvoId")).Should().Equal(antes.Select(r => Sem(r, "usuario", "alvoTipo", "alvoId")),
            "a ação, a data e o IP continuam");
        antes.Should().Contain(r => r.GetRawText().Contains(c.Conta.ToString(), StringComparison.Ordinal));
        depois.Should().NotContain(r => r.GetRawText().Contains(c.Conta.ToString(), StringComparison.Ordinal));
        var senha = depois.Single(r => r.GetProperty("acao").GetString() == "conta.senha.troca");
        senha.GetProperty("usuario").GetProperty("nome").GetString().Should().Be(Rotulo);
        senha.GetProperty("usuario").GetProperty("id").GetGuid().Should().Be(c.Contato.Id);
        senha.GetProperty("alvoTipo").GetString().Should().Be("contato");
        senha.GetProperty("alvoId").GetGuid().Should().Be(c.Contato.Id);
        var csv = await CsvAsync(c.Equipe, "/api/v1/auditoria.csv");
        csv.Should().Contain(Rotulo).And.Contain($"Contato {c.Contato.Id}")
            .And.NotContain(NaConta).And.NotContain(NoCadastro).And.NotContain(c.Conta.ToString());
    }

    [Fact] // F22-82: a conta que ficou passou à equipe desta empresa
    public async Task Filtros_PeloIdDaConta_SoOPeriodoDaEquipeComONome()
    {
        var c = await CenarioAsync();
        await c.Equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{c.Cliente}/contatos/{c.Contato.Id}");
        Avancar();
        var token = await EntrarNaEquipeAsync(c.Equipe, c.Contato.Email);
        (await ContaAsync(c.Equipe, token)).Should().Be(c.Conta);
        var daEquipe = Id(await c.Equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/solicitacoes",
            new { clienteId = c.Cliente, titulo = "Aberta pela equipe", prioridade = "MEDIA" }, token));
        await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/solicitacoes/{daEquipe}/inicio", token: token);
        await TrocarSenhaAsync(c.Equipe, token, SenhaNova, "outra-senha-bem-comprida");

        await AnonimizarAsync(c.Equipe, c.Cliente, c.Contato.Id);

        foreach (var filtro in new[] { "usuarioId", "alvoId" })
        {
            var daConta = await TrilhaAsync(c.Equipe, $"&{filtro}={c.Conta}");
            daConta.Should().NotBeEmpty().And.OnlyContain(r => r.GetProperty("usuario").GetProperty("nome").GetString() == NaConta, filtro);
            daConta.Count(r => r.GetProperty("acao").GetString() == "conta.senha.troca").Should().Be(1, "só a troca feita como equipe ({0})", filtro);
            var doContato = await TrilhaAsync(c.Equipe, $"&{filtro}={c.Contato.Id}");
            doContato.Count(r => r.GetProperty("acao").GetString() == "conta.senha.troca").Should().Be(1, "só a feita como contato ({0})", filtro);
            doContato.Should().NotContain(r => r.GetRawText().Contains(c.Conta.ToString(), StringComparison.Ordinal));
            (await CsvAsync(c.Equipe, $"/api/v1/auditoria.csv?{filtro}={c.Conta}")).Should().NotContain(Rotulo);
        }

        var feed = (await ObterAsync(c.Equipe, $"/api/v1/atividades?pessoaId={c.Conta}")).GetProperty("itens").EnumerateArray().ToList();
        feed.Select(a => a.GetProperty("tipo").GetString()).Should().BeEquivalentTo("SOLICITACAO_ABERTA", "SOLICITACAO_STATUS");
        feed.Should().OnlyContain(a => Autor(a) == NaConta && a.GetProperty("alvo").GetProperty("id").GetGuid() == daEquipe);
        (await ObterAsync(c.Equipe, $"/api/v1/atividades?pessoaId={c.Contato.Id}")).GetProperty("itens").GetArrayLength()
            .Should().Be(0, "o filtro é só de autor da equipe");
    }

    [Fact] // F22-82, na ordem contrária: a conta era da equipe antes de ser do contato (e o período dele ainda está aberto)
    public async Task Filtros_ContaQueFoiDaEquipeAntesDoContato_OPeriodoDaEquipeContinuaComONome()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var email = $"pessoa-{Guid.NewGuid():N}@bomgrao.com.br";
        var daEquipe = await EntrarNaEquipeAsync(equipe, email, "Caio da Equipe");
        var conta = await ContaAsync(equipe, daEquipe);
        var nome = (await ObterAsync(equipe, "/api/v1/auth/eu", daEquipe)).GetProperty("nome").GetString();
        var aberta = Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/solicitacoes",
            new { clienteId = cliente, titulo = "Aberta pela equipe", prioridade = "MEDIA" }, daEquipe));
        await TrocarSenhaAsync(equipe, daEquipe, SenhaNova, "outra-senha-bem-comprida");
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/usuarios/{conta}");
        Avancar();
        var contato = await ContatosDoPortal.CriarAsync(
            api, equipe, cliente, nome: NoCadastro, email: email, senha: "outra-senha-bem-comprida");
        var peloPortal = Id(await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"{Portal}/solicitacoes", new { titulo = "Pelo portal" }, contato.Token));
        await TrocarSenhaAsync(equipe, contato.Token, "outra-senha-bem-comprida", ContatosDoPortal.Senha);
        Avancar();

        await AnonimizarAsync(equipe, cliente, contato.Id);

        foreach (var filtro in new[] { "usuarioId", "alvoId" })
        {
            var daConta = await TrilhaAsync(equipe, $"&{filtro}={conta}");
            daConta.Count(r => r.GetProperty("acao").GetString() == "conta.senha.troca").Should().Be(1, filtro);
            daConta.Where(r => r.GetProperty("usuario").GetProperty("id").GetGuid() == conta).Should().NotBeEmpty()
                .And.OnlyContain(r => r.GetProperty("usuario").GetProperty("nome").GetString() == nome, filtro);
            daConta.Should().NotContain(r => r.GetRawText().Contains(contato.Id.ToString(), StringComparison.Ordinal), filtro);
            (await TotalAsync(equipe, $"/api/v1/auditoria?tamanhoPagina=1&{filtro}={conta}"))
                .Should().Be(daConta.Count, "o total não denuncia os registros escondidos ({0})", filtro);
        }

        var feed = (await ObterAsync(equipe, $"/api/v1/atividades?pessoaId={conta}")).GetProperty("itens").EnumerateArray().ToList();
        feed.Should().ContainSingle().Which.GetProperty("alvo").GetProperty("id").GetGuid().Should().Be(aberta);
        Autor(feed[0]).Should().Be(nome);
        (await ObterAsync(equipe, $"/api/v1/atividades?solicitacaoId={peloPortal}")).GetProperty("itens").EnumerateArray()
            .Select(Autor).Should().NotBeEmpty().And.OnlyContain(n => n == Rotulo);
    }

    [Fact] // F22-05, F22-82: dois clientes com o mesmo número, a mesma conta, e outra empresa
    public async Task Filtros_DoisContatosComOMesmoRotuloEOutraEmpresa_CadaUmSoOSeuPeriodo()
    {
        var equipe = await Equipe.CriarAsync(api);
        var (um, outro) = (await ClienteAsync(equipe), await ClienteAsync(equipe));
        var primeiro = await ContatosDoPortal.CriarAsync(api, equipe, um, nome: NoCadastro, nomeDaConta: NaConta);
        var conta = await ContaAsync(equipe, primeiro.Token);
        await TrocarSenhaAsync(equipe, primeiro.Token, ContatosDoPortal.Senha, SenhaNova);
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{um}/contatos/{primeiro.Id}");
        Avancar();
        var segundo = await ContatosDoPortal.CriarAsync(api, equipe, outro, nome: NoCadastro, email: primeiro.Email, senha: SenhaNova);
        await TrocarSenhaAsync(equipe, segundo.Token, SenhaNova, ContatosDoPortal.Senha);
        var la = await Equipe.CriarAsync(api);
        var clienteDeLa = await ClienteAsync(la);
        var deLa = await ContatosDoPortal.CriarAsync(api, la, clienteDeLa, email: primeiro.Email);
        await TrocarSenhaAsync(la, deLa.Token, ContatosDoPortal.Senha, SenhaNova);
        Avancar();

        await AnonimizarAsync(equipe, um, primeiro.Id);
        await AnonimizarAsync(equipe, outro, segundo.Id);

        foreach (var filtro in new[] { "usuarioId", "alvoId" })
        {
            (await TrilhaAsync(equipe, $"&{filtro}={conta}")).Should().BeEmpty("os dois períodos são de contatos ({0})", filtro);
            (await TotalAsync(equipe, $"/api/v1/auditoria?{filtro}={conta}")).Should().Be(0, filtro);
            foreach (var contato in new[] { primeiro, segundo })
            {
                var dele = await TrilhaAsync(equipe, $"&{filtro}={contato.Id}");
                dele.Count(r => r.GetProperty("acao").GetString() == "conta.senha.troca").Should().Be(1, filtro);
                // Pelo item também vêm o convite e o que a equipe fez nele.
                dele.Where(r => r.GetProperty("usuario").GetProperty("nome").GetString() != "Pessoa da equipe").Should().NotBeEmpty()
                    .And.OnlyContain(r => r.GetProperty("usuario").GetProperty("id").GetGuid() == contato.Id
                        && r.GetProperty("usuario").GetProperty("nome").GetString() == Rotulo, "os dois clientes têm o número 1 ({0})", filtro);
                var oOutro = contato.Id == primeiro.Id ? segundo.Id : primeiro.Id;
                dele.Should().NotContain(r => r.GetRawText().Contains(oOutro.ToString(), StringComparison.Ordinal)
                    || r.GetRawText().Contains(conta.ToString(), StringComparison.Ordinal), filtro);
                (await TrilhaAsync(la, $"&{filtro}={contato.Id}")).Should().BeEmpty("o contato é de outra empresa ({0})", filtro);
            }

            (await TrilhaAsync(la, $"&{filtro}={conta}")).Should().NotBeEmpty()
                .And.Contain(r => r.GetProperty("acao").GetString() == "conta.senha.troca")
                .And.OnlyContain(r => r.GetProperty("usuario").GetProperty("id").GetGuid() == conta, "o período é de cada empresa ({0})", filtro);
        }
    }

    [Fact] // F22-12: a conta é global, o período é de cada empresa
    public async Task Conversa_MesmaContaEmOutraEmpresa_LaContinuaComONome()
    {
        var c = await CenarioAsync();
        var outra = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(outra);
        var la = await ContatosDoPortal.CriarAsync(api, outra, cliente, email: c.Contato.Email, senha: SenhaNova);
        var solicitacao = Id(await outra.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"{Portal}/solicitacoes", new { titulo = "Em outra empresa" }, la.Token));
        await ResponderAsync(outra, solicitacao, la.Token, "Oi");

        await AnonimizarAsync(c.Equipe, c.Cliente, c.Contato.Id);

        var mensagem = (await ObterAsync(outra, $"/api/v1/solicitacoes/{solicitacao}/interacoes"))[0];
        Autor(mensagem).Should().Be(NaConta);
        mensagem.GetProperty("autor").GetProperty("id").GetGuid().Should().Be(c.Conta);
        (await ConversaAsync(c)).Select(Autor).Should().NotContain(NaConta);
    }

    /// <summary>
    /// R1 do design: toda rota de leitura da equipe e do portal, da lista de rotas da própria API, sem o nome nem o Id da conta.
    /// Rota nova entra sozinha; se tiver um parâmetro desconhecido, o teste falha e pede para dizer o que pôr nele.
    /// </summary>
    [Fact] // F22-10 a F22-18, F22-51, F22-81 e o R1
    public async Task TodasAsLeituras_ContatoAnonimizado_NenhumaTemONomeNemOIdDaConta()
    {
        var c = await CenarioAsync("proposta final.pdf");
        await using (var db = api.DaEquipe(c.Equipe.TenantId))
        {
            // Texto livre e nome de anexo não mudam (F22-19): fora daqui, para o nome só poder vir de quem agiu.
            await db.Database.ExecuteSqlAsync($"UPDATE interacoes SET texto = 'Oi' WHERE tenant_id = {c.Equipe.TenantId} AND texto IS NOT NULL");
            await db.Database.ExecuteSqlAsync(
                $"UPDATE anexos SET nome_arquivo = 'briefing.pdf' WHERE interacao_id IN (SELECT id FROM interacoes WHERE tenant_id = {c.Equipe.TenantId}) AND nome_arquivo LIKE 'briefing%'");
        }

        var tarefa = await TarefaAsync(c.Equipe, c.Solicitacao);
        await c.Equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/tarefas/{tarefa}/comentarios", new { texto = "V1" });
        var antes = await RotasComAContaAsync(c, tarefa);

        await AnonimizarAsync(c.Equipe, c.Cliente, c.Contato.Id);

        antes.Should().Contain(
        [
            "/api/v1/solicitacoes/{id:guid}/interacoes", "/api/v1/clientes/{id:guid}/arquivos", "/api/v1/atividades", "/api/v1/auditoria",
            "/api/v1/auditoria.csv", "/api/v1/notificacoes", "/api/v1/anexos/{id:guid}/entrega", "/api/v1/portal/solicitacoes/{id:guid}/interacoes",
        ], "a varredura enxerga as rotas com autor");
        (await RotasComAContaAsync(c, tarefa)).Should().BeEmpty();
    }

    /// <summary>As rotas GET cuja resposta traz um dos nomes, o e-mail ou o Id da conta do contato.</summary>
    private async Task<List<string>> RotasComAContaAsync(Cenario c, Guid tarefa)
    {
        // Só do que a equipe cadastra, sem autor que possa ser contato: aqui não há um registro de cada para abrir.
        string[] semAutor =
        [
            "/api/v1/contratos/{", "/api/v1/projetos/{", "/api/v1/recorrencias/{", "/api/v1/apontamentos/{", "/api/v1/categorias/{",
            "/api/v1/triagem-email/{", "/api/v1/portal/contratos/{",
        ];
        // Sessão própria de quem chama, área de operação, fluxo sem fim (SSE), agenda por token e rotas de teste.
        string[] fora =
        [
            "/api/v1/auth", "/api/v1/operacao", "/api/v1/eventos", "/api/v1/agenda/{", "/api/v1/teste", "/api/v1/portal/teste",
        ];
        var rotas = api.App.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Contains("GET") == true)
            .Select(e => "/" + e.RoutePattern.RawText!.Trim('/'))
            .Where(r => r.StartsWith("/api/v1/", StringComparison.Ordinal)
                && !fora.Concat(semAutor).Any(p => r.StartsWith(p, StringComparison.Ordinal)))
            .Distinct().ToList();
        rotas.Count.Should().BeGreaterThan(30);
        string[] procurados = [NoCadastro, NaConta, c.Contato.Email, c.Conta.ToString()];
        var achadas = new List<string>();
        var semResposta = new List<string>();
        foreach (var rota in rotas)
        {
            var id = rota switch
            {
                _ when rota.Contains("/clientes/{", StringComparison.Ordinal) => c.Cliente,
                _ when rota.Contains("/solicitacoes/{", StringComparison.Ordinal) => c.Solicitacao,
                _ when rota.Contains("/anexos/{", StringComparison.Ordinal) => c.Entrega,
                _ when rota.Contains("/tarefas/{", StringComparison.Ordinal) => tarefa,
                _ => Guid.Empty,
            };
            var caminho = rota.Replace("{id:guid}", id.ToString(), StringComparison.Ordinal);
            (caminho.Contains('{', StringComparison.Ordinal) || (caminho != rota && id == Guid.Empty))
                .Should().BeFalse("a rota {0} é nova: diga aqui que Id pôr nela", rota);
            if (rota == "/api/v1/recorrencias/alvo")
                caminho += "?etiqueta=mensal";
            using var resposta = await c.Equipe.GetAsync(
                caminho, rota.StartsWith(Portal, StringComparison.Ordinal) ? c.Colega.Token : null);
            var texto = await resposta.Content.ReadAsStringAsync();
            if (!resposta.IsSuccessStatusCode)
                semResposta.Add($"{caminho}: {(int)resposta.StatusCode} {texto}");
            if (procurados.Any(p => texto.Contains(p, StringComparison.OrdinalIgnoreCase)))
                achadas.Add(rota);
        }

        semResposta.Should().BeEmpty("toda leitura precisa responder para valer");
        return achadas;
    }

    private void Avancar() => api.Relogio.Agora = api.Relogio.Agora.AddMinutes(1);

    /// <summary>Como a ação do F22b deixa o banco: sem o vínculo da conta e com o contato anonimizado.</summary>
    private async Task AnonimizarAsync(Equipe equipe, Guid clienteId, Guid contatoId)
    {
        await using var db = api.DaEquipe(equipe.TenantId);
        var cliente = await db.Clientes.SingleAsync(c => c.Id == clienteId);
        if (cliente.Contatos.Single(c => c.Id == contatoId).UsuarioId is { } conta)
            db.RemoveRange(await db.Vinculos.Where(v => v.UsuarioId == conta).ToListAsync());
        cliente.AnonimizarContato(contatoId, api.Relogio.Agora).Should().BeTrue();
        await db.SaveChangesAsync();
    }

    private static async Task<Guid> ContaAsync(Equipe equipe, string token) =>
        (await ObterAsync(equipe, "/api/v1/auth/eu", token)).GetProperty("usuarioId").GetGuid();

    private static Task<JsonElement> ObterAsync(Equipe equipe, string rota, string? token = null) =>
        equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, rota, token: token);

    private static Task<JsonElement> SolicitacaoAsync(Cenario c) => ObterAsync(c.Equipe, $"/api/v1/solicitacoes/{c.Solicitacao}");

    private static async Task<List<JsonElement>> ConversaAsync(Cenario c, Guid? solicitacao = null) =>
        [.. (await ObterAsync(c.Equipe, $"/api/v1/solicitacoes/{solicitacao ?? c.Solicitacao}/interacoes")).EnumerateArray()];

    private static async Task<List<JsonElement>> TrilhaAsync(Equipe equipe, string filtro = "") =>
        [.. (await ObterAsync(equipe, $"/api/v1/auditoria?tamanhoPagina=100{filtro}")).GetProperty("itens").EnumerateArray()];

    private static async Task<int> TotalAsync(Equipe equipe, string rota) =>
        (await ObterAsync(equipe, rota)).GetProperty("total").GetInt32();

    private static async Task<string> CsvAsync(Equipe equipe, string rota)
    {
        using var resposta = await equipe.GetAsync(rota);
        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        return await resposta.Content.ReadAsStringAsync();
    }

    private static async Task<JsonElement> AvisoAsync(Cenario c) =>
        (await ObterAsync(c.Equipe, "/api/v1/notificacoes")).GetProperty("itens").EnumerateArray()
            .Should().ContainSingle(n => n.GetProperty("categoria").GetString() == "ENTREGAS").Subject;

    private static Task<JsonElement> ResponderAsync(Equipe equipe, Guid solicitacao, string token, string texto) =>
        equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, $"{Portal}/solicitacoes/{solicitacao}/interacoes", new { texto }, token);

    private static Task<JsonElement> TrocarSenhaAsync(Equipe equipe, string token, string atual, string nova) =>
        equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Post, "/api/v1/auth/conta/senha", new { senhaAtual = atual, senhaNova = nova }, token);

    private async Task<string> LinkAsync(Equipe equipe, Guid solicitacao, Guid contato)
    {
        var emitido = await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/acessos-portal", new { contatoId = contato });
        using var http = api.NovoHttp();
        using var troca = await http.PostAsJsonAsync(
            new Uri("/api/v1/auth/portal/link", UriKind.Relative), new { token = emitido.GetProperty("link").GetString()!.Split('/')[^1] });
        troca.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await Equipe.JsonAsync(troca)).GetProperty("accessToken").GetString()!;
    }

    private async Task ResponderPorEmailAsync(Equipe equipe, Guid solicitacao, int numero, string email, string texto)
    {
        await using var db = api.DaEquipe(equipe.TenantId);
        var token = (await db.ConversasPorEmail.AsNoTracking().SingleAsync(x => x.SolicitacaoId == solicitacao)).Token;
        var conversa = (await EntradaPorEmail.EnderecoAsync(api, equipe.TenantId)).Replace("@", $"+{token}@", StringComparison.Ordinal);
        await EntradaPorEmail.EntregarAsync(
            api, conversa, EntradaPorEmail.Mime(email, $"Re: Forno parou (#{numero})", EntradaPorEmail.NovoMessageId(), texto, para: conversa), email);
    }

    /// <summary>A conta que já existe aceita o convite para a equipe, com a senha que tem.</summary>
    private async Task<string> EntrarNaEquipeAsync(Equipe equipe, string email, string? nome = null)
    {
        var papel = Id((await ObterAsync(equipe, "/api/v1/papeis")).EnumerateArray().Single(p => p.GetProperty("nome").GetString() == Papel.NomeMembro));
        await equipe.EsperarAsync(HttpStatusCode.Accepted, HttpMethod.Post, "/api/v1/convites", new { email, papelId = papel });
        using var http = api.NovoHttp();
        using var aceite = await http.PostAsJsonAsync(new Uri("/api/v1/auth/convite", UriKind.Relative), new
        {
            token = api.Emails.TokenDoConviteEquipe(email), nome, senha = SenhaNova,
            versaoTermos = TextosAceitos.Termos, versaoPrivacidade = TextosAceitos.Privacidade,
        });
        var texto = await aceite.Content.ReadAsStringAsync();
        aceite.StatusCode.Should().Be(HttpStatusCode.Created, "corpo: {0}", texto);
        return JsonDocument.Parse(texto).RootElement.GetProperty("accessToken").GetString()!;
    }

    private async Task<JsonElement> EnviarArquivoAsync(string rota, string token, string arquivo, params (string Campo, string Valor)[] campos)
    {
        using var formulario = new MultipartFormDataContent();
        foreach (var (campo, valor) in campos)
            formulario.Add(new StringContent(valor), campo);
        var parte = new ByteArrayContent(Pdf);
        parte.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        formulario.Add(parte, "anexos", arquivo);
        using var http = api.NovoHttp();
        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri(rota, UriKind.Relative)) { Content = formulario };
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var resposta = await http.SendAsync(pedido);
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.Created, "corpo: {0}", texto);
        return JsonDocument.Parse(texto).RootElement.Clone();
    }

    private static string? Autor(JsonElement item) => item.GetProperty("autor").GetProperty("nome").GetString();

    private static string? Texto(JsonElement interacao) => interacao.GetProperty("texto").GetString();

    /// <summary>O JSON do objeto sem os campos dados, para comparar o que não pode mudar.</summary>
    private static string Sem(JsonElement objeto, params string[] campos) =>
        string.Join('\n', objeto.EnumerateObject().Where(p => !campos.Contains(p.Name)).Select(p => $"{p.Name}={p.Value.GetRawText()}"));
}
