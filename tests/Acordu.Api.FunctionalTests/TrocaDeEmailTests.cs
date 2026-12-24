using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Api.Jobs;
using Acordu.Api.Seguranca;
using Acordu.Application.Abstractions;
using Acordu.Application.Auditoria;
using Acordu.Application.Autenticacao;
using Acordu.Application.Cadastro;
using Acordu.Application.Empresas;
using Acordu.Domain.Entities;
using Acordu.Infrastructure.Persistence.Auditoria;
using Acordu.Infrastructure.Seguranca;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F20, F20-10 a F20-24 e F20-72 (F20d; design D11 e §1.2, "Ordem das conferências", "E-mails da conta" e
/// "Trilha"): a troca do e-mail da conta em Minha conta, com a confirmação pelo endereço novo, o aviso e o "não fui eu" ao
/// atual, o cancelamento e os links públicos.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class TrocaDeEmailTests(ApiFixture api)
{
    private const string Conta = "/api/v1/auth/conta";
    private const string Pedido = "/api/v1/auth/conta/email";
    private const string Cancelamento = "/api/v1/auth/conta/email/cancelamento";
    private const string Confirmacao = "/api/v1/auth/conta/email/confirmacao";
    private const string NaoFuiEu = "/api/v1/auth/conta/email/nao-fui-eu";
    private const string Erros = "https://acordu.app.br/erros/";

    // ---------- F20-10: o pedido não muda nada ainda ----------

    [Fact] // F20-10
    public async Task Pedido_EmailNovoESenhaCerta_NadaMudaLinkDe48hAoNovoEPendenteNoResumo()
    {
        var equipe = await Equipe.CriarAsync(api);
        var novo = NovoEmail();
        var agora = api.Relogio.Agora;

        await PedirAsync(equipe.Dono, novo, Equipe.Senha);

        (await StatusLoginAsync(equipe.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.OK, "continua entrando com o atual");
        (await StatusLoginAsync(novo, Equipe.Senha)).Should().Be(HttpStatusCode.Unauthorized, "o novo ainda não entra");
        var link = api.Emails.Para(novo).Should()
            .ContainSingle(m => m.Categoria == MensagensDeConta.CategoriaTrocaEmailConfirmacao).Subject;
        link.Texto.Should().Contain("válido por 48 horas")
            .And.Contain(Enderecos.ConfirmacaoTrocaEmail(api.Emails.TokenDe(novo, MensagensDeConta.CategoriaTrocaEmailConfirmacao)).ToString())
            .And.NotContain(Equipe.Senha);
        var resumo = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Conta);
        resumo.GetProperty("email").GetString().Should().Be(equipe.EmailDono);
        var troca = resumo.GetProperty("trocaEmail");
        troca.GetProperty("email").GetString().Should().Be(novo);
        troca.GetProperty("expiraEm").GetDateTimeOffset().Should().Be(agora + TimeSpan.FromHours(48));
    }

    [Fact] // F20-10 (o resumo sem pedido pendente)
    public async Task Consulta_SemPedido_TrocaEmailNula()
    {
        var equipe = await Equipe.CriarAsync(api);

        var resumo = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Conta);

        resumo.GetProperty("trocaEmail").ValueKind.Should().Be(JsonValueKind.Null);
    }

    // ---------- F20-11: aviso ao e-mail atual ----------

    [Fact] // F20-11
    public async Task Pedido_EmailAtualConfirmado_AvisoAoAtualComONovoONaoFuiEuEOCanalDoFornecedor()
    {
        var equipe = await Equipe.CriarAsync(api);
        var novo = NovoEmail();

        await PedirAsync(equipe.Dono, novo, Equipe.Senha);

        var aviso = api.Emails.Para(equipe.EmailDono).Should()
            .ContainSingle(m => m.Categoria == MensagensDeConta.CategoriaTrocaEmailPedido).Subject;
        var fornecedor = api.App.Services.GetRequiredService<OpcoesFornecedor>();
        aviso.Texto.Should().Contain(novo)
            .And.Contain(Enderecos.NaoFuiEuTrocaEmail(api.Emails.TokenDe(equipe.EmailDono, MensagensDeConta.CategoriaTrocaEmailPedido)).ToString())
            .And.Contain(fornecedor.FaleComOFornecedor)
            .And.Contain(ApiFixture.ContatoFornecedor)
            .And.NotContain(Equipe.Senha);
    }

    // ---------- F20-12 e F20-13: a confirmação ----------

    [Fact] // F20-12
    public async Task Confirmacao_LinkDentroDoPrazo_OEmailDaContaPassaASerONovoConfirmadoEOAntigoNaoEntra()
    {
        var equipe = await Equipe.CriarAsync(api);
        var novo = NovoEmail();
        await PedirAsync(equipe.Dono, novo, Equipe.Senha);
        api.Relogio.Agora += TimeSpan.FromHours(47);

        try
        {
            await ConfirmarAsync(LinkDeConfirmacao(novo));
        }
        finally
        {
            api.Relogio.Agora -= TimeSpan.FromHours(47);
        }

        (await StatusLoginAsync(novo, Equipe.Senha)).Should().Be(HttpStatusCode.OK, "a próxima entrada é com o novo");
        (await StatusLoginAsync(equipe.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.Unauthorized, "o antigo deixa de entrar");
        var resumo = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Conta);
        resumo.GetProperty("email").GetString().Should().Be(novo);
        resumo.GetProperty("emailConfirmado").GetBoolean().Should().BeTrue();
        resumo.GetProperty("trocaEmail").ValueKind.Should().Be(JsonValueKind.Null);
        (await UsuarioDoBancoAsync(novo)).UserName.Should().Be(novo);
    }

    [Fact] // F20-13
    public async Task Confirmacao_TrocaConfirmada_AvisoAoAntigoComOCanalEAsSessoesContinuam()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outroNavegador = await EntrarAsync(equipe.EmailDono, Equipe.Senha);
        var novo = NovoEmail();
        await PedirAsync(equipe.Dono, novo, Equipe.Senha);

        await ConfirmarAsync(LinkDeConfirmacao(novo));

        var aviso = api.Emails.Para(equipe.EmailDono).Should()
            .ContainSingle(m => m.Categoria == MensagensDeConta.CategoriaTrocaEmailConfirmada).Subject;
        aviso.Texto.Should().Contain(novo).And.Contain("As sessões abertas continuam")
            .And.Contain(api.App.Services.GetRequiredService<OpcoesFornecedor>().FaleComOFornecedor);
        (await StatusAsync(HttpMethod.Get, "/api/v1/auth/eu", equipe.Dono)).Should().Be(HttpStatusCode.OK);
        (await StatusAsync(HttpMethod.Get, "/api/v1/auth/eu", outroNavegador.Token)).Should().Be(HttpStatusCode.OK);
        (await StatusRenovacaoAsync(outroNavegador.Refresh)).Should().Be(HttpStatusCode.OK, "as sessões continuam (pergunta 4)");
        (await ListarSessoesAsync(equipe.Dono)).Should().HaveCount(2);
    }

    [Fact] // F20-12 (premissa do F20d: os links de "Esqueci a senha", que foram ao e-mail antigo, deixam de valer)
    public async Task Confirmacao_LinkDeRedefinicaoPedidoAntes_DeixaDeValer()
    {
        var equipe = await Equipe.CriarAsync(api);
        using (var esqueci = await EnviarAsync(HttpMethod.Post, "/api/v1/auth/senha/esqueci", null, new { email = equipe.EmailDono }))
            esqueci.StatusCode.Should().Be(HttpStatusCode.Accepted);
        var redefinicao = api.Emails.TokenDe(equipe.EmailDono, "redefinicao-senha");
        var novo = NovoEmail();
        await PedirAsync(equipe.Dono, novo, Equipe.Senha);

        await ConfirmarAsync(LinkDeConfirmacao(novo));

        using var resposta = await EnviarAsync(
            HttpMethod.Post, "/api/v1/auth/senha/redefinir", null, new { token = redefinicao, novaSenha = "uma-senha-nova-comprida" });
        resposta.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await StatusLoginAsync(novo, Equipe.Senha)).Should().Be(HttpStatusCode.OK, "a senha não mudou");
    }

    // ---------- F20-14: cancelar ou "não fui eu" ----------

    [Fact] // F20-14 (em Minha conta)
    public async Task Cancelamento_EmMinhaConta_OLinkDoNovoDeixaDeValerEOEmailContinua()
    {
        var equipe = await Equipe.CriarAsync(api);
        var novo = NovoEmail();
        await PedirAsync(equipe.Dono, novo, Equipe.Senha);

        (await StatusAsync(HttpMethod.Post, Cancelamento, equipe.Dono)).Should().Be(HttpStatusCode.NoContent);

        (await StatusConfirmacaoAsync(LinkDeConfirmacao(novo))).Should().Be(HttpStatusCode.Unauthorized);
        var resumo = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Conta);
        resumo.GetProperty("email").GetString().Should().Be(equipe.EmailDono);
        resumo.GetProperty("trocaEmail").ValueKind.Should().Be(JsonValueKind.Null);
        (await StatusLoginAsync(equipe.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.OK);
        var usuario = await UsuarioAsync(equipe.Dono);
        await using var db = api.DaEquipe(equipe.TenantId);
        var registro = (await db.Set<RegistroAuditoria>().IgnoreQueryFilters()
            .Where(r => r.Acao == AcoesAuditoria.ContaEmailCancelamento && r.UsuarioId == usuario)
            .ToListAsync()).Should().ContainSingle().Subject;
        registro.TenantId.Should().Be(equipe.TenantId);
        registro.Dados.Should().BeNull("nunca os endereços");
    }

    [Fact] // F20-14 ("não fui eu" do e-mail antigo)
    public async Task NaoFuiEu_LinkDoAviso_CancelaOPedidoEOLinkDoNovoDeixaDeValer()
    {
        var equipe = await Equipe.CriarAsync(api);
        var novo = NovoEmail();
        await PedirAsync(equipe.Dono, novo, Equipe.Senha);
        var naoFuiEu = api.Emails.TokenDe(equipe.EmailDono, MensagensDeConta.CategoriaTrocaEmailPedido);

        using (var resposta = await EnviarAsync(HttpMethod.Post, NaoFuiEu, null, new { token = naoFuiEu }))
            resposta.StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await StatusConfirmacaoAsync(LinkDeConfirmacao(novo))).Should().Be(HttpStatusCode.Unauthorized);
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Conta)).GetProperty("trocaEmail").ValueKind
            .Should().Be(JsonValueKind.Null);
        (await StatusLoginAsync(equipe.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.OK, "o e-mail continua o atual");
        using var deNovo = await EnviarAsync(HttpMethod.Post, NaoFuiEu, null, new { token = naoFuiEu });
        deNovo.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "o pedido já acabou");
        var usuario = await UsuarioAsync(equipe.Dono);
        await using var db = api.DaEquipe(equipe.TenantId);
        var registro = (await db.Set<RegistroAuditoria>().IgnoreQueryFilters()
            .Where(r => r.Acao == AcoesAuditoria.ContaEmailCancelamento && r.UsuarioId == usuario)
            .ToListAsync()).Should().ContainSingle().Subject;
        registro.TenantId.Should().Be(equipe.TenantId, "o último tenant usado pela conta");
        registro.Dados.Should().Contain("nao-fui-eu").And.NotContain(novo).And.NotContain(equipe.EmailDono);
    }

    [Fact] // F20-14 (sem pedido pendente, nada a cancelar)
    public async Task Cancelamento_SemTrocaPendente_404()
    {
        var equipe = await Equipe.CriarAsync(api);

        using var resposta = await EnviarAsync(HttpMethod.Post, Cancelamento, equipe.Dono);

        resposta.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await resposta.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString()
            .Should().Be(MensagensDaTrocaDeEmail.SemTrocaPendente);
    }

    [Fact] // F20-14 (isolamento: cancelar só mexe na troca da própria conta)
    public async Task Cancelamento_OutraContaDaMesmaEmpresa_ATrocaDelaContinuaPendente()
    {
        var equipe = await Equipe.CriarAsync(api);
        var colega = await equipe.ComPapelAsync(Papel.NomeMembro);
        var novo = NovoEmail();
        await PedirAsync(equipe.Dono, novo, Equipe.Senha);

        (await StatusAsync(HttpMethod.Post, Cancelamento, colega)).Should().Be(HttpStatusCode.NotFound);

        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Conta)).GetProperty("trocaEmail").GetProperty("email")
            .GetString().Should().Be(novo);
        await ConfirmarAsync(LinkDeConfirmacao(novo));
    }

    // ---------- F20-15: pedir de novo substitui ----------

    [Theory] // F20-15
    [InlineData(true)]
    [InlineData(false)]
    public async Task Pedido_DeNovo_OAnteriorDeixaDeValerESoONovoFicaPendente(bool mesmoEndereco)
    {
        var equipe = await Equipe.CriarAsync(api);
        var primeiro = NovoEmail();
        await PedirAsync(equipe.Dono, primeiro, Equipe.Senha);
        var linkAnterior = LinkDeConfirmacao(primeiro);
        var segundo = mesmoEndereco ? primeiro : NovoEmail();

        await PedirAsync(equipe.Dono, segundo, Equipe.Senha);

        var linkNovo = LinkDeConfirmacao(segundo);
        linkNovo.Should().NotBe(linkAnterior);
        (await StatusConfirmacaoAsync(linkAnterior)).Should().Be(HttpStatusCode.Unauthorized, "o link anterior para de funcionar");
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Conta)).GetProperty("trocaEmail").GetProperty("email")
            .GetString().Should().Be(segundo);
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            var usuario = await UsuarioAsync(equipe.Dono);
            (await db.Set<TrocaEmail>().AsNoTracking().CountAsync(t => t.UsuarioId == usuario && t.TerminadaEm == null))
                .Should().Be(1, "só o novo fica pendente");
        }

        await ConfirmarAsync(linkNovo);
        (await StatusLoginAsync(segundo, Equipe.Senha)).Should().Be(HttpStatusCode.OK);
    }

    // ---------- F20-16: link que não vale ----------

    [Fact] // F20-16
    public async Task Confirmacao_LinkVencidoUsadoCanceladoOuSubstituido_MesmaRecusaEOEmailNaoMuda()
    {
        // Vencido.
        var vencida = await Equipe.CriarAsync(api);
        var paraVencer = NovoEmail();
        await PedirAsync(vencida.Dono, paraVencer, Equipe.Senha);
        api.Relogio.Agora += TimeSpan.FromHours(48);
        (HttpStatusCode Status, string? Tipo, string? Mensagem) recusaVencido;
        try
        {
            recusaVencido = await RecusaDaConfirmacaoAsync(LinkDeConfirmacao(paraVencer));
        }
        finally
        {
            api.Relogio.Agora -= TimeSpan.FromHours(48);
        }

        // Já usado.
        var usada = await Equipe.CriarAsync(api);
        var paraUsar = NovoEmail();
        await PedirAsync(usada.Dono, paraUsar, Equipe.Senha);
        await ConfirmarAsync(LinkDeConfirmacao(paraUsar));
        var recusaUsado = await RecusaDaConfirmacaoAsync(LinkDeConfirmacao(paraUsar));

        // Cancelado.
        var cancelada = await Equipe.CriarAsync(api);
        var paraCancelar = NovoEmail();
        await PedirAsync(cancelada.Dono, paraCancelar, Equipe.Senha);
        (await StatusAsync(HttpMethod.Post, Cancelamento, cancelada.Dono)).Should().Be(HttpStatusCode.NoContent);
        var recusaCancelado = await RecusaDaConfirmacaoAsync(LinkDeConfirmacao(paraCancelar));

        // Substituído.
        var substituida = await Equipe.CriarAsync(api);
        var paraSubstituir = NovoEmail();
        await PedirAsync(substituida.Dono, paraSubstituir, Equipe.Senha);
        var linkSubstituido = LinkDeConfirmacao(paraSubstituir);
        await PedirAsync(substituida.Dono, NovoEmail(), Equipe.Senha);
        var recusaSubstituido = await RecusaDaConfirmacaoAsync(linkSubstituido);

        var inexistente = await RecusaDaConfirmacaoAsync("k3JqdGVzdGUtZGUtdG9rZW4tcXVlLW5hby1leGlzdGUtMTIz");
        recusaVencido.Should().Be(inexistente);
        recusaUsado.Should().Be(inexistente);
        recusaCancelado.Should().Be(inexistente);
        recusaSubstituido.Should().Be(inexistente);
        inexistente.Should().Be((HttpStatusCode.Unauthorized, Erros + "nao-autenticado", MensagensDaTrocaDeEmail.LinkDeConfirmacaoInvalido));
        (await StatusLoginAsync(vencida.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.OK, "o e-mail da conta não muda");
        (await StatusLoginAsync(cancelada.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.OK);
        (await StatusLoginAsync(substituida.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.OK);
        (await StatusLoginAsync(paraVencer, Equipe.Senha)).Should().Be(HttpStatusCode.Unauthorized);
    }

    // ---------- F20-17: senha errada e bloqueio ----------

    [Fact] // F20-17
    public async Task Pedido_SenhaErrada_400NoCampoNadaEnviadoEContaParaOBloqueio()
    {
        var equipe = await Equipe.CriarAsync(api);
        var novo = NovoEmail();

        var erro = await TentarAsync(equipe.Dono, novo, "senha-errada-qualquer");

        CampoDoErro(erro, MensagensDaTrocaDeEmail.CampoSenha).Should().Be(MensagensDaTrocaDeEmail.SenhaIncorreta);
        api.Emails.Para(novo).Should().BeEmpty("nada é enviado");
        api.Emails.Para(equipe.EmailDono).Should().NotContain(m => m.Categoria == MensagensDeConta.CategoriaTrocaEmailPedido);
        (await UsuarioDoBancoAsync(equipe.EmailDono)).AccessFailedCount.Should().Be(1, "conta para o bloqueio");
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Conta)).GetProperty("trocaEmail").ValueKind
            .Should().Be(JsonValueKind.Null);
    }

    [Fact] // F20-17 (como F20-04: bloqueada, recusa sem conferir a senha; as falhas da troca somam no bloqueio do login)
    public async Task Pedido_SenhaErradaAteOLimite_BloqueiaSemConferirASenhaEOLoginTambem()
    {
        var equipe = await Equipe.CriarAsync(api);
        for (var i = 0; i < OpcoesIdentidade.TentativasAteBloquear; i++)
            await TentarAsync(equipe.Dono, NovoEmail(), "senha-errada-qualquer");
        var novo = NovoEmail();

        var comACerta = await TentarAsync(equipe.Dono, novo, Equipe.Senha);

        CampoDoErro(comACerta, MensagensDaTrocaDeEmail.CampoSenha).Should().Be(MensagensDaTrocaDeEmail.Bloqueada);
        api.Emails.Para(novo).Should().BeEmpty();
        (await StatusLoginAsync(equipe.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.Unauthorized, "o login também está bloqueado");
        (await StatusAsync(HttpMethod.Get, "/api/v1/auth/eu", equipe.Dono)).Should().Be(HttpStatusCode.OK, "esta sessão continua");
    }

    // ---------- F20-18 e F20-19: e-mail inválido, o próprio ou descartável ----------

    [Theory] // F20-18
    [InlineData("", MensagensDaTrocaDeEmail.InformeOEmail)]
    [InlineData("nao-e-um-email", "E-mail inválido.")]
    [InlineData("ana@semponto", "E-mail inválido.")]
    public async Task Pedido_EmailInvalido_400NoCampoSemContarParaOBloqueioNemEnviar(string email, string mensagem)
    {
        var equipe = await Equipe.CriarAsync(api);

        var erro = await TentarAsync(equipe.Dono, email, "senha-errada-qualquer");

        CampoDoErro(erro, MensagensDaTrocaDeEmail.CampoEmail).Should().Be(mensagem, "o formato vem antes da senha");
        (await UsuarioDoBancoAsync(equipe.EmailDono)).AccessFailedCount.Should().Be(0);
        api.Emails.Para(equipe.EmailDono).Should().NotContain(m => m.Categoria == MensagensDeConta.CategoriaTrocaEmailPedido);
    }

    [Fact] // F20-18 (o próprio e-mail, sem diferença de maiúsculas e espaços)
    public async Task Pedido_OProprioEmailComMaiusculasEEspacos_400NoCampoNadaEnviado()
    {
        var equipe = await Equipe.CriarAsync(api);

        var erro = await TentarAsync(equipe.Dono, $"  {equipe.EmailDono.ToUpperInvariant()} ", Equipe.Senha);

        CampoDoErro(erro, MensagensDaTrocaDeEmail.CampoEmail).Should().Be(MensagensDaTrocaDeEmail.IgualAoAtual);
        api.Emails.Para(equipe.EmailDono).Should().NotContain(m => m.Categoria.StartsWith("troca-email", StringComparison.Ordinal));
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Conta)).GetProperty("trocaEmail").ValueKind
            .Should().Be(JsonValueKind.Null);
    }

    [Fact] // F20-19
    public async Task Pedido_DominioDescartavel_400ComOTextoDoCadastroNadaEnviado()
    {
        var equipe = await Equipe.CriarAsync(api);
        var descartavel = $"ana-{Guid.NewGuid():N}@mailinator.com";

        var erro = await TentarAsync(equipe.Dono, descartavel, "senha-errada-qualquer");

        CampoDoErro(erro, MensagensDaTrocaDeEmail.CampoEmail).Should().Be(MensagensDeCadastro.EmailDescartavel);
        api.Emails.Para(descartavel).Should().BeEmpty();
        (await UsuarioDoBancoAsync(equipe.EmailDono)).AccessFailedCount.Should().Be(0, "antes da senha, sem contar");
    }

    // ---------- F20-20: e-mail de outra conta ----------

    [Fact] // F20-20
    public async Task Pedido_EmailDeOutraConta_MesmaRespostaDoLivreAvisoSemLinkENadaMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        var livre = await Equipe.CriarAsync(api);
        var emailLivre = NovoEmail();

        using var respostaOcupado = await EnviarAsync(HttpMethod.Post, Pedido, equipe.Dono, new { email = outra.EmailDono, senha = Equipe.Senha });
        using var respostaLivre = await EnviarAsync(HttpMethod.Post, Pedido, livre.Dono, new { email = emailLivre, senha = Equipe.Senha });

        respostaOcupado.StatusCode.Should().Be(HttpStatusCode.Accepted);
        respostaLivre.StatusCode.Should().Be(respostaOcupado.StatusCode);
        (await respostaOcupado.Content.ReadAsStringAsync()).Should().Be(await respostaLivre.Content.ReadAsStringAsync());
        var resumoOcupado = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Conta);
        var resumoLivre = await livre.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Conta);
        resumoOcupado.GetProperty("trocaEmail").GetProperty("email").GetString().Should().Be(outra.EmailDono);
        resumoOcupado.GetProperty("trocaEmail").EnumerateObject().Select(p => p.Name)
            .Should().Equal(resumoLivre.GetProperty("trocaEmail").EnumerateObject().Select(p => p.Name));
        var aviso = api.Emails.Para(outra.EmailDono).Should()
            .ContainSingle(m => m.Categoria == MensagensDeConta.CategoriaTrocaEmailEmUso).Subject;
        aviso.Texto.Should().Contain("já é o e-mail da sua conta").And.NotContain("http").And.NotContain(equipe.EmailDono);
        api.Emails.Para(outra.EmailDono).Should().NotContain(m => m.Categoria == MensagensDeConta.CategoriaTrocaEmailConfirmacao);
        (await StatusLoginAsync(outra.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.OK, "a outra conta não muda");
        (await StatusLoginAsync(equipe.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.OK, "nem esta");
        (await StatusAsync(HttpMethod.Get, "/api/v1/auth/eu", outra.Dono)).Should().Be(HttpStatusCode.OK);
    }

    // ---------- F20-21: o endereço passou a ser de outra conta antes da confirmação ----------

    [Fact] // F20-21
    public async Task Confirmacao_EnderecoPassouASerDeOutraConta_RecusaSemMudarNadaNemTocarNaOutra()
    {
        var equipe = await Equipe.CriarAsync(api);
        var novo = NovoEmail();
        await PedirAsync(equipe.Dono, novo, Equipe.Senha);
        var link = LinkDeConfirmacao(novo);
        var (outraConta, _) = await RegistrarComEmailAsync(novo);
        outraConta.Should().NotBe(await UsuarioAsync(equipe.Dono));

        var recusa = await RecusaDaConfirmacaoAsync(link);

        recusa.Status.Should().Be(HttpStatusCode.Unauthorized);
        recusa.Mensagem.Should().Be(MensagensDaTrocaDeEmail.LinkDeConfirmacaoInvalido);
        (await StatusLoginAsync(equipe.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.OK, "o e-mail da conta não muda");
        var daOutra = await UsuarioDoBancoAsync(novo);
        daOutra.Id.Should().Be(outraConta, "a outra conta não é tocada");
        daOutra.Email.Should().Be(novo);
        (await StatusLoginAsync(novo, "senha-da-outra-conta")).Should().Be(HttpStatusCode.OK);
    }

    // ---------- F20-22: e-mail não confirmado, a confirmação libera a empresa ----------

    [Fact] // F20-22
    public async Task Confirmacao_CriadorComEmailNaoConfirmado_ContaConfirmadaEmpresaLiberadaForaDoExpurgoSemAvisoAoAntigo()
    {
        var equipe = await Equipe.CriarAsync(api, confirmar: false);
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu")).GetProperty("tenant")
            .GetProperty("envioLiberado").GetBoolean().Should().BeFalse();
        var novo = NovoEmail();

        await PedirAsync(equipe.Dono, novo, Equipe.Senha);
        await ConfirmarAsync(LinkDeConfirmacao(novo));

        var resumo = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Conta);
        resumo.GetProperty("email").GetString().Should().Be(novo);
        resumo.GetProperty("emailConfirmado").GetBoolean().Should().BeTrue();
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu")).GetProperty("tenant")
            .GetProperty("envioLiberado").GetBoolean().Should().BeTrue("a empresa fica liberada para enviar (RF-AUT-06)");
        api.Emails.Para(equipe.EmailDono).Should().NotContain(
            m => m.Categoria == MensagensDeConta.CategoriaTrocaEmailPedido || m.Categoria == MensagensDeConta.CategoriaTrocaEmailConfirmada,
            "o e-mail antigo nunca foi confirmado");
        await DiarioAsync(TimeSpan.FromDays(8));
        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.Tenants.AnyAsync()).Should().BeTrue("não cai mais no expurgo do cadastro abandonado (RF-AUT-07)");
    }

    [Fact] // F20-22 (o pedido de quem não confirmou o e-mail também não manda nada ao endereço errado)
    public async Task Pedido_EmailAtualNaoConfirmado_SoOLinkAoNovo()
    {
        var equipe = await Equipe.CriarAsync(api, confirmar: false);
        var novo = NovoEmail();

        await PedirAsync(equipe.Dono, novo, Equipe.Senha);

        api.Emails.Para(novo).Should().ContainSingle(m => m.Categoria == MensagensDeConta.CategoriaTrocaEmailConfirmacao);
        api.Emails.Para(equipe.EmailDono).Should().NotContain(m => m.Categoria == MensagensDeConta.CategoriaTrocaEmailPedido);
    }

    // ---------- F20-23: quem também é contato no portal ----------

    [Fact] // F20-23
    public async Task Confirmacao_PessoaDaEquipeQueEContatoEmOutraEmpresa_EntraNoPortalComONovoEOContatoNaoMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var prestador = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(prestador);
        var contato = Cenarios.Id(await prestador.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos", new { nome = "Ana", email = equipe.EmailDono }));
        await prestador.EsperarAsync(
            HttpStatusCode.Accepted, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos/{contato}/acesso-portal",
            new { escopoPortal = "PROPRIAS" });
        using (var aceite = await EnviarAsync(
            HttpMethod.Post, "/api/v1/auth/portal/convite", null, new { token = api.Emails.TokenDoConvite(equipe.EmailDono), senha = Equipe.Senha }))
            aceite.StatusCode.Should().Be(HttpStatusCode.Created);
        var novo = NovoEmail();

        await PedirAsync(equipe.Dono, novo, Equipe.Senha);
        await ConfirmarAsync(LinkDeConfirmacao(novo));

        var sessao = await EntrarAsync(novo, Equipe.Senha);
        var noPortal = await TrocarEmpresaAsync(sessao, prestador.TenantId);
        (await StatusAsync(HttpMethod.Get, "/api/v1/portal/eu", noPortal.Token)).Should().Be(HttpStatusCode.OK, "entra no portal com o novo");
        await using var db = api.DaEquipe(prestador.TenantId);
        (await db.Database.SqlQuery<string>($"SELECT email AS \"Value\" FROM contatos WHERE id = {contato}").SingleAsync())
            .Should().Be(equipe.EmailDono, "o e-mail do contato é dado do prestador (RNF-PRIV-01)");
    }

    // ---------- F20-24: empresa só leitura ----------

    [Theory] // F20-24
    [InlineData("VENCIDA")]
    [InlineData("CANCELADA")]
    public async Task PedidoEConfirmacao_EmpresaSoLeitura_FuncionamComoSempre(string situacao)
    {
        var equipe = await Equipe.CriarAsync(api);
        await SituacaoAsync(equipe.TenantId, situacao);
        var novo = NovoEmail();

        await PedirAsync(equipe.Dono, novo, Equipe.Senha);

        api.Emails.Para(equipe.EmailDono).Should().Contain(m => m.Categoria == MensagensDeConta.CategoriaTrocaEmailPedido);
        await ConfirmarAsync(LinkDeConfirmacao(novo));
        (await StatusLoginAsync(novo, Equipe.Senha)).Should().Be(HttpStatusCode.OK);
        api.Emails.Para(equipe.EmailDono).Should().Contain(m => m.Categoria == MensagensDeConta.CategoriaTrocaEmailConfirmada);
        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.Set<RegistroAuditoria>().IgnoreQueryFilters()
            .CountAsync(r => r.TenantId == equipe.TenantId && (r.Acao == AcoesAuditoria.ContaEmailPedido || r.Acao == AcoesAuditoria.ContaEmailConfirmacao)))
            .Should().Be(2);
    }

    // ---------- F20-72: trilha ----------

    [Fact] // F20-72 e F20-67 (o pedido na trilha da sessão; a confirmação pelo link, no último tenant usado; sem os endereços)
    public async Task Confirmacao_PeloLinkSemSessao_TrilhaNoUltimoTenantUsadoSemOsEnderecos()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outraEmpresa = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        await VincularAsync(usuario, outraEmpresa.TenantId, Papel.NomeMembro);
        var novo = NovoEmail();
        await PedirAsync(equipe.Dono, novo, Equipe.Senha);
        // Depois do pedido, a pessoa passa a usar a outra empresa: é nela que o login abre.
        await equipe.OutraSessaoDoDonoAsync(outraEmpresa.TenantId);

        await ConfirmarAsync(LinkDeConfirmacao(novo));

        await using var db = api.DaEquipe(equipe.TenantId);
        var registros = await db.Set<RegistroAuditoria>().IgnoreQueryFilters()
            .Where(r => r.UsuarioId == usuario && r.Acao.StartsWith("conta.email."))
            .ToListAsync();
        registros.Select(r => (r.Acao, r.TenantId)).Should().BeEquivalentTo(new[]
        {
            (AcoesAuditoria.ContaEmailPedido, (Guid?)equipe.TenantId),
            (AcoesAuditoria.ContaEmailConfirmacao, (Guid?)outraEmpresa.TenantId),
        });
        registros.Should().OnlyContain(r => r.AlvoTipo == "usuario" && r.AlvoId == usuario && r.Dados == null);
        (await LoginAbreEmAsync(novo)).Should().Be(outraEmpresa.TenantId, "o mesmo tenant em que o login abre");
    }

    [Fact] // F20-72 (conta sem vínculo nenhum: a confirmação vai à trilha sem tenant)
    public async Task Confirmacao_ContaSemVinculo_TrilhaSemTenant()
    {
        var equipe = await Equipe.CriarAsync(api);
        var usuario = await UsuarioAsync(equipe.Dono);
        var novo = NovoEmail();
        await PedirAsync(equipe.Dono, novo, Equipe.Senha);
        await using (var db = api.DaEquipe(equipe.TenantId))
            await db.Database.ExecuteSqlAsync($"DELETE FROM vinculos WHERE usuario_id = {usuario}");

        await ConfirmarAsync(LinkDeConfirmacao(novo));

        await using var leitura = api.DaEquipe(equipe.TenantId);
        (await leitura.Set<RegistroAuditoria>().IgnoreQueryFilters()
            .SingleAsync(r => r.UsuarioId == usuario && r.Acao == AcoesAuditoria.ContaEmailConfirmacao))
            .TenantId.Should().BeNull();
    }

    // ---------- pergunta 6: o portal não troca o e-mail ----------

    [Theory] // pergunta 6 (D4: a troca de e-mail tem também a política Equipe)
    [InlineData(Pedido)]
    [InlineData(Cancelamento)]
    public async Task RotaDaTroca_ContatoDoPortal_403(string rota)
    {
        var equipe = await Equipe.CriarAsync(api);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, await Cenarios.ClienteAsync(equipe));

        using var resposta = await EnviarAsync(HttpMethod.Post, rota, contato.Token, new { email = NovoEmail(), senha = ContatosDoPortal.Senha });

        resposta.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        api.Emails.Para(contato.Email).Should().NotContain(m => m.Categoria.StartsWith("troca-email", StringComparison.Ordinal));
    }

    // ---------- retenção (D10) ----------

    [Fact] // D10 (os pedidos terminados ou vencidos saem 30 dias depois; os recentes ficam)
    public async Task ExpurgoSessoes_TrocaTerminadaOuVencidaHaMaisDe30Dias_ApagaEAsRecentesFicam()
    {
        var antiga = await Equipe.CriarAsync(api);
        await PedirAsync(antiga.Dono, NovoEmail(), Equipe.Senha);
        (await StatusAsync(HttpMethod.Post, Cancelamento, antiga.Dono)).Should().Be(HttpStatusCode.NoContent);
        var vencida = await Equipe.CriarAsync(api);
        await PedirAsync(vencida.Dono, NovoEmail(), Equipe.Senha);
        var inicio = api.Relogio.Agora;
        api.Relogio.Agora = inicio + TimeSpan.FromDays(33);
        Guid recenteId;
        try
        {
            var recente = await Equipe.CriarAsync(api);
            recenteId = await UsuarioAsync(recente.Dono);
            await PedirAsync(recente.Dono, NovoEmail(), Equipe.Senha);
            (await StatusAsync(HttpMethod.Post, Cancelamento, recente.Dono)).Should().Be(HttpStatusCode.NoContent);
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

        await using var db = api.DaEquipe(antiga.TenantId);
        var antigaId = await UsuarioAsync(antiga.Dono);
        var vencidaId = await UsuarioAsync(vencida.Dono);
        (await db.Set<TrocaEmail>().AsNoTracking().AnyAsync(t => t.UsuarioId == antigaId)).Should().BeFalse();
        (await db.Set<TrocaEmail>().AsNoTracking().AnyAsync(t => t.UsuarioId == vencidaId)).Should().BeFalse();
        (await db.Set<TrocaEmail>().AsNoTracking().AnyAsync(t => t.UsuarioId == recenteId)).Should().BeTrue();
    }

    [Fact] // D10 (o pedido sai com a conta no expurgo do cadastro abandonado)
    public async Task Diario_CadastroAbandonadoComTrocaPendente_ATrocaSaiComAConta()
    {
        var equipe = await Equipe.CriarAsync(api, confirmar: false);
        var usuario = await UsuarioAsync(equipe.Dono);
        await PedirAsync(equipe.Dono, NovoEmail(), Equipe.Senha);

        await DiarioAsync(TimeSpan.FromDays(8));

        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.Users.AnyAsync(u => u.Id == usuario)).Should().BeFalse();
        (await db.Set<TrocaEmail>().AsNoTracking().AnyAsync(t => t.UsuarioId == usuario)).Should().BeFalse();
    }

    // ---------- testador: tokens, uso cruzado, corridas, avisos, limites e fornecedor ----------

    [Fact] // F20-10 e F20-11 (D11: só o SHA-256 dos dois tokens fica no banco)
    public async Task Pedido_TokensDosLinks_SoOSha256FicaNoBanco()
    {
        var equipe = await Equipe.CriarAsync(api);
        var novo = NovoEmail();
        await PedirAsync(equipe.Dono, novo, Equipe.Senha);
        var confirmacao = LinkDeConfirmacao(novo);
        var naoFuiEu = api.Emails.TokenDe(equipe.EmailDono, MensagensDeConta.CategoriaTrocaEmailPedido);
        var usuario = await UsuarioAsync(equipe.Dono);

        await using var db = api.DaEquipe(equipe.TenantId);
        var pedido = await db.Set<TrocaEmail>().AsNoTracking().SingleAsync(t => t.UsuarioId == usuario);

        pedido.HashConfirmacao.Should().Be(Sha256(confirmacao));
        pedido.HashNaoFuiEu.Should().Be(Sha256(naoFuiEu));
        var linha = await db.Database
            .SqlQuery<string>($"SELECT row_to_json(t)::text AS \"Value\" FROM trocas_email t WHERE usuario_id = {usuario}")
            .SingleAsync();
        linha.Should().NotContain(confirmacao).And.NotContain(naoFuiEu);
    }

    [Fact] // F20-16 (cada token só vale na própria rota)
    public async Task LinksDaTroca_TokenDeUmLinkNaRotaDoOutro_401EOPedidoContinua()
    {
        var equipe = await Equipe.CriarAsync(api);
        var novo = NovoEmail();
        await PedirAsync(equipe.Dono, novo, Equipe.Senha);
        var confirmacao = LinkDeConfirmacao(novo);
        var naoFuiEu = api.Emails.TokenDe(equipe.EmailDono, MensagensDeConta.CategoriaTrocaEmailPedido);

        (await StatusConfirmacaoAsync(naoFuiEu)).Should().Be(HttpStatusCode.Unauthorized, "o aviso não confirma");
        using (var cruzado = await EnviarAsync(HttpMethod.Post, NaoFuiEu, null, new { token = confirmacao }))
            cruzado.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "a confirmação não cancela");

        (await StatusLoginAsync(equipe.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.OK);
        await ConfirmarAsync(confirmacao);
    }

    [Fact] // F20-14 e F20-15 (o "não fui eu" de um pedido substituído ou vencido não cancela nada)
    public async Task NaoFuiEu_PedidoSubstituidoOuVencido_401ENadaCancela()
    {
        var equipe = await Equipe.CriarAsync(api);
        await PedirAsync(equipe.Dono, NovoEmail(), Equipe.Senha);
        var antigo = api.Emails.TokenDe(equipe.EmailDono, MensagensDeConta.CategoriaTrocaEmailPedido);
        var novo = NovoEmail();
        await PedirAsync(equipe.Dono, novo, Equipe.Senha);
        var atual = api.Emails.TokenDe(equipe.EmailDono, MensagensDeConta.CategoriaTrocaEmailPedido);

        using (var substituido = await EnviarAsync(HttpMethod.Post, NaoFuiEu, null, new { token = antigo }))
            substituido.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Conta)).GetProperty("trocaEmail").GetProperty("email")
            .GetString().Should().Be(novo, "o pedido novo continua pendente");

        api.Relogio.Agora += TimeSpan.FromHours(48);
        try
        {
            using var vencido = await EnviarAsync(HttpMethod.Post, NaoFuiEu, null, new { token = atual });
            vencido.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }
        finally
        {
            api.Relogio.Agora -= TimeSpan.FromHours(48);
        }
    }

    [Fact] // F20-12 (premissa do F20d: o link de confirmação do e-mail antigo também deixa de valer)
    public async Task Confirmacao_LinkDeConfirmacaoDoEmailAntigo_DeixaDeValer()
    {
        var equipe = await Equipe.CriarAsync(api, confirmar: false);
        var doCadastro = api.Emails.TokenDe(equipe.EmailDono, "confirmacao-email");
        var novo = NovoEmail();
        await PedirAsync(equipe.Dono, novo, Equipe.Senha);

        await ConfirmarAsync(LinkDeConfirmacao(novo));

        using var resposta = await EnviarAsync(HttpMethod.Post, "/api/v1/auth/confirmacao-email", null, new { token = doCadastro });
        resposta.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "o link foi ao endereço que deixou de ser da conta");
    }

    [Fact] // F20-21 (duas contas pediram o mesmo endereço livre: só a primeira confirmação leva)
    public async Task Confirmacao_DuasContasPediramOMesmoEndereco_SoAPrimeiraFica()
    {
        var primeira = await Equipe.CriarAsync(api);
        var segunda = await Equipe.CriarAsync(api);
        var disputado = NovoEmail();
        await PedirAsync(primeira.Dono, disputado, Equipe.Senha);
        var linkDaPrimeira = LinkDeConfirmacao(disputado);
        await PedirAsync(segunda.Dono, disputado, Equipe.Senha);
        var linkDaSegunda = LinkDeConfirmacao(disputado);
        await ConfirmarAsync(linkDaPrimeira);

        (await StatusConfirmacaoAsync(linkDaSegunda)).Should().Be(HttpStatusCode.Unauthorized);

        (await StatusLoginAsync(segunda.EmailDono, Equipe.Senha)).Should().Be(HttpStatusCode.OK, "a segunda não mudou");
        (await UsuarioDoBancoAsync(disputado)).Id.Should().Be(await UsuarioAsync(primeira.Dono));
    }

    [Fact] // F20-20 (sem link de confirmação gravado; o aviso ao atual e o "não fui eu" são os do endereço livre)
    public async Task Pedido_EmailDeOutraConta_SemTokenDeConfirmacaoENaoFuiEuCancelaComoNoLivre()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);

        await PedirAsync(equipe.Dono, outra.EmailDono, Equipe.Senha);

        var usuario = await UsuarioAsync(equipe.Dono);
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            (await db.Set<TrocaEmail>().AsNoTracking().SingleAsync(t => t.UsuarioId == usuario))
                .HashConfirmacao.Should().BeNull("nada confirma a troca para o endereço de outra conta");
        }

        api.Emails.Para(equipe.EmailDono).Should().ContainSingle(m => m.Categoria == MensagensDeConta.CategoriaTrocaEmailPedido);
        var naoFuiEu = api.Emails.TokenDe(equipe.EmailDono, MensagensDeConta.CategoriaTrocaEmailPedido);
        using var resposta = await EnviarAsync(HttpMethod.Post, NaoFuiEu, null, new { token = naoFuiEu });
        resposta.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact] // F20-10 (design §1.2, "E-mails da conta": nada sai para endereço em .invalid)
    public async Task Pedido_EnderecoEmDominioInvalid_202SemEmailParaEle()
    {
        var equipe = await Equipe.CriarAsync(api);
        var ficticio = $"ana-{Guid.NewGuid():N}@exemplo.invalid";

        await PedirAsync(equipe.Dono, ficticio, Equipe.Senha);

        api.Emails.Para(ficticio).Should().BeEmpty();
    }

    [Fact] // D15 (o limite das ações da conta vale no pedido: 429 sem conferir a senha, gravar nem enviar)
    public async Task Pedido_PassaDoLimiteDaConta_429SemConferirASenhaGravarNemEnviar()
    {
        await using var app = await api.NovaApiAsync(new Dictionary<string, string?> { ["RateLimit:Conta:PorMinuto"] = "1" });
        var equipe = await Equipe.CriarAsync(api);
        using (var primeira = await PostarEmAsync(app, Pedido, equipe.Dono, new { email = NovoEmail(), senha = "senha-errada" }))
            primeira.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var novo = NovoEmail();

        using var segunda = await PostarEmAsync(app, Pedido, equipe.Dono, new { email = novo, senha = Equipe.Senha });
        using var cancelamento = await PostarEmAsync(app, Cancelamento, equipe.Dono, new { });

        segunda.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        cancelamento.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        api.Emails.Para(novo).Should().BeEmpty();
        (await UsuarioDoBancoAsync(equipe.EmailDono)).AccessFailedCount.Should().Be(1, "a senha certa não foi conferida");
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Conta)).GetProperty("trocaEmail").ValueKind
            .Should().Be(JsonValueKind.Null);
    }

    [Theory] // D15 (os links públicos usam o limite de /auth)
    [InlineData(Confirmacao)]
    [InlineData(NaoFuiEu)]
    public async Task LinkPublico_PassaDoLimiteDeAuth_429SemConfirmarNemCancelar(string rota)
    {
        await using var app = await api.NovaApiAsync(new Dictionary<string, string?> { ["RateLimit:Auth:PorMinuto"] = "1" });
        var equipe = await Equipe.CriarAsync(api);
        var novo = NovoEmail();
        await PedirAsync(equipe.Dono, novo, Equipe.Senha);
        var token = rota == Confirmacao
            ? LinkDeConfirmacao(novo)
            : api.Emails.TokenDe(equipe.EmailDono, MensagensDeConta.CategoriaTrocaEmailPedido);
        using (var primeira = await PostarEmAsync(app, rota, null, new { token = "token-que-nao-existe" }))
            primeira.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        using var segunda = await PostarEmAsync(app, rota, null, new { token });

        segunda.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        var resumo = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Conta);
        resumo.GetProperty("email").GetString().Should().Be(equipe.EmailDono);
        resumo.GetProperty("trocaEmail").GetProperty("email").GetString().Should().Be(novo);
    }

    [Fact] // F20-11 e F20-13 (ADR 0017: o fornecedor dos avisos vem da configuração)
    public async Task Avisos_FornecedorConfigurado_UsamONomeEOArtigoDaConfiguracao()
    {
        await using var app = await api.NovaApiAsync(new Dictionary<string, string?>
        {
            ["Fornecedor:Nome"] = "Grupo Exemplo",
            ["Fornecedor:Artigo"] = "nenhum",
        });
        var equipe = await Equipe.CriarAsync(api);
        var novo = NovoEmail();

        using (var pedido = await PostarEmAsync(app, Pedido, equipe.Dono, new { email = novo, senha = Equipe.Senha }))
            pedido.StatusCode.Should().Be(HttpStatusCode.Accepted);
        using (var confirmacao = await PostarEmAsync(app, Confirmacao, null, new { token = LinkDeConfirmacao(novo) }))
            confirmacao.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var avisos = api.Emails.Para(equipe.EmailDono).Where(m =>
            m.Categoria == MensagensDeConta.CategoriaTrocaEmailPedido || m.Categoria == MensagensDeConta.CategoriaTrocaEmailConfirmada)
            .ToList();
        avisos.Should().HaveCount(2).And.OnlyContain(m => m.Texto.Contains($"fale com Grupo Exemplo: {ApiFixture.ContatoFornecedor}"));
    }

    // ---------- apoio ----------

    private EnderecosPublicos Enderecos => api.App.Services.GetRequiredService<EnderecosPublicos>();

    private static string NovoEmail() => $"novo-{Guid.NewGuid():N}@exemplo.com";

    private string LinkDeConfirmacao(string email) => api.Emails.TokenDe(email, MensagensDeConta.CategoriaTrocaEmailConfirmacao);

    private static string Sha256(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static async Task<HttpResponseMessage> PostarEmAsync(
        Microsoft.AspNetCore.Builder.WebApplication app, string rota, string? token, object corpo)
    {
        using var http = app.GetTestClient();
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, new Uri(rota, UriKind.Relative))
        {
            Content = JsonContent.Create(corpo),
        };
        if (token is not null)
            requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await http.SendAsync(requisicao);
    }

    private sealed record Aberta(string Token, string Refresh);

    private async Task PedirAsync(string token, string email, string senha)
    {
        using var resposta = await EnviarAsync(HttpMethod.Post, Pedido, token, new { email, senha });
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.Accepted, "corpo: {0}", texto);
    }

    private async Task<JsonElement> TentarAsync(string token, string email, string senha)
    {
        using var resposta = await EnviarAsync(HttpMethod.Post, Pedido, token, new { email, senha });
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest, "corpo: {0}", texto);
        var corpo = JsonDocument.Parse(texto).RootElement.Clone();
        corpo.GetProperty("type").GetString().Should().Be(Erros + "validacao");
        return corpo;
    }

    private static string? CampoDoErro(JsonElement problema, string campo)
    {
        var erros = problema.GetProperty("errors");
        erros.EnumerateObject().Select(p => p.Name).Should().Equal(campo);
        return erros.GetProperty(campo)[0].GetString();
    }

    private async Task ConfirmarAsync(string token)
    {
        using var resposta = await EnviarAsync(HttpMethod.Post, Confirmacao, null, new { token });
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.NoContent, "corpo: {0}", texto);
    }

    private async Task<HttpStatusCode> StatusConfirmacaoAsync(string token)
    {
        using var resposta = await EnviarAsync(HttpMethod.Post, Confirmacao, null, new { token });
        return resposta.StatusCode;
    }

    private async Task<(HttpStatusCode Status, string? Tipo, string? Mensagem)> RecusaDaConfirmacaoAsync(string token)
    {
        using var resposta = await EnviarAsync(HttpMethod.Post, Confirmacao, null, new { token });
        var texto = await resposta.Content.ReadAsStringAsync();
        if (string.IsNullOrEmpty(texto))
            return (resposta.StatusCode, null, null);
        var problema = JsonDocument.Parse(texto).RootElement;
        return (resposta.StatusCode, problema.GetProperty("type").GetString(), problema.GetProperty("detail").GetString());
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

    private async Task<Guid> LoginAbreEmAsync(string email)
    {
        var sessao = await EntrarAsync(email, Equipe.Senha);
        using var resposta = await EnviarAsync(HttpMethod.Get, "/api/v1/auth/eu", sessao.Token);
        return (await resposta.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("tenant").GetProperty("id").GetGuid();
    }

    private async Task<HttpStatusCode> StatusRenovacaoAsync(string refresh)
    {
        using var http = api.NovoHttp();
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/v1/auth/refresh", UriKind.Relative));
        requisicao.Headers.Add("Cookie", $"acordu_refresh={refresh}");
        using var resposta = await http.SendAsync(requisicao);
        return resposta.StatusCode;
    }

    private async Task<Aberta> EntrarAsync(string email, string senha)
    {
        using var resposta = await EnviarAsync(HttpMethod.Post, "/api/v1/auth/login", null, new { email, senha });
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

    private async Task<List<JsonElement>> ListarSessoesAsync(string token)
    {
        using var resposta = await EnviarAsync(HttpMethod.Get, "/api/v1/auth/conta/sessoes", token);
        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        return [.. JsonDocument.Parse(await resposta.Content.ReadAsStringAsync()).RootElement.Clone().EnumerateArray()];
    }

    /// <summary>Cadastro aberto de outra conta com o e-mail dado (senha "senha-da-outra-conta").</summary>
    private async Task<(Guid UsuarioId, string Token)> RegistrarComEmailAsync(string email)
    {
        using var resposta = await EnviarAsync(HttpMethod.Post, "/api/v1/auth/registro", null, new
        {
            nome = "Outra pessoa",
            email,
            senha = "senha-da-outra-conta",
            nomeEmpresa = "Outra empresa",
            documento = DocumentosDeTeste.Novo(),
            versaoTermos = TextosAceitos.Termos,
            versaoPrivacidade = TextosAceitos.Privacidade,
        });
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.Created, "corpo: {0}", texto);
        var token = JsonDocument.Parse(texto).RootElement.GetProperty("accessToken").GetString()!;
        return (await UsuarioAsync(token), token);
    }

    private async Task<JsonElement> DiarioAsync(TimeSpan adiante)
    {
        var inicio = api.Relogio.Agora;
        api.Relogio.Agora = inicio + adiante;
        try
        {
            using var http = api.NovoHttp();
            using var requisicao = new HttpRequestMessage(HttpMethod.Post, new Uri("/internal/jobs/diario", UriKind.Relative));
            requisicao.Headers.Add(JobsEndpoints.CabecalhoToken, ApiFixture.TokenJobs);
            using var resposta = await http.SendAsync(requisicao);
            var texto = await resposta.Content.ReadAsStringAsync();
            resposta.StatusCode.Should().Be(HttpStatusCode.OK, texto);
            return JsonDocument.Parse(texto).RootElement.Clone();
        }
        finally
        {
            api.Relogio.Agora = inicio;
        }
    }

    private async Task<HttpResponseMessage> EnviarAsync(HttpMethod metodo, string rota, string? token, object? corpo = null)
    {
        using var http = api.NovoHttp();
        using var requisicao = new HttpRequestMessage(metodo, new Uri(rota, UriKind.Relative));
        if (corpo is not null)
            requisicao.Content = JsonContent.Create(corpo);
        if (token is not null)
            requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await http.SendAsync(requisicao);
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
}
