using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Application.Abstractions;
using Acordu.Application.AreaOperacao;
using Acordu.Application.Autenticacao;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Persistence.Auditoria;
using Acordu.Infrastructure.Seguranca;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F20, área de operação (F20h; ADR 0021, itens 7 e 8; design D12): a abertura em duas etapas com o segundo fator
/// obrigatório (F20-62 a F20-64), toda recusa no mesmo 404, e o desligamento do segundo fator de uma conta (F20-65, F20-66).
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed partial class OperacaoComSegundoFatorTests(ApiFixture api)
{
    private const string Sessao = "/api/v1/operacao/sessao";
    private const string SessaoCodigo = "/api/v1/operacao/sessao/codigo";
    private const string Empresas = "/api/v1/operacao/empresas";
    private const string Desligamento = "/api/v1/operacao/contas/segundo-fator/desligamento";
    private const string Login = "/api/v1/auth/login";
    private const string LoginCodigo = "/api/v1/auth/login/codigo";
    private const string RecuperacaoQueNaoExiste = "0000-0000-0000";

    // ---------- F20-62: as duas etapas ----------

    [Fact] // F20-62
    public async Task Sessao_SenhaCertaComSegundoFator_DevolveODesafioSemAbrirASessao()
    {
        await using var op = await OperadorAsync();

        var etapa = await op.SenhaAsync();

        etapa.Status.Should().Be(HttpStatusCode.OK, "corpo: {0}", etapa.Texto);
        etapa.Json.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo("desafio", "expiraEm");
        etapa.Json.GetProperty("expiraEm").GetDateTimeOffset().Should()
            .BeCloseTo(api.Relogio.Agora + TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(1));
        etapa.Refresh.Should().BeNull();
        (await TrilhaAsync(op.Conta)).Should().NotContain(r => r.Acao == "operacao.sessao", "a sessão só abre com o código");
        using var comoToken = await OperadorDaOperacao.EnviarAsync(
            op.App.GetTestClient(), HttpMethod.Get, Empresas, etapa.Json.GetProperty("desafio").GetString());
        comoToken.StatusCode.Should().Be(HttpStatusCode.NotFound, "o desafio não abre a área");
    }

    [Fact] // F20-62 (e F20-49: só o código certo zera a contagem)
    public async Task Codigo_Certo_AbreASessaoDeTrintaMinutosEZeraAContagem()
    {
        await using var op = await OperadorAsync();
        (await op.SenhaAsync("senha-errada-qualquer")).Status.Should().Be(HttpStatusCode.NotFound);
        var desafio = await op.DesafioAsync();
        (await FalhasDaContaAsync(op.Conta)).Should().Be(1, "a senha certa não zera");

        var sessao = await op.CodigoAsync(desafio, op.Codigo(0));

        sessao.Status.Should().Be(HttpStatusCode.OK, "corpo: {0}", sessao.Texto);
        sessao.Json.GetProperty("tipo").GetString().Should().Be("OPERACAO");
        sessao.Json.GetProperty("expiraEm").GetDateTimeOffset().Should().Be(api.Relogio.Agora + TimeSpan.FromMinutes(30));
        sessao.Refresh.Should().BeNull();
        using var lista = await OperadorDaOperacao.EnviarAsync(op.App.GetTestClient(), HttpMethod.Get, Empresas, sessao.Token);
        lista.StatusCode.Should().Be(HttpStatusCode.OK);
        (await FalhasDaContaAsync(op.Conta)).Should().Be(0);
        (await TrilhaAsync(op.Conta)).Should().ContainSingle(r => r.Acao == "operacao.sessao" && r.TenantId == null);
        api.Emails.Para(op.Email).Should().NotContain(m => m.Categoria == MensagensDeConta.CategoriaCodigoRecuperacaoUsado);
    }

    [Fact] // F20-62 (o código de recuperação vale uma vez, com a trilha sem tenant e o aviso à conta)
    public async Task Codigo_DeRecuperacao_AbreASessaoUmaVezRegistraEAvisa()
    {
        await using var op = await OperadorAsync();
        var codigo = op.Recuperacao[0];

        var sessao = await op.CodigoAsync(await op.DesafioAsync(), codigo);
        var deNovo = await op.CodigoAsync(await op.DesafioAsync(), codigo);

        sessao.Status.Should().Be(HttpStatusCode.OK, "corpo: {0}", sessao.Texto);
        deNovo.Status.Should().Be(HttpStatusCode.NotFound, "cada código vale uma vez");
        var uso = (await TrilhaAsync(op.Conta)).Should().ContainSingle(r => r.Acao == "conta.segundo-fator.recuperacao").Subject;
        uso.TenantId.Should().BeNull();
        uso.AlvoId.Should().Be(op.Conta);
        JsonDocument.Parse(uso.Dados!).RootElement.GetRawText().Replace(" ", "", StringComparison.Ordinal).Should().Be("{\"restantes\":9}");
        var aviso = api.Emails.Para(op.Email).Should()
            .ContainSingle(m => m.Categoria == MensagensDeConta.CategoriaCodigoRecuperacaoUsado).Subject;
        aviso.Texto.Should().Contain("Restam 9 códigos").And.NotContain(codigo);
    }

    [Fact] // F20-62 (ADR 0021, item 7: cada desafio só vale na sua etapa)
    public async Task Desafio_DoLoginNaAreaEDaAreaNoLogin_NaoValem()
    {
        await using var op = await OperadorAsync();
        var login = await PostarAsync(op, Login, new { email = op.Email, senha = Equipe.Senha });
        login.Status.Should().Be(HttpStatusCode.Accepted);
        var daArea = await op.DesafioAsync();

        var loginNaArea = await op.CodigoAsync(login.Json.GetProperty("desafio").GetString(), op.Codigo(0));
        var areaNoLogin = await PostarAsync(op, LoginCodigo, new { desafio = daArea, codigo = op.Codigo(0) });
        var tokenComoDesafio = await op.CodigoAsync(op.Equipe.Dono, op.Codigo(0));
        using var comoToken = await OperadorDaOperacao.EnviarAsync(
            op.App.GetTestClient(), HttpMethod.Get, "/api/v1/auth/eu", daArea);

        loginNaArea.Status.Should().Be(HttpStatusCode.NotFound);
        areaNoLogin.Status.Should().Be(HttpStatusCode.Unauthorized);
        tokenComoDesafio.Status.Should().Be(HttpStatusCode.NotFound);
        comoToken.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await op.CodigoAsync(daArea, op.Codigo(0))).Status.Should().Be(HttpStatusCode.OK, "nenhuma recusa gastou o código");
    }

    [Fact] // F20-62 (o mesmo código em duas tentativas ao mesmo tempo)
    public async Task Codigo_CertoSimultaneo_SoUmAbre()
    {
        await using var op = await OperadorAsync();
        var desafio = await op.DesafioAsync();
        var codigo = op.Codigo(0);

        var respostas = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => op.CodigoAsync(desafio, codigo)));

        respostas.Select(r => r.Status).Should().BeEquivalentTo(
            [HttpStatusCode.OK, HttpStatusCode.NotFound, HttpStatusCode.NotFound]);
        (await TrilhaAsync(op.Conta)).Count(r => r.Acao == "operacao.sessao").Should().Be(1);
    }

    // ---------- F20-63: a recusa na etapa do código ----------

    /// <summary>O caso, o motivo na trilha e quantas falhas ele deixa na contagem.</summary>
    public static TheoryData<string, string, int> Recusas => new()
    {
        { "errado", "codigo", 1 },
        { "recuperacao-errado", "codigo", 1 },
        { "ja-usado", "codigo", 1 },
        { "vazio", "codigo", 0 },
        { "nulo", "codigo", 0 },
        { "fora-do-formato", "codigo", 0 },
        { "vencido", "desafio-vencido", 0 },
        { "carimbo", "desafio-vencido", 0 },
        { "fator-desligado", "desafio-vencido", 0 },
        { "fora-da-lista", "nao-operador", 0 },
        { "email-nao-confirmado", "email-nao-confirmado", 0 },
    };

    [Theory] // F20-63
    [MemberData(nameof(Recusas))]
    public async Task Codigo_Recusado_404IgualARotaInexistenteComOMotivoNaTrilha(string caso, string motivo, int falhas)
    {
        await using var op = await OperadorAsync();
        var desafio = await op.DesafioAsync();
        var codigo = caso switch
        {
            "errado" => op.Errado(),
            "recuperacao-errado" => RecuperacaoQueNaoExiste,
            "vazio" => " ",
            "nulo" => null,
            "fora-do-formato" => "12345",
            _ => op.Codigo(0),
        };
        var app = op.App;
        await using var semEle = await api.NovaApiAsync(
            new Dictionary<string, string?> { ["Operacao:Operadores"] = "outra-pessoa@fornecedor.test" });
        var inicio = api.Relogio.Agora;
        switch (caso)
        {
            case "ja-usado":
                (await op.CodigoAsync(desafio, codigo)).Status.Should().Be(HttpStatusCode.OK);
                break;
            case "vencido":
                api.Relogio.Agora = inicio + TimeSpan.FromMinutes(5);
                break;
            case "carimbo":
                await SqlAsync($"UPDATE usuarios SET security_stamp = 'OUTRO' WHERE id = {op.Conta}");
                break;
            case "fator-desligado":
                await SqlAsync($"DELETE FROM segundos_fatores WHERE usuario_id = {op.Conta}");
                break;
            case "fora-da-lista":
                app = semEle;
                break;
            case "email-nao-confirmado":
                await SqlAsync($"UPDATE usuarios SET email_confirmed = false WHERE id = {op.Conta}");
                break;
        }

        try
        {
            using var recusa = await OperadorDaOperacao.CodigoAsync(app.GetTestClient(), desafio, codigo);

            await IgualARotaInexistenteAsync(app, recusa);
        }
        finally
        {
            api.Relogio.Agora = inicio;
        }

        var falha = (await TrilhaAsync(op.Conta)).Should().ContainSingle(r => r.Acao == "operacao.sessao.falha").Subject;
        falha.TenantId.Should().BeNull();
        var dados = JsonDocument.Parse(falha.Dados!).RootElement;
        dados.GetProperty("motivo").GetString().Should().Be(motivo);
        dados.GetProperty("email").GetString().Should().Be(op.Email);
        dados.EnumerateObject().Should().HaveCount(2, "nem o código nem o desafio vão à trilha");
        (await FalhasDaContaAsync(op.Conta)).Should().Be(falhas);
    }

    [Fact] // F20-63 (sem desafio que aponte uma conta, e o corpo que não se lê)
    public async Task Codigo_DesafioQueOAcorduNaoAssinouOuCorpoMalformado_404IgualARotaInexistente()
    {
        await using var op = await OperadorAsync();
        var desafio = await op.DesafioAsync();
        var corpos = new (string Nome, HttpContent Corpo)[]
        {
            ("adulterado", JsonContent.Create(new { desafio = desafio[..^4] + "AAAA", codigo = op.Codigo(0) })),
            ("qualquer texto", JsonContent.Create(new { desafio = "nao-e-um-token", codigo = op.Codigo(0) })),
            ("corpo vazio", JsonContent.Create(new { })),
            ("tipo errado", JsonContent.Create(new { desafio = 1, codigo = 2 })),
            ("JSON quebrado", new StringContent("{ \"desafio\": ", Encoding.UTF8, "application/json")),
            ("sem JSON", new StringContent("codigo=1", Encoding.UTF8, "application/x-www-form-urlencoded")),
        };

        foreach (var (nome, corpo) in corpos)
        {
            var antes = await FalhasSemContaAsync();
            using var recusa = await OperadorDaOperacao.EnviarAsync(op.App.GetTestClient(), HttpMethod.Post, SessaoCodigo, null, corpo);

            await IgualARotaInexistenteAsync(op.App, recusa, nome);
            // O corpo que não é JSON não chega à rota: a barreira da área o recusa, como na primeira etapa.
            (await FalhasSemContaAsync()).Should().Be(antes + (nome == "sem JSON" ? 0 : 1), "a recusa vai à trilha sem conta ({0})", nome);
        }

        (await FalhasDaContaAsync(op.Conta)).Should().Be(0);
    }

    [Fact] // F20-63 (o bloqueio é o mesmo do login, e a senha certa entre os erros não o adia)
    public async Task Codigo_CincoErros_BloqueiaAAreaEOLogin()
    {
        await using var op = await OperadorAsync();
        var desafio = await op.DesafioAsync();
        foreach (var errado in SegundoFatorNosTestes.Errados(api, op.Chave, 5))
        {
            (await op.CodigoAsync(desafio, errado)).Status.Should().Be(HttpStatusCode.NotFound);
            await op.SenhaAsync();
        }

        (await op.CodigoAsync(desafio, op.Codigo(0))).Status.Should().Be(HttpStatusCode.NotFound, "bloqueada, nem o código certo abre");
        (await op.SenhaAsync()).Status.Should().Be(HttpStatusCode.NotFound);
        (await PostarAsync(op, Login, new { email = op.Email, senha = Equipe.Senha })).Status.Should().Be(HttpStatusCode.Unauthorized);

        (await MotivosAsync(op.Conta)).Should().BeEquivalentTo(
            [.. Enumerable.Repeat("codigo", 5), .. Enumerable.Repeat("bloqueado", 3)]);
    }

    [Fact] // F20-63 (tentativas em paralelo não passam das 5)
    public async Task Codigo_ErradosSimultaneos_SoCincoSaoConferidos()
    {
        await using var op = await OperadorAsync();
        var desafio = await op.DesafioAsync();

        var respostas = await Task.WhenAll(
            SegundoFatorNosTestes.Errados(api, op.Chave, 8).Select(codigo => op.CodigoAsync(desafio, codigo)));

        respostas.Should().OnlyContain(r => r.Status == HttpStatusCode.NotFound);
        (await MotivosAsync(op.Conta)).Should().BeEquivalentTo(
            [.. Enumerable.Repeat("codigo", 5), .. Enumerable.Repeat("bloqueado", 3)]);
    }

    [Theory] // F20-63 (quem fecha a conexão depois da conferência não evita a contagem nem a trilha)
    [InlineData("UPDATE usuarios")]
    [InlineData("FROM codigos_recuperacao")]
    public async Task Codigo_ConexaoAbortadaDepoisDoErro_AFalhaContaEVaiATrilha(string comando)
    {
        await using var op = await OperadorAsync();

        await AbortandoAsync(op, comando, RecuperacaoQueNaoExiste);

        (await FalhasDaContaAsync(op.Conta)).Should().Be(1);
        (await MotivosAsync(op.Conta)).Should().Equal("codigo");
    }

    [Theory] // F20-62 (quem abortou depois do código certo: nada abre e o código não é gasto)
    [InlineData("UPDATE codigos_recuperacao")]
    [InlineData("INSERT INTO auditoria")]
    public async Task Codigo_ConexaoAbortadaDepoisDoCerto_NaoGastaNemAbre(string comando)
    {
        await using var op = await OperadorAsync();

        await AbortandoAsync(op, comando, op.Recuperacao[0]);

        (await TrilhaAsync(op.Conta)).Should().NotContain(r => r.Acao == "operacao.sessao");
        api.Emails.Para(op.Email).Should().NotContain(m => m.Categoria == MensagensDeConta.CategoriaCodigoRecuperacaoUsado);
        (await op.CodigoAsync(await op.DesafioAsync(), op.Recuperacao[0])).Status.Should().Be(HttpStatusCode.OK, "o código ainda vale");
    }

    [Fact] // F20-63 (segurança §5.5: toda recusa da etapa do código faz o mesmo trabalho)
    public async Task Codigo_TodaRecusa_MesmosComandosNoBanco()
    {
        var comandos = new ComandosDoBanco();
        await using var op = await OperadorAsync(s => s.ConfigureDbContext<AcorduDbContext>((_, o) => o.AddInterceptors(comandos)));
        await using var semEle = await api.NovaApiAsync(
            new Dictionary<string, string?> { ["Operacao:Operadores"] = "outra-pessoa@fornecedor.test" },
            servicos: s => s.ConfigureDbContext<AcorduDbContext>((_, o) => o.AddInterceptors(comandos)));
        var desafio = await op.DesafioAsync();

        async Task<List<string>> ComandosAsync(string? comDesafio, string? codigo, WebApplication? app = null)
        {
            comandos.Limpar();
            using var recusa = await OperadorDaOperacao.CodigoAsync((app ?? op.App).GetTestClient(), comDesafio, codigo);
            recusa.StatusCode.Should().Be(HttpStatusCode.NotFound);
            return comandos.Lidos();
        }

        var errado = await ComandosAsync(desafio, op.Errado());
        var recuperacaoErrado = await ComandosAsync(desafio, RecuperacaoQueNaoExiste);
        var semConta = await ComandosAsync("nao-e-um-token", op.Errado());
        var recuperacaoSemConta = await ComandosAsync("nao-e-um-token", RecuperacaoQueNaoExiste);
        var vazio = await ComandosAsync(desafio, "");
        var foraDaLista = await ComandosAsync(desafio, op.Errado(), semEle);
        await SqlAsync($"UPDATE usuarios SET lockout_end = now() + interval '100 years' WHERE id = {op.Conta}");
        var bloqueada = await ComandosAsync(desafio, op.Codigo(0));

        errado.Should().Contain(c => c.Contains("INSERT INTO auditoria", StringComparison.Ordinal));
        errado.Should().Contain(c => c.StartsWith("UPDATE usuarios", StringComparison.Ordinal), "o código errado conta para o bloqueio");
        var semContagem = SemContagem(errado);
        semConta.Should().Equal(semContagem);
        vazio.Should().Equal(semContagem);
        foraDaLista.Should().Equal(semContagem);
        bloqueada.Should().Equal(semContagem);
        recuperacaoSemConta.Should().Equal(SemContagem(recuperacaoErrado));
    }

    /// <summary>Sem a gravação da falha e as duas leituras com que o Identity valida a conta antes dela.</summary>
    private static List<string> SemContagem(List<string> comandos) =>
        [.. comandos.Where(c => !c.StartsWith("UPDATE usuarios", StringComparison.Ordinal)
            && !c.Contains("WHERE u.normalized_", StringComparison.Ordinal))];

    // ---------- F20-64: o segundo fator é obrigatório ----------

    [Theory] // F20-64
    [InlineData(false)]
    [InlineData(true)] // o QR pedido e não confirmado ainda não é o fator ligado
    public async Task Sessao_OperadorSemSegundoFator_404ComOMotivoNaTrilha(bool ativacaoPendente)
    {
        await using var op = await OperadorAsync(ligar: false);
        if (ativacaoPendente)
        {
            await op.Equipe.EsperarAsync(
                HttpStatusCode.OK, HttpMethod.Post, "/api/v1/auth/conta/segundo-fator/ativacao", new { senha = Equipe.Senha });
        }

        using var recusa = await OperadorDaOperacao.SessaoAsync(op.App.GetTestClient(), op.Email, Equipe.Senha);

        await IgualARotaInexistenteAsync(op.App, recusa);
        var falha = (await TrilhaAsync(op.Conta)).Should().ContainSingle(r => r.Acao == "operacao.sessao.falha").Subject;
        falha.TenantId.Should().BeNull();
        JsonDocument.Parse(falha.Dados!).RootElement.GetProperty("motivo").GetString().Should().Be("sem-segundo-fator");
        (await TrilhaAsync(op.Conta)).Should().NotContain(r => r.Acao == "operacao.sessao");
    }

    // ---------- F20-65 e F20-66: desligar o segundo fator de uma conta ----------

    [Fact] // F20-65
    public async Task Desligamento_ContaComSegundoFator_ProximaEntradaSoComASenhaAvisoETrilha()
    {
        var pessoa = await Equipe.CriarAsync(api);
        var (chave, codigos) = await SegundoFatorNosTestes.LigarAsync(api, pessoa.Dono);
        var conta = await ContaAsync(pessoa.EmailDono);
        var aberto = await PostarAsync(null, Login, new { email = pessoa.EmailDono, senha = Equipe.Senha });
        var operador = await OperadorDaOperacao.ContaAsync(api.App, OperadorDaOperacao.Email);
        var token = await OperadorDaOperacao.TokenAsync(api);

        var resposta = await PostarAsync(null, Desligamento, new { email = $"  {pessoa.EmailDono.ToUpperInvariant()} " }, token);

        resposta.Status.Should().Be(HttpStatusCode.NoContent, "corpo: {0}", resposta.Texto);
        (await PostarAsync(null, Login, new { email = pessoa.EmailDono, senha = Equipe.Senha })).Status.Should().Be(HttpStatusCode.OK);
        (await PostarAsync(null, LoginCodigo, new
        {
            desafio = aberto.Json.GetProperty("desafio").GetString(), codigo = SegundoFatorNosTestes.CodigoDe(api, chave, 0),
        })).Status.Should().Be(HttpStatusCode.Unauthorized, "o desafio aberto deixa de valer");
        await pessoa.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu");
        (await LinhasDoFatorAsync(conta)).Should().Be((0, 0), "o fator e os códigos de recuperação saem");

        var aviso = api.Emails.Para(pessoa.EmailDono).Should()
            .ContainSingle(m => m.Categoria == MensagensDeConta.CategoriaSegundoFatorDesligado).Subject;
        aviso.Texto.Should().Contain(ApiFixture.ContatoFornecedor).And.NotContain("{{");
        var linha = (await TrilhaDoAlvoAsync(conta)).Should()
            .ContainSingle(r => r.Acao == "operacao.conta.segundo-fator.desligamento").Subject;
        linha.TenantId.Should().BeNull();
        linha.UsuarioId.Should().Be(operador);
        linha.AlvoTipo.Should().Be("usuario");
        linha.Dados.Should().BeNull("nem o e-mail nem código nenhum");
        codigos.Should().NotBeEmpty();
        var daEmpresa = await pessoa.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auditoria");
        daEmpresa.GetRawText().Should().NotContain("operacao.conta", "a empresa não vê");
    }

    [Theory] // F20-65 (os e-mails da conta saem com a empresa só leitura e com o envio a terceiros parado)
    [InlineData(true)]
    [InlineData(false)]
    public async Task Desligamento_EmpresaSoLeituraOuEmailNaoConfirmado_DesligaEAvisa(bool soLeitura)
    {
        var pessoa = await Equipe.CriarAsync(api, confirmar: soLeitura);
        await SegundoFatorNosTestes.LigarAsync(api, pessoa.Dono);
        var agora = api.Relogio.Agora.ToUniversalTime();
        if (soLeitura)
            await SqlAsync($"UPDATE tenants SET situacao = 'VENCIDA', somente_leitura_desde = {agora} WHERE id = {pessoa.TenantId}");

        var resposta = await PostarAsync(null, Desligamento, new { email = pessoa.EmailDono }, await OperadorDaOperacao.TokenAsync(api));

        resposta.Status.Should().Be(HttpStatusCode.NoContent, "corpo: {0}", resposta.Texto);
        api.Emails.Para(pessoa.EmailDono).Should().Contain(m => m.Categoria == MensagensDeConta.CategoriaSegundoFatorDesligado);
    }

    [Fact] // F20-65 (conta em .invalid nunca recebe e-mail, e a falha no aviso não desfaz o desligamento)
    public async Task Desligamento_ContaEmInvalidOuEnvioQueFalha_DesligaMesmoAssim()
    {
        var ficticia = $"ficticia-{Guid.NewGuid():N}@exemplo.invalid";
        var contaFicticia = await OperadorDaOperacao.ComSegundoFatorAsync(api.App, ficticia);
        var comum = $"comum-{Guid.NewGuid():N}@exemplo.com";
        var contaComum = await OperadorDaOperacao.ComSegundoFatorAsync(api.App, comum);
        var token = await OperadorDaOperacao.TokenAsync(api);
        await using var semEnvio = await api.NovaApiAsync(
            new Dictionary<string, string?>(), servicos: s => s.AddSingleton<IEnviadorEmail, EnviadorForaDoAr>());

        var daFicticia = await PostarAsync(null, Desligamento, new { email = ficticia }, token);
        var daComum = await SegundoFatorNosTestes.PostarAsync(semEnvio.GetTestClient(), Desligamento, new { email = comum }, token);

        daFicticia.Status.Should().Be(HttpStatusCode.NoContent);
        api.Emails.Para(ficticia).Should().BeEmpty();
        daComum.Status.Should().Be(HttpStatusCode.NoContent);
        (await LinhasDoFatorAsync(contaFicticia)).Should().Be((0, 0));
        (await LinhasDoFatorAsync(contaComum)).Should().Be((0, 0));
    }

    [Theory] // F20-66
    [InlineData("sem-conta", MensagensDoDesligamento.SemConta)]
    [InlineData("sem-fator", MensagensDoDesligamento.SemSegundoFator)]
    [InlineData("pendente", MensagensDoDesligamento.SemSegundoFator)]
    [InlineData("vazio", MensagensDoDesligamento.InformeOEmail)]
    [InlineData("nulo", MensagensDoDesligamento.InformeOEmail)]
    [InlineData("invalido", null)]
    public async Task Desligamento_SemContaOuSemSegundoFator_400NoEmailSemGravarNemEnviar(string caso, string? mensagem)
    {
        var pessoa = await Equipe.CriarAsync(api);
        if (caso == "pendente")
        {
            await pessoa.EsperarAsync(
                HttpStatusCode.OK, HttpMethod.Post, "/api/v1/auth/conta/segundo-fator/ativacao", new { senha = Equipe.Senha });
        }

        var email = caso switch
        {
            "sem-conta" => $"ninguem-{Guid.NewGuid():N}@exemplo.com",
            "vazio" => " ",
            "nulo" => null,
            "invalido" => "sem-arroba",
            _ => pessoa.EmailDono,
        };
        var conta = await ContaAsync(pessoa.EmailDono);
        var token = await OperadorDaOperacao.TokenAsync(api);
        var antes = await RetratoAsync(conta);
        var enviados = api.Emails.Para(pessoa.EmailDono).Count;

        var recusa = await PostarAsync(null, Desligamento, new { email }, token);

        recusa.Status.Should().Be(HttpStatusCode.BadRequest, "corpo: {0}", recusa.Texto);
        recusa.Campo("email").Should().NotBeNullOrEmpty();
        if (mensagem is not null)
            recusa.Campo("email").Should().Be(mensagem);
        (await RetratoAsync(conta)).Should().Be(antes, "nada foi gravado");
        api.Emails.Para(pessoa.EmailDono).Should().HaveCount(enviados);
        if (email is not null)
            api.Emails.Para(email).Should().NotContain(m => m.Categoria == MensagensDeConta.CategoriaSegundoFatorDesligado);
    }

    [Fact] // F20-65 e F20-66 (dois pedidos ao mesmo tempo: um desliga, o outro já não acha o fator)
    public async Task Desligamento_Simultaneo_UmDesligaEOOutroRecusa()
    {
        var email = $"dupla-{Guid.NewGuid():N}@exemplo.com";
        var conta = await OperadorDaOperacao.ComSegundoFatorAsync(api.App, email);
        var token = await OperadorDaOperacao.TokenAsync(api);

        var respostas = await Task.WhenAll(
            Enumerable.Range(0, 2).Select(_ => PostarAsync(null, Desligamento, new { email }, token)));

        respostas.Select(r => r.Status).Should().BeEquivalentTo([HttpStatusCode.NoContent, HttpStatusCode.BadRequest]);
        (await TrilhaDoAlvoAsync(conta)).Should().ContainSingle();
        api.Emails.Para(email).Should().ContainSingle();
    }

    // ---------- Apoio ----------

    /// <summary>Uma pessoa da equipe na lista de operadores de uma Api própria, com o segundo fator ligado em Minha conta.</summary>
    private sealed record Operador(ApiFixture Api, WebApplication App, Equipe Equipe, Guid Conta, string Chave, List<string> Recuperacao)
        : IAsyncDisposable
    {
        public string Email => Equipe.EmailDono;

        public string Codigo(int deslocamento) => SegundoFatorNosTestes.CodigoDe(Api, Chave, deslocamento);

        public string Errado() => SegundoFatorNosTestes.Errados(Api, Chave, 1)[0];

        public Task<RespostaDaApi> SenhaAsync(string senha = Apoio.Equipe.Senha) =>
            SegundoFatorNosTestes.PostarAsync(App.GetTestClient(), Sessao, new { email = Email, senha });

        public Task<string> DesafioAsync() => OperadorDaOperacao.DesafioAsync(App.GetTestClient(), Email, Apoio.Equipe.Senha);

        public Task<RespostaDaApi> CodigoAsync(string? desafio, string? codigo) =>
            SegundoFatorNosTestes.PostarAsync(App.GetTestClient(), SessaoCodigo, new { desafio, codigo });

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }

    private async Task<Operador> OperadorAsync(Action<IServiceCollection>? servicos = null, bool ligar = true)
    {
        var equipe = await Equipe.CriarAsync(api);
        var (chave, codigos) = ligar ? await SegundoFatorNosTestes.LigarAsync(api, equipe.Dono) : (string.Empty, []);
        var app = await api.NovaApiAsync(
            new Dictionary<string, string?> { ["Operacao:Operadores"] = equipe.EmailDono }, servicos: servicos);
        return new Operador(api, app, equipe, await ContaAsync(equipe.EmailDono), chave, codigos);
    }

    private Task<RespostaDaApi> PostarAsync(Operador? op, string rota, object corpo, string? token = null) =>
        SegundoFatorNosTestes.PostarAsync(op?.App.GetTestClient() ?? api.NovoHttp(), rota, corpo, token);

    /// <summary>Faz a etapa do código numa Api em que a conexão cai logo antes do primeiro comando com o trecho.</summary>
    private async Task AbortandoAsync(Operador op, string comando, string codigo)
    {
        var desafio = await op.DesafioAsync();
        using var abortar = new AbortarAntesDoComando(comando);
        await using var app = await api.NovaApiAsync(
            new Dictionary<string, string?> { ["Operacao:Operadores"] = op.Email },
            antes: a => a.Use((http, proximo) =>
            {
                http.RequestAborted = abortar.Token;
                return proximo(http);
            }),
            servicos: s => s.ConfigureDbContext<AcorduDbContext>((_, opcoes) => opcoes.AddInterceptors(abortar)));

        (await SegundoFatorNosTestes.PostarAsync(app.GetTestClient(), SessaoCodigo, new { desafio, codigo })).Should().NotBeNull();

        abortar.Abortado.Should().BeTrue("a conexão caiu no meio");
    }

    /// <summary>O status, o corpo (sem o <c>traceId</c>) e os cabeçalhos são os de uma rota que não existe.</summary>
    private static async Task IgualARotaInexistenteAsync(WebApplication app, HttpResponseMessage recusa, string caso = "")
    {
        using var inexistente = await OperadorDaOperacao.EnviarAsync(
            app.GetTestClient(), HttpMethod.Post, "/api/v1/rota-que-nao-existe", null, JsonContent.Create(new { }));
        recusa.StatusCode.Should().Be(HttpStatusCode.NotFound, caso);
        (await SemRastreioAsync(recusa)).Should().Be(await SemRastreioAsync(inexistente), caso);
        Cabecalhos(recusa).Should().BeEquivalentTo(Cabecalhos(inexistente), caso);
    }

    private static IEnumerable<string> Cabecalhos(HttpResponseMessage resposta) =>
        resposta.Headers.Concat(resposta.Content.Headers).Select(c => c.Key)
            .Where(c => c is not ("X-Trace-Id" or "X-Correlation-Id" or "traceparent"));

    private static async Task<string> SemRastreioAsync(HttpResponseMessage resposta) =>
        string.Join('|', JsonDocument.Parse(await resposta.Content.ReadAsStringAsync()).RootElement.EnumerateObject()
            .Where(p => p.Name is not ("traceId" or "instance")).Select(p => $"{p.Name}={p.Value}"));

    private async Task<Guid> ContaAsync(string email)
    {
        await using var db = api.DaEquipe(Guid.NewGuid());
        return await db.Set<Usuario>().Where(u => u.Email == email).Select(u => u.Id).SingleAsync();
    }

    private async Task<int> FalhasDaContaAsync(Guid conta)
    {
        await using var db = api.DaEquipe(Guid.NewGuid());
        return await db.Set<Usuario>().Where(u => u.Id == conta).Select(u => u.AccessFailedCount).SingleAsync();
    }

    private async Task<(int Fatores, int Codigos)> LinhasDoFatorAsync(Guid conta)
    {
        await using var db = api.DaEquipe(Guid.NewGuid());
        return (await db.Set<SegundoFator>().CountAsync(f => f.UsuarioId == conta),
            await db.Set<CodigoRecuperacao>().CountAsync(c => c.UsuarioId == conta));
    }

    /// <summary>O que uma recusa do desligamento não pode mudar: o carimbo, o fator e as linhas da trilha da área.</summary>
    private async Task<(string? Carimbo, int Fatores, int Trilha)> RetratoAsync(Guid conta)
    {
        await using var db = api.DaEquipe(Guid.NewGuid());
        return (
            await db.Set<Usuario>().Where(u => u.Id == conta).Select(u => u.SecurityStamp).SingleAsync(),
            await db.Set<SegundoFator>().CountAsync(f => f.UsuarioId == conta),
            await db.Set<RegistroAuditoria>().IgnoreQueryFilters()
                .CountAsync(r => r.Acao == "operacao.conta.segundo-fator.desligamento"));
    }

    private async Task<List<RegistroAuditoria>> TrilhaAsync(Guid conta)
    {
        await using var db = api.DaEquipe(Guid.NewGuid());
        return await db.Set<RegistroAuditoria>().IgnoreQueryFilters().AsNoTracking().Where(r => r.UsuarioId == conta).ToListAsync();
    }

    private async Task<List<RegistroAuditoria>> TrilhaDoAlvoAsync(Guid conta)
    {
        await using var db = api.DaEquipe(Guid.NewGuid());
        return await db.Set<RegistroAuditoria>().IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.AlvoId == conta && r.Acao.StartsWith("operacao.")).ToListAsync();
    }

    private async Task<int> FalhasSemContaAsync()
    {
        await using var db = api.DaEquipe(Guid.NewGuid());
        var dados = await db.Set<RegistroAuditoria>().IgnoreQueryFilters()
            .Where(r => r.UsuarioId == null && r.TenantId == null && r.Acao == "operacao.sessao.falha")
            .Select(r => r.Dados!).ToListAsync();
        return dados.Count(d => d.Contains("desafio-vencido", StringComparison.Ordinal));
    }

    private async Task<List<string?>> MotivosAsync(Guid conta) =>
        [.. (await TrilhaAsync(conta)).Where(r => r.Acao == "operacao.sessao.falha")
            .Select(r => JsonDocument.Parse(r.Dados!).RootElement.GetProperty("motivo").GetString())];

    private async Task SqlAsync(FormattableString sql)
    {
        await using var db = api.DaEquipe(Guid.NewGuid());
        await db.Database.ExecuteSqlAsync(sql);
    }

    private sealed class EnviadorForaDoAr : IEnviadorEmail
    {
        public Task EnviarAsync(MensagemEmail mensagem, CancellationToken cancellationToken = default) =>
            throw new HttpRequestException("Envio fora do ar.");
    }

    /// <summary>Os comandos que uma requisição manda ao banco, sem os nomes dos parâmetros.</summary>
    private sealed partial class ComandosDoBanco : DbCommandInterceptor
    {
        private readonly ConcurrentQueue<string> _comandos = new();

        public void Limpar() => _comandos.Clear();

        public List<string> Lidos() => [.. _comandos];

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Guardar(command);
            return new(result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Guardar(command);
            return new(result);
        }

        private void Guardar(DbCommand command) => _comandos.Enqueue(Parametro().Replace(command.CommandText, "@p"));

        [GeneratedRegex(@"@\w+")]
        private static partial Regex Parametro();
    }
}
