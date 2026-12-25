using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Application.Autenticacao;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Seguranca;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Acordu.Api.FunctionalTests;

/// <summary>Bordas do F20-62 a F20-66: bloqueio somado, código de uso único, conta que muda entre as etapas e desligamento.</summary>
public sealed partial class OperacaoComSegundoFatorTests
{
    private const string TrocaDeSenha = "/api/v1/auth/conta/senha";

    // ---------- F20-63: o bloqueio é um só ----------

    [Fact] // F20-63 (falhas do login, de Minha conta e da área somam; a senha certa na área não zera)
    public async Task Codigo_FalhasDoLoginEDeMinhaConta_SomamComAsDaArea()
    {
        await using var op = await OperadorAsync();
        var desafio = await op.DesafioAsync();

        for (var i = 0; i < 2; i++)
        {
            (await PostarAsync(null, Login, new { email = op.Email, senha = "senha-errada-qualquer" }))
                .Status.Should().Be(HttpStatusCode.Unauthorized);
        }

        for (var i = 0; i < 2; i++)
        {
            (await PostarAsync(
                    null, TrocaDeSenha, new { senhaAtual = "senha-errada-qualquer", senhaNova = "outra-senha-boa-123" }, op.Equipe.Dono))
                .Status.Should().Be(HttpStatusCode.BadRequest);
        }

        (await op.SenhaAsync()).Status.Should().Be(HttpStatusCode.OK);
        (await FalhasDaContaAsync(op.Conta)).Should().Be(4);
        (await op.CodigoAsync(desafio, op.Errado())).Status.Should().Be(HttpStatusCode.NotFound);

        (await op.CodigoAsync(desafio, op.Codigo(0))).Status.Should().Be(HttpStatusCode.NotFound, "a quinta falha bloqueia");
        (await MotivosAsync(op.Conta)).Should().BeEquivalentTo("codigo", "bloqueado");
    }

    // ---------- F20-62: cada código uma vez, entre o login e a área ----------

    [Theory] // F20-62
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task Codigo_UsadoNoLoginOuNaArea_NaoValeNaOutra(bool recuperacao, bool primeiroNoLogin)
    {
        await using var op = await OperadorAsync();
        var codigo = recuperacao ? op.Recuperacao[0] : op.Codigo(0);
        var doLogin = await DesafioDoLoginAsync(op);
        var daArea = await op.DesafioAsync();

        Task<RespostaDaApi> NoLoginAsync() => PostarAsync(op, LoginCodigo, new { desafio = doLogin, codigo });

        var primeira = primeiroNoLogin ? await NoLoginAsync() : await op.CodigoAsync(daArea, codigo);
        var segunda = primeiroNoLogin ? await op.CodigoAsync(daArea, codigo) : await NoLoginAsync();

        primeira.Status.Should().Be(HttpStatusCode.OK, "corpo: {0}", primeira.Texto);
        segunda.Status.Should().NotBe(HttpStatusCode.OK, "corpo: {0}", segunda.Texto);
    }

    [Theory] // F20-62 (o mesmo código nos dois ao mesmo tempo: um só entra)
    [InlineData(false)]
    [InlineData(true)]
    public async Task Codigo_MesmoCodigoNoLoginENaAreaAoMesmoTempo_SoUmEntra(bool recuperacao)
    {
        await using var op = await OperadorAsync();
        var codigo = recuperacao ? op.Recuperacao[0] : op.Codigo(0);
        var doLogin = await DesafioDoLoginAsync(op);
        var daArea = await op.DesafioAsync();

        var respostas = await Task.WhenAll(
            PostarAsync(op, LoginCodigo, new { desafio = doLogin, codigo }), op.CodigoAsync(daArea, codigo));

        respostas.Count(r => r.Status == HttpStatusCode.OK).Should().Be(
            1, "login: {0}; área: {1}", respostas[0].Texto, respostas[1].Texto);
    }

    // ---------- F20-63: recusas com um desafio que não é o desta etapa, e a conta que muda no meio ----------

