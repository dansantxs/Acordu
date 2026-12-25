using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Application.Autenticacao;
using Acordu.Domain.Entities;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Persistence.Auditoria;
using Acordu.Infrastructure.Seguranca;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F20, login em duas etapas (F20f; ADR 0021, itens 3 a 5; design D5 e §1.2): o desafio (F20-46, F20-48, F20-50), o
/// código (F20-47, F20-49, F20-51, F20-52), a sessão que segue sem pedir o código (F20-56), os convites (F20-57), a
/// redefinição (F20-58), a empresa só leitura (F20-60) e a trilha do login (F20-69, F20-70).
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class LoginComSegundoFatorTests(ApiFixture api)
{
    private const string Login = "/api/v1/auth/login";
    private const string LoginCodigo = "/api/v1/auth/login/codigo";
    private const string Convite = "/api/v1/auth/convite";
    private const string ConvitePortal = "/api/v1/auth/portal/convite";
    private const string Desligamento = "/api/v1/auth/conta/segundo-fator/desligamento";
    private const string Erros = "https://acordu.app.br/erros/";
    private const string OutraSenha = "uma-senha-nova-comprida";

    // ---------- F20-46 e F20-48: a primeira etapa ----------

    [Fact] // F20-46
    public async Task Login_SenhaCertaComSegundoFator_202ComDesafioSemCookieNemSessao()
    {
        var equipe = await Equipe.CriarAsync(api);
        await LigarAsync(equipe);
        var usuario = await UsuarioAsync(equipe.EmailDono);
        var sessoes = await SessoesAsync(usuario.Id);

        var login = await EntrarAsync(equipe);

        login.Status.Should().Be(HttpStatusCode.Accepted, "corpo: {0}", login.Texto);
        login.Refresh.Should().BeNull("sem o código não há sessão nem cookie");
        login.Json.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo("desafio", "expiraEm");
        login.Json.GetProperty("expiraEm").GetDateTimeOffset().Should()
            .BeCloseTo(api.Relogio.Agora + TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(1));
        (await SessoesAsync(usuario.Id)).Should().Be(sessoes);
        (await TrilhaAsync(equipe.TenantId)).Should().NotContain(r => r.Acao == "login.sucesso");
    }

    [Fact] // F20-46 (ADR 0021, item 5: o desafio não abre a API, e o access token não serve de desafio)
    public async Task Desafio_ComoAccessTokenEOContrario_401()
    {
        var equipe = await Equipe.CriarAsync(api);
        var (chave, _) = await LigarAsync(equipe);
        var desafio = await DesafioAsync(equipe);

        using var http = api.NovoHttp();
        using var eu = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/v1/auth/eu", UriKind.Relative));
        eu.Headers.Authorization = new AuthenticationHeaderValue("Bearer", desafio);
        using var comoToken = await http.SendAsync(eu);
        var comoDesafio = await CodigoAsync(equipe.Dono, Codigo(chave, 0));
        var adulterado = await CodigoAsync(desafio[..^4] + "AAAA", Codigo(chave, 0));
        var qualquer = await CodigoAsync("nao-e-um-token", Codigo(chave, 0));

        comoToken.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        EtapaRecusada(comoDesafio);
        EtapaRecusada(adulterado);
        EtapaRecusada(qualquer);
    }

    [Fact] // F20-48
    public async Task Login_SenhaErradaComSegundoFator_401IgualAoDaContaSemEle()
    {
        var com = await Equipe.CriarAsync(api);
        await LigarAsync(com);
        var sem = await Equipe.CriarAsync(api);

        var recusaCom = await EntrarAsync(com, "senha-errada-qualquer");
        var recusaSem = await EntrarAsync(sem, "senha-errada-qualquer");

        recusaCom.Status.Should().Be(HttpStatusCode.Unauthorized);
        SemRastreio(recusaCom).Should().Be(SemRastreio(recusaSem), "a recusa não revela o segundo fator");
        recusaCom.Refresh.Should().BeNull();
    }

    // ---------- F20-47: o código certo ----------

    [Fact] // F20-47
    public async Task Codigo_Certo_AbreASessaoNoUltimoTenantUsado()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.EmailDono);
        await VincularAsync(usuario.Id, outra.TenantId, Papel.NomeMembro);
        var (chave, _) = await LigarAsync(equipe);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, "/api/v1/auth/tenant-ativo", new { tenantId = outra.TenantId });

        var sessao = await CodigoAsync(await DesafioAsync(equipe), Codigo(chave, 0));

        sessao.Status.Should().Be(HttpStatusCode.OK, "corpo: {0}", sessao.Texto);
        sessao.Refresh.Should().NotBeNullOrEmpty("o cookie do login de hoje");
        var eu = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu", token: sessao.Token);
        eu.GetProperty("tenant").GetProperty("id").GetGuid().Should().Be(outra.TenantId);
        (await TrilhaAsync(outra.TenantId)).Should().ContainSingle(r => r.Acao == "login.sucesso" && r.UsuarioId == usuario.Id);
        (await TrilhaAsync(equipe.TenantId)).Should().NotContain(r => r.Acao == "login.sucesso");
    }

    // ---------- F20-49 e F20-70: o código errado ----------

    [Fact] // F20-49 e F20-70
    public async Task Codigo_Errado_400NoCodigoSemSessaoContaETrilhaSemTenant()
    {
        var equipe = await Equipe.CriarAsync(api);
        var (chave, _) = await LigarAsync(equipe);
        var usuario = await UsuarioAsync(equipe.EmailDono);
        var sessoes = await SessoesAsync(usuario.Id);
        var errado = Errado(chave);

        var recusa = await CodigoAsync(await DesafioAsync(equipe), errado);

        recusa.Status.Should().Be(HttpStatusCode.BadRequest, "corpo: {0}", recusa.Texto);
        recusa.Campo("codigo").Should().Be(MensagensDoSegundoFator.CodigoIncorreto);
        recusa.Refresh.Should().BeNull();
        (await SessoesAsync(usuario.Id)).Should().Be(sessoes);
        (await UsuarioAsync(equipe.EmailDono)).AccessFailedCount.Should().Be(1);
        var falha = (await FalhasAsync(usuario.Id)).Should().ContainSingle().Subject;
        falha.TenantId.Should().BeNull("visível só para a operação");
        var dados = JsonDocument.Parse(falha.Dados!).RootElement;
        dados.GetProperty("motivo").GetString().Should().Be("codigo");
        dados.GetProperty("email").GetString().Should().Be(equipe.EmailDono);
        falha.Dados.Should().NotContain(errado);
        var trilha = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auditoria");
        trilha.GetRawText().Should().NotContain("login.falha", "a empresa não vê");
    }

    [Fact] // F20-49 (pergunta 10: os erros de código e de senha somam, e a senha certa entre eles não zera)
    public async Task CodigoESenhaErrados_Somados_BloqueiamMesmoComASenhaCertaNoMeio()
    {
        var equipe = await Equipe.CriarAsync(api);
        var (chave, _) = await LigarAsync(equipe);
        var errados = SegundoFatorNosTestes.Errados(api, chave, 3);

        for (var i = 0; i < 2; i++)
            (await EntrarAsync(equipe, "senha-errada-qualquer")).Status.Should().Be(HttpStatusCode.Unauthorized);
        var desafio = "";
        foreach (var errado in errados)
        {
            // A senha certa de novo a cada tentativa: não zera a contagem.
            desafio = await DesafioAsync(equipe);
            (await CodigoAsync(desafio, errado)).Status.Should().Be(HttpStatusCode.BadRequest);
        }

        var usuario = await UsuarioAsync(equipe.EmailDono);
        usuario.LockoutEnd.Should().NotBeNull("5 falhas somadas bloqueiam");
        EtapaRecusada(await CodigoAsync(desafio, Codigo(chave, 0)));
        (await EntrarAsync(equipe)).Status.Should().Be(HttpStatusCode.Unauthorized, "o login também bloqueado");
        (await FalhasAsync(usuario.Id)).Select(Motivo).Should().Contain("bloqueado");
    }

    [Fact] // F20-49 (só o código certo zera a contagem)
    public async Task Codigo_Certo_ZeraAContagem()
    {
        var equipe = await Equipe.CriarAsync(api);
        var (chave, _) = await LigarAsync(equipe);
        await EntrarAsync(equipe, "senha-errada-qualquer");
        var desafio = await DesafioAsync(equipe);
        await CodigoAsync(desafio, Errado(chave));
        (await UsuarioAsync(equipe.EmailDono)).AccessFailedCount.Should().Be(2);

        (await CodigoAsync(desafio, Codigo(chave, 0))).Status.Should().Be(HttpStatusCode.OK);

        (await UsuarioAsync(equipe.EmailDono)).AccessFailedCount.Should().Be(0);
    }

    [Fact] // F20-49 (tentativas ao mesmo tempo não passam do limite: cada código só é conferido depois da falha anterior contar)
    public async Task Codigo_ErradosSimultaneos_SoCincoConferidosEAContaBloqueia()
    {
        var equipe = await Equipe.CriarAsync(api);
        var (chave, _) = await LigarAsync(equipe);
        var desafio = await DesafioAsync(equipe);

        var respostas = await Task.WhenAll(SegundoFatorNosTestes.Errados(api, chave, 12).Select(c => CodigoAsync(desafio, c)));

        respostas.Count(r => r.Status == HttpStatusCode.BadRequest).Should().Be(OpcoesIdentidade.TentativasAteBloquear);
        respostas.Count(r => r.Status == HttpStatusCode.Unauthorized).Should().Be(12 - OpcoesIdentidade.TentativasAteBloquear);
        (await UsuarioAsync(equipe.EmailDono)).LockoutEnd.Should().NotBeNull();
        EtapaRecusada(await CodigoAsync(desafio, Codigo(chave, 0)));
    }

    [Fact] // F20-49 (falhas de senha ao mesmo tempo também contam todas)
    public async Task Login_SenhasErradasSimultaneas_TodasContam()
    {
        var equipe = await Equipe.CriarAsync(api);

        await Task.WhenAll(Enumerable.Range(0, 4).Select(i => EntrarAsync(equipe, $"senha-errada-{i}")));

        (await UsuarioAsync(equipe.EmailDono)).AccessFailedCount.Should().Be(4);
    }

    [Theory] // F20-49 (F20-59 no login: fora do formato não consulta o banco nem conta)
    [InlineData("", MensagensDoSegundoFator.InformeOCodigo)]
    [InlineData("12345", MensagensDoSegundoFator.ForaDoFormato)]
    [InlineData("abcdef", MensagensDoSegundoFator.ForaDoFormato)]
    public async Task Codigo_VazioOuForaDoFormato_400SemContarNemTrilha(string codigo, string mensagem)
    {
        var equipe = await Equipe.CriarAsync(api);
        await LigarAsync(equipe);
        var usuario = await UsuarioAsync(equipe.EmailDono);

        var recusa = await CodigoAsync(await DesafioAsync(equipe), codigo);

        recusa.Status.Should().Be(HttpStatusCode.BadRequest);
        recusa.Campo("codigo").Should().Be(mensagem);
        (await UsuarioAsync(equipe.EmailDono)).AccessFailedCount.Should().Be(0);
        (await FalhasAsync(usuario.Id)).Should().BeEmpty();
    }

    [Fact] // F20-49 (o limite das rotas de /auth vale na etapa do código)
    public async Task Codigo_PassaDoLimiteDeAuth_429()
    {
        await using var app = await api.NovaApiAsync(new Dictionary<string, string?> { ["RateLimit:Auth:PorMinuto"] = "1" });

        var primeira = await SegundoFatorNosTestes.PostarAsync(app.GetTestClient(), LoginCodigo, new { desafio = "x", codigo = "123456" });
        var segunda = await SegundoFatorNosTestes.PostarAsync(app.GetTestClient(), LoginCodigo, new { desafio = "x", codigo = "123456" });

        primeira.Status.Should().Be(HttpStatusCode.Unauthorized);
        segunda.Status.Should().Be(HttpStatusCode.TooManyRequests);
    }

    // ---------- F20-50: a etapa vence ----------

    [Fact] // F20-50 e F20-70
    public async Task Codigo_DepoisDos5Minutos_401ETrilhaComDesafioVencido()
    {
        var equipe = await Equipe.CriarAsync(api);
        var (chave, _) = await LigarAsync(equipe);
        var usuario = await UsuarioAsync(equipe.EmailDono);
        var desafio = await DesafioAsync(equipe);
        var inicio = api.Relogio.Agora;
        RespostaDaApi vencida;
        api.Relogio.Agora = inicio + TimeSpan.FromMinutes(5);
        try
        {
            vencida = await CodigoAsync(desafio, Codigo(chave, 0));
        }
        finally
        {
            api.Relogio.Agora = inicio;
        }

        EtapaRecusada(vencida);
        vencida.Detalhe.Should().Be("A etapa do código venceu. Entre de novo.");
        var falha = (await FalhasAsync(usuario.Id)).Should().ContainSingle().Subject;
        falha.TenantId.Should().BeNull();
        Motivo(falha).Should().Be("desafio-vencido");
        (await UsuarioAsync(equipe.EmailDono)).AccessFailedCount.Should().Be(0, "o código nem foi conferido");
    }

    [Fact] // F20-50 (dentro do prazo ainda vale)
    public async Task Codigo_PoucoAntesDos5Minutos_AbreASessao()
    {
        var equipe = await Equipe.CriarAsync(api);
        var (chave, _) = await LigarAsync(equipe);
        var desafio = await DesafioAsync(equipe);
        var inicio = api.Relogio.Agora;
        api.Relogio.Agora = inicio + TimeSpan.FromSeconds(298);
        try
        {
            (await CodigoAsync(desafio, Codigo(chave, 0))).Status.Should().Be(HttpStatusCode.OK);
        }
        finally
        {
            api.Relogio.Agora = inicio;
        }
    }

    [Fact] // F20-50 (ADR 0021, item 5: trocar a senha ou desligar o fator invalida o desafio aberto)
    public async Task Codigo_SenhaRedefinidaOuFatorDesligadoDepoisDoDesafio_401()
    {
        var redefinida = await Equipe.CriarAsync(api);
        var (chave, _) = await LigarAsync(redefinida);
        var desafio = await DesafioAsync(redefinida);
        (await (await RedefinicaoAsync(redefinida.EmailDono, Equipe.Senha))()).Status.Should().Be(HttpStatusCode.NoContent);
        var desligada = await Equipe.CriarAsync(api);
        var (_, codigos) = await LigarAsync(desligada);
        var desafioDesligado = await DesafioAsync(desligada);
        await desligada.EsperarAsync(
            HttpStatusCode.NoContent, HttpMethod.Post, Desligamento, new { senha = Equipe.Senha, codigo = codigos[0] });

        EtapaRecusada(await CodigoAsync(desafio, Codigo(chave, 0)));
        EtapaRecusada(await CodigoAsync(desafioDesligado, codigos[1]));
    }

    [Fact] // F20-50 (trava da conta: a redefinição que grava antes da trava vence a etapa do código)
    public async Task Codigo_RedefinicaoAntesDaTrava_401ENaoAbreSessao()
    {
        var equipe = await Equipe.CriarAsync(api);
        var (_, codigos) = await LigarAsync(equipe);
        var usuario = await UsuarioAsync(equipe.EmailDono);
        var desafio = await DesafioAsync(equipe);
        var outra = new AcaoAntesDaTravaDaConta(await RedefinicaoAsync(equipe.EmailDono, OutraSenha));
        await using var app = await ApiComAsync(outra);

        var codigo = await SegundoFatorNosTestes.PostarAsync(app.GetTestClient(), LoginCodigo, new { desafio, codigo = codigos[0] });

        (await outra.ResultadoAsync()).Status.Should().Be(HttpStatusCode.NoContent);
        EtapaRecusada(codigo);
        (await RestantesAsync(usuario.Id)).Should().Be(10, "o código não foi gasto");
    }

    // ---------- F20-51: o código já usado ----------

    [Fact] // F20-51
    public async Task Codigo_DoAplicativoJaUsadoParaEntrar_400ComoErrado()
    {
        var equipe = await Equipe.CriarAsync(api);
        var (chave, _) = await LigarAsync(equipe);
        (await CodigoAsync(await DesafioAsync(equipe), Codigo(chave, 0))).Status.Should().Be(HttpStatusCode.OK);

        var deNovo = await CodigoAsync(await DesafioAsync(equipe), Codigo(chave, 0));

        deNovo.Status.Should().Be(HttpStatusCode.BadRequest);
        deNovo.Campo("codigo").Should().Be(MensagensDoSegundoFator.CodigoIncorreto);
        (await UsuarioAsync(equipe.EmailDono)).AccessFailedCount.Should().Be(1);
    }

    [Theory] // F20-51 e F20-52 (o mesmo código em dois logins ao mesmo tempo: um passa)
    [InlineData(false)]
    [InlineData(true)]
    public async Task Codigo_OMesmoEmDoisLoginsSimultaneos_SoUmEntra(bool recuperacao)
    {
        var equipe = await Equipe.CriarAsync(api);
        var (chave, codigos) = await LigarAsync(equipe);
        var codigo = recuperacao ? codigos[0] : Codigo(chave, 0);
        var desafios = new[] { await DesafioAsync(equipe), await DesafioAsync(equipe) };

        var respostas = await Task.WhenAll(desafios.Select(d => CodigoAsync(d, codigo)));

        respostas.Select(r => r.Status).Should().BeEquivalentTo([HttpStatusCode.OK, HttpStatusCode.BadRequest]);
    }

    // ---------- F20-52 e F20-69: o código de recuperação ----------

    [Fact] // F20-52 e F20-69
    public async Task CodigoDeRecuperacao_NaoUsado_AbreASessaoNaoValeMaisAvisaERegistra()
    {
        var equipe = await Equipe.CriarAsync(api);
        var (_, codigos) = await LigarAsync(equipe);
        var usuario = await UsuarioAsync(equipe.EmailDono);

        var sessao = await CodigoAsync(await DesafioAsync(equipe), codigos[2].ToLowerInvariant());

        sessao.Status.Should().Be(HttpStatusCode.OK, "corpo: {0}", sessao.Texto);
        var aviso = api.Emails.Para(equipe.EmailDono).Should()
            .ContainSingle(m => m.Categoria == MensagensDeConta.CategoriaCodigoRecuperacaoUsado).Subject;
        aviso.Texto.Should().Contain("Restam 9 códigos de recuperação").And.NotContain(codigos[2]);
        var trilha = await TrilhaAsync(equipe.TenantId);
        trilha.Should().ContainSingle(r => r.Acao == "login.sucesso" && r.UsuarioId == usuario.Id);
        var uso = trilha.Should().ContainSingle(r => r.Acao == "conta.segundo-fator.recuperacao").Subject;
        uso.AlvoId.Should().Be(usuario.Id);
        JsonDocument.Parse(uso.Dados!).RootElement.EnumerateObject().Should().ContainSingle()
            .Which.Value.GetInt32().Should().Be(9, "só quantos restam, nunca o código");
        var deNovo = await CodigoAsync(await DesafioAsync(equipe), codigos[2]);
        deNovo.Status.Should().Be(HttpStatusCode.BadRequest);
        deNovo.Campo("codigo").Should().Be(MensagensDoSegundoFator.CodigoIncorreto);
    }

    [Fact] // F20-52 (chave perdida: o aplicativo não confere, e o código de recuperação ainda entra)
    public async Task CodigoDeRecuperacao_NenhumaChaveAbreOSegredo_Entra()
    {
        var equipe = await Equipe.CriarAsync(api);
        var (chave, codigos) = await LigarAsync(equipe);
        await using var app = await api.NovaApiAsync(new Dictionary<string, string?>
        {
            ["Conta:ChaveSegundoFator"] = Convert.ToBase64String(new byte[CifraSegundoFator.TamanhoChave]),
        });
        var desafio = await DesafioAsync(equipe);

        var aplicativo = await SegundoFatorNosTestes.PostarAsync(app.GetTestClient(), LoginCodigo, new { desafio, codigo = Codigo(chave, 0) });
        var recuperacao = await SegundoFatorNosTestes.PostarAsync(app.GetTestClient(), LoginCodigo, new { desafio, codigo = codigos[0] });

        aplicativo.Status.Should().Be(HttpStatusCode.BadRequest);
        recuperacao.Status.Should().Be(HttpStatusCode.OK, "corpo: {0}", recuperacao.Texto);
    }

    [Fact] // F20-52 (isolamento: o código de recuperação de outra conta não entra)
    public async Task CodigoDeRecuperacao_DeOutraConta_400EContinuaValendoNaDela()
    {
        var equipe = await Equipe.CriarAsync(api);
        await LigarAsync(equipe);
        var outra = await Equipe.CriarAsync(api);
        var (_, deOutra) = await LigarAsync(outra);

        (await CodigoAsync(await DesafioAsync(equipe), deOutra[0])).Status.Should().Be(HttpStatusCode.BadRequest);

        (await CodigoAsync(await DesafioAsync(outra), deOutra[0])).Status.Should().Be(HttpStatusCode.OK);
    }

    // ---------- F20-56: renovar e trocar de empresa ----------

    [Fact] // F20-56
    public async Task RenovacaoETrocaDeEmpresa_ComSegundoFator_NaoPedemOCodigo()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        await VincularAsync((await UsuarioAsync(equipe.EmailDono)).Id, outra.TenantId, Papel.NomeMembro);
        var (chave, _) = await LigarAsync(equipe);
        var sessao = await CodigoAsync(await DesafioAsync(equipe), Codigo(chave, 0));

        var renovada = await SegundoFatorNosTestes.PostarAsync(api.NovoHttp(), "/api/v1/auth/refresh", null, refresh: sessao.Refresh);
        renovada.Status.Should().Be(HttpStatusCode.OK, "corpo: {0}", renovada.Texto);
        var trocada = await SegundoFatorNosTestes.PostarAsync(
            api.NovoHttp(), "/api/v1/auth/tenant-ativo", new { tenantId = outra.TenantId }, renovada.Token, renovada.Refresh);

        trocada.Status.Should().Be(HttpStatusCode.OK, "corpo: {0}", trocada.Texto);
        trocada.Token.Should().NotBeNullOrEmpty();
    }

    // ---------- F20-57: convites com conta existente ----------

    [Theory] // F20-57
    [InlineData(Convite)]
    [InlineData(ConvitePortal)]
    public async Task Convite_ContaComSegundoFator_PedeOCodigoESoOCertoCriaOVinculo(string rota)
    {
        var (convidado, prestador, token) = await ConvidadoAsync(rota);
        var (chave, _) = await LigarAsync(convidado);
        var usuario = await UsuarioAsync(convidado.EmailDono);
        var sessoes = await SessoesAsync(usuario.Id);
        await EntrarAsync(convidado, "senha-errada-qualquer");

        var semCodigo = await AceitarAsync(rota, token, null);
        semCodigo.Status.Should().Be(HttpStatusCode.BadRequest, "corpo: {0}", semCodigo.Texto);
        semCodigo.Campo("codigo").Should().Be("Informe o código do aplicativo autenticador ou um código de recuperação.");
        (await UsuarioAsync(convidado.EmailDono)).AccessFailedCount.Should().Be(1, "a senha certa sem o código não conta nem zera");
        var fora = await AceitarAsync(rota, token, "12ab");
        fora.Campo("codigo").Should().Be(MensagensDoSegundoFator.ForaDoFormato);
        (await UsuarioAsync(convidado.EmailDono)).AccessFailedCount.Should().Be(1);
        var errado = await AceitarAsync(rota, token, Errado(chave));
        errado.Status.Should().Be(HttpStatusCode.BadRequest);
        errado.Campo("codigo").Should().Be(MensagensDoSegundoFator.CodigoIncorreto);
        errado.Refresh.Should().BeNull();
        (await UsuarioAsync(convidado.EmailDono)).AccessFailedCount.Should().Be(2);
        (await VinculadoAsync(usuario.Id, prestador.TenantId)).Should().BeFalse();
        (await SessoesAsync(usuario.Id)).Should().Be(sessoes);
        (await ConsultaDoConviteAsync(rota, token)).Should().Be(HttpStatusCode.OK, "o convite continua pendente");

        var certo = await AceitarAsync(rota, token, Codigo(chave, 0));

        certo.Status.Should().Be(HttpStatusCode.Created, "corpo: {0}", certo.Texto);
        certo.Refresh.Should().NotBeNullOrEmpty();
        (await VinculadoAsync(usuario.Id, prestador.TenantId)).Should().BeTrue();
        (await UsuarioAsync(convidado.EmailDono)).AccessFailedCount.Should().Be(0, "só o código certo zera");
        (await CodigoAsync(await DesafioAsync(convidado), Codigo(chave, 0))).Status.Should().Be(HttpStatusCode.BadRequest, "o código já foi usado");
    }

    [Theory] // F20-57 (com um código de recuperação: usado uma vez, com aviso e trilha na empresa do convite)
    [InlineData(Convite)]
    [InlineData(ConvitePortal)]
    public async Task Convite_CodigoDeRecuperacao_AceitaAvisaERegistraNaEmpresaDoConvite(string rota)
    {
        var (convidado, prestador, token) = await ConvidadoAsync(rota);
        var (_, codigos) = await LigarAsync(convidado);
        var usuario = await UsuarioAsync(convidado.EmailDono);

        (await AceitarAsync(rota, token, codigos[0])).Status.Should().Be(HttpStatusCode.Created);

        (await RestantesAsync(usuario.Id)).Should().Be(9);
        api.Emails.Para(convidado.EmailDono).Should().ContainSingle(m => m.Categoria == MensagensDeConta.CategoriaCodigoRecuperacaoUsado);
        (await TrilhaAsync(prestador.TenantId)).Should().ContainSingle(r => r.Acao == "conta.segundo-fator.recuperacao" && r.AlvoId == usuario.Id);
        (await TrilhaAsync(convidado.TenantId)).Should().NotContain(r => r.Acao == "conta.segundo-fator.recuperacao");
    }

    [Theory] // F20-57 (recusa depois do código certo: a transação volta inteira, e o código não é gasto)
    [InlineData(Convite)]
    [InlineData(ConvitePortal)]
    public async Task Convite_EmpresaSoLeituraComCodigoCerto_422ENaoGastaOCodigo(string rota)
    {
        var (convidado, prestador, token) = await ConvidadoAsync(rota);
        var (_, codigos) = await LigarAsync(convidado);
        var usuario = await UsuarioAsync(convidado.EmailDono);
        await SituacaoAsync(prestador.TenantId, "VENCIDA");

        var recusa = await AceitarAsync(rota, token, codigos[0]);

        recusa.Status.Should().Be(HttpStatusCode.UnprocessableEntity, "corpo: {0}", recusa.Texto);
        (await RestantesAsync(usuario.Id)).Should().Be(10);
        api.Emails.Para(convidado.EmailDono).Should().NotContain(m => m.Categoria == MensagensDeConta.CategoriaCodigoRecuperacaoUsado);
    }

    [Fact] // F20-57 e F20-49 (códigos errados ao mesmo tempo no aceite também não passam do limite)
    public async Task Convite_CodigosErradosSimultaneos_SoCincoConferidosEAContaBloqueia()
    {
        var (convidado, prestador, token) = await ConvidadoAsync(Convite);
        var (chave, _) = await LigarAsync(convidado);

        var respostas = await Task.WhenAll(
            SegundoFatorNosTestes.Errados(api, chave, 10).Select(c => AceitarAsync(Convite, token, c)));

        respostas.Should().OnlyContain(r => r.Status == HttpStatusCode.BadRequest);
        respostas.Count(r => r.Campo("codigo") is not null).Should().Be(OpcoesIdentidade.TentativasAteBloquear);
        respostas.Count(r => r.Campo("senha") == MensagensDoSegundoFator.Bloqueada).Should().Be(5);
        (await VinculadoAsync((await UsuarioAsync(convidado.EmailDono)).Id, prestador.TenantId)).Should().BeFalse();
    }

    [Fact] // F20-57 (trava da conta: a redefinição que grava antes da trava vence o aceite com a senha antiga)
    public async Task Convite_RedefinicaoAntesDaTrava_400NaSenhaENadaMuda()
    {
        var (convidado, prestador, token) = await ConvidadoAsync(Convite);
        var (_, codigos) = await LigarAsync(convidado);
        var usuario = await UsuarioAsync(convidado.EmailDono);
        var outra = new AcaoAntesDaTravaDaConta(await RedefinicaoAsync(convidado.EmailDono, OutraSenha));
        await using var app = await ApiComAsync(outra);

        var aceite = await AceitarAsync(Convite, token, codigos[0], app.GetTestClient());

        (await outra.ResultadoAsync()).Status.Should().Be(HttpStatusCode.NoContent);
        aceite.Status.Should().Be(HttpStatusCode.BadRequest, "corpo: {0}", aceite.Texto);
        aceite.Campo("senha").Should().StartWith("Senha incorreta.");
        (await VinculadoAsync(usuario.Id, prestador.TenantId)).Should().BeFalse();
        (await RestantesAsync(usuario.Id)).Should().Be(10);
        (await UsuarioAsync(convidado.EmailDono)).AccessFailedCount.Should().Be(0);
    }

    [Fact] // F20-46 e F20-47 (contato do portal: as duas etapas, e a sessão que abre é só a do portal)
    public async Task Login_ContatoDoPortalComSegundoFator_PedeOCodigoEAbreSoOPortal()
    {
        var equipe = await Equipe.CriarAsync(api);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, await Cenarios.ClienteAsync(equipe));
        var (chave, _) = await SegundoFatorNosTestes.LigarAsync(api, contato.Token, ContatosDoPortal.Senha);

        var login = await SegundoFatorNosTestes.PostarAsync(
            api.NovoHttp(), Login, new { email = contato.Email, senha = ContatosDoPortal.Senha });

        login.Status.Should().Be(HttpStatusCode.Accepted, "corpo: {0}", login.Texto);
        login.Refresh.Should().BeNull();
        var sessao = await CodigoAsync(login.Json.GetProperty("desafio").GetString()!, Codigo(chave, 0));
        sessao.Status.Should().Be(HttpStatusCode.OK, "corpo: {0}", sessao.Texto);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/portal/eu", token: sessao.Token);
        await equipe.EsperarAsync(HttpStatusCode.Forbidden, HttpMethod.Get, "/api/v1/clientes", token: sessao.Token);
    }

    [Fact] // F20-50 (ADR 0021, item 5: a troca em Minha conta, e desligar e ligar de novo, mudam o carimbo do desafio)
    public async Task Codigo_SenhaTrocadaOuFatorReligadoDepoisDoDesafio_401()
    {
        var trocada = await Equipe.CriarAsync(api);
        var (chave, codigos) = await LigarAsync(trocada);
        var desafio = await DesafioAsync(trocada);
        await trocada.EsperarAsync(
            HttpStatusCode.NoContent, HttpMethod.Post, "/api/v1/auth/conta/senha",
            new { senhaAtual = Equipe.Senha, senhaNova = OutraSenha, codigo = codigos[0] });
        var religada = await Equipe.CriarAsync(api);
        var (_, antigos) = await LigarAsync(religada);
        var desafioReligado = await DesafioAsync(religada);
        await religada.EsperarAsync(
            HttpStatusCode.NoContent, HttpMethod.Post, Desligamento, new { senha = Equipe.Senha, codigo = antigos[0] });
        var (chaveNova, _) = await LigarAsync(religada);

        EtapaRecusada(await CodigoAsync(desafio, Codigo(chave, 0)));
        EtapaRecusada(await CodigoAsync(desafioReligado, Codigo(chaveNova, 0)));
    }

    [Theory] // F20-57 (senha errada responde como hoje: não pede o código, não o gasta e conta)
    [InlineData(Convite)]
    [InlineData(ConvitePortal)]
    public async Task Convite_SenhaErradaComSegundoFator_400NaSenhaSemRevelarOFator(string rota)
    {
        var (convidado, prestador, token) = await ConvidadoAsync(rota);
        var (_, codigos) = await LigarAsync(convidado);
        var usuario = await UsuarioAsync(convidado.EmailDono);

        foreach (var codigo in new[] { null, codigos[0] })
        {
            var recusa = await AceitarAsync(rota, token, codigo, senha: "senha-errada-qualquer");
            recusa.Status.Should().Be(HttpStatusCode.BadRequest, "corpo: {0}", recusa.Texto);
            recusa.Campo("senha").Should().StartWith("Senha incorreta.");
            recusa.Campo("codigo").Should().BeNull();
        }

        (await UsuarioAsync(convidado.EmailDono)).AccessFailedCount.Should().Be(2);
        (await RestantesAsync(usuario.Id)).Should().Be(10);
        (await VinculadoAsync(usuario.Id, prestador.TenantId)).Should().BeFalse();
    }

    [Theory] // F20-49 e F20-57 (senha e código somam no aceite; bloqueada, nem o código certo cria o vínculo)
    [InlineData(Convite)]
    [InlineData(ConvitePortal)]
    public async Task Convite_FalhasSomadasComASenhaCertaNoMeio_BloqueiaERecusaOCodigoCerto(string rota)
    {
        var (convidado, prestador, token) = await ConvidadoAsync(rota);
        var (chave, codigos) = await LigarAsync(convidado);
        var usuario = await UsuarioAsync(convidado.EmailDono);
        var sessoes = await SessoesAsync(usuario.Id);
        var desafio = await DesafioAsync(convidado);
        for (var i = 0; i < 2; i++)
            await AceitarAsync(rota, token, null, senha: "senha-errada-qualquer");
        foreach (var errado in SegundoFatorNosTestes.Errados(api, chave, 3))
        {
            (await AceitarAsync(rota, token, null)).Campo("codigo").Should().Be(MensagensDoSegundoFator.InformeOCodigo);
            (await AceitarAsync(rota, token, errado)).Campo("codigo").Should().Be(MensagensDoSegundoFator.CodigoIncorreto);
        }

        var aceite = await AceitarAsync(rota, token, codigos[0]);

        aceite.Status.Should().Be(HttpStatusCode.BadRequest, "corpo: {0}", aceite.Texto);
        aceite.Campo("senha").Should().Be(MensagensDoSegundoFator.Bloqueada);
        EtapaRecusada(await CodigoAsync(desafio, codigos[1]));
        (await RestantesAsync(usuario.Id)).Should().Be(10, "nenhum código é gasto com a conta bloqueada");
        (await VinculadoAsync(usuario.Id, prestador.TenantId)).Should().BeFalse();
        (await SessoesAsync(usuario.Id)).Should().Be(sessoes);
        (await ConsultaDoConviteAsync(rota, token)).Should().Be(HttpStatusCode.OK, "o convite continua pendente");
    }

    // ---------- F20-58: redefinição de senha ----------

    [Fact] // F20-58
    public async Task RedefinicaoDeSenha_ComSegundoFator_ASenhaMudaEAProximaEntradaPedeOCodigo()
    {
        var equipe = await Equipe.CriarAsync(api);
        var (chave, _) = await LigarAsync(equipe);

        (await (await RedefinicaoAsync(equipe.EmailDono, OutraSenha))()).Status.Should().Be(HttpStatusCode.NoContent);

        (await EntrarAsync(equipe)).Status.Should().Be(HttpStatusCode.Unauthorized, "a senha antiga não vale");
        var login = await EntrarAsync(equipe, OutraSenha);
        login.Status.Should().Be(HttpStatusCode.Accepted, "o segundo fator continua ligado");
        (await CodigoAsync(login.Json.GetProperty("desafio").GetString()!, Codigo(chave, 0))).Status.Should().Be(HttpStatusCode.OK);
    }

    // ---------- F20-60: empresa só leitura ----------

    [Theory] // F20-60
    [InlineData("VENCIDA")]
    [InlineData("CANCELADA")]
    public async Task SegundoFator_EmpresaSoLeitura_LigaUsaGeraEDesligaComoSempre(string situacao)
    {
        var equipe = await Equipe.CriarAsync(api);
        await SituacaoAsync(equipe.TenantId, situacao);

        var (chave, codigos) = await LigarAsync(equipe);
        var sessao = await CodigoAsync(await DesafioAsync(equipe), codigos[0]);
        sessao.Status.Should().Be(HttpStatusCode.OK, "corpo: {0}", sessao.Texto);
        var novos = await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Post, "/api/v1/auth/conta/segundo-fator/codigos",
            new { senha = Equipe.Senha, codigo = Codigo(chave, 0) }, sessao.Token);
        novos.GetProperty("codigosRecuperacao").GetArrayLength().Should().Be(10);
        await equipe.EsperarAsync(
            HttpStatusCode.NoContent, HttpMethod.Post, Desligamento, new { senha = Equipe.Senha, codigo = Codigo(chave, 1) }, sessao.Token);

        (await EntrarAsync(equipe)).Status.Should().Be(HttpStatusCode.OK, "a próxima entrada é só com a senha");
        api.Emails.Para(equipe.EmailDono).Select(m => m.Categoria).Should().Contain(
        [
            MensagensDeConta.CategoriaSegundoFatorLigado, MensagensDeConta.CategoriaCodigoRecuperacaoUsado,
            MensagensDeConta.CategoriaSegundoFatorDesligado,
        ]);
        (await TrilhaAsync(equipe.TenantId)).Select(r => r.Acao).Should().Contain(
        [
            "conta.segundo-fator.ativacao", "conta.segundo-fator.recuperacao", "conta.segundo-fator.codigos",
            "conta.segundo-fator.desativacao",
        ]);
    }

    // ---------- Rodada 1 da revisão: a contagem não depende da conexão do cliente ----------

    [Theory] // F20-49 (a conexão abortada depois do erro conhecido: a falha conta e vai à trilha mesmo assim)
    [InlineData("senha", "FOR UPDATE")]
    [InlineData("codigo", "UPDATE usuarios")]
    [InlineData("codigo", "FROM codigos_recuperacao")] // entre conferir o código e contar
    public async Task Login_ConexaoAbortadaDepoisDoErro_AFalhaContaEVaiATrilha(string motivo, string comando)
    {
        var equipe = await Equipe.CriarAsync(api);
        var (chave, _) = await LigarAsync(equipe);
        var usuario = await UsuarioAsync(equipe.EmailDono);
        var codigo = comando.StartsWith("FROM", StringComparison.Ordinal) ? RecuperacaoQueNaoExiste : Errado(chave);
        var (rota, corpo) = motivo == "senha"
            ? (Login, (object)new { email = equipe.EmailDono, senha = "senha-errada-qualquer" })
            : (LoginCodigo, new { desafio = await DesafioAsync(equipe), codigo });

        await PostarAbortandoAsync(rota, corpo, comando);

        (await UsuarioAsync(equipe.EmailDono)).AccessFailedCount.Should().Be(1);
        (await FalhasAsync(usuario.Id)).Should().ContainSingle().Which.Dados.Should().Contain(motivo);
    }

    [Theory] // F20-57 e F20-49 (o mesmo no aceite de convite)
    [InlineData(Convite, "UPDATE usuarios")]
    [InlineData(Convite, "FROM codigos_recuperacao")]
    [InlineData(ConvitePortal, "UPDATE usuarios")]
    [InlineData(ConvitePortal, "FROM codigos_recuperacao")]
    public async Task Convite_ConexaoAbortadaDepoisDoCodigoErrado_AFalhaConta(string rota, string comando)
    {
        var (convidado, prestador, token) = await ConvidadoAsync(rota);
        await LigarAsync(convidado);

        await PostarAbortandoAsync(rota, CorpoDoAceite(rota, token, RecuperacaoQueNaoExiste), comando);

        var usuario = await UsuarioAsync(convidado.EmailDono);
        usuario.AccessFailedCount.Should().Be(1);
        (await VinculadoAsync(usuario.Id, prestador.TenantId)).Should().BeFalse();
    }

    [Fact] // F20-55 e F20-49 (o mesmo nas ações da conta com o código)
    public async Task Desligamento_ConexaoAbortadaDepoisDoCodigoErrado_AFalhaConta()
    {
        var equipe = await Equipe.CriarAsync(api);
        await LigarAsync(equipe);

        await PostarAbortandoAsync(
            Desligamento, new { senha = Equipe.Senha, codigo = RecuperacaoQueNaoExiste }, "FROM codigos_recuperacao", equipe.Dono);

        (await UsuarioAsync(equipe.EmailDono)).AccessFailedCount.Should().Be(1);
    }

    [Fact] // F20-47 e F20-52 (premissa 1: o vínculo saiu entre as duas etapas)
    public async Task Codigo_VinculoRemovidoDepoisDoDesafio_401SemVinculoENaoGastaOCodigo()
    {
        var equipe = await Equipe.CriarAsync(api);
        var (_, codigos) = await LigarAsync(equipe);
        var usuario = await UsuarioAsync(equipe.EmailDono);
        var desafio = await DesafioAsync(equipe);
        var sessoes = await SessoesAsync(usuario.Id);
        await using (var db = api.DaEquipe(equipe.TenantId))
            await db.Vinculos.Where(v => v.UsuarioId == usuario.Id).ExecuteDeleteAsync();

        EtapaRecusada(await CodigoAsync(desafio, codigos[0]));

        Motivo((await FalhasAsync(usuario.Id)).Should().ContainSingle().Subject).Should().Be("sem-vinculo");
        (await RestantesAsync(usuario.Id)).Should().Be(10, "o código não foi gasto");
        (await SessoesAsync(usuario.Id)).Should().Be(sessoes);
        api.Emails.Para(equipe.EmailDono).Should().NotContain(m => m.Categoria == MensagensDeConta.CategoriaCodigoRecuperacaoUsado);
    }

    [Theory] // F20-49 (quem abortou depois do código certo: a transação volta, o código não é gasto e nada abre)
    [InlineData(true, "UPDATE codigos_recuperacao")]
    [InlineData(true, "INSERT INTO sessoes_conta")]
    [InlineData(false, "UPDATE segundos_fatores")]
    [InlineData(false, "INSERT INTO sessoes_conta")]
    public async Task Codigo_ConexaoAbortadaDepoisDoCodigoCerto_NaoGastaNemAbreSessao(bool recuperacao, string comando)
    {
        var equipe = await Equipe.CriarAsync(api);
        var (chave, codigos) = await LigarAsync(equipe);
        var usuario = await UsuarioAsync(equipe.EmailDono);
        await EntrarAsync(equipe, "senha-errada-qualquer");
        var desafio = await DesafioAsync(equipe);
        var sessoes = await SessoesAsync(usuario.Id);
        var codigo = recuperacao ? codigos[0] : Codigo(chave, 0);

        await PostarAbortandoAsync(LoginCodigo, new { desafio, codigo }, comando);

        (await SessoesAsync(usuario.Id)).Should().Be(sessoes);
        (await RestantesAsync(usuario.Id)).Should().Be(10);
        (await UsuarioAsync(equipe.EmailDono)).AccessFailedCount.Should().Be(1, "a contagem não zera sem a sessão");
        (await TrilhaAsync(equipe.TenantId)).Select(r => r.Acao).Should()
            .NotContain(["login.sucesso", "conta.segundo-fator.recuperacao"]);
        api.Emails.Para(equipe.EmailDono).Should().NotContain(m => m.Categoria == MensagensDeConta.CategoriaCodigoRecuperacaoUsado);
        (await CodigoAsync(desafio, codigo)).Status.Should().Be(HttpStatusCode.OK, "o mesmo código ainda vale");
    }

    [Theory] // F20-57 (o mesmo no aceite: nem vínculo nem sessão, o convite continua pendente e o código vale)
    [InlineData(Convite, "UPDATE codigos_recuperacao")]
    [InlineData(Convite, "INSERT INTO sessoes_conta")]
    [InlineData(ConvitePortal, "UPDATE codigos_recuperacao")]
    [InlineData(ConvitePortal, "INSERT INTO sessoes_conta")]
    public async Task Convite_ConexaoAbortadaDepoisDoCodigoCerto_NaoGastaNemCriaVinculo(string rota, string comando)
    {
        var (convidado, prestador, token) = await ConvidadoAsync(rota);
        var (_, codigos) = await LigarAsync(convidado);
        var usuario = await UsuarioAsync(convidado.EmailDono);
        var sessoes = await SessoesAsync(usuario.Id);

        await PostarAbortandoAsync(rota, CorpoDoAceite(rota, token, codigos[0]), comando);

        (await SessoesAsync(usuario.Id)).Should().Be(sessoes);
        (await VinculadoAsync(usuario.Id, prestador.TenantId)).Should().BeFalse();
        (await RestantesAsync(usuario.Id)).Should().Be(10);
        (await AceitarAsync(rota, token, codigos[0])).Status.Should().Be(HttpStatusCode.Created);
    }

    [Fact] // F20-49 (a conexão abortada na área de operação: a falha conta e vai à trilha)
    public async Task SessaoDeOperacao_ConexaoAbortadaDepoisDaSenhaErrada_AFalhaContaEVaiATrilha()
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.EmailDono);

        await PostarAbortandoAsync(
            "/api/v1/operacao/sessao", new { email = equipe.EmailDono, senha = "senha-errada-qualquer" }, "FOR UPDATE",
            configuracao: new() { ["Operacao:Operadores"] = equipe.EmailDono });

        (await UsuarioAsync(equipe.EmailDono)).AccessFailedCount.Should().Be(1);
        await using var db = api.DaEquipe(Guid.NewGuid());
        (await db.Set<RegistroAuditoria>().IgnoreQueryFilters().AsNoTracking()
                .CountAsync(r => r.UsuarioId == usuario.Id && r.Acao == "operacao.sessao.falha"))
            .Should().Be(1);
    }

    // ---------- Área de operação: só a regra da contagem (design §1.2; a etapa do código está em OperacaoComSegundoFatorTests) ----------

    [Fact] // F20-49 (ADR 0021, item 4: a senha certa na área não vira atalho para zerar a contagem)
    public async Task SessaoDeOperacao_SenhaCertaComSegundoFator_NaoZeraAContagem()
    {
        var equipe = await Equipe.CriarAsync(api);
        await LigarAsync(equipe);
        await EntrarAsync(equipe, "senha-errada-qualquer");
        await using var app = await api.NovaApiAsync(new Dictionary<string, string?> { ["Operacao:Operadores"] = equipe.EmailDono });

        using var sessao = await OperadorDaOperacao.SessaoAsync(app.GetTestClient(), equipe.EmailDono, Equipe.Senha);

        sessao.StatusCode.Should().Be(HttpStatusCode.OK, "a senha certa leva à etapa do código");
        (await UsuarioAsync(equipe.EmailDono)).AccessFailedCount.Should().Be(1);
    }

    [Fact] // F20-49 (a senha errada na área conta para o mesmo bloqueio: todas, mesmo ao mesmo tempo)
    public async Task SessaoDeOperacao_SenhasErradasSimultaneas_404ETodasContam()
    {
        var equipe = await Equipe.CriarAsync(api);
        await using var app = await api.NovaApiAsync(new Dictionary<string, string?> { ["Operacao:Operadores"] = equipe.EmailDono });

        var respostas = await Task.WhenAll(Enumerable.Range(0, 4).Select(async i =>
        {
            using var resposta = await OperadorDaOperacao.SessaoAsync(app.GetTestClient(), equipe.EmailDono, $"senha-errada-{i}");
            return resposta.StatusCode;
        }));

        respostas.Should().OnlyContain(status => status == HttpStatusCode.NotFound);
        (await UsuarioAsync(equipe.EmailDono)).AccessFailedCount.Should().Be(4);
    }

    // ---------- Apoio ----------

    /// <summary>No formato de um código de recuperação, mas de conta nenhuma.</summary>
    private const string RecuperacaoQueNaoExiste = "0000-0000-0000";

    /// <summary>
    /// Faz o POST numa Api em que a requisição é abortada logo antes do primeiro comando ao banco com o trecho. A resposta não
    /// importa: o cliente já foi embora.
    /// </summary>
    private async Task PostarAbortandoAsync(
        string rota, object corpo, string comando, string? token = null, Dictionary<string, string?>? configuracao = null)
    {
        using var abortar = new AbortarAntesDoComando(comando);
        await using var app = await api.NovaApiAsync(
            configuracao ?? [],
            antes: a => a.Use((http, proximo) =>
            {
                http.RequestAborted = abortar.Token;
                return proximo(http);
            }),
            servicos: s => s.ConfigureDbContext<AcorduDbContext>((_, opcoes) => opcoes.AddInterceptors(abortar)));

        await SegundoFatorNosTestes.PostarAsync(app.GetTestClient(), rota, corpo, token);

        abortar.Abortado.Should().BeTrue("a requisição foi abortada no meio");
    }

    private Task<(string Chave, List<string> Codigos)> LigarAsync(Equipe equipe) => SegundoFatorNosTestes.LigarAsync(api, equipe.Dono);

    private string Codigo(string chave, int deslocamento) => SegundoFatorNosTestes.CodigoDe(api, chave, deslocamento);

    private string Errado(string chave) => SegundoFatorNosTestes.Errados(api, chave, 1)[0];

    private Task<RespostaDaApi> EntrarAsync(Equipe equipe, string senha = Equipe.Senha) =>
        SegundoFatorNosTestes.PostarAsync(api.NovoHttp(), Login, new { email = equipe.EmailDono, senha });

    private async Task<string> DesafioAsync(Equipe equipe)
    {
        var login = await EntrarAsync(equipe);
        login.Status.Should().Be(HttpStatusCode.Accepted, "corpo: {0}", login.Texto);
        return login.Json.GetProperty("desafio").GetString()!;
    }

    private Task<RespostaDaApi> CodigoAsync(string desafio, string codigo) =>
        SegundoFatorNosTestes.PostarAsync(api.NovoHttp(), LoginCodigo, new { desafio, codigo });

    private static void EtapaRecusada(RespostaDaApi resposta)
    {
        resposta.Status.Should().Be(HttpStatusCode.Unauthorized, "corpo: {0}", resposta.Texto);
        resposta.Json.GetProperty("type").GetString().Should().Be(Erros + "nao-autenticado");
        resposta.Detalhe.Should().Be(MensagensDoSegundoFator.EtapaVencida);
        resposta.Refresh.Should().BeNull();
    }

    /// <summary>O corpo sem o <c>traceId</c>, que muda a cada requisição.</summary>
    private static string SemRastreio(RespostaDaApi resposta) =>
        string.Join('|', resposta.Json.EnumerateObject().Where(p => p.Name != "traceId").Select(p => $"{p.Name}={p.Value}"));

    /// <summary>Uma conta com empresa própria, convidada por outra empresa (equipe) ou como contato de um cliente dela (portal).</summary>
    private async Task<(Equipe Convidado, Equipe Prestador, string Token)> ConvidadoAsync(string rota)
    {
        var convidado = await Equipe.CriarAsync(api);
        var prestador = await Equipe.CriarAsync(api);
        if (rota == Convite)
        {
            Guid papel;
            await using (var db = api.DaEquipe(prestador.TenantId))
                papel = (await db.Papeis.ToListAsync()).Single(p => p.Nome == Papel.NomeMembro).Id;
            await prestador.EsperarAsync(
                HttpStatusCode.Accepted, HttpMethod.Post, "/api/v1/convites", new { email = convidado.EmailDono, papelId = papel });
            return (convidado, prestador, api.Emails.TokenDoConviteEquipe(convidado.EmailDono));
        }

        var cliente = await Cenarios.ClienteAsync(prestador);
        var contato = Cenarios.Id(await prestador.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos", new { nome = "Ana", email = convidado.EmailDono }));
        await prestador.EsperarAsync(
            HttpStatusCode.Accepted, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos/{contato}/acesso-portal",
            new { escopoPortal = "PROPRIAS" });
        return (convidado, prestador, api.Emails.TokenDoConvite(convidado.EmailDono));
    }

    private Task<RespostaDaApi> AceitarAsync(
        string rota, string token, string? codigo, HttpClient? http = null, string senha = Equipe.Senha)
    {
        object corpo = rota == Convite
            ? new { token, senha, codigo, versaoTermos = TextosAceitos.Termos, versaoPrivacidade = TextosAceitos.Privacidade }
            : new { token, senha, codigo };
        return SegundoFatorNosTestes.PostarAsync(http ?? api.NovoHttp(), rota, corpo);
    }

    private static object CorpoDoAceite(string rota, string token, string codigo) =>
        rota == Convite
            ? new { token, senha = Equipe.Senha, codigo, versaoTermos = TextosAceitos.Termos, versaoPrivacidade = TextosAceitos.Privacidade }
            : new { token, senha = Equipe.Senha, codigo };

    private async Task<HttpStatusCode> ConsultaDoConviteAsync(string rota, string token) =>
        (await SegundoFatorNosTestes.PostarAsync(api.NovoHttp(), rota + "/consulta", new { token })).Status;

    private async Task<Func<Task<RespostaDaApi>>> RedefinicaoAsync(string email, string novaSenha)
    {
        (await SegundoFatorNosTestes.PostarAsync(api.NovoHttp(), "/api/v1/auth/senha/esqueci", new { email }))
            .Status.Should().Be(HttpStatusCode.Accepted);
        var token = api.Emails.TokenDe(email, "redefinicao-senha");
        return () => SegundoFatorNosTestes.PostarAsync(api.NovoHttp(), "/api/v1/auth/senha/redefinir", new { token, novaSenha });
    }

    private Task<WebApplication> ApiComAsync(AcaoAntesDaTravaDaConta outra) =>
        api.NovaApiAsync(
            new Dictionary<string, string?>(),
            servicos: s => s.ConfigureDbContext<AcorduDbContext>((_, opcoes) => opcoes.AddInterceptors(outra)));

    private async Task<Usuario> UsuarioAsync(string email)
    {
        await using var db = api.DaEquipe(Guid.NewGuid());
        return await db.Set<Usuario>().AsNoTracking().SingleAsync(u => u.Email == email);
    }

    private async Task<int> SessoesAsync(Guid usuario)
    {
        await using var db = api.DaEquipe(Guid.NewGuid());
        return await db.Set<SessaoConta>().CountAsync(s => s.UsuarioId == usuario);
    }

    private async Task<int> RestantesAsync(Guid usuario)
    {
        await using var db = api.DaEquipe(Guid.NewGuid());
        return await db.Set<CodigoRecuperacao>().CountAsync(c => c.UsuarioId == usuario && c.UsadoEm == null);
    }

    private async Task<bool> VinculadoAsync(Guid usuario, Guid tenantId)
    {
        await using var db = api.DaEquipe(tenantId);
        return await db.Vinculos.AnyAsync(v => v.UsuarioId == usuario);
    }

    private async Task VincularAsync(Guid usuario, Guid tenantId, string papel)
    {
        await using var db = api.DaEquipe(tenantId);
        db.Add(Vinculo.Criar(Guid.NewGuid(), usuario, (await db.Papeis.ToListAsync()).Single(p => p.Nome == papel)));
        await db.SaveChangesAsync();
    }

    private async Task<List<RegistroAuditoria>> TrilhaAsync(Guid tenantId)
    {
        await using var db = api.DaEquipe(tenantId);
        return await db.Set<RegistroAuditoria>().AsNoTracking().ToListAsync();
    }

    private async Task<List<RegistroAuditoria>> FalhasAsync(Guid usuario)
    {
        await using var db = api.DaEquipe(Guid.NewGuid());
        return await db.Set<RegistroAuditoria>().IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.UsuarioId == usuario && r.Acao == "login.falha").ToListAsync();
    }

    private static string? Motivo(RegistroAuditoria falha) =>
        JsonDocument.Parse(falha.Dados!).RootElement.GetProperty("motivo").GetString();

    private async Task SituacaoAsync(Guid tenantId, string situacao)
    {
        var desde = api.Relogio.Agora.ToUniversalTime();
        await using var db = api.DaEquipe(tenantId);
        await db.Database.ExecuteSqlAsync(
            $"UPDATE tenants SET situacao = {situacao}, somente_leitura_desde = {desde} WHERE id = {tenantId}");
    }
}
