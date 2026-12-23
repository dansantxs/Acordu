using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Api.Jobs;
using Acordu.Api.Seguranca;
using Acordu.Domain.Entities;
using Acordu.Infrastructure.Seguranca;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F20, F20-26, F20-27, F20-28, F20-30, F20-31 e F20-71 (F20a; design D1, D2, D3 e D10; ADR 0020), e F20-32 e F20-41
/// (F20b, o servidor por trás da tela): a sessão da conta
/// registrada no servidor, a lista de Minha conta, os encerramentos, os fins de sessão que cortam na requisição seguinte e o
/// expurgo das sessões terminadas.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class SessoesDaContaTests(ApiFixture api)
{
    private const string Sessoes = "/api/v1/auth/conta/sessoes";
    private const string Erros = "https://acordu.app.br/erros/";
    private const string Firefox = "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:133.0) Gecko/20100101 Firefox/133.0";
    private const string ChromeAndroid =
        "Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36";

    // ---------- F20-25: uma linha por sessão aberta ----------

    [Fact] // F20-25
    public async Task Lista_DoisNavegadoresESegundaEmpresa_UmaLinhaPorSessaoComOsDadosMaisRecentePrimeiro()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outraEmpresa = await Equipe.CriarAsync(api);
        await RenomearAsync(outraEmpresa.TenantId, "Agência Ponto");
        await VincularAsync(await UsuarioAsync(equipe.Dono), outraEmpresa.TenantId, Papel.NomeMembro);
        api.Relogio.Agora = api.Relogio.Agora.AddMinutes(1);
        var noFirefox = await EntrarAsync(equipe.EmailDono, Firefox);
        var abertaNoFirefox = api.Relogio.Agora;
        api.Relogio.Agora = api.Relogio.Agora.AddMinutes(1);
        var noCelular = await TrocarEmpresaAsync(await EntrarAsync(equipe.EmailDono, ChromeAndroid), outraEmpresa.TenantId);
        var abertaNoCelular = api.Relogio.Agora;
        // A troca de empresa do apoio não manda User-Agent (o navegador real sempre manda): o celular renova em seguida.
        noCelular = await RenovarAsync(noCelular.Refresh, ChromeAndroid);
        api.Relogio.Agora = api.Relogio.Agora.AddMinutes(5);
        var renovada = await RenovarAsync(noFirefox.Refresh, Firefox);

        var lista = await ListarAsync(renovada.Token);

        lista.Should().HaveCount(3);
        lista.Select(s => s.GetProperty("ultimoUsoEm").GetDateTimeOffset()).Should().BeInDescendingOrder();
        lista[0].GetProperty("id").GetGuid().Should().Be(SessaoDoToken(renovada.Token));
        lista[0].GetProperty("atual").GetBoolean().Should().BeTrue();
        lista[0].GetProperty("navegador").GetString().Should().Be("Firefox 133");
        lista[0].GetProperty("sistema").GetString().Should().Be("Windows");
        lista[0].GetProperty("empresa").GetString().Should().Be("Estúdio Traço");
        lista[0].GetProperty("abertaEm").GetDateTimeOffset().Should().Be(abertaNoFirefox);
        lista[0].GetProperty("ultimoUsoEm").GetDateTimeOffset().Should().Be(api.Relogio.Agora);
        lista[1].GetProperty("id").GetGuid().Should().Be(SessaoDoToken(noCelular.Token));
        lista[1].GetProperty("atual").GetBoolean().Should().BeFalse();
        lista[1].GetProperty("navegador").GetString().Should().Be("Chrome 131");
        lista[1].GetProperty("sistema").GetString().Should().Be("Android 14");
        lista[1].GetProperty("empresa").GetString().Should().Be("Agência Ponto");
        lista[1].GetProperty("abertaEm").GetDateTimeOffset().Should().Be(abertaNoCelular);
        lista.Skip(1).Should().OnlyContain(s => !s.GetProperty("atual").GetBoolean());
    }

    // ---------- F20-26: renovar e trocar de empresa continuam a mesma sessão ----------

    [Fact] // F20-26
    public async Task Lista_RenovacaoETrocaDeEmpresa_UmaLinhaSoComUltimoUsoEEmpresaAtualizados()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        await RenomearAsync(outra.TenantId, "Agência Ponto");
        var usuario = await UsuarioAsync(equipe.Dono);
        await VincularAsync(usuario, outra.TenantId, Papel.NomeMembro);
        var abertura = (await ListarAsync(equipe.Dono)).Single();

        // A página recarrega (ou a sessão renova sozinha): o mesmo id, com o último uso e o navegador novos.
        api.Relogio.Agora = api.Relogio.Agora.AddMinutes(7);
        var renovada = await RenovarAsync(equipe.RefreshDono, Firefox);
        var depoisDaRenovacao = (await ListarAsync(renovada.Token)).Should().ContainSingle().Subject;
        depoisDaRenovacao.GetProperty("id").GetGuid().Should().Be(abertura.GetProperty("id").GetGuid());
        depoisDaRenovacao.GetProperty("ultimoUsoEm").GetDateTimeOffset().Should().Be(api.Relogio.Agora);
        depoisDaRenovacao.GetProperty("abertaEm").GetDateTimeOffset().Should().Be(abertura.GetProperty("abertaEm").GetDateTimeOffset());
        depoisDaRenovacao.GetProperty("navegador").GetString().Should().Be("Firefox 133");
        depoisDaRenovacao.GetProperty("sistema").GetString().Should().Be("Windows");
        depoisDaRenovacao.GetProperty("empresa").GetString().Should().Be("Estúdio Traço");
        depoisDaRenovacao.GetProperty("superficie").GetString().Should().Be("EQUIPE");
        depoisDaRenovacao.GetProperty("atual").GetBoolean().Should().BeTrue();

        // Troca de empresa: a mesma sessão, agora na outra.
        api.Relogio.Agora = api.Relogio.Agora.AddMinutes(3);
        var trocada = await TrocarEmpresaAsync(renovada, outra.TenantId);
        var depoisDaTroca = (await ListarAsync(trocada.Token)).Should().ContainSingle().Subject;
        depoisDaTroca.GetProperty("id").GetGuid().Should().Be(abertura.GetProperty("id").GetGuid());
        depoisDaTroca.GetProperty("empresa").GetString().Should().Be("Agência Ponto");
        depoisDaTroca.GetProperty("ultimoUsoEm").GetDateTimeOffset().Should().Be(api.Relogio.Agora);

        // O access token emitido na empresa anterior já não vale (D2: a sessão está em outro tenant); a renovação segue
        // na empresa nova, na mesma sessão.
        await EsperarEncerradaAsync(renovada.Token);
        var deNovo = await RenovarAsync(trocada.Refresh);
        (await ListarAsync(deNovo.Token)).Should().ContainSingle()
            .Which.GetProperty("id").GetGuid().Should().Be(abertura.GetProperty("id").GetGuid());
        await using var db = api.DaEquipe(outra.TenantId);
        (await db.Set<SessaoConta>().CountAsync(s => s.UsuarioId == usuario)).Should().Be(1);
        (await db.Set<RefreshToken>().CountAsync(r => r.UsuarioId == usuario && r.SessaoId == abertura.GetProperty("id").GetGuid()))
            .Should().Be(4, "o do cadastro, o da renovação, o da troca e o da última renovação, todos na mesma sessão");
    }

    // ---------- F20-27: encerrar uma sessão ----------

    [Fact] // F20-27
    public async Task Encerramento_OutraSessaoDaConta_SaiDaListaECaiNaRequisicaoSeguinteEEstaContinua()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outroNavegador = await EntrarAsync(equipe.EmailDono, ChromeAndroid);
        var lista = await ListarAsync(equipe.Dono);
        lista.Should().HaveCount(2);
        var outra = lista.Single(s => !s.GetProperty("atual").GetBoolean());
        outra.GetProperty("navegador").GetString().Should().Be("Chrome 131");
        outra.GetProperty("sistema").GetString().Should().Be("Android 14");
        var id = outra.GetProperty("id").GetGuid();

        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Post, $"{Sessoes}/{id}/encerramento");

        (await ListarAsync(equipe.Dono)).Should().ContainSingle().Which.GetProperty("atual").GetBoolean().Should().BeTrue();
        await EsperarEncerradaAsync(outroNavegador.Token);
        (await TentarRenovarAsync(outroNavegador.Refresh)).Should().Be(HttpStatusCode.Unauthorized, "o refresh dela foi revogado");
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu");
        var trilha = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auditoria?acao=conta.sessao.encerramento"))
            .GetProperty("itens");
        var registro = trilha.EnumerateArray().Should().ContainSingle().Subject;
        registro.GetProperty("alvoTipo").GetString().Should().Be("sessao");
        registro.GetProperty("alvoId").GetGuid().Should().Be(id);
        registro.GetProperty("frase").GetString().Should().Be("encerrou uma sessão aberta da própria conta");
        registro.GetProperty("usuario").GetProperty("id").GetGuid().Should().Be(await UsuarioAsync(equipe.Dono));
        registro.GetProperty("dados").ValueKind.Should().Be(JsonValueKind.Null, "nem o navegador nem o IP da sessão encerrada");
    }

    [Fact] // F20-27 (e F20-29, na API: a atual sai pelo menu)
    public async Task Encerramento_EstaSessao_422SemEncerrar()
    {
        var equipe = await Equipe.CriarAsync(api);
        var atual = (await ListarAsync(equipe.Dono)).Single().GetProperty("id").GetGuid();

        var recusa = await equipe.EsperarAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Post, $"{Sessoes}/{atual}/encerramento");

        recusa.GetProperty("type").GetString().Should().Be(Erros + "transicao-invalida");
        recusa.GetProperty("detail").GetString().Should().Be("Para sair desta sessão, use Sair no menu.");
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu");
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auditoria?acao=conta.sessao.encerramento"))
            .GetProperty("itens").GetArrayLength().Should().Be(0);
    }

    // ---------- F20-28: encerrar todas as outras ----------

    [Fact] // F20-28
    public async Task EncerramentoOutras_SessoesEmOutroNavegadorOutraEmpresaENoPortal_SoEstaFicaEAsOutrasCaem()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outraEmpresa = await Equipe.CriarAsync(api);
        await RenomearAsync(outraEmpresa.TenantId, "Agência Ponto");
        var usuario = await UsuarioAsync(equipe.Dono);
        await VincularAsync(usuario, outraEmpresa.TenantId, Papel.NomeMembro);
        var segundoNavegador = await EntrarAsync(equipe.EmailDono, Firefox);
        var naOutraEmpresa = await TrocarEmpresaAsync(await EntrarAsync(equipe.EmailDono, ChromeAndroid), outraEmpresa.TenantId);
        var prestador = await Equipe.CriarAsync(api);
        var noPortal = await ContatoComAMesmaContaAsync(prestador, equipe.EmailDono);

        var antes = await ListarAsync(equipe.Dono);
        antes.Should().HaveCount(4);
        antes.Select(s => s.GetProperty("superficie").GetString()).Should().BeEquivalentTo(["EQUIPE", "EQUIPE", "EQUIPE", "PORTAL"]);
        antes.Select(s => s.GetProperty("empresa").GetString()).Should().Contain(["Agência Ponto", "Estúdio Traço"]);

        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Post, $"{Sessoes}/encerramento");

        (await ListarAsync(equipe.Dono)).Should().ContainSingle().Which.GetProperty("atual").GetBoolean().Should().BeTrue();
        await EsperarEncerradaAsync(segundoNavegador.Token);
        await EsperarEncerradaAsync(naOutraEmpresa.Token);
        await EsperarEncerradaAsync(noPortal, "/api/v1/portal/eu");
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu");
        var registro = (await equipe.EsperarAsync(
                HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auditoria?acao=conta.sessao.encerramento-outras"))
            .GetProperty("itens").EnumerateArray().Should().ContainSingle().Subject;
        registro.GetProperty("dados").GetProperty("quantas").GetInt32().Should().Be(3);
        registro.GetProperty("frase").GetString().Should().Be("encerrou as outras 3 sessões abertas da própria conta");
        // Na trilha da empresa de onde a pessoa agiu, não na da outra (pergunta 11 da spec).
        (await outraEmpresa.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auditoria?acao=conta.sessao.encerramento-outras"))
            .GetProperty("itens").GetArrayLength().Should().Be(0);
    }

    [Fact] // F20-28 e ADR 0020, item 5: o refresh emitido pela API anterior na janela do deploy (sem sessão) também cai
    public async Task EncerramentoOutras_RefreshSemSessaoDaJanelaDoDeploy_RevogadoERenovacaoRecusada()
    {
        var equipe = await Equipe.CriarAsync(api);
        var daJanela = await EntrarAsync(equipe.EmailDono, Firefox);
        var sessaoDaJanela = SessaoDoToken(daJanela.Token);
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            await db.Database.ExecuteSqlAsync($"UPDATE refresh_tokens SET sessao_id = NULL WHERE sessao_id = {sessaoDaJanela}");
            await db.Database.ExecuteSqlAsync($"DELETE FROM sessoes_conta WHERE id = {sessaoDaJanela}");
        }

        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Post, $"{Sessoes}/encerramento");

        (await TentarRenovarAsync(daJanela.Refresh)).Should().Be(HttpStatusCode.Unauthorized, "o refresh sem sessão foi revogado");
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            var usuario = await UsuarioAsync(equipe.Dono);
            (await db.Set<RefreshToken>().AnyAsync(r => r.UsuarioId == usuario && r.SessaoId == null && r.RevogadoEm == null))
                .Should().BeFalse();
            (await db.Set<SessaoConta>().CountAsync(s => s.UsuarioId == usuario)).Should().Be(1, "a renovação recusada não abre sessão");
        }

        (await ListarAsync(equipe.Dono)).Should().ContainSingle().Which.GetProperty("atual").GetBoolean().Should().BeTrue();
        (await TentarRenovarAsync(equipe.RefreshDono)).Should().Be(HttpStatusCode.OK, "esta sessão continua");
    }

    // ---------- F20-30: isolamento ----------

    [Fact] // F20-30: a revogação dos refresh sem sessão (janela do deploy) fica na própria conta
    public async Task EncerramentoOutras_RefreshSemSessaoDeColega_ContinuaRenovando()
    {
        var equipe = await Equipe.CriarAsync(api);
        var doColega = await equipe.ComPapelAsync(Papel.NomeMembro);
        var email = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu", token: doColega))
            .GetProperty("email").GetString()!;
        var colega = await TrocarEmpresaAsync(await EntrarAsync(email, Firefox), equipe.TenantId);
        var sessaoDoColega = SessaoDoToken(colega.Token);
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            await db.Database.ExecuteSqlAsync($"UPDATE refresh_tokens SET sessao_id = NULL WHERE sessao_id = {sessaoDoColega}");
            await db.Database.ExecuteSqlAsync($"DELETE FROM sessoes_conta WHERE id = {sessaoDoColega}");
        }

        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Post, $"{Sessoes}/encerramento");

        (await TentarRenovarAsync(colega.Refresh)).Should().Be(HttpStatusCode.OK);
    }

    [Fact] // F20-30
    public async Task Encerramento_SessaoDeOutraContaDaMesmaEmpresaOuDeOutra_404ENadaMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var colega = await equipe.ComPapelAsync(Papel.NomeMembro);
        var deOutraEmpresa = await Equipe.CriarAsync(api);
        var daColega = (await ListarAsync(colega)).Single().GetProperty("id").GetGuid();
        var daOutraEmpresa = (await ListarAsync(deOutraEmpresa.Dono)).Single().GetProperty("id").GetGuid();

        foreach (var alheia in new[] { daColega, daOutraEmpresa, Guid.NewGuid() })
        {
            var recusa = await equipe.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Post, $"{Sessoes}/{alheia}/encerramento");
            recusa.GetProperty("type").GetString().Should().Be(Erros + "nao-encontrado");
        }

        (await ListarAsync(equipe.Dono)).Select(s => s.GetProperty("id").GetGuid()).Should().NotContain([daColega, daOutraEmpresa]);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu", token: colega);
        await deOutraEmpresa.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu");
        (await ListarAsync(colega)).Should().ContainSingle();
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auditoria?acao=conta.sessao.encerramento"))
            .GetProperty("itens").GetArrayLength().Should().Be(0);
    }

    [Fact] // F20-30: "encerrar todas as outras" não alcança a sessão de outra conta
    public async Task EncerramentoOutras_ColegaDaMesmaEmpresa_ContinuaComASessaoDela()
    {
        var equipe = await Equipe.CriarAsync(api);
        var colega = await equipe.ComPapelAsync(Papel.NomeMembro);

        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Post, $"{Sessoes}/encerramento");

        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu", token: colega);
        (await ListarAsync(colega)).Should().ContainSingle();
    }

    // ---------- F20-32: empresa só leitura ----------

    [Theory] // F20-32
    [InlineData("VENCIDA")]
    [InlineData("CANCELADA")]
    public async Task ListaEEncerramentos_EmpresaSoLeitura_FuncionamComoSempre(string situacao)
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente);
        var segundoNavegador = await EntrarAsync(equipe.EmailDono, Firefox);
        var terceiroNavegador = await EntrarAsync(equipe.EmailDono, ChromeAndroid);
        var contatoNoCelular = await EntrarAsync(contato.Email, ChromeAndroid, ContatosDoPortal.Senha);
        await SituacaoAsync(equipe.TenantId, situacao);

        // Equipe: lista, encerra uma e as outras.
        (await ListarAsync(equipe.Dono)).Should().HaveCount(3);
        await equipe.EsperarAsync(
            HttpStatusCode.NoContent, HttpMethod.Post, $"{Sessoes}/{SessaoDoToken(segundoNavegador.Token)}/encerramento");
        await EsperarEncerradaAsync(segundoNavegador.Token);
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Post, $"{Sessoes}/encerramento");
        await EsperarEncerradaAsync(terceiroNavegador.Token);
        (await ListarAsync(equipe.Dono)).Should().ContainSingle().Which.GetProperty("atual").GetBoolean().Should().BeTrue();

        // Portal, com o envio indisponível: o contato também lista e encerra as outras.
        (await ListarAsync(contato.Token)).Should().HaveCount(2);
        using var encerramento = await EnviarAsync(HttpMethod.Post, $"{Sessoes}/encerramento", contato.Token);
        encerramento.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await EsperarEncerradaAsync(contatoNoCelular.Token, "/api/v1/portal/eu");
        (await ListarAsync(contato.Token)).Should().ContainSingle();
    }

    // ---------- F20-41: no portal, cada contato vê só as sessões da própria conta ----------

    [Fact] // F20-41
    public async Task Lista_ContatosDeClientesDiferentes_CadaUmVeSoAsSuasENaoEncerraAsDoOutro()
    {
        var equipe = await Equipe.CriarAsync(api);
        var contatoA = await ContatosDoPortal.CriarAsync(api, equipe, await Cenarios.ClienteAsync(equipe), escopo: "PROPRIAS");
        var contatoB = await ContatosDoPortal.CriarAsync(api, equipe, await Cenarios.ClienteAsync(equipe), nome: "Rui Lima");
        var aNoCelular = await EntrarAsync(contatoA.Email, ChromeAndroid, ContatosDoPortal.Senha);

        var deA = await ListarAsync(contatoA.Token);
        var deB = await ListarAsync(contatoB.Token);

        deA.Select(s => s.GetProperty("id").GetGuid()).Should()
            .BeEquivalentTo([SessaoDoToken(contatoA.Token), SessaoDoToken(aNoCelular.Token)]);
        deB.Select(s => s.GetProperty("id").GetGuid()).Should().Equal(SessaoDoToken(contatoB.Token));
        foreach (var linha in deA.Concat(deB))
        {
            linha.GetProperty("superficie").GetString().Should().Be("PORTAL");
            linha.GetProperty("empresa").GetString().Should().Be("Estúdio Traço");
            // Só o que a tela mostra: nada do contato, do cliente nem da conta.
            linha.EnumerateObject().Select(p => p.Name).Should()
                .BeEquivalentTo(["id", "navegador", "sistema", "superficie", "empresa", "abertaEm", "ultimoUsoEm", "atual"]);
        }

        // A não alcança a sessão de B, nem pelo identificador nem por "encerrar todas as outras".
        using (var recusa = await EnviarAsync(HttpMethod.Post, $"{Sessoes}/{SessaoDoToken(contatoB.Token)}/encerramento", contatoA.Token))
            recusa.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using (var outras = await EnviarAsync(HttpMethod.Post, $"{Sessoes}/encerramento", contatoA.Token))
            outras.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await EsperarEncerradaAsync(aNoCelular.Token, "/api/v1/portal/eu");
        using var euDeB = await EnviarAsync(HttpMethod.Get, "/api/v1/portal/eu", contatoB.Token);
        euDeB.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ListarAsync(contatoB.Token)).Should().ContainSingle();
    }

    // ---------- F20-31: a sessão que terminou não aparece e cai ----------

    [Fact] // F20-31 (saiu)
    public async Task Lista_SessaoQueSaiu_NaoApareceECai()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await EntrarAsync(equipe.EmailDono);

        using (var saida = await EnviarAsync(HttpMethod.Post, "/api/v1/auth/logout", null, outra.Refresh))
            saida.StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await ListarAsync(equipe.Dono)).Should().ContainSingle().Which.GetProperty("atual").GetBoolean().Should().BeTrue();
        await EsperarEncerradaAsync(outra.Token);
    }

    [Fact] // F20-31 (venceu)
    public async Task Lista_SessaoVencida_NaoAparece()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await EntrarAsync(equipe.EmailDono);
        var usuario = await UsuarioAsync(equipe.Dono);
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            await db.Set<SessaoConta>()
                .Where(s => s.UsuarioId == usuario && s.Id == SessaoDoToken(outra.Token))
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.ExpiraEm, api.Relogio.Agora.AddMinutes(-1)));
        }

        (await ListarAsync(equipe.Dono)).Should().ContainSingle().Which.GetProperty("atual").GetBoolean().Should().BeTrue();
        await EsperarEncerradaAsync(outra.Token);
    }

    [Fact] // F20-31 (redefinição de senha) e pergunta 2: todas caem na hora
    public async Task RedefinicaoDeSenha_SessoesAbertas_TodasCaemESaemDaLista()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await EntrarAsync(equipe.EmailDono);
        using (var pedido = await EnviarAsync(HttpMethod.Post, "/api/v1/auth/senha/esqueci", null, corpo: new { email = equipe.EmailDono }))
            pedido.StatusCode.Should().Be(HttpStatusCode.Accepted);

        using (var redefinicao = await EnviarAsync(
            HttpMethod.Post, "/api/v1/auth/senha/redefinir", null,
            corpo: new { token = api.Emails.TokenDe(equipe.EmailDono, "redefinicao-senha"), novaSenha = "outra-senha-bem-comprida" }))
            redefinicao.StatusCode.Should().Be(HttpStatusCode.NoContent);

        await EsperarEncerradaAsync(equipe.Dono);
        await EsperarEncerradaAsync(outra.Token);
        var nova = await EntrarAsync(equipe.EmailDono, senha: "outra-senha-bem-comprida");
        (await ListarAsync(nova.Token)).Should().ContainSingle().Which.GetProperty("id").GetGuid().Should().Be(SessaoDoToken(nova.Token));
        await MotivoAsync(SessaoDoToken(equipe.Dono), "redefinicao-senha");
    }

    [Fact] // F20-31 (reuso do refresh): as sessões da conta naquela empresa caem
    public async Task Renovacao_RefreshJaUsado_SessoesDaEmpresaCaemESaemDaLista()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await EntrarAsync(equipe.EmailDono);
        var renovada = await RenovarAsync(outra.Refresh);

        (await TentarRenovarAsync(outra.Refresh)).Should().Be(HttpStatusCode.Unauthorized, "reapresentar o refresh trocado é reuso");

        await EsperarEncerradaAsync(renovada.Token);
        await EsperarEncerradaAsync(equipe.Dono);
        (await TentarRenovarAsync(renovada.Refresh)).Should().Be(HttpStatusCode.Unauthorized);
        var nova = await EntrarAsync(equipe.EmailDono);
        (await ListarAsync(nova.Token)).Should().ContainSingle().Which.GetProperty("atual").GetBoolean().Should().BeTrue();
        await MotivoAsync(SessaoDoToken(outra.Token), "reuso");
    }

    [Fact] // F20-31 (remoção da equipe) e pergunta 2: cai na hora só naquela empresa
    public async Task RemocaoDaEquipe_SessaoNaquelaEmpresa_CaiNaHoraEAOutraContinua()
    {
        var equipe = await Equipe.CriarAsync(api);
        var membro = await equipe.ComPapelAsync(Papel.NomeMembro);
        var usuario = await UsuarioAsync(membro);
        var propria = (await EuAsync(membro)).GetProperty("tenants").EnumerateArray()
            .Single(t => t.GetProperty("id").GetGuid() != equipe.TenantId).GetProperty("id").GetGuid();
        var email = (await EuAsync(membro)).GetProperty("email").GetString()!;
        var naPropria = await TrocarEmpresaAsync(await EntrarAsync(email), propria);

        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/usuarios/{usuario}");

        await EsperarEncerradaAsync(membro);
        (await ListarAsync(naPropria.Token)).Should().ContainSingle()
            .Which.GetProperty("id").GetGuid().Should().Be(SessaoDoToken(naPropria.Token));
        await MotivoAsync(SessaoDoToken(membro), "remocao-equipe");
    }

    [Fact] // F20-31 (acesso ao portal revogado) e pergunta 2
    public async Task RevogacaoDoAcessoAoPortal_SessaoDoContato_CaiNaHoraEEncerrada()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente);
        (await ListarAsync(contato.Token)).Should().ContainSingle().Which.GetProperty("superficie").GetString().Should().Be("PORTAL");

        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{cliente}/contatos/{contato.Id}/acesso-portal");

        await EsperarEncerradaAsync(contato.Token, "/api/v1/portal/eu");
        await MotivoAsync(SessaoDoToken(contato.Token), "acesso-portal-revogado");
    }

    [Fact] // F20-31: os dados da sessão terminada saem até 30 dias depois do fim
    public async Task ExpurgoSessoes_TerminadaHaMaisDe30Dias_ApagaComOsRefreshEAsRecentesFicam()
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        var antiga = await EntrarAsync(equipe.EmailDono);
        using (var saida = await EnviarAsync(HttpMethod.Post, "/api/v1/auth/logout", null, antiga.Refresh))
            saida.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var inicio = api.Relogio.Agora;
        JsonElement resultado;
        try
        {
            api.Relogio.Agora = inicio.AddDays(2);
            var recente = await EntrarAsync(equipe.EmailDono);
            using (var saida = await EnviarAsync(HttpMethod.Post, "/api/v1/auth/logout", null, recente.Refresh))
                saida.StatusCode.Should().Be(HttpStatusCode.NoContent);

            // 31 dias depois da primeira saída: ela passou do prazo; a segunda saiu há 29 dias; a do cadastro venceu há 1.
            api.Relogio.Agora = inicio.AddDays(31);
            using var http = api.NovoHttp();
            using var requisicao = new HttpRequestMessage(HttpMethod.Post, new Uri("/internal/jobs/expurgo-sessoes", UriKind.Relative));
            requisicao.Headers.Add(JobsEndpoints.CabecalhoToken, ApiFixture.TokenJobs);
            using var resposta = await http.SendAsync(requisicao);
            resposta.StatusCode.Should().Be(HttpStatusCode.OK);
            resultado = await resposta.Content.ReadFromJsonAsync<JsonElement>();
        }
        finally
        {
            api.Relogio.Agora = inicio;
        }

        resultado.GetProperty("sessoesRemovidas").GetInt32().Should().BeGreaterThanOrEqualTo(1);
        await using var db = api.DaEquipe(equipe.TenantId);
        var sessoes = await db.Set<SessaoConta>().AsNoTracking().Where(s => s.UsuarioId == usuario).ToListAsync();
        sessoes.Should().HaveCount(2, "a da saída recente e a do cadastro, vencida há um dia, ficam");
        sessoes.Should().NotContain(s => s.Id == SessaoDoToken(antiga.Token));
        (await db.Set<RefreshToken>().AnyAsync(r => r.SessaoId == SessaoDoToken(antiga.Token)))
            .Should().BeFalse("os refresh tokens dela saem junto");
        (await db.Set<RefreshToken>().AnyAsync(r => r.SessaoId == SessaoDoToken(equipe.Dono))).Should().BeTrue();
    }

    [Fact] // F20-31 e D10: o passo no diário
    public async Task Diario_PassoExpurgoSessoes_ContaNaResposta()
    {
        using var http = api.NovoHttp();
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, new Uri("/internal/jobs/diario", UriKind.Relative));
        requisicao.Headers.Add(JobsEndpoints.CabecalhoToken, ApiFixture.TokenJobs);

        using var resposta = await http.SendAsync(requisicao);

        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        var resultado = await resposta.Content.ReadFromJsonAsync<JsonElement>();
        resultado.GetProperty("sessoesRemovidas").GetInt32().Should().BeGreaterThanOrEqualTo(0);
        resultado.GetProperty("refreshTokensRemovidos").GetInt32().Should().BeGreaterThanOrEqualTo(0);
        resultado.GetProperty("falhas").GetInt32().Should().Be(0);
    }

    [Fact] // F20-31 (renovação sem vínculo): a sessão termina e sai da lista
    public async Task Renovacao_ContaSemVinculoNaEmpresa_401ESessaoEncerradaForaDaLista()
    {
        var equipe = await Equipe.CriarAsync(api);
        var membro = await equipe.ComPapelAsync(Papel.NomeMembro);
        var eu = await EuAsync(membro);
        var usuario = eu.GetProperty("usuarioId").GetGuid();
        var email = eu.GetProperty("email").GetString()!;
        var propria = eu.GetProperty("tenants").EnumerateArray()
            .Single(t => t.GetProperty("id").GetGuid() != equipe.TenantId).GetProperty("id").GetGuid();
        var naEquipe = await TrocarEmpresaAsync(await EntrarAsync(email), equipe.TenantId);
        var naPropria = await TrocarEmpresaAsync(await EntrarAsync(email), propria);
        // O vínculo some por fora dos caminhos que encerram sessões.
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            db.Vinculos.Remove(await db.Vinculos.SingleAsync(v => v.UsuarioId == usuario));
            await db.SaveChangesAsync();
        }

        (await TentarRenovarAsync(naEquipe.Refresh)).Should().Be(HttpStatusCode.Unauthorized);

        await EsperarEncerradaAsync(naEquipe.Token);
        await MotivoAsync(SessaoDoToken(naEquipe.Token), "sem-vinculo");
        (await ListarAsync(naPropria.Token)).Select(s => s.GetProperty("id").GetGuid())
            .Should().Contain(SessaoDoToken(naPropria.Token)).And.NotContain(SessaoDoToken(naEquipe.Token));
    }

    [Fact] // F20-27 e F20-31: a que já terminou responde como inexistente, e o motivo do primeiro fim fica
    public async Task Encerramento_SessaoJaTerminada_404EMotivoNaoMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await EntrarAsync(equipe.EmailDono);
        using (var saida = await EnviarAsync(HttpMethod.Post, "/api/v1/auth/logout", null, outra.Refresh))
            saida.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var recusa = await equipe.EsperarAsync(
            HttpStatusCode.NotFound, HttpMethod.Post, $"{Sessoes}/{SessaoDoToken(outra.Token)}/encerramento");

        recusa.GetProperty("type").GetString().Should().Be(Erros + "nao-encontrado");
        await MotivoAsync(SessaoDoToken(outra.Token), "saida");
    }

    [Fact] // F20-30 e D2: o sid de outra conta, ou o tenant que não é o da sessão, não valem
    public async Task Requisicao_SidDeOutraContaOuTenantDiferenteDaSessao_401()
    {
        var equipe = await Equipe.CriarAsync(api);
        var colega = await equipe.ComPapelAsync(Papel.NomeMembro);
        var outraEmpresa = await Equipe.CriarAsync(api);

        await EsperarEncerradaAsync(ReassinarCom(equipe.Dono, ClaimsAcordu.Sessao, SessaoDoToken(colega).ToString()));
        await EsperarEncerradaAsync(ReassinarCom(equipe.Dono, ClaimsAcordu.Tenant, outraEmpresa.TenantId.ToString()));
        // O mesmo token, reassinado sem mudança, vale: o 401 acima é da conferência, não da assinatura.
        await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu",
            token: ReassinarCom(equipe.Dono, ClaimsAcordu.Sessao, SessaoDoToken(equipe.Dono).ToString()));
    }

    [Fact] // F20-26 e ADR 0020, item 5: refresh ativo sem sessão (emitido entre a migration e a versão nova) ganha uma
    public async Task Renovacao_RefreshSemSessao_AbreUmaSessaoEListaAMostra()
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            await db.Database.ExecuteSqlAsync($"UPDATE refresh_tokens SET sessao_id = NULL WHERE usuario_id = {usuario}");
            await db.Database.ExecuteSqlAsync($"DELETE FROM sessoes_conta WHERE usuario_id = {usuario}");
        }

        var renovada = await RenovarAsync(equipe.RefreshDono, Firefox);

        var sessao = (await ListarAsync(renovada.Token)).Should().ContainSingle().Subject;
        sessao.GetProperty("id").GetGuid().Should().Be(SessaoDoToken(renovada.Token));
        sessao.GetProperty("navegador").GetString().Should().Be("Firefox 133");
    }

    [Fact] // F20-31: vencida sem encerramento há mais de 30 dias e refresh soltos antigos também saem
    public async Task ExpurgoSessoes_VencidaHaMaisDe30DiasERefreshSoltos_ApagaSoOsForaDoPrazo()
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        var vencida = SessaoDoToken((await EntrarAsync(equipe.EmailDono)).Token);
        var agora = api.Relogio.Agora;
        var antes = agora.AddDays(-31);
        var dentro = agora.AddDays(-29);
        var futuro = agora.AddDays(5);
        Guid[] soltos = [Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7()];
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            await db.Set<SessaoConta>().Where(s => s.Id == vencida)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.ExpiraEm, antes));
            // Revogado, consumido e vencido fora do prazo; o quarto, revogado há 29 dias, fica.
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO refresh_tokens (id, usuario_id, tenant_id, hash, criado_em, expira_em, consumido_em, revogado_em)
                VALUES ({soltos[0]}, {usuario}, {equipe.TenantId}, {Hash()}, {antes}, {futuro}, NULL, {antes}),
                       ({soltos[1]}, {usuario}, {equipe.TenantId}, {Hash()}, {antes}, {futuro}, {antes}, NULL),
                       ({soltos[2]}, {usuario}, {equipe.TenantId}, {Hash()}, {antes}, {antes}, NULL, NULL),
                       ({soltos[3]}, {usuario}, {equipe.TenantId}, {Hash()}, {antes}, {futuro}, NULL, {dentro})
                """);
        }

        using var http = api.NovoHttp();
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, new Uri("/internal/jobs/expurgo-sessoes", UriKind.Relative));
        requisicao.Headers.Add(JobsEndpoints.CabecalhoToken, ApiFixture.TokenJobs);
        using var resposta = await http.SendAsync(requisicao);

        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        await using var leitura = api.DaEquipe(equipe.TenantId);
        (await leitura.Set<SessaoConta>().AnyAsync(s => s.Id == vencida)).Should().BeFalse("venceu há 31 dias");
        (await leitura.Set<SessaoConta>().AnyAsync(s => s.Id == SessaoDoToken(equipe.Dono))).Should().BeTrue("a aberta fica");
        (await leitura.Set<RefreshToken>().Where(r => soltos.Contains(r.Id)).Select(r => r.Id).ToListAsync())
            .Should().Equal(soltos[3]);

        static string Hash() => $"{Guid.NewGuid():N}{Guid.NewGuid():N}";
    }

    // ---------- F20-71: a lista é leitura ----------

    [Fact] // F20-71
    public async Task Lista_Leitura_NadaVaiATrilha()
    {
        var equipe = await Equipe.CriarAsync(api);
        await EntrarAsync(equipe.EmailDono);
        var antes = await TrilhaAsync(equipe);

        await ListarAsync(equipe.Dono);
        await ListarAsync(equipe.Dono);

        (await TrilhaAsync(equipe)).Should().BeEquivalentTo(antes);
    }

    // ---------- D2: a conferência por requisição ----------

    [Fact] // ADR 0020, item 5: token emitido antes do F20a, sem sid
    public async Task Requisicao_TokenSemSessao_401ComoOTokenVencido()
    {
        var equipe = await Equipe.CriarAsync(api);
        var semSid = TokenSemSessao(equipe.Dono);

        using var resposta = await EnviarAsync(HttpMethod.Get, "/api/v1/clientes", semSid);

        resposta.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var problema = await resposta.Content.ReadFromJsonAsync<JsonElement>();
        problema.GetProperty("type").GetString().Should().Be(Erros + "nao-autenticado");
        problema.GetProperty("detail").GetString().Should().Be(SessaoDaConta.Encerrada);
        // O SPA renova e segue: o refresh continua valendo.
        var renovada = await RenovarAsync(equipe.RefreshDono);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/clientes", token: renovada.Token);
    }

    [Fact] // D2: rotas públicas não conferem a sessão (o Bearer de outra sessão é ignorado)
    public async Task RotaPublica_TokenDeSessaoEncerrada_NaoConfere()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await EntrarAsync(equipe.EmailDono);
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Post, $"{Sessoes}/encerramento");

        using var cadastro = await EnviarAsync(HttpMethod.Get, "/api/v1/auth/cadastro", outra.Token);

        cadastro.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // ---------- apoio ----------

    private sealed record Aberta(string Token, string Refresh);

    private async Task<List<JsonElement>> ListarAsync(string token)
    {
        using var resposta = await EnviarAsync(HttpMethod.Get, Sessoes, token);
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, "corpo: {0}", texto);
        return [.. JsonDocument.Parse(texto).RootElement.Clone().EnumerateArray()];
    }

    private async Task<Aberta> EntrarAsync(string email, string? userAgent = null, string senha = Equipe.Senha)
    {
        using var resposta = await EnviarAsync(HttpMethod.Post, "/api/v1/auth/login", null, corpo: new { email, senha }, userAgent: userAgent);
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, "corpo: {0}", texto);
        return new Aberta(JsonDocument.Parse(texto).RootElement.GetProperty("accessToken").GetString()!, Cookie(resposta));
    }

    private async Task<Aberta> RenovarAsync(string refresh, string? userAgent = null)
    {
        using var resposta = await EnviarAsync(HttpMethod.Post, "/api/v1/auth/refresh", null, refresh, userAgent: userAgent);
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, "corpo: {0}", texto);
        return new Aberta(JsonDocument.Parse(texto).RootElement.GetProperty("accessToken").GetString()!, Cookie(resposta));
    }

    private async Task<HttpStatusCode> TentarRenovarAsync(string refresh)
    {
        using var resposta = await EnviarAsync(HttpMethod.Post, "/api/v1/auth/refresh", null, refresh);
        return resposta.StatusCode;
    }

    private async Task<Aberta> TrocarEmpresaAsync(Aberta sessao, Guid tenantId)
    {
        using var resposta = await EnviarAsync(
            HttpMethod.Post, "/api/v1/auth/tenant-ativo", sessao.Token, sessao.Refresh, corpo: new { tenantId });
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, "corpo: {0}", texto);
        return new Aberta(JsonDocument.Parse(texto).RootElement.GetProperty("accessToken").GetString()!, Cookie(resposta));
    }

    /// <summary>A sessão encerrada cai na requisição seguinte: o mesmo 401 do token vencido (D2).</summary>
    private async Task EsperarEncerradaAsync(string token, string rota = "/api/v1/auth/eu")
    {
        using var resposta = await EnviarAsync(HttpMethod.Get, rota, token);
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "corpo: {0}", texto);
        var problema = JsonDocument.Parse(texto).RootElement;
        problema.GetProperty("type").GetString().Should().Be(Erros + "nao-autenticado");
        problema.GetProperty("detail").GetString().Should().Be(SessaoDaConta.Encerrada);
    }

    private async Task<HttpResponseMessage> EnviarAsync(
        HttpMethod metodo, string rota, string? token, string? refresh = null, object? corpo = null, string? userAgent = null)
    {
        using var http = api.NovoHttp();
        using var requisicao = new HttpRequestMessage(metodo, new Uri(rota, UriKind.Relative));
        if (corpo is not null)
            requisicao.Content = JsonContent.Create(corpo);
        if (token is not null)
            requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (refresh is not null)
            requisicao.Headers.Add("Cookie", $"acordu_refresh={refresh}");
        if (userAgent is not null)
            requisicao.Headers.TryAddWithoutValidation("User-Agent", userAgent);
        return await http.SendAsync(requisicao);
    }

    private static string Cookie(HttpResponseMessage resposta) =>
        resposta.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("acordu_refresh=", StringComparison.Ordinal))
            .Split(';')[0]["acordu_refresh=".Length..];

    private async Task<JsonElement> EuAsync(string token)
    {
        using var resposta = await EnviarAsync(HttpMethod.Get, "/api/v1/auth/eu", token);
        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await resposta.Content.ReadFromJsonAsync<JsonElement>()).Clone();
    }

    private async Task<Guid> UsuarioAsync(string token) => (await EuAsync(token)).GetProperty("usuarioId").GetGuid();

    private static Guid SessaoDoToken(string token) => Guid.Parse(new JsonWebToken(token).GetClaim(ClaimsAcordu.Sessao).Value);

    private async Task MotivoAsync(Guid sessao, string motivo)
    {
        await using var db = api.DaEquipe(Guid.NewGuid());
        var linha = await db.Set<SessaoConta>().AsNoTracking().SingleAsync(s => s.Id == sessao);
        linha.EncerradaEm.Should().NotBeNull();
        linha.Motivo.Should().Be(motivo);
    }

    private async Task SituacaoAsync(Guid tenantId, string situacao)
    {
        var desde = api.Relogio.Agora.ToUniversalTime();
        await using var db = api.DaEquipe(tenantId);
        await db.Database.ExecuteSqlAsync(
            $"UPDATE tenants SET situacao = {situacao}, somente_leitura_desde = {desde} WHERE id = {tenantId}");
    }

    private async Task RenomearAsync(Guid tenantId, string nome)
    {
        await using var db = api.DaEquipe(tenantId);
        await db.Database.ExecuteSqlAsync($"UPDATE tenants SET nome = {nome} WHERE id = {tenantId}");
    }

    private async Task VincularAsync(Guid usuarioId, Guid tenantId, string papel)
    {
        await using var db = api.DaEquipe(tenantId);
        var alvo = (await db.Papeis.ToListAsync()).Single(p => p.Nome == papel);
        db.Add(Vinculo.Criar(Guid.NewGuid(), usuarioId, alvo));
        await db.SaveChangesAsync();
    }

    /// <summary>A mesma conta como contato de um cliente de outro prestador, com o convite aceito com a senha dela.</summary>
    private async Task<string> ContatoComAMesmaContaAsync(Equipe prestador, string email)
    {
        var cliente = await Cenarios.ClienteAsync(prestador);
        var contato = Cenarios.Id(await prestador.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos", new { nome = "Ana", email }));
        await prestador.EsperarAsync(
            HttpStatusCode.Accepted, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos/{contato}/acesso-portal",
            new { escopoPortal = "PROPRIAS" });
        using var resposta = await EnviarAsync(
            HttpMethod.Post, "/api/v1/auth/portal/convite", null, corpo: new { token = api.Emails.TokenDoConvite(email), senha = Equipe.Senha });
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.Created, "corpo: {0}", texto);
        return JsonDocument.Parse(texto).RootElement.GetProperty("accessToken").GetString()!;
    }

    private static async Task<List<Guid>> TrilhaAsync(Equipe equipe) =>
        [.. (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auditoria"))
            .GetProperty("itens").EnumerateArray().Select(r => r.GetProperty("id").GetGuid())];

    /// <summary>O mesmo token com uma claim trocada, assinado com a chave da API.</summary>
    private string ReassinarCom(string token, string tipo, string valor)
    {
        var claims = new JsonWebToken(token).Claims
            .Where(c => c.Type is not ("iss" or "aud" or "exp" or "nbf" or "iat"))
            .Select(c => new Claim(c.Type, c.Type == tipo ? valor : c.Value));
        return Assinar(claims);
    }

    /// <summary>O mesmo token, assinado de novo sem o <c>sid</c>: como os emitidos antes do F20a.</summary>
    private string TokenSemSessao(string token) =>
        Assinar(new JsonWebToken(token).Claims
            .Where(c => c.Type is not (ClaimsAcordu.Sessao or "iss" or "aud" or "exp" or "nbf" or "iat"))
            .Select(c => new Claim(c.Type, c.Value)));

    private string Assinar(IEnumerable<Claim> claims)
    {
        var agora = api.Relogio.Agora;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = ConfiguracaoJwt.Emissor,
            Audience = ConfiguracaoJwt.Audiencia,
            IssuedAt = agora.UtcDateTime,
            NotBefore = agora.UtcDateTime,
            Expires = agora.AddMinutes(30).UtcDateTime,
            Subject = new ClaimsIdentity(claims),
            SigningCredentials = new SigningCredentials(
                api.App.Services.GetRequiredService<ConfiguracaoJwt>().Chave, SecurityAlgorithms.HmacSha256),
        });
    }
}