    [Theory] // F20-63
    [InlineData("do-login")]
    [InlineData("token-de-acesso")]
    public async Task Codigo_DesafioDeOutroUso_404IgualARotaInexistenteSemConta(string caso)
    {
        await using var op = await OperadorAsync();
        var desafio = caso == "do-login" ? await DesafioDoLoginAsync(op) : op.Equipe.Dono;
        var antes = await FalhasSemContaAsync();

        using var recusa = await OperadorDaOperacao.CodigoAsync(op.App.GetTestClient(), desafio, op.Codigo(0));

        await IgualARotaInexistenteAsync(op.App, recusa);
        (await FalhasSemContaAsync()).Should().Be(antes + 1);
        await using var db = api.DaEquipe(Guid.NewGuid());
        var semConta = await db.Set<Infrastructure.Persistence.Auditoria.RegistroAuditoria>().IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.Acao == "operacao.sessao.falha" && r.UsuarioId == null)
            .Select(r => r.Dados!).ToListAsync();
        semConta.Should().NotContain(d => d.Contains(desafio, StringComparison.Ordinal) || d.Contains(op.Codigo(0), StringComparison.Ordinal));
        (await FalhasDaContaAsync(op.Conta)).Should().Be(0);
    }

    [Theory] // F20-63 (a conta muda entre as etapas pelas rotas de verdade)
    [InlineData("senha-trocada")]
    [InlineData("fator-desligado")]
    public async Task Codigo_ContaMudadaEmMinhaContaEntreAsEtapas_404SemContar(string caso)
    {
        await using var op = await OperadorAsync();
        var desafio = await op.DesafioAsync();
        if (caso == "senha-trocada")
        {
            await op.Equipe.EsperarAsync(
                HttpStatusCode.NoContent, HttpMethod.Post, TrocaDeSenha,
                new { senhaAtual = Apoio.Equipe.Senha, senhaNova = "outra-senha-boa-123", codigo = op.Recuperacao[0] });
        }
        else
        {
            await op.Equipe.EsperarAsync(
                HttpStatusCode.NoContent, HttpMethod.Post, "/api/v1/auth/conta/segundo-fator/desligamento",
                new { senha = Apoio.Equipe.Senha, codigo = op.Recuperacao[0] });
        }

        using var recusa = await OperadorDaOperacao.CodigoAsync(op.App.GetTestClient(), desafio, op.Codigo(0));

        await IgualARotaInexistenteAsync(op.App, recusa);
        (await MotivosAsync(op.Conta)).Should().Equal("desafio-vencido");
        (await FalhasDaContaAsync(op.Conta)).Should().Be(0);
    }

    [Theory] // F20-63 e F20-65 (o que termina entre a conferência do desafio e a trava da conta já vale)
    [InlineData("desligamento", "desafio-vencido")]
    [InlineData("bloqueio", "bloqueado")]
    public async Task Codigo_ContaMudadaAntesDaTrava_404ComOMotivo(string caso, string motivo)
    {
        var token = await OperadorDaOperacao.TokenAsync(api);
        Operador? alvo = null;
        var antesDaTrava = new AcaoAntesDaTravaDaConta(async () =>
        {
            if (caso == "desligamento")
                return await PostarAsync(null, Desligamento, new { email = alvo!.Email }, token);
            await SqlAsync($"UPDATE usuarios SET lockout_end = now() + interval '100 years' WHERE id = {alvo!.Conta}");
            return new RespostaDaApi(HttpStatusCode.NoContent, string.Empty, null);
        });
        await using var op = await OperadorAsync();
        alvo = op;
        var desafio = await op.DesafioAsync();
        await using var app = await api.NovaApiAsync(
            new Dictionary<string, string?> { ["Operacao:Operadores"] = op.Email },
            servicos: s => s.ConfigureDbContext<AcorduDbContext>((_, o) => o.AddInterceptors(antesDaTrava)));

        using var recusa = await OperadorDaOperacao.CodigoAsync(app.GetTestClient(), desafio, op.Codigo(0));

        (await antesDaTrava.ResultadoAsync()).Status.Should().Be(HttpStatusCode.NoContent);
        await IgualARotaInexistenteAsync(app, recusa);
        (await MotivosAsync(op.Conta)).Should().Equal(motivo);
        (await TrilhaAsync(op.Conta)).Should().NotContain(r => r.Acao == "operacao.sessao");
    }

    [Fact] // F20-63 (quem fecha a conexão depois da senha errada não evita a contagem nem a trilha)
    public async Task Sessao_ConexaoAbortadaDepoisDaSenhaErrada_AFalhaContaEVaiATrilha()
    {
        await using var op = await OperadorAsync();
        using var abortar = new AbortarAntesDoComando("FOR UPDATE");
        await using var app = await api.NovaApiAsync(
            new Dictionary<string, string?> { ["Operacao:Operadores"] = op.Email },
            antes: a => a.Use((http, proximo) =>
            {
                http.RequestAborted = abortar.Token;
                return proximo(http);
            }),
            servicos: s => s.ConfigureDbContext<AcorduDbContext>((_, opcoes) => opcoes.AddInterceptors(abortar)));

        await SegundoFatorNosTestes.PostarAsync(
            app.GetTestClient(), Sessao, new { email = op.Email, senha = "senha-errada-qualquer" });

        abortar.Abortado.Should().BeTrue("a conexão caiu no meio");
        (await FalhasDaContaAsync(op.Conta)).Should().Be(1);
        (await MotivosAsync(op.Conta)).Should().Equal("senha");
    }

    // ---------- F20-65 e F20-66: desligamento ----------

    [Fact] // F20-65 (os desafios abertos continuam sem valer mesmo com o fator religado: o carimbo mudou)
    public async Task Desligamento_FatorReligadoDepois_DesafiosDeAntesContinuamSemValer()
    {
        await using var op = await OperadorAsync();
        var doLogin = await DesafioDoLoginAsync(op);
        var daArea = await op.DesafioAsync();
        var token = await OperadorDaOperacao.TokenAsync(api);

        (await PostarAsync(null, Desligamento, new { email = op.Email }, token)).Status.Should().Be(HttpStatusCode.NoContent);
        var (chave, _) = await SegundoFatorNosTestes.LigarAsync(api, op.Equipe.Dono);
        var codigo = SegundoFatorNosTestes.CodigoDe(api, chave, 0);

        (await op.CodigoAsync(daArea, codigo)).Status.Should().Be(HttpStatusCode.NotFound);
        (await PostarAsync(op, LoginCodigo, new { desafio = doLogin, codigo })).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await MotivosAsync(op.Conta)).Should().Equal("desafio-vencido");
    }

    [Theory] // F20-65 (só a sessão de operação desliga: nem um desafio, nem o operador que saiu da lista)
    [InlineData("desafio-da-area")]
    [InlineData("desafio-do-login")]
    [InlineData("fora-da-lista")]
    public async Task Desligamento_SemSessaoDeOperacaoValida_404SemGravarNemEnviar(string caso)
    {
        await using var op = await OperadorAsync();
        await using var semEle = await api.NovaApiAsync(
            new Dictionary<string, string?> { ["Operacao:Operadores"] = "outra-pessoa@fornecedor.test" });
        var credencial = caso switch
        {
            "desafio-da-area" => await op.DesafioAsync(),
            "desafio-do-login" => await DesafioDoLoginAsync(op),
            _ => (await op.CodigoAsync(await op.DesafioAsync(), op.Codigo(0))).Token,
        };
        var app = caso == "fora-da-lista" ? semEle : op.App;
        var antes = await RetratoAsync(op.Conta);
        var enviados = api.Emails.Para(op.Email).Count;

        using var recusa = await OperadorDaOperacao.EnviarAsync(
            app.GetTestClient(), HttpMethod.Post, Desligamento, credencial, JsonContent.Create(new { email = op.Email }));

        recusa.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await RetratoAsync(op.Conta)).Should().Be(antes);
        api.Emails.Para(op.Email).Should().HaveCount(enviados);
    }

    [Fact] // F20-65 (conta do portal, de contato: desliga e a próxima entrada é só com a senha)
    public async Task Desligamento_ContaDoPortal_ProximaEntradaSoComASenha()
    {
        var equipe = await Equipe.CriarAsync(api);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, await Cenarios.ClienteAsync(equipe));
        await SegundoFatorNosTestes.LigarAsync(api, contato.Token, ContatosDoPortal.Senha);
        var token = await OperadorDaOperacao.TokenAsync(api);

        var resposta = await PostarAsync(null, Desligamento, new { email = contato.Email }, token);

        resposta.Status.Should().Be(HttpStatusCode.NoContent, "corpo: {0}", resposta.Texto);
        (await PostarAsync(null, Login, new { email = contato.Email, senha = ContatosDoPortal.Senha }))
            .Status.Should().Be(HttpStatusCode.OK);
        api.Emails.Para(contato.Email).Should().ContainSingle(
            m => m.Categoria == MensagensDeConta.CategoriaSegundoFatorDesligado);
    }

    [Fact] // F20-65 (o desligamento ao mesmo tempo que o código do login: sem erro do servidor e o fator sai)
    public async Task Desligamento_AoMesmoTempoDoCodigoNoLogin_DesligaSemErroDoServidor()
    {
        await using var op = await OperadorAsync();
        var doLogin = await DesafioDoLoginAsync(op);
        var token = await OperadorDaOperacao.TokenAsync(api);

        var respostas = await Task.WhenAll(
            PostarAsync(null, Desligamento, new { email = op.Email }, token),
            PostarAsync(op, LoginCodigo, new { desafio = doLogin, codigo = op.Recuperacao[0] }));

        respostas[0].Status.Should().Be(HttpStatusCode.NoContent, "corpo: {0}", respostas[0].Texto);
        respostas[1].Status.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Unauthorized);
        (await LinhasDoFatorAsync(op.Conta)).Should().Be((0, 0));
    }

    private async Task<string> DesafioDoLoginAsync(Operador op)
    {
        var login = await PostarAsync(op, Login, new { email = op.Email, senha = Apoio.Equipe.Senha });
        login.Status.Should().Be(HttpStatusCode.Accepted, "corpo: {0}", login.Texto);
        return login.Json.GetProperty("desafio").GetString()!;
    }
}
