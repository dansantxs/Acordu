using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Api.Seguranca;
using Acordu.Application.Abstractions;
using Acordu.Application.Auditoria;
using Acordu.Application.Autenticacao;
using Acordu.Application.Empresas;
using Acordu.Domain.Entities;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Persistence.Auditoria;
using Acordu.Infrastructure.Seguranca;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F20, F20-01 a F20-09 e F20-40 (F20c; design D4, D15 e §1.2, "Ordem das conferências", "Troca de senha" e "E-mails
/// da conta"): a troca de senha em Minha conta, pela equipe e pelo portal, com o resumo da conta (<c>GET /auth/conta</c>) e o
/// limite das ações da conta.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class TrocaDeSenhaTests(ApiFixture api)
{
    private const string Conta = "/api/v1/auth/conta";
    private const string Senha = "/api/v1/auth/conta/senha";
    private const string Erros = "https://acordu.app.br/erros/";
    private const string NovaSenha = "uma-senha-nova-comprida";
    private const string CabecalhoIp = "X-Ip-De-Teste";
    private const string Firefox = "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:133.0) Gecko/20100101 Firefox/133.0";

    // ---------- GET /auth/conta ----------

    [Fact] // apoio da tela (contrato §2)
    public async Task Consulta_EquipeEContato_EmailDaContaEConfirmacao()
    {
        var equipe = await Equipe.CriarAsync(api);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, await Cenarios.ClienteAsync(equipe));

        var daEquipe = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Conta);
        using var doContato = await EnviarAsync(HttpMethod.Get, Conta, contato.Token);

        daEquipe.GetProperty("email").GetString().Should().Be(equipe.EmailDono);
        daEquipe.GetProperty("emailConfirmado").GetBoolean().Should().BeTrue();
        doContato.StatusCode.Should().Be(HttpStatusCode.OK);
        var corpo = await doContato.Content.ReadFromJsonAsync<JsonElement>();
        corpo.GetProperty("email").GetString().Should().Be(contato.Email);
        corpo.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo("email", "emailConfirmado", "trocaEmail", "segundoFator");
        corpo.GetProperty("segundoFator").GetProperty("ligado").GetBoolean().Should().BeFalse();
        corpo.GetProperty("segundoFator").GetProperty("codigosRestantes").GetInt32().Should().Be(0);
    }

    // ---------- F20-01: a senha muda e esta sessão continua ----------

    [Fact] // F20-01
    public async Task Troca_SenhaAtualCertaENovaValida_ASenhaMudaEEstaSessaoContinua()
    {
        var equipe = await Equipe.CriarAsync(api);

        await TrocarAsync(equipe.Dono, Equipe.Senha, NovaSenha);

        (await StatusAsync(HttpMethod.Get, "/api/v1/auth/eu", equipe.Dono)).Should().Be(HttpStatusCode.OK, "esta sessão continua");
        (await StatusRenovacaoAsync(equipe.RefreshDono)).Should().Be(HttpStatusCode.OK, "sem pedir para entrar de novo");
        (await StatusLoginAsync(equipe.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.Unauthorized, "a senha antiga não entra");
        (await StatusLoginAsync(equipe.EmailDono, NovaSenha)).Should().Be(HttpStatusCode.OK);
    }

    [Fact] // F20-01 (trilha da empresa da sessão, sem a senha; ADR 0008)
    public async Task Troca_SenhaTrocada_RegistraNaTrilhaDaEmpresaDaSessaoSemASenha()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        await VincularAsync(usuario, outra.TenantId, Papel.NomeMembro);

        await TrocarAsync(equipe.Dono, Equipe.Senha, NovaSenha);

        await using var db = api.DaEquipe(equipe.TenantId);
        var registros = await db.Set<RegistroAuditoria>().IgnoreQueryFilters()
            .Where(r => r.UsuarioId == usuario && r.Acao == "conta.senha.troca")
            .ToListAsync();
        var registro = registros.Should().ContainSingle().Subject;
        registro.TenantId.Should().Be(equipe.TenantId, "a da sessão de onde a pessoa agiu, não a outra empresa dela");
        registro.AlvoTipo.Should().Be("usuario");
        registro.AlvoId.Should().Be(usuario);
        registro.Dados.Should().BeNull("nunca a senha");
    }

    // ---------- F20-02: as outras sessões caem, esta continua ----------

    [Fact] // F20-02
    public async Task Troca_SessoesEmOutroNavegadorOutraEmpresaENoPortal_AsOutrasCaemESaemDaListaEEstaContinua()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outraEmpresa = await Equipe.CriarAsync(api);
        var prestador = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        await VincularAsync(usuario, outraEmpresa.TenantId, Papel.NomeMembro);
        var outroNavegador = await EntrarAsync(equipe.EmailDono, Equipe.Senha);
        var naOutraEmpresa = await equipe.OutraSessaoDoDonoAsync(outraEmpresa.TenantId);
        var noPortal = await ContatoComAMesmaContaAsync(prestador, equipe.EmailDono);
        (await ListarAsync(equipe.Dono)).Should().HaveCount(4);

        await TrocarAsync(equipe.Dono, Equipe.Senha, NovaSenha);

        await EsperarEncerradaAsync(outroNavegador.Token);
        await EsperarEncerradaAsync(naOutraEmpresa);
        await EsperarEncerradaAsync(noPortal, "/api/v1/portal/eu");
        (await StatusRenovacaoAsync(outroNavegador.Refresh)).Should().Be(HttpStatusCode.Unauthorized);
        var lista = await ListarAsync(equipe.Dono);
        lista.Should().ContainSingle().Which.GetProperty("atual").GetBoolean().Should().BeTrue();
        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.Set<SessaoConta>().AsNoTracking().Where(s => s.UsuarioId == usuario && s.EncerradaEm != null)
            .Select(s => s.Motivo).ToListAsync())
            .Should().HaveCount(3).And.OnlyContain(m => m == MotivosFimSessao.TrocaSenha);
    }

    // ---------- F20-03: senha atual errada ----------

    [Fact] // F20-03
    public async Task Troca_SenhaAtualErrada_400NoCampoNadaMudaEContaParaOBloqueio()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outroNavegador = await EntrarAsync(equipe.EmailDono, Equipe.Senha);

        var erro = await TentarAsync(equipe.Dono, "senha-errada-qualquer", NovaSenha);

        CampoDoErro(erro, MensagensDaTrocaDeSenha.CampoSenhaAtual).Should().Be(MensagensDaTrocaDeSenha.SenhaAtualIncorreta);
        (await UsuarioDoBancoAsync(equipe.EmailDono)).AccessFailedCount.Should().Be(1, "a falha conta para o bloqueio");
        (await StatusAsync(HttpMethod.Get, "/api/v1/auth/eu", outroNavegador.Token)).Should().Be(HttpStatusCode.OK, "nada muda");
        (await StatusLoginAsync(equipe.EmailDono, NovaSenha)).Should().Be(HttpStatusCode.Unauthorized);
        (await StatusLoginAsync(equipe.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.OK, "a senha continua a atual");
        api.Emails.Para(equipe.EmailDono).Should().NotContain(m => m.Categoria == MensagensDeConta.CategoriaSenhaTrocada);
    }

    // ---------- F20-04: conta bloqueada ----------

    [Fact] // F20-04
    public async Task Troca_ContaBloqueada_RecusaSemConferirASenhaEstaSessaoContinuaEOLoginTambemBloqueado()
    {
        var equipe = await Equipe.CriarAsync(api);
        for (var i = 0; i < OpcoesIdentidade.TentativasAteBloquear; i++)
            await StatusLoginAsync(equipe.EmailDono, "senha-errada-qualquer");
        var antes = await UsuarioDoBancoAsync(equipe.EmailDono);
        antes.LockoutEnd.Should().NotBeNull("5 falhas bloqueiam");

        var comACerta = await TentarAsync(equipe.Dono, Equipe.Senha, NovaSenha);
        var comAErrada = await TentarAsync(equipe.Dono, "senha-errada-qualquer", NovaSenha);

        CampoDoErro(comACerta, MensagensDaTrocaDeSenha.CampoSenhaAtual).Should().Be(MensagensDaTrocaDeSenha.Bloqueada);
        CampoDoErro(comAErrada, MensagensDaTrocaDeSenha.CampoSenhaAtual)
            .Should().Be(MensagensDaTrocaDeSenha.Bloqueada, "a senha não é conferida durante o bloqueio");
        var depois = await UsuarioDoBancoAsync(equipe.EmailDono);
        depois.PasswordHash.Should().Be(antes.PasswordHash);
        depois.LockoutEnd.Should().Be(antes.LockoutEnd);
        depois.AccessFailedCount.Should().Be(antes.AccessFailedCount);
        (await StatusAsync(HttpMethod.Get, "/api/v1/auth/eu", equipe.Dono)).Should().Be(HttpStatusCode.OK, "esta sessão continua");
        (await StatusLoginAsync(equipe.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.Unauthorized, "o login também está bloqueado");
    }

    // ---------- F20-05: senha nova curta ----------

    [Fact] // F20-05
    public async Task Troca_SenhaNovaComMenosDe10_400NoCampoComOTextoDoCadastroSemContarParaOBloqueio()
    {
        var equipe = await Equipe.CriarAsync(api);
        using var cadastro = await EnviarAsync(HttpMethod.Post, "/api/v1/auth/registro", null, new
        {
            nome = "Ana", email = $"curta-{Guid.NewGuid():N}@exemplo.com", senha = "curta", nomeEmpresa = "X",
            documento = DocumentosDeTeste.Novo(), versaoTermos = TextosAceitos.Termos, versaoPrivacidade = TextosAceitos.Privacidade,
        });
        var textoDoCadastro = (await cadastro.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("errors").GetProperty("senha")[0].GetString();

        var comACerta = await TentarAsync(equipe.Dono, Equipe.Senha, "curta");
        var comAErrada = await TentarAsync(equipe.Dono, "senha-errada-qualquer", "123456789");

        CampoDoErro(comACerta, MensagensDaTrocaDeSenha.CampoSenhaNova).Should().Be(textoDoCadastro);
        CampoDoErro(comAErrada, MensagensDaTrocaDeSenha.CampoSenhaNova).Should().Be(textoDoCadastro, "a senha nova vem antes da atual");
        (await UsuarioDoBancoAsync(equipe.EmailDono)).AccessFailedCount.Should().Be(0, "não conta para o bloqueio");
        (await StatusLoginAsync(equipe.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.OK, "nada muda");
    }

    [Fact] // F20-05 (campos vazios: 400 sem conferir nada)
    public async Task Troca_CamposVazios_400NoCampoSemContarParaOBloqueio()
    {
        var equipe = await Equipe.CriarAsync(api);

        var semAtual = await TentarAsync(equipe.Dono, "", NovaSenha);
        var semNova = await TentarAsync(equipe.Dono, "senha-errada-qualquer", null);

        CampoDoErro(semAtual, MensagensDaTrocaDeSenha.CampoSenhaAtual).Should().Be(MensagensDaTrocaDeSenha.InformeASenhaAtual);
        CampoDoErro(semNova, MensagensDaTrocaDeSenha.CampoSenhaNova).Should().Be(MensagensDaTrocaDeSenha.InformeASenhaNova);
        (await UsuarioDoBancoAsync(equipe.EmailDono)).AccessFailedCount.Should().Be(0);
    }

    // ---------- F20-06: a nova igual à atual ----------

    [Fact] // F20-06
    public async Task Troca_NovaIgualAAtual_400NoCampoDaSenhaNovaENadaMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outroNavegador = await EntrarAsync(equipe.EmailDono, Equipe.Senha);
        var antes = await UsuarioDoBancoAsync(equipe.EmailDono);

        var erro = await TentarAsync(equipe.Dono, Equipe.Senha, Equipe.Senha);

        CampoDoErro(erro, MensagensDaTrocaDeSenha.CampoSenhaNova).Should().Be("A senha nova precisa ser diferente da atual.");
        var depois = await UsuarioDoBancoAsync(equipe.EmailDono);
        depois.PasswordHash.Should().Be(antes.PasswordHash);
        depois.SecurityStamp.Should().Be(antes.SecurityStamp);
        (await StatusAsync(HttpMethod.Get, "/api/v1/auth/eu", outroNavegador.Token)).Should().Be(HttpStatusCode.OK);
        api.Emails.Para(equipe.EmailDono).Should().NotContain(m => m.Categoria == MensagensDeConta.CategoriaSenhaTrocada);
    }

    // ---------- F20-07: o e-mail da conta ----------

    [Fact] // F20-07
    public async Task Troca_SenhaTrocada_EmailDaContaComQuandoONavegadorOEsqueciEOCanalDoFornecedor()
    {
        var equipe = await Equipe.CriarAsync(api);
        var noFirefox = await EntrarAsync(equipe.EmailDono, Equipe.Senha, Firefox);
        var agora = api.Relogio.Agora;

        await TrocarAsync(noFirefox.Token, Equipe.Senha, NovaSenha);

        var aviso = api.Emails.Para(equipe.EmailDono).Should()
            .ContainSingle(m => m.Categoria == MensagensDeConta.CategoriaSenhaTrocada).Subject;
        var local = TimeZoneInfo.ConvertTime(agora, TimeZoneInfo.FindSystemTimeZoneById(CalendarioUtil.FusoPadrao));
        var fornecedor = api.App.Services.GetRequiredService<OpcoesFornecedor>();
        aviso.Assunto.Should().Be("A senha da sua conta do Acordu foi trocada");
        aviso.Texto.Should().Contain($"foi trocada em {local:dd/MM/yyyy}, às {local:HH:mm}")
            .And.Contain("Navegador: Firefox 133 no Windows.")
            .And.Contain("\"Esqueci a senha\"")
            .And.Contain(api.App.Services.GetRequiredService<EnderecosPublicos>().EsqueciSenha().ToString())
            .And.Contain(fornecedor.FaleComOFornecedor)
            .And.Contain(ApiFixture.ContatoFornecedor)
            .And.NotContain(Equipe.Senha).And.NotContain(NovaSenha);
    }

    // ---------- F20-08: limite das ações da conta ----------

    [Fact] // F20-08 (por conta)
    public async Task Troca_MesmaContaPassaDoLimite_429SemConferirASenhaNemGravar()
    {
        await using var app = await ApiComLimiteAsync("2");
        var equipe = await Equipe.CriarAsync(api);

        (await TentarEmAsync(app, "198.51.100.11", equipe.Dono, "senha-errada-1")).Should().Be(HttpStatusCode.BadRequest);
        (await TentarEmAsync(app, "198.51.100.12", equipe.Dono, "senha-errada-2")).Should().Be(HttpStatusCode.BadRequest);
        var antes = await UsuarioDoBancoAsync(equipe.EmailDono);

        using var terceira = await EnviarEmAsync(app, "198.51.100.13", HttpMethod.Post, Senha, equipe.Dono,
            new { senhaAtual = Equipe.Senha, senhaNova = NovaSenha });

        terceira.StatusCode.Should().Be(HttpStatusCode.TooManyRequests, "outro IP, a mesma conta");
        var problema = await terceira.Content.ReadFromJsonAsync<JsonElement>();
        problema.GetProperty("type").GetString().Should().Be(Erros + "limite-requisicoes");
        problema.GetProperty("detail").GetString().Should().Be(LimiteDaConta.Mensagem);
        var depois = await UsuarioDoBancoAsync(equipe.EmailDono);
        depois.AccessFailedCount.Should().Be(antes.AccessFailedCount, "a senha não foi conferida");
        depois.PasswordHash.Should().Be(antes.PasswordHash, "nada foi gravado, nem com a senha certa");
        using var leitura = await EnviarEmAsync(app, "198.51.100.13", HttpMethod.Get, Conta, equipe.Dono);
        leitura.StatusCode.Should().Be(HttpStatusCode.OK, "as leituras não contam no limite");
    }

    [Fact] // F20-08 (por IP)
    public async Task Troca_MesmoIpPassaDoLimiteComOutraConta_429SemConferirASenha()
    {
        await using var app = await ApiComLimiteAsync("2");
        var primeira = await Equipe.CriarAsync(api);
        var segunda = await Equipe.CriarAsync(api);
        const string Ip = "2001:db8:20:8::1";

        (await TentarEmAsync(app, Ip, primeira.Dono, "senha-errada-1")).Should().Be(HttpStatusCode.BadRequest);
        (await TentarEmAsync(app, "2001:db8:20:8::2", primeira.Dono, "senha-errada-2")).Should().Be(HttpStatusCode.BadRequest);

        (await TentarEmAsync(app, Ip, segunda.Dono, "senha-errada-3"))
            .Should().Be(HttpStatusCode.TooManyRequests, "o mesmo /64, outra conta");
        (await UsuarioDoBancoAsync(segunda.EmailDono)).AccessFailedCount.Should().Be(0, "a senha não foi conferida");
        (await TentarEmAsync(app, "198.51.100.30", segunda.Dono, "senha-errada-4"))
            .Should().Be(HttpStatusCode.BadRequest, "de outro IP, a outra conta segue");
    }

    [Theory] // F20-08 (configuração: valor presente e inválido impede a subida)
    [InlineData("0")]
    [InlineData("-3")]
    [InlineData("dez")]
    public void Limite_ValorInvalido_ImpedeASubida(string valor)
    {
        var configuracao = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["RateLimit:Conta:PorMinuto"] = valor })
            .Build();

        var subir = () => LimiteDaConta.DaConfiguracao(configuracao);

        subir.Should().Throw<InvalidOperationException>().WithMessage("*RateLimit__Conta__PorMinuto*");
    }

    [Fact] // F20-08 (padrão de 10 por minuto, D15)
    public void Limite_SemValor_DezPorMinuto() =>
        LimiteDaConta.DaConfiguracao(new ConfigurationBuilder().Build()).PorMinuto.Should().Be(10);

    // ---------- F20-09: empresa só leitura ----------

    [Theory] // F20-09
    [InlineData("VENCIDA")]
    [InlineData("CANCELADA")]
    public async Task Troca_EmpresaSoLeitura_FuncionaComoSempre(string situacao)
    {
        var equipe = await Equipe.CriarAsync(api);
        var outroNavegador = await EntrarAsync(equipe.EmailDono, Equipe.Senha);
        await SituacaoAsync(equipe.TenantId, situacao);

        await TrocarAsync(equipe.Dono, Equipe.Senha, NovaSenha);

        await EsperarEncerradaAsync(outroNavegador.Token);
        (await StatusAsync(HttpMethod.Get, "/api/v1/auth/eu", equipe.Dono)).Should().Be(HttpStatusCode.OK);
        (await StatusLoginAsync(equipe.EmailDono, NovaSenha)).Should().Be(HttpStatusCode.OK);
        api.Emails.Para(equipe.EmailDono).Should().Contain(m => m.Categoria == MensagensDeConta.CategoriaSenhaTrocada);
    }

    // ---------- F20-40: pelo portal, a sessão da equipe cai ----------

    [Fact] // F20-40
    public async Task Troca_PeloPortalComSessaoNaEquipeDeOutraEmpresa_ASessaoDaEquipeCaiEADoPortalContinua()
    {
        var prestador = await Equipe.CriarAsync(api);
        var outraEmpresa = await Equipe.CriarAsync(api);
        var contato = await ContatosDoPortal.CriarAsync(api, prestador, await Cenarios.ClienteAsync(prestador));
        var usuario = await UsuarioAsync(contato.Token);
        await VincularAsync(usuario, outraEmpresa.TenantId, Papel.NomeMembro);
        var naEquipe = await TrocarEmpresaAsync(await EntrarAsync(contato.Email, ContatosDoPortal.Senha), outraEmpresa.TenantId);
        (await StatusAsync(HttpMethod.Get, "/api/v1/auth/eu", naEquipe.Token)).Should().Be(HttpStatusCode.OK);

        await TrocarAsync(contato.Token, ContatosDoPortal.Senha, NovaSenha);

        await EsperarEncerradaAsync(naEquipe.Token);
        (await StatusAsync(HttpMethod.Get, "/api/v1/portal/eu", contato.Token)).Should().Be(HttpStatusCode.OK, "a do portal continua");
        (await ListarAsync(contato.Token)).Should().ContainSingle().Which.GetProperty("superficie").GetString().Should().Be("PORTAL");
        (await StatusLoginAsync(contato.Email, NovaSenha)).Should().Be(HttpStatusCode.OK);
        await using var db = api.DaEquipe(prestador.TenantId);
        (await db.Set<RegistroAuditoria>().IgnoreQueryFilters()
            .CountAsync(r => r.UsuarioId == usuario && r.Acao == "conta.senha.troca" && r.TenantId == prestador.TenantId))
            .Should().Be(1, "na trilha da empresa do portal de onde o contato agiu");
    }

    // ---------- complementos do testador (F20c) ----------

    [Fact] // F20-02 (isolamento: só as sessões e a senha da própria conta)
    public async Task Troca_OutraContaNaMesmaEmpresa_SessoesESenhaDelaNaoMudam()
    {
        var equipe = await Equipe.CriarAsync(api);
        var colega = await equipe.ComPapelAsync(Papel.NomeMembro);
        var usuarioDoColega = await UsuarioAsync(colega);
        var doDono = await UsuarioAsync(equipe.Dono);
        await using var antes = api.DaEquipe(equipe.TenantId);
        var hashDoColega = (await antes.Set<Usuario>().AsNoTracking().SingleAsync(u => u.Id == usuarioDoColega)).PasswordHash;

        await TrocarAsync(equipe.Dono, Equipe.Senha, NovaSenha);

        usuarioDoColega.Should().NotBe(doDono);
        (await StatusAsync(HttpMethod.Get, "/api/v1/auth/eu", colega)).Should().Be(HttpStatusCode.OK);
        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.Set<Usuario>().AsNoTracking().SingleAsync(u => u.Id == usuarioDoColega)).PasswordHash.Should().Be(hashDoColega);
        (await db.Set<SessaoConta>().AsNoTracking().Where(s => s.UsuarioId == usuarioDoColega && s.EncerradaEm != null).CountAsync())
            .Should().Be(0);
    }

    [Fact] // F20-03 e F20-04 (as falhas da troca somam no bloqueio do login)
    public async Task Troca_SenhaAtualErradaAteOLimite_BloqueiaATrocaEOLogin()
    {
        var equipe = await Equipe.CriarAsync(api);
        for (var i = 0; i < OpcoesIdentidade.TentativasAteBloquear; i++)
        {
            var erro = await TentarAsync(equipe.Dono, "senha-errada-qualquer", NovaSenha);
            CampoDoErro(erro, MensagensDaTrocaDeSenha.CampoSenhaAtual).Should().Be(MensagensDaTrocaDeSenha.SenhaAtualIncorreta);
        }

        var comACerta = await TentarAsync(equipe.Dono, Equipe.Senha, NovaSenha);

        CampoDoErro(comACerta, MensagensDaTrocaDeSenha.CampoSenhaAtual).Should().Be(MensagensDaTrocaDeSenha.Bloqueada);
        (await StatusLoginAsync(equipe.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.Unauthorized);
        (await StatusAsync(HttpMethod.Get, "/api/v1/auth/eu", equipe.Dono)).Should().Be(HttpStatusCode.OK, "esta sessão continua");
    }

    [Fact] // F20-07 e F20-40 (o contato também recebe; dia e hora no fuso da empresa da sessão, não no padrão)
    public async Task Troca_PeloPortalComPrestadorEmOutroFuso_EmailAoContatoNoFusoDoPrestador()
    {
        const string Fuso = "Pacific/Auckland";
        var prestador = await Equipe.CriarAsync(api);
        var contato = await ContatosDoPortal.CriarAsync(api, prestador, await Cenarios.ClienteAsync(prestador));
        await using (var db = api.DaEquipe(prestador.TenantId))
        {
            (await db.Database.ExecuteSqlAsync($"UPDATE calendarios SET fuso_horario = {Fuso} WHERE tenant_id = {prestador.TenantId}"))
                .Should().Be(1);
        }

        var agora = api.Relogio.Agora;

        await TrocarAsync(contato.Token, ContatosDoPortal.Senha, NovaSenha);

        var local = TimeZoneInfo.ConvertTime(agora, TimeZoneInfo.FindSystemTimeZoneById(Fuso));
        api.Emails.Para(contato.Email).Should()
            .ContainSingle(m => m.Categoria == MensagensDeConta.CategoriaSenhaTrocada)
            .Which.Texto.Should().Contain($"foi trocada em {local:dd/MM/yyyy}, às {local:HH:mm}");
    }

    [Fact] // F20-08 (ordem das conferências: o limite vem antes de qualquer outra recusa)
    public async Task Troca_LimiteEstouradoComCamposVazios_429AntesDaValidacao()
    {
        await using var app = await ApiComLimiteAsync("1");
        var equipe = await Equipe.CriarAsync(api);
        (await TentarEmAsync(app, "198.51.100.41", equipe.Dono, "senha-errada-1")).Should().Be(HttpStatusCode.BadRequest);

        using var vazia = await EnviarEmAsync(app, "198.51.100.41", HttpMethod.Post, Senha, equipe.Dono,
            new { senhaAtual = "", senhaNova = "" });

        vazia.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    // ---------- devolução da revisão (F20c, rodada 2) ----------

    [Fact] // F20-02 (refresh ativo sem sessão, emitido pela API anterior ao F20a: também é outra sessão da conta)
    public async Task Troca_RefreshSemSessaoDaJanelaDoDeploy_RevogadoEEstaSessaoContinua()
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        var daJanela = await EntrarAsync(equipe.EmailDono, Equipe.Senha);
        var sessaoDaJanela = Guid.Parse(new JsonWebToken(daJanela.Token).GetClaim(ClaimsAcordu.Sessao).Value);
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            await db.Database.ExecuteSqlAsync($"UPDATE refresh_tokens SET sessao_id = NULL WHERE sessao_id = {sessaoDaJanela}");
            await db.Database.ExecuteSqlAsync($"DELETE FROM sessoes_conta WHERE id = {sessaoDaJanela}");
        }

        await TrocarAsync(equipe.Dono, Equipe.Senha, NovaSenha);

        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            (await db.Set<RefreshToken>().AsNoTracking()
                .AnyAsync(r => r.UsuarioId == usuario && r.SessaoId == null && r.ConsumidoEm == null && r.RevogadoEm == null))
                .Should().BeFalse("o refresh sem sessão foi revogado");
        }

        (await StatusRenovacaoAsync(daJanela.Refresh)).Should().Be(HttpStatusCode.Unauthorized);
        (await StatusRenovacaoAsync(equipe.RefreshDono)).Should().Be(HttpStatusCode.OK, "esta sessão continua");
    }

    [Fact] // F20-07 (a conexão abortada logo depois do commit não cala o aviso de segurança)
    public async Task Troca_ConexaoAbortadaDepoisDoCommit_OAvisoAindaSai()
    {
        var equipe = await Equipe.CriarAsync(api);
        using var abortar = new AbortarDepoisDoCommit();
        await using var app = await api.NovaApiAsync(
            new Dictionary<string, string?>(),
            antes: a => a.Use((http, proximo) =>
            {
                if (HttpMethods.IsPost(http.Request.Method) && http.Request.Path.Value == Senha)
                    http.RequestAborted = abortar.Token;
                return proximo(http);
            }),
            servicos: s => s.ConfigureDbContext<AcorduDbContext>((_, opcoes) => opcoes.AddInterceptors(abortar)));

        using var resposta = await EnviarEmAsync(app, "198.51.100.61", HttpMethod.Post, Senha, equipe.Dono,
            new { senhaAtual = Equipe.Senha, senhaNova = NovaSenha });

        abortar.Abortado.Should().BeTrue("a requisição foi cancelada logo depois do commit");
        (await StatusLoginAsync(equipe.EmailDono, NovaSenha)).Should().Be(HttpStatusCode.OK, "a senha foi trocada");
        api.Emails.Para(equipe.EmailDono).Should().ContainSingle(m => m.Categoria == MensagensDeConta.CategoriaSenhaTrocada);
    }

    [Theory] // F20-07 (falha no aviso fica no log e não muda a resposta: a senha já foi trocada)
    [InlineData(false)]
    [InlineData(true)]
    public async Task Troca_FalhaNoAviso_204EASenhaTrocada(bool tempoEsgotado)
    {
        var equipe = await Equipe.CriarAsync(api);
        var falho = new AvisoQueFalha(api.Emails, equipe.EmailDono, tempoEsgotado);
        await using var app = await api.NovaApiAsync(
            new Dictionary<string, string?>(), servicos: s => s.AddSingleton<IEnviadorEmail>(falho));

        using var resposta = await EnviarEmAsync(app, "198.51.100.62", HttpMethod.Post, Senha, equipe.Dono,
            new { senhaAtual = Equipe.Senha, senhaNova = NovaSenha });

        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.NoContent, "corpo: {0}", texto);
        falho.Tentativas.Should().Be(1);
        (await StatusLoginAsync(equipe.EmailDono, NovaSenha)).Should().Be(HttpStatusCode.OK);
        api.Emails.Para(equipe.EmailDono).Should().NotContain(m => m.Categoria == MensagensDeConta.CategoriaSenhaTrocada);
    }

    [Fact] // F20-08 (D15: toda escrita de /auth/conta passa pelo limite, não só a troca de senha)
    public async Task EncerramentoOutras_MesmaContaPassaDoLimite_429ENadaEncerrado()
    {
        const string Encerramento = "/api/v1/auth/conta/sessoes/encerramento";
        await using var app = await ApiComLimiteAsync("1");
        var equipe = await Equipe.CriarAsync(api);
        using (var primeira = await EnviarEmAsync(app, "198.51.100.71", HttpMethod.Post, Encerramento, equipe.Dono))
            primeira.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var outroNavegador = await EntrarAsync(equipe.EmailDono, Equipe.Senha);

        using var segunda = await EnviarEmAsync(app, "198.51.100.72", HttpMethod.Post, Encerramento, equipe.Dono);

        segunda.StatusCode.Should().Be(HttpStatusCode.TooManyRequests, "outro IP, a mesma conta");
        var problema = await segunda.Content.ReadFromJsonAsync<JsonElement>();
        problema.GetProperty("type").GetString().Should().Be(Erros + "limite-requisicoes");
        problema.GetProperty("detail").GetString().Should().Be(LimiteDaConta.Mensagem);
        (await StatusAsync(HttpMethod.Get, "/api/v1/auth/eu", outroNavegador.Token))
            .Should().Be(HttpStatusCode.OK, "nada foi encerrado");
    }

    // ---------- #374: a senha nova invalida os links de redefinição pendentes ----------

    [Fact] // #374
    public async Task Troca_LinkDeRedefinicaoPedidoAntes_DeixaDeValerComARespostaDoLinkVencido()
    {
        var equipe = await Equipe.CriarAsync(api);
        var link = await PedirRedefinicaoAsync(equipe.EmailDono);

        await TrocarAsync(equipe.Dono, Equipe.Senha, NovaSenha);

        var vencido = await RedefinirComRespostaDeLinkVencidoAsync(link, "mais-uma-senha-comprida");
        vencido.Should().BeEquivalentTo(await RespostaDoLinkVencidoAsync(equipe.EmailDono));
        (await StatusLoginAsync(equipe.EmailDono, NovaSenha)).Should().Be(HttpStatusCode.OK, "a senha da troca continua");
    }

    [Fact] // #374
    public async Task Redefinicao_OutroLinkPendenteDaConta_DeixaDeValerComARespostaDoLinkVencido()
    {
        var equipe = await Equipe.CriarAsync(api);
        var primeiro = await PedirRedefinicaoAsync(equipe.EmailDono);
        // Um segundo link pendente ao mesmo tempo (dois pedidos simultâneos): o novo pedido pela API já revoga o anterior.
        string segundo;
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            var (registro, token) = TokenConta.Emitir(
                await UsuarioAsync(equipe.Dono), FinalidadeTokenConta.RedefinicaoSenha, api.Relogio.Agora, TimeSpan.FromHours(1));
            db.Add(registro);
            await db.SaveChangesAsync();
            segundo = token;
        }

        using (var resposta = await EnviarAsync(
            HttpMethod.Post, "/api/v1/auth/senha/redefinir", null, new { token = segundo, novaSenha = NovaSenha }))
            resposta.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var vencido = await RedefinirComRespostaDeLinkVencidoAsync(primeiro, "mais-uma-senha-comprida");
        vencido.Should().BeEquivalentTo(await RespostaDoLinkVencidoAsync(equipe.EmailDono));
        (await StatusLoginAsync(equipe.EmailDono, NovaSenha)).Should().Be(HttpStatusCode.OK, "vale a senha do segundo link");
    }

    [Fact] // #374
    public async Task Troca_LinkDeOutraContaEConfirmacaoDaPropria_ContinuamValendo()
    {
        var a = await Equipe.CriarAsync(api);
        var b = await Equipe.CriarAsync(api);
        var linkDeB = await PedirRedefinicaoAsync(b.EmailDono);
        // Link de confirmação de e-mail pendente da própria conta A (outra finalidade), inserido direto.
        string confirmacaoDeA;
        await using (var db = api.DaEquipe(a.TenantId))
        {
            var (registro, token) = TokenConta.Emitir(
                await UsuarioAsync(a.Dono), FinalidadeTokenConta.ConfirmacaoEmail, api.Relogio.Agora, TimeSpan.FromHours(48));
            db.Add(registro);
            await db.SaveChangesAsync();
            confirmacaoDeA = token;
        }

        await TrocarAsync(a.Dono, Equipe.Senha, NovaSenha);

        using (var resposta = await EnviarAsync(
            HttpMethod.Post, "/api/v1/auth/senha/redefinir", null, new { token = linkDeB, novaSenha = NovaSenha }))
            resposta.StatusCode.Should().Be(HttpStatusCode.NoContent, "a troca na conta A não mexe nos links da conta B");
        using (var resposta = await EnviarAsync(
            HttpMethod.Post, "/api/v1/auth/confirmacao-email", null, new { token = confirmacaoDeA }))
            resposta.StatusCode.Should().Be(HttpStatusCode.NoContent, "a troca só revoga os links de redefinição");
    }

    // ---------- apoio ----------

    private async Task<string> PedirRedefinicaoAsync(string email)
    {
        using var resposta = await EnviarAsync(HttpMethod.Post, "/api/v1/auth/senha/esqueci", null, new { email });
        resposta.StatusCode.Should().Be(HttpStatusCode.Accepted);
        return api.Emails.TokenDe(email, "redefinicao-senha");
    }

    /// <summary>Usa o link de redefinição esperando a recusa; devolve o status, o tipo e a mensagem.</summary>
    private async Task<(HttpStatusCode Status, string? Tipo, string? Mensagem)> RedefinirComRespostaDeLinkVencidoAsync(
        string token, string novaSenha)
    {
        using var resposta = await EnviarAsync(HttpMethod.Post, "/api/v1/auth/senha/redefinir", null, new { token, novaSenha });
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "corpo: {0}", texto);
        var problema = JsonDocument.Parse(texto).RootElement;
        return (resposta.StatusCode, problema.GetProperty("type").GetString(), problema.GetProperty("detail").GetString());
    }

    /// <summary>A resposta de um link de redefinição que venceu (pede um novo e passa da validade de 1 h).</summary>
    private async Task<(HttpStatusCode Status, string? Tipo, string? Mensagem)> RespostaDoLinkVencidoAsync(string email)
    {
        var link = await PedirRedefinicaoAsync(email);
        var agora = api.Relogio.Agora;
        api.Relogio.Agora = agora + ServicoAutenticacao.ValidadeRedefinicao;
        try
        {
            return await RedefinirComRespostaDeLinkVencidoAsync(link, "senha-do-link-vencido");
        }
        finally
        {
            api.Relogio.Agora = agora;
        }
    }

    private sealed record Aberta(string Token, string Refresh);

    private async Task TrocarAsync(string token, string senhaAtual, string senhaNova)
    {
        using var resposta = await EnviarAsync(HttpMethod.Post, Senha, token, new { senhaAtual, senhaNova });
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.NoContent, "corpo: {0}", texto);
    }

    /// <summary>Uma troca que tem de dar <c>400 validacao</c>; devolve o corpo.</summary>
    private async Task<JsonElement> TentarAsync(string token, string? senhaAtual, string? senhaNova)
    {
        using var resposta = await EnviarAsync(HttpMethod.Post, Senha, token, new { senhaAtual, senhaNova });
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest, "corpo: {0}", texto);
        var corpo = JsonDocument.Parse(texto).RootElement.Clone();
        corpo.GetProperty("type").GetString().Should().Be(Erros + "validacao");
        return corpo;
    }

    /// <summary>O único campo com erro, e a mensagem dele.</summary>
    private static string? CampoDoErro(JsonElement problema, string campo)
    {
        var erros = problema.GetProperty("errors");
        erros.EnumerateObject().Select(p => p.Name).Should().Equal(campo);
        return erros.GetProperty(campo)[0].GetString();
    }

    private async Task<HttpStatusCode> StatusAsync(HttpMethod metodo, string rota, string token)
    {
        using var resposta = await EnviarAsync(metodo, rota, token);
        return resposta.StatusCode;
    }

    private async Task<HttpStatusCode> StatusLoginAsync(string email, string senha)
    {
        using var resposta = await EnviarAsync(HttpMethod.Post, "/api/v1/auth/login", null, new { email, senha });
        return resposta.StatusCode;
    }

    private async Task<HttpStatusCode> StatusRenovacaoAsync(string refresh)
    {
        using var http = api.NovoHttp();
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/v1/auth/refresh", UriKind.Relative));
        requisicao.Headers.Add("Cookie", $"acordu_refresh={refresh}");
        using var resposta = await http.SendAsync(requisicao);
        return resposta.StatusCode;
    }

    private async Task<Aberta> EntrarAsync(string email, string senha, string? userAgent = null)
    {
        using var resposta = await EnviarAsync(HttpMethod.Post, "/api/v1/auth/login", null, new { email, senha }, userAgent);
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, "corpo: {0}", texto);
        return new Aberta(JsonDocument.Parse(texto).RootElement.GetProperty("accessToken").GetString()!, Cookie(resposta));
    }

    private async Task<Aberta> TrocarEmpresaAsync(Aberta sessao, Guid tenantId)
    {
        using var http = api.NovoHttp();
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/v1/auth/tenant-ativo", UriKind.Relative))
        {
            Content = JsonContent.Create(new { tenantId }),
        };
        requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", sessao.Token);
        requisicao.Headers.Add("Cookie", $"acordu_refresh={sessao.Refresh}");
        using var resposta = await http.SendAsync(requisicao);
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, "corpo: {0}", texto);
        return new Aberta(JsonDocument.Parse(texto).RootElement.GetProperty("accessToken").GetString()!, Cookie(resposta));
    }

    private async Task<List<JsonElement>> ListarAsync(string token)
    {
        using var resposta = await EnviarAsync(HttpMethod.Get, "/api/v1/auth/conta/sessoes", token);
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, "corpo: {0}", texto);
        return [.. JsonDocument.Parse(texto).RootElement.Clone().EnumerateArray()];
    }

    /// <summary>A sessão encerrada cai na requisição seguinte: o mesmo 401 do token vencido (ADR 0020, item 2).</summary>
    private async Task EsperarEncerradaAsync(string token, string rota = "/api/v1/auth/eu")
    {
        using var resposta = await EnviarAsync(HttpMethod.Get, rota, token);
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "corpo: {0}", texto);
        JsonDocument.Parse(texto).RootElement.GetProperty("detail").GetString().Should().Be(SessaoDaConta.Encerrada);
    }

    private async Task<HttpResponseMessage> EnviarAsync(
        HttpMethod metodo, string rota, string? token, object? corpo = null, string? userAgent = null)
    {
        using var http = api.NovoHttp();
        using var requisicao = Requisicao(metodo, rota, token, corpo);
        if (userAgent is not null)
            requisicao.Headers.TryAddWithoutValidation("User-Agent", userAgent);
        return await http.SendAsync(requisicao);
    }

    private static HttpRequestMessage Requisicao(HttpMethod metodo, string rota, string? token, object? corpo)
    {
        var requisicao = new HttpRequestMessage(metodo, new Uri(rota, UriKind.Relative));
        if (corpo is not null)
            requisicao.Content = JsonContent.Create(corpo);
        if (token is not null)
            requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return requisicao;
    }

    private static string Cookie(HttpResponseMessage resposta) =>
        resposta.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("acordu_refresh=", StringComparison.Ordinal))
            .Split(';')[0]["acordu_refresh=".Length..];

    private async Task<Guid> UsuarioAsync(string token)
    {
        using var resposta = await EnviarAsync(HttpMethod.Get, "/api/v1/auth/eu", token);
        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await resposta.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("usuarioId").GetGuid();
    }

    private async Task<Usuario> UsuarioDoBancoAsync(string email)
    {
        await using var db = api.DaEquipe(Guid.NewGuid());
        var normalizado = email.ToUpperInvariant();
        return await db.Set<Usuario>().AsNoTracking().SingleAsync(u => u.NormalizedEmail == normalizado);
    }

    private async Task VincularAsync(Guid usuarioId, Guid tenantId, string papel)
    {
        await using var db = api.DaEquipe(tenantId);
        var alvo = (await db.Papeis.ToListAsync()).Single(p => p.Nome == papel);
        db.Add(Vinculo.Criar(Guid.NewGuid(), usuarioId, alvo));
        await db.SaveChangesAsync();
    }

    private async Task SituacaoAsync(Guid tenantId, string situacao)
    {
        var desde = api.Relogio.Agora.ToUniversalTime();
        await using var db = api.DaEquipe(tenantId);
        await db.Database.ExecuteSqlAsync(
            $"UPDATE tenants SET situacao = {situacao}, somente_leitura_desde = {desde} WHERE id = {tenantId}");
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
            HttpMethod.Post, "/api/v1/auth/portal/convite", null, new { token = api.Emails.TokenDoConvite(email), senha = Equipe.Senha });
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.Created, "corpo: {0}", texto);
        return JsonDocument.Parse(texto).RootElement.GetProperty("accessToken").GetString()!;
    }

    /// <summary>Outra Api sobre o mesmo banco e a mesma chave do JWT, com o limite das ações da conta baixo e o IP do cabeçalho.</summary>
    private Task<WebApplication> ApiComLimiteAsync(string porMinuto) => api.NovaApiAsync(
        new Dictionary<string, string?> { ["RateLimit:Conta:PorMinuto"] = porMinuto },
        antes: app => app.Use((http, proximo) =>
        {
            if (http.Request.Headers.TryGetValue(CabecalhoIp, out var ip))
                http.Connection.RemoteIpAddress = IPAddress.Parse(ip.ToString());
            return proximo(http);
        }));

    private static async Task<HttpStatusCode> TentarEmAsync(WebApplication app, string ip, string token, string senhaAtual)
    {
        using var resposta = await EnviarEmAsync(app, ip, HttpMethod.Post, Senha, token, new { senhaAtual, senhaNova = NovaSenha });
        return resposta.StatusCode;
    }

    private static async Task<HttpResponseMessage> EnviarEmAsync(
        WebApplication app, string ip, HttpMethod metodo, string rota, string token, object? corpo = null)
    {
        using var http = app.GetTestClient();
        using var requisicao = Requisicao(metodo, rota, token, corpo);
        requisicao.Headers.Add(CabecalhoIp, ip);
        return await http.SendAsync(requisicao);
    }

    /// <summary>Cancela o token da requisição assim que a transação da troca de senha (a que leva a trilha dela) é confirmada.</summary>
    private sealed class AbortarDepoisDoCommit : DbTransactionInterceptor, IDisposable
    {
        private readonly CancellationTokenSource _fonte = new();

        public CancellationToken Token => _fonte.Token;

        public bool Abortado => _fonte.IsCancellationRequested;

        public override async Task TransactionCommittedAsync(
            DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            if (eventData.Context?.ChangeTracker.Entries<RegistroAuditoria>()
                .Any(e => e.Entity.Acao == AcoesAuditoria.ContaSenhaTroca) == true)
            {
                await _fonte.CancelAsync();
            }
        }

        public void Dispose() => _fonte.Dispose();
    }

    /// <summary>Falha o aviso de senha trocada a um endereço (erro de rede ou tempo esgotado do provedor) e entrega o resto.</summary>
    private sealed class AvisoQueFalha(IEnviadorEmail caixa, string falhaPara, bool tempoEsgotado) : IEnviadorEmail
    {
        public int Tentativas { get; private set; }

        public Task EnviarAsync(MensagemEmail mensagem, CancellationToken cancellationToken = default)
        {
            if (mensagem.Para != falhaPara || mensagem.Categoria != MensagensDeConta.CategoriaSenhaTrocada)
                return caixa.EnviarAsync(mensagem, cancellationToken);
            Tentativas++;
            return tempoEsgotado
                ? throw new TaskCanceledException("Tempo esgotado simulado no provedor.")
                : throw new HttpRequestException("Falha simulada no envio.");
        }
    }
}
