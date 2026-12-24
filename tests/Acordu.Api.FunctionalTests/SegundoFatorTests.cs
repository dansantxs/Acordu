using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Api.Jobs;
using Acordu.Application.Autenticacao;
using Acordu.Domain.Entities;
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
/// Spec do F20, segundo fator na conta (F20e; ADR 0021; design D6, D7, D9 e §1.2): ligar (F20-42), confirmar (F20-43,
/// F20-44), o e-mail (F20-45), códigos novos (F20-53), desligar (F20-54, F20-55), o código fora do formato (F20-59), o código
/// pedido nas trocas de senha e de e-mail, as corridas sob a trava da conta, a rotação da chave e o expurgo com a conta
/// (F20-33). O código do aplicativo vem do mesmo <see cref="Totp"/> no relógio fixo dos testes: a confirmação usa o passo
/// anterior ao atual, e as ações seguintes, o atual e o próximo (o código já usado não vale de novo).
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed partial class SegundoFatorTests(ApiFixture api)
{
    private const string Conta = "/api/v1/auth/conta";
    private const string Ativacao = "/api/v1/auth/conta/segundo-fator/ativacao";
    private const string Confirmacao = "/api/v1/auth/conta/segundo-fator/confirmacao";
    private const string Desligamento = "/api/v1/auth/conta/segundo-fator/desligamento";
    private const string Codigos = "/api/v1/auth/conta/segundo-fator/codigos";
    private const string Senha = "/api/v1/auth/conta/senha";
    private const string Email = "/api/v1/auth/conta/email";
    private const string Erros = "https://acordu.app.br/erros/";
    private const string NovaSenha = "uma-senha-nova-comprida";

    // ---------- F20-42: ligar pede a senha e mostra a chave ----------

    [Fact] // F20-42
    public async Task Ativacao_SenhaCerta_ChaveEUriDoAcorduComOEmailEAindaNaoLiga()
    {
        var equipe = await Equipe.CriarAsync(api);

        var ativacao = await EsperarAsync(HttpStatusCode.OK, Ativacao, equipe.Dono, new { senha = Equipe.Senha });

        var chave = ativacao.GetProperty("chave").GetString()!;
        chave.Should().MatchRegex("^[A-Z2-7]{32}$", "20 bytes em base32, para digitar");
        Totp.DeBase32(chave).Should().HaveCount(Totp.TamanhoSegredo);
        ativacao.GetProperty("uri").GetString().Should().Be(
            $"otpauth://totp/Acordu:{Uri.EscapeDataString(equipe.EmailDono)}?secret={chave}&issuer=Acordu&algorithm=SHA1&digits=6&period=30",
            "no aplicativo, a conta aparece como Acordu com o e-mail da pessoa");
        var resumo = await EsperarAsync(HttpStatusCode.OK, Conta, equipe.Dono, metodo: HttpMethod.Get);
        resumo.GetProperty("segundoFator").GetProperty("ligado").GetBoolean().Should().BeFalse("ainda não está ligado");
        (await StatusLoginAsync(equipe.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.OK);
        (await AcoesNaTrilhaAsync(equipe)).Should().NotContain(a => a.StartsWith("conta.segundo-fator", StringComparison.Ordinal));
        api.Emails.Para(equipe.EmailDono).Should().NotContain(m => m.Categoria.StartsWith("segundo-fator", StringComparison.Ordinal));
    }

    [Fact] // F20-42 (D6: o segredo só cifrado no banco, com a chave atual)
    public async Task Ativacao_SegredoNoBanco_SoCifradoComAChaveDaConfiguracao()
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);

        var chave = (await EsperarAsync(HttpStatusCode.OK, Ativacao, equipe.Dono, new { senha = Equipe.Senha }))
            .GetProperty("chave").GetString()!;

        var fator = await FatorAsync(usuario);
        var segredo = Totp.DeBase32(chave);
        fator!.Segredo.Should().BeNull();
        fator.SegredoPendente.Should().NotBeNull();
        Contem(fator.SegredoPendente!, segredo).Should().BeFalse("nunca a chave em claro");
        var cifra = new CifraSegundoFator(Convert.FromBase64String(ApiFixture.ChaveSegundoFator));
        cifra.Decifrar(fator.SegredoPendente!, usuario).Segredo.Should().Equal(segredo);
    }

    [Fact] // F20-42 (a senha errada conta para o bloqueio, como nas outras ações da conta)
    public async Task Ativacao_SenhaErrada_400NaSenhaContaParaOBloqueioENadaGrava()
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);

        var erro = await EsperarAsync(HttpStatusCode.BadRequest, Ativacao, equipe.Dono, new { senha = "senha-errada-qualquer" });

        Campo(erro, "senha").Should().Be(MensagensDoSegundoFator.SenhaIncorreta);
        (await UsuarioDoBancoAsync(usuario)).AccessFailedCount.Should().Be(1);
        (await FatorAsync(usuario)).Should().BeNull();
    }

    [Fact] // F20-42 (um pedido novo substitui o anterior: só o último QR confirma)
    public async Task Ativacao_DeNovo_OQrAnteriorDeixaDeValer()
    {
        var equipe = await Equipe.CriarAsync(api);
        var primeira = await AtivarAsync(equipe.Dono);
        var segunda = await AtivarAsync(equipe.Dono);

        var erro = await EsperarAsync(HttpStatusCode.BadRequest, Confirmacao, equipe.Dono, new { codigo = CodigoDe(primeira, -1) });

        Campo(erro, "codigo").Should().Be(MensagensDoSegundoFator.CodigoIncorreto);
        await EsperarAsync(HttpStatusCode.OK, Confirmacao, equipe.Dono, new { codigo = CodigoDe(segunda, -1) });
    }

    // ---------- F20-43: o código certo liga e mostra os códigos uma vez ----------

    [Fact] // F20-43
    public async Task Confirmacao_CodigoCerto_LigaEMostraDezCodigosDeRecuperacaoUmaVez()
    {
        var equipe = await Equipe.CriarAsync(api);
        var chave = await AtivarAsync(equipe.Dono);

        var resposta = await EsperarAsync(HttpStatusCode.OK, Confirmacao, equipe.Dono, new { codigo = CodigoDe(chave, -1) });

        var codigos = resposta.GetProperty("codigosRecuperacao").EnumerateArray().Select(c => c.GetString()!).ToList();
        codigos.Should().HaveCount(10).And.OnlyHaveUniqueItems()
            .And.OnlyContain(c => FormatoDoCodigo().IsMatch(c), "12 símbolos sem I, L, O nem U, em três grupos");
        var resumo = await EsperarAsync(HttpStatusCode.OK, Conta, equipe.Dono, metodo: HttpMethod.Get);
        resumo.GetProperty("segundoFator").GetProperty("ligado").GetBoolean().Should().BeTrue();
        resumo.GetProperty("segundoFator").GetProperty("codigosRestantes").GetInt32().Should().Be(10);
        resumo.GetRawText().Should().NotContainAny(codigos, "os códigos não são mostrados de novo");
        var usuario = await UsuarioAsync(equipe.Dono);
        await using var db = api.DaEquipe(equipe.TenantId);
        var hashes = await db.Set<CodigoRecuperacao>().AsNoTracking().Where(c => c.UsuarioId == usuario).Select(c => c.Hash).ToListAsync();
        hashes.Should().BeEquivalentTo(codigos.Select(c => Sha256(c.Replace("-", string.Empty, StringComparison.Ordinal))), "só o SHA-256");
    }

    [Fact] // F20-43 (trilha da empresa da sessão, sem chave nem código; ADR 0008)
    public async Task Confirmacao_Ligado_RegistraNaTrilhaDaEmpresaDaSessaoSemChaveNemCodigo()
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);

        await LigarAsync(equipe.Dono);

        await using var db = api.DaEquipe(equipe.TenantId);
        var registro = (await db.Set<RegistroAuditoria>().IgnoreQueryFilters()
            .Where(r => r.UsuarioId == usuario && r.Acao == "conta.segundo-fator.ativacao").ToListAsync())
            .Should().ContainSingle().Subject;
        registro.TenantId.Should().Be(equipe.TenantId);
        registro.AlvoTipo.Should().Be("usuario");
        registro.AlvoId.Should().Be(usuario);
        registro.Dados.Should().BeNull("nunca a chave, o código nem os códigos de recuperação");
    }

    [Fact] // F20-43 (já ligado: confirmar de novo não muda nada)
    public async Task Confirmacao_JaLigado_422ENadaMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var (chave, _) = await LigarAsync(equipe.Dono);

        var erro = await EsperarAsync(HttpStatusCode.UnprocessableEntity, Confirmacao, equipe.Dono, new { codigo = CodigoDe(chave, 0) });

        erro.GetProperty("type").GetString().Should().Be(Erros + "transicao-invalida");
        (await EsperarAsync(HttpStatusCode.UnprocessableEntity, Ativacao, equipe.Dono, new { senha = Equipe.Senha }))
            .GetProperty("detail").GetString().Should().Be(MensagensDoSegundoFator.JaLigado);
    }

    // ---------- F20-44: código errado ou nenhum, não liga ----------

    [Fact] // F20-44
    public async Task Confirmacao_CodigoErrado_400NoCodigoNaoLigaESemContarParaOBloqueio()
    {
        var equipe = await Equipe.CriarAsync(api);
        var chave = await AtivarAsync(equipe.Dono);
        var usuario = await UsuarioAsync(equipe.Dono);

        var erro = await EsperarAsync(HttpStatusCode.BadRequest, Confirmacao, equipe.Dono, new { codigo = OutroCodigo(chave) });

        Campo(erro, "codigo").Should().Be(MensagensDoSegundoFator.CodigoIncorreto);
        (await UsuarioDoBancoAsync(usuario)).AccessFailedCount.Should().Be(0, "o segredo ainda não protege nada");
        (await FatorAsync(usuario))!.Ligado.Should().BeFalse();
        (await StatusLoginAsync(equipe.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.OK, "a próxima entrada continua só com a senha");
        api.Emails.Para(equipe.EmailDono).Should().NotContain(m => m.Categoria == MensagensDeConta.CategoriaSegundoFatorLigado);
    }

    [Fact] // F20-44 (fecha sem digitar: o QR vence em 15 min e não liga)
    public async Task Confirmacao_DepoisDos15Minutos_422NaoLigaEOLoginContinuaSoComASenha()
    {
        var equipe = await Equipe.CriarAsync(api);
        var chave = await AtivarAsync(equipe.Dono);
        var usuario = await UsuarioAsync(equipe.Dono);
        var inicio = api.Relogio.Agora;
        JsonElement erro;
        api.Relogio.Agora = inicio + SegundoFator.ValidadeAtivacao;
        try
        {
            erro = await EsperarAsync(HttpStatusCode.UnprocessableEntity, Confirmacao, equipe.Dono, new { codigo = CodigoDe(chave, 0) });
        }
        finally
        {
            api.Relogio.Agora = inicio;
        }

        erro.GetProperty("detail").GetString().Should().Be(MensagensDoSegundoFator.SemAtivacao);
        (await FatorAsync(usuario))!.Ligado.Should().BeFalse();
        (await StatusLoginAsync(equipe.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.OK);
        var resumo = await EsperarAsync(HttpStatusCode.OK, Conta, equipe.Dono, metodo: HttpMethod.Get);
        resumo.GetProperty("segundoFator").GetProperty("ligado").GetBoolean().Should().BeFalse();
    }

    [Fact] // F20-44 (D10: a ativação nunca confirmada sai no expurgo diário depois de vencer)
    public async Task ExpurgoSessoes_AtivacaoVencidaSemConfirmar_ApagaEALigadaFica()
    {
        var vencida = await Equipe.CriarAsync(api);
        await AtivarAsync(vencida.Dono);
        var ligada = await Equipe.CriarAsync(api);
        await LigarAsync(ligada.Dono);
        var inicio = api.Relogio.Agora;
        api.Relogio.Agora = inicio + SegundoFator.ValidadeAtivacao + TimeSpan.FromMinutes(1);
        try
        {
            using var http = api.NovoHttp();
            using var requisicao = new HttpRequestMessage(HttpMethod.Post, new Uri("/internal/jobs/expurgo-sessoes", UriKind.Relative));
            requisicao.Headers.Add(JobsEndpoints.CabecalhoToken, ApiFixture.TokenJobs);
            using var resposta = await http.SendAsync(requisicao);
            resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        }
        finally
        {
            api.Relogio.Agora = inicio;
        }

        (await FatorAsync(await UsuarioAsync(vencida.Dono))).Should().BeNull();
        (await FatorAsync(await UsuarioAsync(ligada.Dono)))!.Ligado.Should().BeTrue();
    }

    // ---------- F20-45: e-mail da conta ao ligar ----------

    [Fact] // F20-45
    public async Task Confirmacao_Ligado_EmailDaContaComOCanalDoFornecedorSemChaveNemCodigos()
    {
        var equipe = await Equipe.CriarAsync(api);

        var (chave, codigos) = await LigarAsync(equipe.Dono);

        var aviso = api.Emails.Para(equipe.EmailDono).Should()
            .ContainSingle(m => m.Categoria == MensagensDeConta.CategoriaSegundoFatorLigado).Subject;
        aviso.Assunto.Should().Contain("segundo fator").And.Contain("ligado");
        aviso.Texto.Should().Contain($"fale com o Acordu: {ApiFixture.ContatoFornecedor}", "o canal do fornecedor, se não foi ela");
        aviso.Texto.Should().NotContain(chave).And.NotContainAny(codigos);
    }

    [Fact] // F20-45 e F20-54 (ADR 0017: o nome do fornecedor vem da configuração, nunca fixo)
    public async Task Avisos_FornecedorConfigurado_UsamONomeEOArtigoDaConfiguracao()
    {
        await using var app = await api.NovaApiAsync(new Dictionary<string, string?>
        {
            ["Fornecedor:Nome"] = "Grupo Exemplo",
            ["Fornecedor:Artigo"] = "nenhum",
        });
        var equipe = await Equipe.CriarAsync(api);
        var chave = (await PostarEmAsync(app, Ativacao, equipe.Dono, new { senha = Equipe.Senha })).Corpo.GetProperty("chave").GetString()!;
        (await PostarEmAsync(app, Confirmacao, equipe.Dono, new { codigo = CodigoDe(chave, -1) })).Status.Should().Be(HttpStatusCode.OK);
        (await PostarEmAsync(app, Desligamento, equipe.Dono, new { senha = Equipe.Senha, codigo = CodigoDe(chave, 0) }))
            .Status.Should().Be(HttpStatusCode.NoContent);

        var avisos = api.Emails.Para(equipe.EmailDono).Where(m => m.Categoria.StartsWith("segundo-fator", StringComparison.Ordinal)).ToList();
        avisos.Should().HaveCount(2).And.OnlyContain(m => m.Texto.Contains($"fale com Grupo Exemplo: {ApiFixture.ContatoFornecedor}"));
    }

    // ---------- F20-53: códigos novos ----------

    [Fact] // F20-53
    public async Task Codigos_SenhaECodigoCertos_OsAnterioresDeixamDeValerEOsNovosAparecemUmaVez()
    {
        var equipe = await Equipe.CriarAsync(api);
        var (chave, anteriores) = await LigarAsync(equipe.Dono);

        var resposta = await EsperarAsync(HttpStatusCode.OK, Codigos, equipe.Dono, new { senha = Equipe.Senha, codigo = CodigoDe(chave, 0) });

        var novos = resposta.GetProperty("codigosRecuperacao").EnumerateArray().Select(c => c.GetString()!).ToList();
        novos.Should().HaveCount(10).And.OnlyHaveUniqueItems().And.NotIntersectWith(anteriores);
        var recusa = await EsperarAsync(
            HttpStatusCode.BadRequest, Senha, equipe.Dono, new { senhaAtual = Equipe.Senha, senhaNova = NovaSenha, codigo = anteriores[0] });
        Campo(recusa, "codigo").Should().Be(MensagensDoSegundoFator.CodigoIncorreto, "os anteriores deixam de valer");
        var resumo = await EsperarAsync(HttpStatusCode.OK, Conta, equipe.Dono, metodo: HttpMethod.Get);
        resumo.GetProperty("segundoFator").GetProperty("codigosRestantes").GetInt32().Should().Be(10);
        resumo.GetRawText().Should().NotContainAny(novos);
        (await AcoesNaTrilhaAsync(equipe)).Should().Contain("conta.segundo-fator.codigos");
    }

    [Fact] // F20-53 (a tela mostra quantos ainda valem: o código de recuperação usado sai da conta)
    public async Task Consulta_CodigoDeRecuperacaoUsado_MostraQuantosAindaValem()
    {
        var equipe = await Equipe.CriarAsync(api);
        var (_, codigos) = await LigarAsync(equipe.Dono);

        await EsperarAsync(HttpStatusCode.NoContent, Senha, equipe.Dono, new { senhaAtual = Equipe.Senha, senhaNova = NovaSenha, codigo = codigos[3] });

        var resumo = await EsperarAsync(HttpStatusCode.OK, Conta, equipe.Dono, metodo: HttpMethod.Get);
        resumo.GetProperty("segundoFator").GetProperty("codigosRestantes").GetInt32().Should().Be(9);
    }

    // ---------- F20-54: desligar ----------

    [Fact] // F20-54
    public async Task Desligamento_SenhaECodigoDoAplicativo_DesligaOsCodigosDeixamDeValerEOAvisoSai()
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        var (chave, codigos) = await LigarAsync(equipe.Dono);

        await EsperarAsync(HttpStatusCode.NoContent, Desligamento, equipe.Dono, new { senha = Equipe.Senha, codigo = CodigoDe(chave, 0) });

        (await FatorAsync(usuario)).Should().BeNull();
        await using (var db = api.DaEquipe(equipe.TenantId))
            (await db.Set<CodigoRecuperacao>().AsNoTracking().AnyAsync(c => c.UsuarioId == usuario)).Should().BeFalse("os códigos deixam de valer");
        var resumo = await EsperarAsync(HttpStatusCode.OK, Conta, equipe.Dono, metodo: HttpMethod.Get);
        resumo.GetProperty("segundoFator").GetProperty("ligado").GetBoolean().Should().BeFalse();
        resumo.GetProperty("segundoFator").GetProperty("codigosRestantes").GetInt32().Should().Be(0);
        (await StatusLoginAsync(equipe.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.OK, "a próxima entrada é só com a senha");
        await EsperarAsync(HttpStatusCode.NoContent, Senha, equipe.Dono, new { senhaAtual = Equipe.Senha, senhaNova = NovaSenha, codigo = codigos[0] });
        var aviso = api.Emails.Para(equipe.EmailDono).Should()
            .ContainSingle(m => m.Categoria == MensagensDeConta.CategoriaSegundoFatorDesligado).Subject;
        aviso.Texto.Should().Contain($"fale com o Acordu: {ApiFixture.ContatoFornecedor}");
        (await AcoesNaTrilhaAsync(equipe)).Should().Contain("conta.segundo-fator.desativacao");
    }

    [Fact] // F20-54 (com um código de recuperação no lugar do aplicativo)
    public async Task Desligamento_SenhaECodigoDeRecuperacao_DesligaEOCodigoNaoVoltaAValer()
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        var (_, codigos) = await LigarAsync(equipe.Dono);

        await EsperarAsync(HttpStatusCode.NoContent, Desligamento, equipe.Dono, new { senha = Equipe.Senha, codigo = codigos[5].ToLowerInvariant() });

        (await FatorAsync(usuario)).Should().BeNull();
        (await StatusLoginAsync(equipe.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.OK);
        api.Emails.Para(equipe.EmailDono).Should().ContainSingle(m => m.Categoria == MensagensDeConta.CategoriaSegundoFatorDesligado);
        api.Emails.Para(equipe.EmailDono).Should().NotContain(
            m => m.Categoria == MensagensDeConta.CategoriaCodigoRecuperacaoUsado, "o fator desligou: não sobra código para contar");
    }

    [Fact] // F20-54 (isolamento: desligar o próprio não toca no segundo fator de outra conta da mesma empresa)
    public async Task Desligamento_OutraContaDaMesmaEmpresa_OFatorDelaContinuaLigado()
    {
        var equipe = await Equipe.CriarAsync(api);
        var colega = await equipe.ComPapelAsync(Papel.NomeMembro);
        var (chave, _) = await LigarAsync(equipe.Dono);
        await LigarAsync(colega);

        await EsperarAsync(HttpStatusCode.NoContent, Desligamento, equipe.Dono, new { senha = Equipe.Senha, codigo = CodigoDe(chave, 0) });

        var resumo = await EsperarAsync(HttpStatusCode.OK, Conta, colega, metodo: HttpMethod.Get);
        resumo.GetProperty("segundoFator").GetProperty("ligado").GetBoolean().Should().BeTrue();
        resumo.GetProperty("segundoFator").GetProperty("codigosRestantes").GetInt32().Should().Be(10);
    }

    [Fact] // F20-54 e F20-55 (isolamento: o código de recuperação de outra conta, de outra empresa, não vale)
    public async Task Desligamento_CodigoDeRecuperacaoDeOutraContaDeOutraEmpresa_400NoCodigoENadaMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        await LigarAsync(equipe.Dono);
        var (_, deOutra) = await LigarAsync(outra.Dono);
        var usuario = await UsuarioAsync(equipe.Dono);

        var erro = await EsperarAsync(HttpStatusCode.BadRequest, Desligamento, equipe.Dono, new { senha = Equipe.Senha, codigo = deOutra[0] });

        Campo(erro, "codigo").Should().Be(MensagensDoSegundoFator.CodigoIncorreto);
        (await FatorAsync(usuario))!.Ligado.Should().BeTrue();
        var resumo = await EsperarAsync(HttpStatusCode.OK, Conta, outra.Dono, metodo: HttpMethod.Get);
        resumo.GetProperty("segundoFator").GetProperty("codigosRestantes").GetInt32().Should().Be(10, "o da outra conta não foi gasto");
    }

    [Fact] // F20-54 (sem o fator ligado não há o que desligar)
    public async Task Desligamento_SemSegundoFator_422()
    {
        var equipe = await Equipe.CriarAsync(api);

        var erro = await EsperarAsync(HttpStatusCode.UnprocessableEntity, Desligamento, equipe.Dono, new { senha = Equipe.Senha, codigo = "123456" });

        erro.GetProperty("detail").GetString().Should().Be(MensagensDoSegundoFator.NaoLigado);
    }

    // ---------- F20-55: senha certa e código errado ----------

    public static TheoryData<string> RotasComSenhaECodigo => new() { Desligamento, Codigos };

    [Theory] // F20-55
    [MemberData(nameof(RotasComSenhaECodigo))]
    public async Task SenhaCertaCodigoErrado_DesligarOuGerar_400NoCodigoNadaMudaEContaParaOBloqueio(string rota)
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        var (chave, codigos) = await LigarAsync(equipe.Dono);

        var erro = await EsperarAsync(HttpStatusCode.BadRequest, rota, equipe.Dono, new { senha = Equipe.Senha, codigo = OutroCodigo(chave) });

        Campo(erro, "codigo").Should().Be(MensagensDoSegundoFator.CodigoIncorreto);
        (await UsuarioDoBancoAsync(usuario)).AccessFailedCount.Should().Be(1, "conta para o bloqueio");
        (await FatorAsync(usuario))!.Ligado.Should().BeTrue("nada muda");
        await using var db = api.DaEquipe(equipe.TenantId);
        var hashes = await db.Set<CodigoRecuperacao>().AsNoTracking().Where(c => c.UsuarioId == usuario && c.UsadoEm == null)
            .Select(c => c.Hash).ToListAsync();
        hashes.Should().BeEquivalentTo(codigos.Select(c => Sha256(c.Replace("-", string.Empty, StringComparison.Ordinal))));
        (await AcoesNaTrilhaAsync(equipe)).Should().NotContain(["conta.segundo-fator.desativacao", "conta.segundo-fator.codigos"]);
    }

    [Fact] // F20-55 e F20-51 (o código do aplicativo já usado vale como errado, e conta)
    public async Task Desligamento_CodigoDoAplicativoJaUsado_400NoCodigoEContaParaOBloqueio()
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        var (chave, _) = await LigarAsync(equipe.Dono);
        var codigo = CodigoDe(chave, 0);
        await EsperarAsync(HttpStatusCode.OK, Codigos, equipe.Dono, new { senha = Equipe.Senha, codigo });

        var erro = await EsperarAsync(HttpStatusCode.BadRequest, Desligamento, equipe.Dono, new { senha = Equipe.Senha, codigo });

        Campo(erro, "codigo").Should().Be(MensagensDoSegundoFator.CodigoIncorreto);
        (await UsuarioDoBancoAsync(usuario)).AccessFailedCount.Should().Be(1);
        (await FatorAsync(usuario))!.Ligado.Should().BeTrue();
    }

    [Fact] // F20-55 (os erros de código somam com os de senha no mesmo bloqueio; ADR 0021, item 4)
    public async Task SenhaCertaCodigoErrado_AteOLimite_BloqueiaSemConferirASenhaEOLoginTambem()
    {
        var equipe = await Equipe.CriarAsync(api);
        var (chave, _) = await LigarAsync(equipe.Dono);
        await EsperarAsync(HttpStatusCode.BadRequest, Ativacao, equipe.Dono, new { senha = "senha-errada-qualquer" }); // 1 de senha
        for (var i = 0; i < OpcoesIdentidade.TentativasAteBloquear - 1; i++)
            await EsperarAsync(HttpStatusCode.BadRequest, Codigos, equipe.Dono, new { senha = Equipe.Senha, codigo = OutroCodigo(chave) });

        var erro = await EsperarAsync(HttpStatusCode.BadRequest, Desligamento, equipe.Dono, new { senha = Equipe.Senha, codigo = CodigoDe(chave, 0) });

        Campo(erro, "senha").Should().Be(MensagensDoSegundoFator.Bloqueada, "a senha certa não zerou a contagem com o fator ligado");
        (await StatusLoginAsync(equipe.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.Unauthorized, "o login também bloqueado");
        (await FatorAsync(await UsuarioAsync(equipe.Dono)))!.Ligado.Should().BeTrue();
    }

    [Fact] // F20-55 (só o código certo zera a contagem; ADR 0021, item 4)
    public async Task Codigos_SenhaCertaECodigoCerto_ZeraAContagem()
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        var (chave, _) = await LigarAsync(equipe.Dono);
        await EsperarAsync(HttpStatusCode.BadRequest, Codigos, equipe.Dono, new { senha = Equipe.Senha, codigo = OutroCodigo(chave) });
        await EsperarAsync(HttpStatusCode.BadRequest, Senha, equipe.Dono, new { senhaAtual = Equipe.Senha, senhaNova = NovaSenha });
        (await UsuarioDoBancoAsync(usuario)).AccessFailedCount.Should().Be(1, "a senha certa sem o código não zerou");

        await EsperarAsync(HttpStatusCode.OK, Codigos, equipe.Dono, new { senha = Equipe.Senha, codigo = CodigoDe(chave, 0) });

        (await UsuarioDoBancoAsync(usuario)).AccessFailedCount.Should().Be(0);
    }

    // ---------- F20-59: código fora do formato ----------

    public static TheoryData<string, string, string> ForaDoFormato => new()
    {
        { Desligamento, "12a456", MensagensDoSegundoFator.ForaDoFormato },
        { Desligamento, "", MensagensDoSegundoFator.InformeOCodigo },
        { Codigos, "abc", MensagensDoSegundoFator.ForaDoFormato },
        { Codigos, "   ", MensagensDoSegundoFator.InformeOCodigo },
        { Senha, "1234567", MensagensDoSegundoFator.ForaDoFormato },
        { Senha, "", MensagensDoSegundoFator.InformeOCodigo },
        { Email, "ABCD-EFGH-IJKL", MensagensDoSegundoFator.ForaDoFormato },
        { Email, "", MensagensDoSegundoFator.InformeOCodigo },
    };

    [Theory] // F20-59
    [MemberData(nameof(ForaDoFormato))]
    public async Task Codigo_ForaDoFormatoOuVazio_400NoCampoSemContarParaOBloqueio(string rota, string codigo, string mensagem)
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        await LigarAsync(equipe.Dono);
        object corpo = rota switch
        {
            Senha => new { senhaAtual = Equipe.Senha, senhaNova = NovaSenha, codigo },
            Email => new { email = $"novo-{Guid.NewGuid():N}@exemplo.com", senha = Equipe.Senha, codigo },
            _ => new { senha = Equipe.Senha, codigo },
        };

        var erro = await EsperarAsync(HttpStatusCode.BadRequest, rota, equipe.Dono, corpo);

        Campo(erro, "codigo").Should().Be(mensagem);
        (await UsuarioDoBancoAsync(usuario)).AccessFailedCount.Should().Be(0, "fora do formato não conta para o bloqueio");
        (await FatorAsync(usuario))!.Ligado.Should().BeTrue();
        (await StatusLoginAsync(equipe.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.Accepted, "nada muda");
    }

    [Theory] // F20-59 (na confirmação, só o código do aplicativo)
    [InlineData("", MensagensDoSegundoFator.InformeOCodigo)]
    [InlineData("12345a", MensagensDoSegundoFator.SoDoAplicativo)]
    [InlineData("ABCD-EFGH-JKMN", MensagensDoSegundoFator.SoDoAplicativo)]
    public async Task Confirmacao_CodigoForaDoFormato_400NoCampoSemContarENaoLiga(string codigo, string mensagem)
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        await AtivarAsync(equipe.Dono);

        var erro = await EsperarAsync(HttpStatusCode.BadRequest, Confirmacao, equipe.Dono, new { codigo });

        Campo(erro, "codigo").Should().Be(mensagem);
        (await UsuarioDoBancoAsync(usuario)).AccessFailedCount.Should().Be(0);
        (await FatorAsync(usuario))!.Ligado.Should().BeFalse();
    }

    [Fact] // F20-59 (o formato é conferido antes do banco: também sem o fator ligado)
    public async Task TrocaDeSenha_SemSegundoFatorCodigoForaDoFormato_400NoCodigoENadaMuda()
    {
        var equipe = await Equipe.CriarAsync(api);

        var erro = await EsperarAsync(
            HttpStatusCode.BadRequest, Senha, equipe.Dono, new { senhaAtual = Equipe.Senha, senhaNova = NovaSenha, codigo = "letras" });

        Campo(erro, "codigo").Should().Be(MensagensDoSegundoFator.ForaDoFormato);
        (await StatusLoginAsync(equipe.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.OK);
    }

    // ---------- trocas de senha e de e-mail com o segundo fator (ADR 0021, item 6; "confirmar com a senha") ----------

    [Fact] // ADR 0021, item 6 (F20-01 com o fator ligado)
    public async Task TrocaDeSenha_ComSegundoFatorESemCodigo_400NoCodigoSemContarENadaMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        await LigarAsync(equipe.Dono);

        var erro = await EsperarAsync(HttpStatusCode.BadRequest, Senha, equipe.Dono, new { senhaAtual = Equipe.Senha, senhaNova = NovaSenha });

        Campo(erro, "codigo").Should().Be(MensagensDoSegundoFator.InformeOCodigo);
        (await UsuarioDoBancoAsync(usuario)).AccessFailedCount.Should().Be(0);
        (await StatusLoginAsync(equipe.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.Accepted, "a senha continua a atual");
    }

    [Fact] // ADR 0021, item 6 (o código errado conta para o bloqueio, como a senha errada)
    public async Task TrocaDeSenha_ComSegundoFatorECodigoErrado_400NoCodigoContaENadaMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        var (chave, _) = await LigarAsync(equipe.Dono);

        var erro = await EsperarAsync(
            HttpStatusCode.BadRequest, Senha, equipe.Dono, new { senhaAtual = Equipe.Senha, senhaNova = NovaSenha, codigo = OutroCodigo(chave) });

        Campo(erro, "codigo").Should().Be(MensagensDoSegundoFator.CodigoIncorreto);
        (await UsuarioDoBancoAsync(usuario)).AccessFailedCount.Should().Be(1);
        (await StatusLoginAsync(equipe.EmailDono, NovaSenha)).Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact] // ADR 0021, item 6 (com o código certo, a troca de senha segue como no F20c e o fator continua)
    public async Task TrocaDeSenha_ComSegundoFatorECodigoCerto_TrocaEOFatorContinuaLigado()
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        var (chave, _) = await LigarAsync(equipe.Dono);

        await EsperarAsync(HttpStatusCode.NoContent, Senha, equipe.Dono, new { senhaAtual = Equipe.Senha, senhaNova = NovaSenha, codigo = CodigoDe(chave, 0) });

        (await StatusLoginAsync(equipe.EmailDono, NovaSenha)).Should().Be(HttpStatusCode.Accepted);
        (await FatorAsync(usuario))!.Ligado.Should().BeTrue();
        api.Emails.Para(equipe.EmailDono).Should().Contain(m => m.Categoria == MensagensDeConta.CategoriaSenhaTrocada);
    }

    [Fact] // ADR 0021, itens 3 e 6 (o código de recuperação na troca: vale uma vez, o aviso diz quantos restam e a trilha registra)
    public async Task TrocaDeSenha_CodigoDeRecuperacao_UsadoUmaVezComAvisoETrilhaSemOCodigo()
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        var (_, codigos) = await LigarAsync(equipe.Dono);

        await EsperarAsync(HttpStatusCode.NoContent, Senha, equipe.Dono, new { senhaAtual = Equipe.Senha, senhaNova = NovaSenha, codigo = codigos[0] });
        var erro = await EsperarAsync(
            HttpStatusCode.BadRequest, Senha, equipe.Dono, new { senhaAtual = NovaSenha, senhaNova = Equipe.Senha, codigo = codigos[0] });

        Campo(erro, "codigo").Should().Be(MensagensDoSegundoFator.CodigoIncorreto, "o código de recuperação é de uso único");
        var aviso = api.Emails.Para(equipe.EmailDono).Should()
            .ContainSingle(m => m.Categoria == MensagensDeConta.CategoriaCodigoRecuperacaoUsado).Subject;
        aviso.Texto.Should().Contain("Restam 9 códigos").And.NotContain(codigos[0]);
        await using var db = api.DaEquipe(equipe.TenantId);
        var registro = (await db.Set<RegistroAuditoria>().IgnoreQueryFilters()
            .Where(r => r.UsuarioId == usuario && r.Acao == "conta.segundo-fator.recuperacao").ToListAsync())
            .Should().ContainSingle().Subject;
        registro.TenantId.Should().Be(equipe.TenantId);
        registro.Dados.Should().NotContain(codigos[0]);
        JsonDocument.Parse(registro.Dados!).RootElement.GetProperty("restantes").GetInt32().Should().Be(9);
    }

    [Fact] // ADR 0021, item 6 (a troca de e-mail também pede o código)
    public async Task TrocaDeEmail_ComSegundoFator_PedeOCodigoEComOCertoFicaPendente()
    {
        var equipe = await Equipe.CriarAsync(api);
        var (chave, _) = await LigarAsync(equipe.Dono);
        var novo = $"novo-{Guid.NewGuid():N}@exemplo.com";

        var semCodigo = await EsperarAsync(HttpStatusCode.BadRequest, Email, equipe.Dono, new { email = novo, senha = Equipe.Senha });
        var errado = await EsperarAsync(HttpStatusCode.BadRequest, Email, equipe.Dono, new { email = novo, senha = Equipe.Senha, codigo = OutroCodigo(chave) });
        api.Emails.Para(novo).Should().BeEmpty("nada é enviado nas recusas");
        await EsperarAsync(HttpStatusCode.Accepted, Email, equipe.Dono, new { email = novo, senha = Equipe.Senha, codigo = CodigoDe(chave, 0) });

        Campo(semCodigo, "codigo").Should().Be(MensagensDoSegundoFator.InformeOCodigo);
        Campo(errado, "codigo").Should().Be(MensagensDoSegundoFator.CodigoIncorreto);
        var resumo = await EsperarAsync(HttpStatusCode.OK, Conta, equipe.Dono, metodo: HttpMethod.Get);
        resumo.GetProperty("trocaEmail").GetProperty("email").GetString().Should().Be(novo);
    }

    // ---------- corridas sob a trava da conta ----------

    [Fact] // ADR 0021, item 3 (duas requisições ao mesmo tempo com o mesmo código de recuperação: uma passa)
    public async Task CodigoDeRecuperacao_OutraAcaoUsaOMesmoCodigoAntesDaTrava_RecusaSemContarENadaMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        var (_, codigos) = await LigarAsync(equipe.Dono);
        var novo = $"novo-{Guid.NewGuid():N}@exemplo.com";
        var outra = new OutraAcaoAntesDaTrava(() => PostarAsync(
            api.NovoHttp(), Email, equipe.Dono, new { email = novo, senha = Equipe.Senha, codigo = codigos[0] }));
        await using var app = await ApiComAsync(outra);

        var senha = await PostarAsync(app.GetTestClient(), Senha, equipe.Dono, new { senhaAtual = Equipe.Senha, senhaNova = NovaSenha, codigo = codigos[0] });
        var pedido = await outra.ResultadoAsync();

        pedido.Status.Should().Be(HttpStatusCode.Accepted, "corpo: {0}", pedido.Corpo);
        senha.Status.Should().Be(HttpStatusCode.BadRequest, "o código já foi usado sob a trava; corpo: {0}", senha.Corpo);
        Campo(JsonDocument.Parse(senha.Corpo).RootElement, "codigo").Should().Be(MensagensDoSegundoFator.CodigoIncorreto);
        (await UsuarioDoBancoAsync(usuario)).AccessFailedCount.Should().Be(0, "a corrida não é tentativa errada");
        (await StatusLoginAsync(equipe.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.Accepted, "a senha não mudou");
        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.Set<CodigoRecuperacao>().AsNoTracking().CountAsync(c => c.UsuarioId == usuario && c.UsadoEm != null))
            .Should().Be(1, "o código foi usado uma vez só");
        (await db.Set<TrocaEmail>().AsNoTracking().CountAsync(t => t.UsuarioId == usuario && t.TerminadaEm == null))
            .Should().Be(1, "a troca de senha recusada não cancelou o pedido");
    }

    [Fact] // ADR 0021, item 3 (as duas requisições soltas ao mesmo tempo, sem interceptar nada: uma passa)
    public async Task CodigoDeRecuperacao_DuasRequisicoesSimultaneas_SoUmaPassa()
    {
        var equipe = await Equipe.CriarAsync(api);
        var (_, codigos) = await LigarAsync(equipe.Dono);

        var respostas = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => PostarAsync(
            api.NovoHttp(), Codigos, equipe.Dono, new { senha = Equipe.Senha, codigo = codigos[0] })));

        respostas.Select(r => r.Status).Should().BeEquivalentTo([HttpStatusCode.OK, HttpStatusCode.BadRequest]);
        var recusa = respostas.Single(r => r.Status == HttpStatusCode.BadRequest);
        Campo(JsonDocument.Parse(recusa.Corpo).RootElement, "codigo").Should().Be(MensagensDoSegundoFator.CodigoIncorreto);
        var resumo = await EsperarAsync(HttpStatusCode.OK, Conta, equipe.Dono, metodo: HttpMethod.Get);
        resumo.GetProperty("segundoFator").GetProperty("codigosRestantes").GetInt32().Should().Be(10, "só uma geração valeu");
        (await AcoesNaTrilhaAsync(equipe)).Count(a => a == "conta.segundo-fator.codigos").Should().Be(1);
    }

    [Fact] // D7 e F20-51 (o mesmo código do aplicativo em outra ação que fez commit antes da trava não vale de novo)
    public async Task CodigoDoAplicativo_OutraAcaoUsaOMesmoPassoAntesDaTrava_RecusaSemContar()
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        var (chave, _) = await LigarAsync(equipe.Dono);
        var codigo = CodigoDe(chave, 0);
        var outra = new OutraAcaoAntesDaTrava(() => PostarAsync(
            api.NovoHttp(), Email, equipe.Dono, new { email = $"novo-{Guid.NewGuid():N}@exemplo.com", senha = Equipe.Senha, codigo }));
        await using var app = await ApiComAsync(outra);

        var desligar = await PostarAsync(app.GetTestClient(), Desligamento, equipe.Dono, new { senha = Equipe.Senha, codigo });
        var pedido = await outra.ResultadoAsync();

        pedido.Status.Should().Be(HttpStatusCode.Accepted, "corpo: {0}", pedido.Corpo);
        desligar.Status.Should().Be(HttpStatusCode.BadRequest, "corpo: {0}", desligar.Corpo);
        (await UsuarioDoBancoAsync(usuario)).AccessFailedCount.Should().Be(0);
        (await FatorAsync(usuario))!.Ligado.Should().BeTrue("o desligamento que perdeu não gravou nada");
    }

    [Fact] // Trava da conta (convenções §1): a redefinição que faz commit antes da trava vence o desligamento feito com a senha antiga
    public async Task Desligamento_RedefinicaoAntesDaTrava_RecusaComoSenhaIncorretaEOFatorContinua()
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        var (chave, _) = await LigarAsync(equipe.Dono);
        using (var http = api.NovoHttp())
        using (var esqueci = await http.PostAsJsonAsync(new Uri("/api/v1/auth/senha/esqueci", UriKind.Relative), new { email = equipe.EmailDono }))
            esqueci.StatusCode.Should().Be(HttpStatusCode.Accepted);
        var redefinicao = api.Emails.TokenDe(equipe.EmailDono, "redefinicao-senha");
        var outra = new OutraAcaoAntesDaTrava(() => PostarAsync(
            api.NovoHttp(), "/api/v1/auth/senha/redefinir", null, new { token = redefinicao, novaSenha = NovaSenha }));
        await using var app = await ApiComAsync(outra);

        var desligar = await PostarAsync(app.GetTestClient(), Desligamento, equipe.Dono, new { senha = Equipe.Senha, codigo = CodigoDe(chave, 0) });
        var redefinida = await outra.ResultadoAsync();

        redefinida.Status.Should().Be(HttpStatusCode.NoContent, "corpo: {0}", redefinida.Corpo);
        desligar.Status.Should().Be(HttpStatusCode.BadRequest, "corpo: {0}", desligar.Corpo);
        Campo(JsonDocument.Parse(desligar.Corpo).RootElement, "senha").Should().Be(MensagensDoSegundoFator.SenhaIncorreta);
        (await FatorAsync(usuario))!.Ligado.Should().BeTrue("a redefinição não desliga o segundo fator (ADR 0021, item 6)");
    }

    [Fact] // Trava da conta (rodada 1 da revisão do F20e): a redefinição que faz commit antes da trava vence a confirmação
    public async Task Confirmacao_RedefinicaoAntesDaTrava_422NaoLigaENadaGrava()
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        var chave = await AtivarAsync(equipe.Dono);
        var outra = new OutraAcaoAntesDaTrava(await RedefinicaoAsync(equipe, NovaSenha));
        await using var app = await ApiComAsync(outra);

        var confirmacao = await PostarAsync(app.GetTestClient(), Confirmacao, equipe.Dono, new { codigo = CodigoDe(chave, 0) });
        var redefinida = await outra.ResultadoAsync();

        redefinida.Status.Should().Be(HttpStatusCode.NoContent, "corpo: {0}", redefinida.Corpo);
        confirmacao.Status.Should().Be(HttpStatusCode.UnprocessableEntity, "corpo: {0}", confirmacao.Corpo);
        JsonDocument.Parse(confirmacao.Corpo).RootElement.GetProperty("detail").GetString().Should().Be(MensagensDoSegundoFator.SemAtivacao);
        (await FatorAsync(usuario))!.Ligado.Should().BeFalse("a confirmação que perdeu não ligou o fator");
        (await HashesQueValemAsync(usuario)).Should().BeEmpty("nenhum código de recuperação foi gravado");
        (await AcoesNaTrilhaAsync(equipe)).Should().NotContain("conta.segundo-fator.ativacao");
        api.Emails.Para(equipe.EmailDono).Should().NotContain(m => m.Categoria == MensagensDeConta.CategoriaSegundoFatorLigado);
    }

    [Theory] // Trava da conta (rodada 1 da revisão do F20e): a redefinição com a mesma senha também vence (o carimbo mudou)
    [InlineData(Desligamento)]
    [InlineData(Codigos)]
    public async Task DesligarOuGerar_RedefinicaoComAMesmaSenhaAntesDaTrava_400NaSenhaENadaMuda(string rota)
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        var (chave, codigos) = await LigarAsync(equipe.Dono);
        var outra = new OutraAcaoAntesDaTrava(await RedefinicaoAsync(equipe, Equipe.Senha));
        await using var app = await ApiComAsync(outra);

        var acao = await PostarAsync(app.GetTestClient(), rota, equipe.Dono, new { senha = Equipe.Senha, codigo = CodigoDe(chave, 0) });
        var redefinida = await outra.ResultadoAsync();

        redefinida.Status.Should().Be(HttpStatusCode.NoContent, "corpo: {0}", redefinida.Corpo);
        acao.Status.Should().Be(HttpStatusCode.BadRequest, "corpo: {0}", acao.Corpo);
        Campo(JsonDocument.Parse(acao.Corpo).RootElement, "senha").Should().Be(MensagensDoSegundoFator.SenhaIncorreta);
        (await UsuarioDoBancoAsync(usuario)).AccessFailedCount.Should().Be(0, "a corrida não é tentativa errada");
        (await FatorAsync(usuario))!.Ligado.Should().BeTrue();
        (await HashesQueValemAsync(usuario)).Should().BeEquivalentTo(HashesDe(codigos), "os códigos não mudaram");
        (await AcoesNaTrilhaAsync(equipe)).Should().NotContain("conta.segundo-fator.desativacao")
            .And.NotContain("conta.segundo-fator.codigos");
        api.Emails.Para(equipe.EmailDono).Should().NotContain(m => m.Categoria == MensagensDeConta.CategoriaSegundoFatorDesligado);
    }

    [Theory] // Trava da conta (rodada 1 da revisão do F20e): as trocas com código perdem para a redefinição com a mesma senha
    [InlineData(Senha)]
    [InlineData(Email)]
    public async Task TrocaComCodigo_RedefinicaoComAMesmaSenhaAntesDaTrava_400NaSenhaENadaGrava(string rota)
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        var (_, codigos) = await LigarAsync(equipe.Dono);
        var outra = new OutraAcaoAntesDaTrava(await RedefinicaoAsync(equipe, Equipe.Senha));
        await using var app = await ApiComAsync(outra);
        object corpo = rota == Senha
            ? new { senhaAtual = Equipe.Senha, senhaNova = NovaSenha, codigo = codigos[0] }
            : new { email = $"novo-{Guid.NewGuid():N}@exemplo.com", senha = Equipe.Senha, codigo = codigos[0] };

        var troca = await PostarAsync(app.GetTestClient(), rota, equipe.Dono, corpo);
        var redefinida = await outra.ResultadoAsync();

        redefinida.Status.Should().Be(HttpStatusCode.NoContent, "corpo: {0}", redefinida.Corpo);
        troca.Status.Should().Be(HttpStatusCode.BadRequest, "corpo: {0}", troca.Corpo);
        var (campo, mensagem) = rota == Senha
            ? ("senhaAtual", MensagensDaTrocaDeSenha.SenhaAtualIncorreta)
            : ("senha", MensagensDaTrocaDeEmail.SenhaIncorreta);
        Campo(JsonDocument.Parse(troca.Corpo).RootElement, campo).Should().Be(mensagem, "corpo: {0}", troca.Corpo);
        (await UsuarioDoBancoAsync(usuario)).AccessFailedCount.Should().Be(0, "a corrida não é tentativa errada");
        (await AcoesNaTrilhaAsync(equipe)).Should().NotContain("conta.senha.troca").And.NotContain("conta.email.pedido")
            .And.NotContain("conta.segundo-fator.recuperacao");
        api.Emails.Para(equipe.EmailDono).Should().NotContain(m =>
            m.Categoria == MensagensDeConta.CategoriaCodigoRecuperacaoUsado || m.Categoria == MensagensDeConta.CategoriaSenhaTrocada);
        (await StatusLoginAsync(equipe.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.Accepted, "a senha não mudou");
        (await HashesQueValemAsync(usuario)).Should().BeEquivalentTo(HashesDe(codigos), "o código de recuperação não foi gasto");
        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.Set<TrocaEmail>().AsNoTracking().CountAsync(t => t.UsuarioId == usuario && t.TerminadaEm == null))
            .Should().Be(0, "nenhum pedido de troca de e-mail ficou");
    }

    // ---------- D6: a rotação da chave ----------

    [Fact] // D6 (a chave anterior decifra, e o código aceito regrava com a atual)
    public async Task Codigo_SegredoCifradoComAChaveAnterior_ConfereERegravaComAAtual()
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        var (chave, _) = await LigarAsync(equipe.Dono);
        var nova = RandomNumberGenerator.GetBytes(CifraSegundoFator.TamanhoChave);
        await using var app = await api.NovaApiAsync(new Dictionary<string, string?>
        {
            ["Conta:ChaveSegundoFator"] = Convert.ToBase64String(nova),
            ["Conta:ChaveSegundoFatorAnterior"] = ApiFixture.ChaveSegundoFator,
        });

        var codigos = await PostarEmAsync(app, Codigos, equipe.Dono, new { senha = Equipe.Senha, codigo = CodigoDe(chave, 0) });

        codigos.Status.Should().Be(HttpStatusCode.OK);
        var fator = await FatorAsync(usuario);
        var (segredo, comAnterior) = new CifraSegundoFator(nova).Decifrar(fator!.Segredo!, usuario);
        comAnterior.Should().BeFalse("regravado com a chave atual");
        segredo.Should().Equal(Totp.DeBase32(chave));
    }

    [Fact] // D6 (chave perdida: o código do aplicativo não confere, e o de recuperação ainda desliga; nunca 500)
    public async Task Codigo_NenhumaChaveAbreOSegredo_AplicativoNaoConfereERecuperacaoDesliga()
    {
        var equipe = await Equipe.CriarAsync(api);
        var (chave, codigos) = await LigarAsync(equipe.Dono);
        await using var app = await api.NovaApiAsync(new Dictionary<string, string?>
        {
            ["Conta:ChaveSegundoFator"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(CifraSegundoFator.TamanhoChave)),
        });

        var aplicativo = await PostarEmAsync(app, Codigos, equipe.Dono, new { senha = Equipe.Senha, codigo = CodigoDe(chave, 0) });
        var recuperacao = await PostarEmAsync(app, Desligamento, equipe.Dono, new { senha = Equipe.Senha, codigo = codigos[0] });

        aplicativo.Status.Should().Be(HttpStatusCode.BadRequest);
        Campo(aplicativo.Corpo, "codigo").Should().Be(MensagensDoSegundoFator.CodigoIncorreto);
        recuperacao.Status.Should().Be(HttpStatusCode.NoContent);
        (await FatorAsync(await UsuarioAsync(equipe.Dono))).Should().BeNull();
    }

    [Fact] // D6 (rodada 1 da revisão): a chave que não abre o segredo deixa um log de erro só com a conta, para a operação notar
    public async Task Codigo_NenhumaChaveAbreOSegredo_LogDeErroSoComAContaSemSegredoCodigoNemEmail()
    {
        var ligada = await Equipe.CriarAsync(api);
        var (chave, _) = await LigarAsync(ligada.Dono);
        var pendente = await Equipe.CriarAsync(api);
        var chavePendente = await AtivarAsync(pendente.Dono);
        var logs = new LogsCapturados();
        await using var app = await api.NovaApiAsync(
            new Dictionary<string, string?>
            {
                ["Logs:Formato"] = "json",
                ["Conta:ChaveSegundoFator"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(CifraSegundoFator.TamanhoChave)),
            },
            servicos: s => s.AddSingleton<Microsoft.Extensions.Logging.ILoggerProvider>(logs));
        logs.Formatador = app.Services.GetServices<Microsoft.Extensions.Logging.Console.ConsoleFormatter>()
            .OfType<Acordu.Api.Operacao.FormatadorLogJson>().Single();
        var codigo = CodigoDe(chave, 0);
        var codigoPendente = CodigoDe(chavePendente, 0);

        var gerar = await PostarEmAsync(app, Codigos, ligada.Dono, new { senha = Equipe.Senha, codigo });
        var confirmacao = await PostarEmAsync(app, Confirmacao, pendente.Dono, new { codigo = codigoPendente });
        var troca = await PostarEmAsync(app, Senha, ligada.Dono, new { senhaAtual = Equipe.Senha, senhaNova = NovaSenha, codigo });

        troca.Status.Should().Be(HttpStatusCode.BadRequest);
        gerar.Status.Should().Be(HttpStatusCode.BadRequest);
        confirmacao.Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        var erros = logs.Linhas
            .Where(l => l.GetProperty("severity").GetString() == "ERROR" && l.GetProperty("eventId").GetInt32() == 305)
            .Select(l => l.GetRawText()).ToList();
        erros.Should().HaveCount(3, "códigos novos, confirmação pendente e troca de senha");
        var contaLigada = (await UsuarioAsync(ligada.Dono)).ToString();
        var contaPendente = (await UsuarioAsync(pendente.Dono)).ToString();
        erros.Where(l => l.Contains(contaLigada, StringComparison.Ordinal)).Should().HaveCount(2);
        erros.Should().ContainSingle(l => l.Contains(contaPendente, StringComparison.Ordinal));
        foreach (var linha in erros)
        {
            linha.Should().NotContain(chave).And.NotContain(chavePendente).And.NotContain(codigo).And.NotContain(codigoPendente)
                .And.NotContain(ligada.EmailDono).And.NotContain(pendente.EmailDono);
        }
    }

    [Theory] // D6 e design §1.2, "Configuração" (sem a chave, ou com ela inválida, a API não sobe)
    [InlineData(null, null)]
    [InlineData("curta", null)]
    [InlineData("MTIzNDU2Nzg5MDEyMzQ1Njc4OTAx", null)]
    [InlineData("cPuimGTCHyUwujcvviFr049e4XkB5PIXx+vlRCEuSqc=", "nao-e-base64!")]
    public async Task Api_SemChaveDoSegundoFatorOuComChaveInvalida_NaoSobe(string? chave, string? anterior)
    {
        var acao = () => api.NovaApiAsync(new Dictionary<string, string?>
        {
            ["Conta:ChaveSegundoFator"] = chave,
            ["Conta:ChaveSegundoFatorAnterior"] = anterior,
        });

        (await acao.Should().ThrowAsync<InvalidOperationException>()).WithMessage("*Conta__ChaveSegundoFator*");
    }

    // ---------- F20-33: expurgo com a conta ----------

    [Fact] // F20-33
    public async Task Diario_CadastroAbandonadoComSegundoFator_SessoesFatorECodigosSaemComAConta()
    {
        var equipe = await Equipe.CriarAsync(api, confirmar: false);
        var usuario = await UsuarioAsync(equipe.Dono);
        await LigarAsync(equipe.Dono);
        await EsperarAsync(HttpStatusCode.OK, Ativacao, (await Equipe.CriarAsync(api)).Dono, new { senha = Equipe.Senha });

        var inicio = api.Relogio.Agora;
        api.Relogio.Agora = inicio + TimeSpan.FromDays(8);
        try
        {
            using var http = api.NovoHttp();
            using var requisicao = new HttpRequestMessage(HttpMethod.Post, new Uri("/internal/jobs/diario", UriKind.Relative));
            requisicao.Headers.Add(JobsEndpoints.CabecalhoToken, ApiFixture.TokenJobs);
            using var resposta = await http.SendAsync(requisicao);
            resposta.StatusCode.Should().Be(HttpStatusCode.OK, await resposta.Content.ReadAsStringAsync());
        }
        finally
        {
            api.Relogio.Agora = inicio;
        }

        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.Users.AnyAsync(u => u.Id == usuario)).Should().BeFalse("a conta foi apagada");
        (await db.Set<SessaoConta>().AsNoTracking().AnyAsync(s => s.UsuarioId == usuario)).Should().BeFalse();
        (await db.Set<RefreshToken>().AsNoTracking().AnyAsync(r => r.UsuarioId == usuario)).Should().BeFalse();
        (await db.Set<SegundoFator>().AsNoTracking().AnyAsync(f => f.UsuarioId == usuario)).Should().BeFalse();
        (await db.Set<CodigoRecuperacao>().AsNoTracking().AnyAsync(c => c.UsuarioId == usuario)).Should().BeFalse();
    }

    // ---------- F20-35 e F20-39: o contato do portal usa o mesmo segundo fator ----------

    [Fact] // F20-35 (o contato do portal com conta liga e desliga, sem permissão de papel)
    public async Task ContatoDoPortal_LigaEDesliga_ComoAEquipe()
    {
        var equipe = await Equipe.CriarAsync(api);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, await Cenarios.ClienteAsync(equipe));
        var chave = (await EsperarAsync(HttpStatusCode.OK, Ativacao, contato.Token, new { senha = ContatosDoPortal.Senha }))
            .GetProperty("chave").GetString()!;

        await EsperarAsync(HttpStatusCode.OK, Confirmacao, contato.Token, new { codigo = CodigoDe(chave, -1) });
        await EsperarAsync(HttpStatusCode.NoContent, Desligamento, contato.Token, new { senha = ContatosDoPortal.Senha, codigo = CodigoDe(chave, 0) });

        api.Emails.Para(contato.Email).Should().Contain(m => m.Categoria == MensagensDeConta.CategoriaSegundoFatorLigado)
            .And.Contain(m => m.Categoria == MensagensDeConta.CategoriaSegundoFatorDesligado);
    }

    // ---------- testador: o que mais cada "então" pede (isolamento, senha errada, corridas, chave e limite) ----------

    [Fact] // F20-33 (isolamento: o expurgo de uma conta não toca no segundo fator de outra)
    public async Task Diario_CadastroAbandonado_OSegundoFatorDeOutraContaFica()
    {
        var abandonada = await Equipe.CriarAsync(api, confirmar: false);
        var usuarioAbandonada = await UsuarioAsync(abandonada.Dono);
        await LigarAsync(abandonada.Dono);
        var fica = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(fica.Dono);
        var (_, codigos) = await LigarAsync(fica.Dono);

        var inicio = api.Relogio.Agora;
        api.Relogio.Agora = inicio + TimeSpan.FromDays(8);
        try
        {
            using var http = api.NovoHttp();
            using var requisicao = new HttpRequestMessage(HttpMethod.Post, new Uri("/internal/jobs/diario", UriKind.Relative));
            requisicao.Headers.Add(JobsEndpoints.CabecalhoToken, ApiFixture.TokenJobs);
            using var resposta = await http.SendAsync(requisicao);
            resposta.StatusCode.Should().Be(HttpStatusCode.OK, await resposta.Content.ReadAsStringAsync());
        }
        finally
        {
            api.Relogio.Agora = inicio;
        }

        (await FatorAsync(usuarioAbandonada)).Should().BeNull();
        (await FatorAsync(usuario))!.Ligado.Should().BeTrue();
        (await HashesQueValemAsync(usuario)).Should().BeEquivalentTo(HashesDe(codigos));
    }

    [Fact] // F20-53 (isolamento: os códigos novos de uma conta não mexem nos de outra da mesma empresa)
    public async Task Codigos_Novos_OsDaOutraContaDaMesmaEmpresaContinuamValendo()
    {
        var equipe = await Equipe.CriarAsync(api);
        var colega = await equipe.ComPapelAsync(Papel.NomeMembro);
        var (chave, _) = await LigarAsync(equipe.Dono);
        var (_, doColega) = await LigarAsync(colega);

        await EsperarAsync(HttpStatusCode.OK, Codigos, equipe.Dono, new { senha = Equipe.Senha, codigo = CodigoDe(chave, 0) });

        (await HashesQueValemAsync(await UsuarioAsync(colega))).Should().BeEquivalentTo(HashesDe(doColega));
    }

    [Theory] // F20-53 e F20-54 ("confirmando com a senha": a errada recusa, conta e não gasta o código)
    [MemberData(nameof(RotasComSenhaECodigo))]
    public async Task SenhaErradaCodigoCerto_DesligarOuGerar_400NaSenhaNadaMudaEOCodigoNaoEGasto(string rota)
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        var (_, codigos) = await LigarAsync(equipe.Dono);

        var erro = await EsperarAsync(HttpStatusCode.BadRequest, rota, equipe.Dono, new { senha = "senha-errada-qualquer", codigo = codigos[0] });
        var vazia = await EsperarAsync(HttpStatusCode.BadRequest, rota, equipe.Dono, new { senha = "", codigo = codigos[0] });

        Campo(erro, "senha").Should().Be(MensagensDoSegundoFator.SenhaIncorreta);
        Campo(vazia, "senha").Should().Be(MensagensDoSegundoFator.InformeASenha);
        (await UsuarioDoBancoAsync(usuario)).AccessFailedCount.Should().Be(1, "só a senha errada conta");
        (await FatorAsync(usuario))!.Ligado.Should().BeTrue();
        (await HashesQueValemAsync(usuario)).Should().BeEquivalentTo(HashesDe(codigos));
    }

    [Fact] // F20-53 e F20-54 (trilha da empresa da sessão, a conta no alvo, sem dados)
    public async Task GerarEDesligar_Trilha_NaEmpresaDaSessaoComAContaNoAlvoESemDados()
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        var (chave, _) = await LigarAsync(equipe.Dono);

        await EsperarAsync(HttpStatusCode.OK, Codigos, equipe.Dono, new { senha = Equipe.Senha, codigo = CodigoDe(chave, 0) });
        await EsperarAsync(HttpStatusCode.NoContent, Desligamento, equipe.Dono, new { senha = Equipe.Senha, codigo = CodigoDe(chave, 1) });

        await using var db = api.DaEquipe(equipe.TenantId);
        var registros = await db.Set<RegistroAuditoria>().IgnoreQueryFilters()
            .Where(r => r.UsuarioId == usuario && (r.Acao == "conta.segundo-fator.codigos" || r.Acao == "conta.segundo-fator.desativacao"))
            .ToListAsync();
        registros.Select(r => r.Acao).Should().BeEquivalentTo("conta.segundo-fator.codigos", "conta.segundo-fator.desativacao");
        registros.Should().OnlyContain(r => r.TenantId == equipe.TenantId && r.AlvoTipo == "usuario" && r.AlvoId == usuario && r.Dados == null);
    }

    [Fact] // F20-51 (o código que confirmou a ativação não vale de novo na ação seguinte)
    public async Task Desligamento_ComOCodigoQueConfirmouAAtivacao_400NoCodigoEOFatorContinua()
    {
        var equipe = await Equipe.CriarAsync(api);
        var (chave, _) = await LigarAsync(equipe.Dono);

        var erro = await EsperarAsync(HttpStatusCode.BadRequest, Desligamento, equipe.Dono, new { senha = Equipe.Senha, codigo = CodigoDe(chave, -1) });

        Campo(erro, "codigo").Should().Be(MensagensDoSegundoFator.CodigoIncorreto);
        (await FatorAsync(await UsuarioAsync(equipe.Dono)))!.Ligado.Should().BeTrue();
    }

    [Fact] // D7 (duas requisições soltas ao mesmo tempo com o mesmo código do aplicativo: uma passa)
    public async Task CodigoDoAplicativo_DuasRequisicoesSimultaneas_SoUmaPassa()
    {
        var equipe = await Equipe.CriarAsync(api);
        var (chave, _) = await LigarAsync(equipe.Dono);
        var codigo = CodigoDe(chave, 0);

        var respostas = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => PostarAsync(
            api.NovoHttp(), Codigos, equipe.Dono, new { senha = Equipe.Senha, codigo })));

        respostas.Select(r => r.Status).Should().BeEquivalentTo([HttpStatusCode.OK, HttpStatusCode.BadRequest]);
        (await AcoesNaTrilhaAsync(equipe)).Count(a => a == "conta.segundo-fator.codigos").Should().Be(1);
    }

    [Fact] // F20-43 (duas confirmações: a primeira liga, a outra não troca os códigos já mostrados)
    public async Task Confirmacao_OutraConfirmaAntesDaTrava_422EOsCodigosDaPrimeiraValem()
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        var chave = await AtivarAsync(equipe.Dono);
        var codigo = CodigoDe(chave, 0);
        var outra = new OutraAcaoAntesDaTrava(() => PostarAsync(api.NovoHttp(), Confirmacao, equipe.Dono, new { codigo }));
        await using var app = await ApiComAsync(outra);

        var perdeu = await PostarAsync(app.GetTestClient(), Confirmacao, equipe.Dono, new { codigo });
        var ganhou = await outra.ResultadoAsync();

        ganhou.Status.Should().Be(HttpStatusCode.OK, "corpo: {0}", ganhou.Corpo);
        perdeu.Status.Should().Be(HttpStatusCode.UnprocessableEntity, "corpo: {0}", perdeu.Corpo);
        var mostrados = JsonDocument.Parse(ganhou.Corpo).RootElement.GetProperty("codigosRecuperacao")
            .EnumerateArray().Select(c => c.GetString()!).ToList();
        (await HashesQueValemAsync(usuario)).Should().BeEquivalentTo(HashesDe(mostrados));
        (await AcoesNaTrilhaAsync(equipe)).Count(a => a == "conta.segundo-fator.ativacao").Should().Be(1);
        api.Emails.Para(equipe.EmailDono).Count(m => m.Categoria == MensagensDeConta.CategoriaSegundoFatorLigado).Should().Be(1);
    }

    [Fact] // ADR 0021, item 6 (o fator ligado no meio de uma troca de senha sem código não deixa a troca passar)
    public async Task TrocaDeSenha_FatorLigadoAntesDaTrava_400PedindoOCodigoEASenhaNaoMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        var chave = await AtivarAsync(equipe.Dono);
        var outra = new OutraAcaoAntesDaTrava(() => PostarAsync(
            api.NovoHttp(), Confirmacao, equipe.Dono, new { codigo = CodigoDe(chave, -1) }));
        await using var app = await ApiComAsync(outra);

        var troca = await PostarAsync(app.GetTestClient(), Senha, equipe.Dono, new { senhaAtual = Equipe.Senha, senhaNova = NovaSenha });
        var ligou = await outra.ResultadoAsync();

        ligou.Status.Should().Be(HttpStatusCode.OK, "corpo: {0}", ligou.Corpo);
        troca.Status.Should().Be(HttpStatusCode.BadRequest, "corpo: {0}", troca.Corpo);
        Campo(JsonDocument.Parse(troca.Corpo).RootElement, "codigo").Should().Be(MensagensDoSegundoFator.InformeOCodigo);
        (await UsuarioDoBancoAsync(usuario)).AccessFailedCount.Should().Be(0);
        (await StatusLoginAsync(equipe.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.Accepted, "a senha não mudou, e o fator ligou");
    }

    [Fact] // ADR 0021, itens 3 e 6 (o código de recuperação também vale na troca de e-mail, com aviso e trilha)
    public async Task TrocaDeEmail_CodigoDeRecuperacao_UsadoUmaVezComAvisoDosQueRestamETrilha()
    {
        var equipe = await Equipe.CriarAsync(api);
        var (_, codigos) = await LigarAsync(equipe.Dono);

        await EsperarAsync(
            HttpStatusCode.Accepted, Email, equipe.Dono,
            new { email = $"novo-{Guid.NewGuid():N}@exemplo.com", senha = Equipe.Senha, codigo = codigos[0] });

        api.Emails.Para(equipe.EmailDono).Should()
            .ContainSingle(m => m.Categoria == MensagensDeConta.CategoriaCodigoRecuperacaoUsado)
            .Which.Texto.Should().Contain("Restam 9 códigos").And.Contain($"fale com o Acordu: {ApiFixture.ContatoFornecedor}");
        (await AcoesNaTrilhaAsync(equipe)).Should().ContainSingle(a => a == "conta.segundo-fator.recuperacao");
        (await HashesQueValemAsync(await UsuarioAsync(equipe.Dono))).Should().BeEquivalentTo(HashesDe(codigos.Skip(1)));
    }

    [Fact] // ADR 0017 (o aviso do código de recuperação usado também traz o fornecedor da configuração)
    public async Task AvisoDeCodigoUsado_FornecedorConfigurado_UsaONomeDaConfiguracao()
    {
        await using var app = await api.NovaApiAsync(new Dictionary<string, string?>
        {
            ["Fornecedor:Nome"] = "Grupo Exemplo",
            ["Fornecedor:Artigo"] = "nenhum",
        });
        var equipe = await Equipe.CriarAsync(api);
        var (_, codigos) = await LigarAsync(equipe.Dono);

        var troca = await PostarEmAsync(app, Senha, equipe.Dono, new { senhaAtual = Equipe.Senha, senhaNova = NovaSenha, codigo = codigos[0] });

        troca.Status.Should().Be(HttpStatusCode.NoContent);
        api.Emails.Para(equipe.EmailDono).Should()
            .ContainSingle(m => m.Categoria == MensagensDeConta.CategoriaCodigoRecuperacaoUsado)
            .Which.Texto.Should().Contain($"fale com Grupo Exemplo: {ApiFixture.ContatoFornecedor}");
    }

    [Fact] // D6 (chave que não abre o segredo: trocas, consulta e confirmação pendente respondem sem 500)
    public async Task ChaveTrocada_TrocasConsultaEConfirmacaoPendente_NuncaErro500()
    {
        var ligada = await Equipe.CriarAsync(api);
        var (chave, _) = await LigarAsync(ligada.Dono);
        var pendente = await Equipe.CriarAsync(api);
        var chavePendente = await AtivarAsync(pendente.Dono);
        await using var app = await api.NovaApiAsync(new Dictionary<string, string?>
        {
            ["Conta:ChaveSegundoFator"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(CifraSegundoFator.TamanhoChave)),
        });

        var senha = await PostarEmAsync(app, Senha, ligada.Dono, new { senhaAtual = Equipe.Senha, senhaNova = NovaSenha, codigo = CodigoDe(chave, 0) });
        var email = await PostarEmAsync(
            app, Email, ligada.Dono, new { email = $"novo-{Guid.NewGuid():N}@exemplo.com", senha = Equipe.Senha, codigo = CodigoDe(chave, 0) });
        var confirmacao = await PostarEmAsync(app, Confirmacao, pendente.Dono, new { codigo = CodigoDe(chavePendente, 0) });
        using var http = app.GetTestClient();
        using var consulta = new HttpRequestMessage(HttpMethod.Get, new Uri(Conta, UriKind.Relative));
        consulta.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ligada.Dono);
        using var resumo = await http.SendAsync(consulta);

        senha.Status.Should().Be(HttpStatusCode.BadRequest);
        email.Status.Should().Be(HttpStatusCode.BadRequest);
        confirmacao.Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        confirmacao.Corpo.GetProperty("detail").GetString().Should().Be(MensagensDoSegundoFator.SemAtivacao);
        resumo.StatusCode.Should().Be(HttpStatusCode.OK);
        (await FatorAsync(await UsuarioAsync(pendente.Dono)))!.Ligado.Should().BeFalse();
    }

    [Fact] // D15 (as quatro rotas do segundo fator entram no limite das ações da conta: 429 sem conferir nem gravar)
    public async Task RotasDoSegundoFator_PassamDoLimiteDaConta_429SemConferirNemGravar()
    {
        await using var app = await api.NovaApiAsync(new Dictionary<string, string?> { ["RateLimit:Conta:PorMinuto"] = "1" });
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        (await PostarEmAsync(app, Ativacao, equipe.Dono, new { senha = "senha-errada-qualquer" }))
            .Status.Should().Be(HttpStatusCode.BadRequest);

        foreach (var rota in new[] { Ativacao, Confirmacao, Desligamento, Codigos })
        {
            var (status, _) = await PostarAsync(app.GetTestClient(), rota, equipe.Dono, new { senha = Equipe.Senha, codigo = "123456" });
            status.Should().Be(HttpStatusCode.TooManyRequests, "rota {0}", rota);
        }

        (await FatorAsync(usuario)).Should().BeNull();
        (await UsuarioDoBancoAsync(usuario)).AccessFailedCount.Should().Be(1);
    }

    // ---------- apoio ----------

    [Fact] // D6 (rodada 1): com a chave que abre (a atual, ou a anterior na rotação) o log 305 não aparece, certo ou errado o código
    public async Task Codigo_AChaveAbreOSegredo_SemLogDeChave()
    {
        var ligada = await Equipe.CriarAsync(api);
        var (chave, codigos) = await LigarAsync(ligada.Dono);
        var pendente = await Equipe.CriarAsync(api);
        var chavePendente = await AtivarAsync(pendente.Dono);
        var logs = new LogsCapturados();
        await using var app = await api.NovaApiAsync(
            new Dictionary<string, string?>
            {
                ["Logs:Formato"] = "json",
                ["Conta:ChaveSegundoFator"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(CifraSegundoFator.TamanhoChave)),
                ["Conta:ChaveSegundoFatorAnterior"] = ApiFixture.ChaveSegundoFator,
            },
            servicos: s => s.AddSingleton<Microsoft.Extensions.Logging.ILoggerProvider>(logs));
        logs.Formatador = app.Services.GetServices<Microsoft.Extensions.Logging.Console.ConsoleFormatter>()
            .OfType<Acordu.Api.Operacao.FormatadorLogJson>().Single();

        var errado = await PostarEmAsync(app, Codigos, ligada.Dono, new { senha = Equipe.Senha, codigo = OutroCodigo(chave) });
        var certo = await PostarEmAsync(app, Codigos, ligada.Dono, new { senha = Equipe.Senha, codigo = CodigoDe(chave, 0) });
        var recuperacaoInexistente = await PostarEmAsync(app, Desligamento, ligada.Dono, new { senha = Equipe.Senha, codigo = codigos[0] });
        var confirmacao = await PostarEmAsync(app, Confirmacao, pendente.Dono, new { codigo = CodigoDe(chavePendente, 0) });
        app.Services.GetRequiredService<Microsoft.Extensions.Logging.ILoggerFactory>().CreateLogger("teste")
            .Log(Microsoft.Extensions.Logging.LogLevel.Warning, default, "captura ligada", null, (texto, _) => texto);

        errado.Status.Should().Be(HttpStatusCode.BadRequest);
        certo.Status.Should().Be(HttpStatusCode.OK);
        recuperacaoInexistente.Status.Should().Be(HttpStatusCode.BadRequest, "os códigos anteriores saíram");
        confirmacao.Status.Should().Be(HttpStatusCode.OK);
        var linhas = logs.Linhas.Select(l => l.GetRawText()).ToList();
        linhas.Should().Contain(l => l.Contains("captura ligada", StringComparison.Ordinal), "sem captura o teste não provaria nada");
        linhas.Should().NotContain(l => l.Contains("nenhuma chave da configuração", StringComparison.Ordinal));
    }

    [Fact] // Trava da conta (rodada 1): na ativação, a redefinição com a mesma senha também vence, e nada fica pendente
    public async Task Ativacao_RedefinicaoComAMesmaSenhaAntesDaTrava_400NaSenhaENadaGrava()
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        var outra = new OutraAcaoAntesDaTrava(await RedefinicaoAsync(equipe, Equipe.Senha));
        await using var app = await ApiComAsync(outra);

        var ativacao = await PostarAsync(app.GetTestClient(), Ativacao, equipe.Dono, new { senha = Equipe.Senha });
        var redefinida = await outra.ResultadoAsync();

        redefinida.Status.Should().Be(HttpStatusCode.NoContent, "corpo: {0}", redefinida.Corpo);
        ativacao.Status.Should().Be(HttpStatusCode.BadRequest, "corpo: {0}", ativacao.Corpo);
        Campo(JsonDocument.Parse(ativacao.Corpo).RootElement, "senha").Should().Be(MensagensDoSegundoFator.SenhaIncorreta);
        (await FatorAsync(usuario)).Should().BeNull("nenhuma chave ficou pendente");
        (await UsuarioDoBancoAsync(usuario)).AccessFailedCount.Should().Be(0);
    }

    [Fact] // Trava da conta (rodada 1): a troca de senha comum, em Minha conta, também encerra a ativação pedida antes
    public async Task Confirmacao_TrocaDeSenhaAntesDaTrava_422NaoLigaENadaGrava()
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        var chave = await AtivarAsync(equipe.Dono);
        var outra = new OutraAcaoAntesDaTrava(() => PostarAsync(
            api.NovoHttp(), Senha, equipe.Dono, new { senhaAtual = Equipe.Senha, senhaNova = NovaSenha }));
        await using var app = await ApiComAsync(outra);

        var confirmacao = await PostarAsync(app.GetTestClient(), Confirmacao, equipe.Dono, new { codigo = CodigoDe(chave, 0) });
        var trocada = await outra.ResultadoAsync();

        trocada.Status.Should().Be(HttpStatusCode.NoContent, "corpo: {0}", trocada.Corpo);
        confirmacao.Status.Should().Be(HttpStatusCode.UnprocessableEntity, "corpo: {0}", confirmacao.Corpo);
        JsonDocument.Parse(confirmacao.Corpo).RootElement.GetProperty("detail").GetString().Should().Be(MensagensDoSegundoFator.SemAtivacao);
        (await FatorAsync(usuario))!.Ligado.Should().BeFalse();
        (await HashesQueValemAsync(usuario)).Should().BeEmpty();
        (await AcoesNaTrilhaAsync(equipe)).Should().NotContain("conta.segundo-fator.ativacao");
        api.Emails.Para(equipe.EmailDono).Should().NotContain(m => m.Categoria == MensagensDeConta.CategoriaSegundoFatorLigado);
    }

    [Theory] // Trava da conta: a troca de senha comum (sem a redefinição) entre a conferência e a trava vence as ações com a senha antiga
    [InlineData(Desligamento)]
    [InlineData(Codigos)]
    [InlineData(Email)]
    public async Task AcaoComCodigo_TrocaDeSenhaAntesDaTrava_400NaSenhaENadaMuda(string rota)
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        var (_, codigos) = await LigarAsync(equipe.Dono);
        var outra = new OutraAcaoAntesDaTrava(() => PostarAsync(
            api.NovoHttp(), Senha, equipe.Dono, new { senhaAtual = Equipe.Senha, senhaNova = NovaSenha, codigo = codigos[0] }));
        await using var app = await ApiComAsync(outra);
        object corpo = rota == Email
            ? new { email = $"novo-{Guid.NewGuid():N}@exemplo.com", senha = Equipe.Senha, codigo = codigos[1] }
            : new { senha = Equipe.Senha, codigo = codigos[1] };

        var acao = await PostarAsync(app.GetTestClient(), rota, equipe.Dono, corpo);
        var trocada = await outra.ResultadoAsync();

        trocada.Status.Should().Be(HttpStatusCode.NoContent, "corpo: {0}", trocada.Corpo);
        acao.Status.Should().Be(HttpStatusCode.BadRequest, "corpo: {0}", acao.Corpo);
        Campo(JsonDocument.Parse(acao.Corpo).RootElement, "senha").Should().Be(MensagensDoSegundoFator.SenhaIncorreta);
        (await FatorAsync(usuario))!.Ligado.Should().BeTrue();
        (await HashesQueValemAsync(usuario)).Should().BeEquivalentTo(HashesDe(codigos.Skip(1)), "só a troca de senha gastou o dela");
        (await UsuarioDoBancoAsync(usuario)).AccessFailedCount.Should().Be(0);
        (await AcoesNaTrilhaAsync(equipe)).Should().NotContain("conta.segundo-fator.desativacao")
            .And.NotContain("conta.segundo-fator.codigos").And.NotContain("conta.email.pedido");
        api.Emails.Para(equipe.EmailDono).Should().NotContain(m => m.Categoria == MensagensDeConta.CategoriaSegundoFatorDesligado);
    }

    [Theory] // Rodada 1 (premissa 11): o desligamento no meio muda o carimbo, mas não recusa a troca que veio com código
    [InlineData(Senha)]
    [InlineData(Email)]
    public async Task TrocaComCodigo_FatorDesligadoAntesDaTrava_ATrocaPassaSemGastarOCodigo(string rota)
    {
        var equipe = await Equipe.CriarAsync(api);
        var (_, codigos) = await LigarAsync(equipe.Dono);
        var outra = new OutraAcaoAntesDaTrava(() => PostarAsync(
            api.NovoHttp(), Desligamento, equipe.Dono, new { senha = Equipe.Senha, codigo = codigos[0] }));
        await using var app = await ApiComAsync(outra);
        object corpo = rota == Senha
            ? new { senhaAtual = Equipe.Senha, senhaNova = NovaSenha, codigo = codigos[1] }
            : new { email = $"novo-{Guid.NewGuid():N}@exemplo.com", senha = Equipe.Senha, codigo = codigos[1] };

        var troca = await PostarAsync(app.GetTestClient(), rota, equipe.Dono, corpo);
        var desligado = await outra.ResultadoAsync();

        desligado.Status.Should().Be(HttpStatusCode.NoContent, "corpo: {0}", desligado.Corpo);
        troca.Status.Should().Be(rota == Senha ? HttpStatusCode.NoContent : HttpStatusCode.Accepted, "corpo: {0}", troca.Corpo);
        (await AcoesNaTrilhaAsync(equipe)).Should().NotContain("conta.segundo-fator.recuperacao");
        api.Emails.Para(equipe.EmailDono).Should().NotContain(m => m.Categoria == MensagensDeConta.CategoriaCodigoRecuperacaoUsado);
    }

    private static List<string> HashesDe(IEnumerable<string> codigos) =>
        codigos.Select(c => Sha256(c.Replace("-", string.Empty, StringComparison.Ordinal))).ToList();

    private async Task<List<string>> HashesQueValemAsync(Guid usuario)
    {
        await using var db = api.DaEquipe(Guid.NewGuid());
        return await db.Set<CodigoRecuperacao>().AsNoTracking().Where(c => c.UsuarioId == usuario && c.UsadoEm == null)
            .Select(c => c.Hash).ToListAsync();
    }

    [GeneratedRegex("^[0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{4}$")]
    private static partial Regex FormatoDoCodigo();

    /// <summary>O código do aplicativo no passo atual do relógio dos testes mais <paramref name="deslocamento"/>.</summary>
    private string CodigoDe(string chave, int deslocamento) =>
        Totp.Codigo(Totp.DeBase32(chave), Totp.Passo(api.Relogio.Agora) + deslocamento);

    /// <summary>Um código de 6 dígitos que não confere em nenhum passo aceito agora.</summary>
    private string OutroCodigo(string chave)
    {
        var validos = Enumerable.Range(-2, 5).Select(d => CodigoDe(chave, d)).ToHashSet();
        return Enumerable.Range(0, 1_000_000).Select(n => n.ToString("D6", System.Globalization.CultureInfo.InvariantCulture))
            .First(c => !validos.Contains(c));
    }

    private async Task<string> AtivarAsync(string token, string senha = Equipe.Senha) =>
        (await EsperarAsync(HttpStatusCode.OK, Ativacao, token, new { senha })).GetProperty("chave").GetString()!;

    /// <summary>Liga com o código do passo anterior ao atual; devolve a chave e os códigos de recuperação.</summary>
    private async Task<(string Chave, List<string> Codigos)> LigarAsync(string token, string senha = Equipe.Senha)
    {
        var chave = await AtivarAsync(token, senha);
        var resposta = await EsperarAsync(HttpStatusCode.OK, Confirmacao, token, new { codigo = CodigoDe(chave, -1) });
        return (chave, resposta.GetProperty("codigosRecuperacao").EnumerateArray().Select(c => c.GetString()!).ToList());
    }

    private async Task<JsonElement> EsperarAsync(
        HttpStatusCode status, string rota, string token, object? corpo = null, HttpMethod? metodo = null)
    {
        using var http = api.NovoHttp();
        using var requisicao = new HttpRequestMessage(metodo ?? HttpMethod.Post, new Uri(rota, UriKind.Relative))
        {
            Content = corpo is null ? null : JsonContent.Create(corpo),
        };
        requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var resposta = await http.SendAsync(requisicao);
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(status, "corpo: {0}", texto);
        return texto.Length == 0 ? default : JsonDocument.Parse(texto).RootElement.Clone();
    }

    private static async Task<(HttpStatusCode Status, JsonElement Corpo)> PostarEmAsync(
        WebApplication app, string rota, string token, object corpo)
    {
        var (status, texto) = await PostarAsync(app.GetTestClient(), rota, token, corpo);
        return (status, texto.Length == 0 ? default : JsonDocument.Parse(texto).RootElement.Clone());
    }

    private static async Task<(HttpStatusCode Status, string Corpo)> PostarAsync(HttpClient http, string rota, string? token, object? corpo)
    {
        using (http)
        {
            using var requisicao = new HttpRequestMessage(HttpMethod.Post, new Uri(rota, UriKind.Relative))
            {
                Content = corpo is null ? null : JsonContent.Create(corpo),
            };
            if (token is not null)
                requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var resposta = await http.SendAsync(requisicao);
            return (resposta.StatusCode, await resposta.Content.ReadAsStringAsync());
        }
    }

    private static string? Campo(JsonElement problema, string campo) =>
        problema.TryGetProperty("errors", out var erros) && erros.TryGetProperty(campo, out var lista)
            ? lista.EnumerateArray().First().GetString()
            : null;

    private async Task<HttpStatusCode> StatusLoginAsync(string email, string senha)
    {
        using var http = api.NovoHttp();
        using var login = await http.PostAsJsonAsync(new Uri("/api/v1/auth/login", UriKind.Relative), new { email, senha });
        return login.StatusCode;
    }

    private async Task<Guid> UsuarioAsync(string token)
    {
        using var http = api.NovoHttp();
        using var eu = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/v1/auth/eu", UriKind.Relative));
        eu.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var resposta = await http.SendAsync(eu);
        return (await resposta.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("usuarioId").GetGuid();
    }

    private async Task<Usuario> UsuarioDoBancoAsync(Guid id)
    {
        await using var db = api.DaEquipe(Guid.NewGuid());
        return await db.Set<Usuario>().AsNoTracking().SingleAsync(u => u.Id == id);
    }

    private async Task<SegundoFator?> FatorAsync(Guid usuario)
    {
        await using var db = api.DaEquipe(Guid.NewGuid());
        return await db.Set<SegundoFator>().AsNoTracking().SingleOrDefaultAsync(f => f.UsuarioId == usuario);
    }

    private async Task<List<string>> AcoesNaTrilhaAsync(Equipe equipe)
    {
        await using var db = api.DaEquipe(equipe.TenantId);
        return await db.Set<RegistroAuditoria>().AsNoTracking().Select(r => r.Acao).ToListAsync();
    }

    private static bool Contem(byte[] onde, byte[] trecho) =>
        Enumerable.Range(0, onde.Length - trecho.Length + 1).Any(i => onde.AsSpan(i, trecho.Length).SequenceEqual(trecho));

    private static string Sha256(string texto) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(texto)));

    /// <summary>Pede o link de redefinição agora e devolve a ação que o usa (a outra ação do interceptor).</summary>
    private async Task<Func<Task<(HttpStatusCode, string)>>> RedefinicaoAsync(Equipe equipe, string novaSenha)
    {
        using (var http = api.NovoHttp())
        using (var esqueci = await http.PostAsJsonAsync(new Uri("/api/v1/auth/senha/esqueci", UriKind.Relative), new { email = equipe.EmailDono }))
            esqueci.StatusCode.Should().Be(HttpStatusCode.Accepted);
        var token = api.Emails.TokenDe(equipe.EmailDono, "redefinicao-senha");
        return () => PostarAsync(api.NovoHttp(), "/api/v1/auth/senha/redefinir", null, new { token, novaSenha });
    }

    private async Task<WebApplication> ApiComAsync(DbCommandInterceptor outra) =>
        await api.NovaApiAsync(
            new Dictionary<string, string?>(),
            servicos: s => s.ConfigureDbContext<AcorduDbContext>((_, opcoes) => opcoes.AddInterceptors(outra)));

    /// <summary>
    /// No primeiro <c>SELECT … FOR UPDATE</c> dentro de uma transação (a trava da conta, antes de ela valer), faz a outra ação
    /// inteira: ela termina e faz commit entre o que a ação em teste conferiu antes da transação e a trava (como em
    /// <c>TravaDaContaTests</c>).
    /// </summary>
    private sealed class OutraAcaoAntesDaTrava(Func<Task<(HttpStatusCode, string)>> acao) : DbCommandInterceptor
    {
        private Task<(HttpStatusCode, string)>? _outra;

        public Task<(HttpStatusCode Status, string Corpo)> ResultadoAsync() =>
            _outra ?? throw new InvalidOperationException("A ação em teste não chegou à trava da conta.");

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (_outra is null && command.Transaction is not null && command.CommandText.Contains("FOR UPDATE", StringComparison.Ordinal))
            {
                _outra = Task.Run(acao);
                await _outra.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            }

            return result;
        }
    }
}
