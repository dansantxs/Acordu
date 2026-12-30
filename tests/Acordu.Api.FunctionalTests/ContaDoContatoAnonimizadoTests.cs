using System.Linq.Expressions;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Application.Cadastro;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Infrastructure.MultiTenancy;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Persistence.Auditoria;
using Acordu.Infrastructure.Seguranca;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;
using static Acordu.Api.FunctionalTests.Apoio.Anonimizacao;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F22, F22c, F22-23 a F22-29 (design D4): a conta do portal sem outro uso sai com o contato anonimizado; a que tem
/// outro uso, em qualquer empresa, não muda, e ninguém fica sabendo qual das duas aconteceu.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class ContaDoContatoAnonimizadoTests(ApiFixture api)
{
    private const string Nome = "Marina Souza";
    private const string Portal = "/api/v1/portal";
    private const string Login = "/api/v1/auth/login";

    private static async Task<Guid> ContaAsync(Equipe equipe, string token) =>
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu", token: token)).GetProperty("usuarioId").GetGuid();

    private Task<RespostaDaApi> EntrarAsync(string email, string senha = ContatosDoPortal.Senha) =>
        SegundoFatorNosTestes.PostarAsync(api.NovoHttp(), Login, new { email, senha });

    private async Task<(Equipe Equipe, Guid Cliente, ContatoComAcesso Contato, Guid Conta)> CenarioAsync()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: Nome);
        return (equipe, cliente, contato, await ContaAsync(equipe, contato.Token));
    }

    private static Task<JsonElement> RevogarAsync(Equipe equipe, Guid cliente, Guid contato) =>
        equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{cliente}/contatos/{contato}/acesso-portal");

    [Theory] // F22-23, F22-24
    [InlineData(false)]
    [InlineData(true)]
    public async Task Anonimizar_ContaSemOutroUso_ApagadaComTudoEOLoginRespondeComoEmailSemConta(bool revogadoAntes)
    {
        var (equipe, cliente, contato, conta) = await CenarioAsync();
        await EncherContaAsync(api, conta);
        if (revogadoAntes)
            await RevogarAsync(equipe, cliente, contato.Id);
        var antes = await FotoDaContaAsync(api, conta);
        antes.Split('\n').Select(l => l.Split(' ')[0]).Distinct()
            .Should().BeEquivalentTo("conta", "sessao", "refresh", "token", "troca", "codigo", "fator", "claim", "login", "identity");

        await AnonimizarAsync(equipe, cliente, contato.Id);

        (await FotoDaContaAsync(api, conta)).Should().BeEmpty();
        var recusa = await EntrarAsync(contato.Email);
        var desconhecido = await EntrarAsync($"ninguem-{Guid.NewGuid():N}@bomgrao.com.br");
        recusa.Status.Should().Be(HttpStatusCode.Unauthorized);
        SemRastro(recusa.Json).Should().Be(SemRastro(desconhecido.Json));
        await equipe.EsperarAsync(HttpStatusCode.Unauthorized, HttpMethod.Get, $"{Portal}/eu", token: contato.Token);
        var emails = api.Emails.Para(contato.Email).Count;
        (await SegundoFatorNosTestes.PostarAsync(api.NovoHttp(), "/api/v1/auth/senha/esqueci", new { email = contato.Email }))
            .Status.Should().Be(HttpStatusCode.Accepted);
        api.Emails.Para(contato.Email).Should().HaveCount(emails);
    }

    [Fact] // F22-23: a conta que aceitou o convite antigo e a que está ligada agora, as duas sem outro uso
    public async Task Anonimizar_ContatoQueUsouDuasContas_AsDuasApagadas()
    {
        var (equipe, cliente, contato, primeira) = await CenarioAsync();
        await RevogarAsync(equipe, cliente, contato.Id);
        var email = $"outra-{Guid.NewGuid():N}@bomgrao.com.br";
        await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Patch, $"/api/v1/clientes/{cliente}/contatos/{contato.Id}", new { nome = Nome, email });
        await equipe.EsperarAsync(
            HttpStatusCode.Accepted, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos/{contato.Id}/acesso-portal", new { escopoPortal = "PROPRIAS" });
        var aceite = await SegundoFatorNosTestes.PostarAsync(
            api.NovoHttp(), "/api/v1/auth/portal/convite", new { token = api.Emails.TokenDoConvite(email), nome = Nome, senha = ContatosDoPortal.Senha });
        var segunda = await ContaAsync(equipe, aceite.Token);
        segunda.Should().NotBe(primeira);

        await AnonimizarAsync(equipe, cliente, contato.Id);

        (await FotoDaContaAsync(api, primeira)).Should().BeEmpty();
        (await FotoDaContaAsync(api, segunda)).Should().BeEmpty();
    }

    [Theory] // F22-25
    [InlineData("contato")]
    [InlineData("equipe")]
    public async Task Anonimizar_ContaComVinculoEmOutraEmpresa_SoOAcessoAEstaAcaba(string papel)
    {
        var (equipe, cliente, contato, conta) = await CenarioAsync();
        var outra = await Equipe.CriarAsync(api);
        if (papel == "contato")
            await ContatosDoPortal.CriarAsync(api, outra, await ClienteAsync(outra), nome: Nome, email: contato.Email);
        else
            await ComoEquipeAsync(outra.TenantId, conta);
        var la = await EntrarNaAsync(contato.Email, outra.TenantId);
        var (daOutra, daConta) = (await FotoAsync(api, outra.TenantId), await SemEstaEmpresaAsync());

        await AnonimizarAsync(equipe, cliente, contato.Id);

        (await FotoAsync(api, outra.TenantId)).Should().Be(daOutra);
        (await SemEstaEmpresaAsync()).Should().Be(daConta);
        await outra.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu", token: la);
        await equipe.EsperarAsync(HttpStatusCode.Unauthorized, HttpMethod.Get, $"{Portal}/eu", token: contato.Token);
        (await EntrarAsync(contato.Email)).Status.Should().Be(HttpStatusCode.OK);

        // As sessões desta empresa são encerradas; o resto da conta não pode mudar.
        async Task<string> SemEstaEmpresaAsync() => string.Join('\n', (await FotoDaContaAsync(api, conta)).Split('\n')
            .Where(l => !l.Contains(equipe.TenantId.ToString(), StringComparison.Ordinal) || l.StartsWith("conta ", StringComparison.Ordinal)));
    }

    /// <summary>
    /// Cada motivo de ficar, sozinho. Os que a cadeia normal traz juntos (o vínculo e o convite aceito) são gravados direto, para
    /// provar um de cada vez.
    /// </summary>
    [Theory] // F22-25, F22-26; design D4
    [InlineData("vínculo de equipe em outra empresa")]
    [InlineData("vínculo de equipe nesta empresa")]
    [InlineData("vínculo com outro cliente desta empresa")]
    [InlineData("já foi da equipe desta empresa")]
    [InlineData("já foi da equipe de outra empresa")]
    [InlineData("já foi de outro contato deste cliente")]
    [InlineData("já foi de um contato de outro cliente")]
    [InlineData("já foi de um contato de outra empresa")]
    [InlineData("ligada a um contato de outra empresa")]
    [InlineData("criou uma empresa")]
    [InlineData("sessão em outra empresa")]
    [InlineData("refresh em outra empresa")]
    [InlineData("aceite dos textos legais")]
    [InlineData("agiu em outra empresa")]
    [InlineData("operador")]
    public async Task Anonimizar_ContaComOutroUso_Fica(string uso)
    {
        var (equipe, cliente, contato, conta) = await CenarioAsync();
        var outra = await Equipe.CriarAsync(api);
        var agora = api.Relogio.Agora;
        // Sem o vínculo deste contato: o uso nesta empresa não pode depender dele, e a conta só pode ter um por empresa.
        if (uso is "vínculo de equipe nesta empresa" or "vínculo com outro cliente desta empresa")
            await RevogarAsync(equipe, cliente, contato.Id);
        switch (uso)
        {
            case "vínculo de equipe em outra empresa":
                await ComoEquipeAsync(outra.TenantId, conta);
                break;
            case "vínculo de equipe nesta empresa":
                await ComoEquipeAsync(equipe.TenantId, conta);
                break;
            case "vínculo com outro cliente desta empresa":
                var outroCliente = await ClienteAsync(equipe, "Oficina do Zé");
                await GravarAsync(equipe.TenantId, async db => Vinculo.Criar(
                    Guid.NewGuid(), conta, (await db.Papeis.ToListAsync()).Single(p => p.Tipo == TipoPapel.Cliente), outroCliente, EscopoPortal.Proprias));
                break;
            case "já foi da equipe desta empresa":
                await ConviteDeEquipeAceitoAsync(equipe.TenantId, conta);
                break;
            case "já foi da equipe de outra empresa":
                await ConviteDeEquipeAceitoAsync(outra.TenantId, conta);
                break;
            case "já foi de outro contato deste cliente":
                await ConviteAceitoAsync(equipe.TenantId, cliente, await ContatoAsync(equipe, cliente), conta);
                break;
            case "já foi de um contato de outro cliente":
                var oficina = await ClienteAsync(equipe, "Oficina do Zé");
                await ConviteAceitoAsync(equipe.TenantId, oficina, await ContatoAsync(equipe, oficina), conta);
                break;
            case "já foi de um contato de outra empresa":
                var deLa = await ClienteAsync(outra);
                await ConviteAceitoAsync(outra.TenantId, deLa, await ContatoAsync(outra, deLa), conta);
                break;
            case "ligada a um contato de outra empresa":
                var ligado = await ContatoAsync(outra, await ClienteAsync(outra));
                await using (var db = api.DaEquipe(outra.TenantId))
                    await db.Database.ExecuteSqlAsync($"UPDATE contatos SET usuario_id = {conta} WHERE id = {ligado}");
                break;
            case "criou uma empresa":
                await using (var db = api.DaEquipe(outra.TenantId))
                    await db.Database.ExecuteSqlAsync($"UPDATE tenants SET criado_por_usuario_id = {conta} WHERE id = {outra.TenantId}");
                break;
            case "sessão em outra empresa":
                await GravarAsync(outra.TenantId, _ => Task.FromResult(
                    SessaoConta.Abrir(conta, outra.TenantId, ("Firefox", "Linux"), agora, agora.AddDays(1))));
                break;
            case "refresh em outra empresa":
                await using (var db = api.DaEquipe(equipe.TenantId))
                    await db.Database.ExecuteSqlAsync($"UPDATE refresh_tokens SET tenant_id = {outra.TenantId} WHERE usuario_id = {conta}");
                break;
            case "aceite dos textos legais":
                await GravarAsync(equipe.TenantId, _ => Task.FromResult(
                    AceiteTexto.Registrar(conta, TipoTextoLegal.Termos, "1", "Fornecedor", FormaAceiteTexto.Aceite, agora)));
                break;
            case "agiu em outra empresa":
                await GravarAsync(outra.TenantId, _ => Task.FromResult(
                    RegistroAuditoria.Criar(outra.TenantId, conta, "cliente.importacao", null, null, null, null, agora)));
                break;
        }

        var antes = await UsuarioAsync(conta);
        WebApplication? comOperador = uso != "operador"
            ? null
            : await api.NovaApiAsync(new Dictionary<string, string?> { ["Operacao:Operadores"] = contato.Email.ToUpperInvariant() });
        using var http = comOperador?.GetTestClient() ?? api.NovoHttp();

        using var resposta = await PedirAsync(http, equipe.Dono, cliente, contato.Id);

        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        (await UsuarioAsync(conta)).Should().Be(antes).And.Contain(contato.Email);
        await equipe.EsperarAsync(HttpStatusCode.Unauthorized, HttpMethod.Get, $"{Portal}/eu", token: contato.Token);
        if (comOperador is not null)
            await comOperador.DisposeAsync();
    }

    [Fact] // F22-26, pela cadeia normal: ela foi da equipe e contato de outro cliente, e o que fez continua com o nome
    public async Task Anonimizar_ContaQueJaTeveOutrosPapeisNaEmpresa_OQueFezNelesContinuaComONome()
    {
        const string NaConta = "Mari da Padaria";
        var equipe = await Equipe.CriarAsync(api);
        var oficina = await ClienteAsync(equipe, "Oficina do Zé");
        var antigo = await ContatosDoPortal.CriarAsync(api, equipe, oficina, nome: "Marina na Oficina", nomeDaConta: NaConta);
        var conta = await ContaAsync(equipe, antigo.Token);
        var pedido = Id(await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"{Portal}/solicitacoes", new { titulo = "Elevador" }, antigo.Token));
        await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"{Portal}/solicitacoes/{pedido}/interacoes", new { texto = "Pela oficina" }, antigo.Token);
        await RevogarAsync(equipe, oficina, antigo.Id);
        api.Relogio.Agora = api.Relogio.Agora.AddMinutes(1);
        await ComoEquipeAsync(equipe.TenantId, conta);
        await ConviteDeEquipeAceitoAsync(equipe.TenantId, conta);
        var daEquipe = await EntrarNaAsync(antigo.Email, equipe.TenantId);
        var tarefa = await TarefaAsync(equipe);
        await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/tarefas/{tarefa}/comentarios", new { texto = "Pela equipe" }, daEquipe);
        await using (var db = api.DaEquipe(equipe.TenantId))
            await db.Vinculos.Where(v => v.UsuarioId == conta).ExecuteDeleteAsync();
        api.Relogio.Agora = api.Relogio.Agora.AddMinutes(1);
        var padaria = await ClienteAsync(equipe);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, padaria, nome: Nome, email: antigo.Email);

        await AnonimizarAsync(equipe, padaria, contato.Id);

        (await UsuarioAsync(conta)).Should().Contain(NaConta);
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/solicitacoes/{pedido}/interacoes"))
            .EnumerateArray().Select(i => i.GetProperty("autor").GetProperty("nome").GetString()).Should().Equal(NaConta);
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/tarefas/{tarefa}/comentarios"))
            .GetRawText().Should().Contain(NaConta);
    }

    /// <summary>
    /// A mesma conta, contato desta empresa e de outro cliente (desta ou de outra empresa), com uma mensagem em cada um. Na mesma
    /// empresa ela só tem um acesso por vez: o primeiro é revogado antes do segundo.
    /// </summary>
    private async Task<(Uso Primeiro, Uso Segundo, Guid Conta)> DoisContatosAsync(bool mesmaEmpresa)
    {
        var email = $"contato-{Guid.NewGuid():N}@bomgrao.com.br";
        var primeira = await Equipe.CriarAsync(api);
        var primeiro = await UsarAsync(primeira, "Oficina do Zé", "Marina da Oficina");
        var conta = await ContaAsync(primeira, primeiro.Contato.Token);
        if (mesmaEmpresa)
        {
            await RevogarAsync(primeira, primeiro.Cliente, primeiro.Contato.Id);
            api.Relogio.Agora = api.Relogio.Agora.AddMinutes(1);
        }

        var segundo = await UsarAsync(mesmaEmpresa ? primeira : await Equipe.CriarAsync(api), "Padaria Bom Grão", Nome);
        (await ContaAsync(segundo.Equipe, segundo.Contato.Token)).Should().Be(conta);
        return (primeiro, segundo, conta);

        async Task<Uso> UsarAsync(Equipe equipe, string nomeDoCliente, string nome)
        {
            var cliente = await ClienteAsync(equipe, nomeDoCliente);
            var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: nome, email: email);
            var pedido = Id(await equipe.EsperarAsync(
                HttpStatusCode.Created, HttpMethod.Post, $"{Portal}/solicitacoes", new { titulo = "Pedido" }, contato.Token));
            await equipe.EsperarAsync(
                HttpStatusCode.Created, HttpMethod.Post, $"{Portal}/solicitacoes/{pedido}/interacoes", new { texto = "Olá" }, contato.Token);
            return new Uso(equipe, cliente, contato, pedido);
        }
    }

    private static async Task<string?> AutorAsync(Uso uso) =>
        (await uso.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/solicitacoes/{uso.Pedido}/interacoes"))
            .EnumerateArray().Single().GetProperty("autor").GetProperty("nome").GetString();

    [Theory] // F22-83
    [InlineData(true)]
    [InlineData(false)]
    public async Task Anonimizar_OOutroContatoDaContaJaAnonimizado_ContaApagadaECadaUmComOSeuRotulo(bool mesmaEmpresa)
    {
        var (primeiro, segundo, conta) = await DoisContatosAsync(mesmaEmpresa);
        if (!mesmaEmpresa)
        {
            // O que sobra na outra empresa: sessão e refresh recentes e o login na trilha de lá.
            // Na segunda vez o login já cai nela, a última em que a conta esteve.
            await EntrarNaAsync(primeiro.Contato.Email, primeiro.Equipe.TenantId);
            await EntrarNaAsync(primeiro.Contato.Email, primeiro.Equipe.TenantId);
            await using var db = api.DaEquipe(primeiro.Equipe.TenantId);
            (await db.Set<RegistroAuditoria>().AnyAsync(r => r.UsuarioId == conta)).Should().BeTrue();
        }

        // Para a empresa ter mais de um anonimizado, e o rótulo de cada contato ser o dele.
        await AnonimizarAsync(primeiro.Equipe, primeiro.Cliente, await ContatoAsync(primeiro.Equipe, primeiro.Cliente));
        await AnonimizarAsync(primeiro.Equipe, primeiro.Cliente, primeiro.Contato.Id);
        (await UsuarioAsync(conta)).Should().Contain(primeiro.Contato.Email, "o outro contato ainda está vivo");
        if (!mesmaEmpresa)
            (await FotoDaContaAsync(api, conta)).Should().Contain(primeiro.Equipe.TenantId.ToString(), "a sessão de lá ainda não expurgou");
        var daPrimeira = await FotoAsync(api, primeiro.Equipe.TenantId);

        var resposta = await AnonimizarAsync(segundo.Equipe, segundo.Cliente, segundo.Contato.Id);

        (await FotoDaContaAsync(api, conta)).Should().BeEmpty();
        (await EntrarAsync(primeiro.Contato.Email)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await AutorAsync(primeiro)).Should().Be("Contato removido 2");
        (await AutorAsync(segundo)).Should().Be("Contato removido 1");
        if (mesmaEmpresa)
            return;
        (await FotoAsync(api, primeiro.Equipe.TenantId)).Should().Be(daPrimeira);
        var trilha = await segundo.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auditoria?tamanhoPagina=100");
        (resposta.GetRawText() + trilha.GetRawText()).Should().NotContain(primeiro.Equipe.TenantId.ToString())
            .And.NotContain(primeiro.Cliente.ToString()).And.NotContain(primeiro.Contato.Id.ToString());
    }

    /// <summary>O outro contato só está inativo, ou já foi anonimizado e a conta tem ainda outro papel naquela empresa.</summary>
    [Theory] // F22-83, F22-25, F22-26
    [InlineData("só inativo", true)]
    [InlineData("só inativo", false)]
    [InlineData("já foi da equipe de lá", false)]
    [InlineData("é da equipe de lá", false)]
    [InlineData("já foi de mais um contato de lá", false)]
    [InlineData("agiu em uma terceira empresa", false)]
    public async Task Anonimizar_OOutroContatoInativoOuComMaisUmUso_AContaFica(string uso, bool mesmaEmpresa)
    {
        var (primeiro, segundo, conta) = await DoisContatosAsync(mesmaEmpresa);
        var (la, cliente) = (primeiro.Equipe, primeiro.Cliente);
        if (uso == "só inativo")
            await la.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{cliente}/contatos/{primeiro.Contato.Id}");
        else
            await AnonimizarAsync(la, cliente, primeiro.Contato.Id);
        switch (uso)
        {
            case "já foi da equipe de lá":
                await ConviteDeEquipeAceitoAsync(la.TenantId, conta);
                break;
            case "é da equipe de lá":
                await ComoEquipeAsync(la.TenantId, conta);
                break;
            case "já foi de mais um contato de lá":
                await ConviteAceitoAsync(la.TenantId, cliente, await ContatoAsync(la, cliente), conta);
                break;
            case "agiu em uma terceira empresa":
                var terceira = (await Equipe.CriarAsync(api)).TenantId;
                await GravarAsync(terceira, _ => Task.FromResult(
                    RegistroAuditoria.Criar(terceira, conta, "cliente.importacao", null, null, null, null, api.Relogio.Agora)));
                break;
        }

        var antes = await UsuarioAsync(conta);

        await AnonimizarAsync(segundo.Equipe, segundo.Cliente, segundo.Contato.Id);

        (await UsuarioAsync(conta)).Should().Be(antes).And.Contain(segundo.Contato.Email);
    }

    [Fact] // F22-83, F22-26: indicação retirada só deixa a trilha da demonstração, e ela segura mesmo com um anonimizado lá
    public async Task Anonimizar_FoiIndicadaNaDemonstracaoOndeTambemFoiContatoAnonimizado_AContaFica()
    {
        var demonstracao = await Demonstracoes.GarantirAsync(api, await OperadorDaOperacao.TokenAsync(api));
        var (equipe, cliente, contato, conta) = await CenarioAsync();
        await GravarAsync(demonstracao, _ => Task.FromResult(
            RegistroAuditoria.Criar(demonstracao, conta, "cliente.importacao", null, null, null, null, api.Relogio.Agora)));
        await using (var db = api.DaEquipe(demonstracao))
        {
            var deLa = await db.Clientes.AsNoTracking().Include(c => c.Contatos).FirstAsync(c => c.Contatos.Any());
            var removido = deLa.Contatos[0].Id;
            await ConviteAceitoAsync(demonstracao, deLa.Id, removido, conta);
            await db.Database.ExecuteSqlAsync(
                $"UPDATE contatos SET anonimizado_em = {api.Relogio.Agora}, numero_anonimizacao = 1 WHERE id = {removido}");
        }

        await AnonimizarAsync(equipe, cliente, contato.Id);

        var depois = await UsuarioAsync(conta);
        // A demonstração é uma só para a suíte: sai com o contato mexido, e o próximo teste cria a dele.
        await Demonstracoes.ApagarAsync(api);
        depois.Should().Contain(contato.Email);
    }

    private sealed record Uso(Equipe Equipe, Guid Cliente, ContatoComAcesso Contato, Guid Pedido);

    [Fact] // F22-27
    public async Task Anonimizar_SemAcessoComOEmailDeUmaConta_AContaNaoETocada()
    {
        var (outra, _, dono, conta) = await CenarioAsync();
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var contato = await ContatoAsync(equipe, cliente, dono.Email);
        // Convite pendente também não basta: só o aceito liga a conta ao contato.
        await equipe.EsperarAsync(
            HttpStatusCode.Accepted, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos/{contato}/acesso-portal", new { escopoPortal = "PROPRIAS" });
        var antes = await FotoAsync(api, outra.TenantId, conta);

        await AnonimizarAsync(equipe, cliente, contato);

        (await FotoAsync(api, outra.TenantId, conta)).Should().Be(antes);
        await outra.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Portal}/eu", token: dono.Token);
    }

    [Fact] // F22-28
    public async Task Anonimizar_ContaApagadaOuNao_RespostaTrilhaELogIguais()
    {
        var (app, logs) = await ApiQueParaAoGravarAsync(api, _ => false, _ => Task.CompletedTask);
        await using var _ = app;
        using var http = app.GetTestClient();

        var apagada = await UmaAsync(comOutroUso: false);
        var ficou = await UmaAsync(comOutroUso: true);

        ficou.Should().Be(apagada);

        // Tudo o que sai para a empresa e para quem opera, sem os identificadores de cada caso.
        async Task<string> UmaAsync(bool comOutroUso)
        {
            var (equipe, cliente, contato, conta) = await CenarioAsync();
            if (comOutroUso)
            {
                var outra = await Equipe.CriarAsync(api);
                await ContatosDoPortal.CriarAsync(api, outra, await ClienteAsync(outra), nome: Nome, email: contato.Email);
            }

            var dono = await ContaAsync(equipe, equipe.Dono);
            using var resposta = await PedirAsync(http, equipe.Dono, cliente, contato.Id);
            resposta.StatusCode.Should().Be(HttpStatusCode.OK);
            (await FotoDaContaAsync(api, conta)).Should().Match(f => (f.Length > 0) == comOutroUso);
            var trilha = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auditoria?tamanhoPagina=100")).GetProperty("itens")
                .EnumerateArray().Select(i => string.Join(' ', i.EnumerateObject().Where(p => p.Name != "id").Select(p => p.Value.GetRawText())))
                // O relógio dos testes está parado: registros do mesmo instante saem em qualquer ordem.
                .Order(StringComparer.Ordinal);
            var ficha = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/clientes/{cliente}");
            var texto = string.Join('\n',
            [
                await resposta.Content.ReadAsStringAsync(),
                string.Join(',', resposta.Headers.Select(h => h.Key).Order()),
                string.Join('\n', ficha.EnumerateObject().Where(p => p.Name != "versao").Select(p => p.Value.GetRawText())),
                .. trilha,
                Linhas(logs)[^1],
            ]);
            foreach (var (id, qual) in new[] { (equipe.TenantId, "empresa"), (cliente, "cliente"), (contato.Id, "contato"), (dono, "dono"), (conta, "conta") })
                texto = texto.Replace(id.ToString(), qual, StringComparison.Ordinal);
            return texto.Replace(equipe.EmailDono, "e-mail do dono", StringComparison.Ordinal).Replace(contato.Email, "e-mail", StringComparison.Ordinal);
        }
    }

    [Theory] // F22-29: o aceite de outra empresa chega com a anonimização já decidida, ou termina antes de ela decidir
    [InlineData(false)]
    [InlineData(true)]
    public async Task Anonimizar_ConviteDeOutraEmpresaNoMesmoInstante_ContaComVinculoOuAceiteRecusado(bool aceiteNoMeio)
    {
        var (equipe, cliente, contato, conta) = await CenarioAsync();
        var outra = await Equipe.CriarAsync(api);
        var la = await ClienteAsync(outra);
        var convidado = await ContatoAsync(outra, la, contato.Email);
        await outra.EsperarAsync(
            HttpStatusCode.Accepted, HttpMethod.Post, $"/api/v1/clientes/{la}/contatos/{convidado}/acesso-portal", new { escopoPortal = "PROPRIAS" });
        var token = api.Emails.TokenDoConvite(contato.Email);
        Task<RespostaDaApi> AceitarAsync(HttpClient http) =>
            SegundoFatorNosTestes.PostarAsync(http, "/api/v1/auth/portal/convite", new { token, senha = ContatosDoPortal.Senha });

        RespostaDaApi aceite;
        if (aceiteNoMeio)
        {
            // Para o aceite quando ele já travou a conta e vai gravar: a anonimização espera a trava e, depois dela, vê o vínculo.
            Task<JsonElement>? anonimizacao = null;
            var (app, _) = await ApiQueParaAoGravarAsync(api, db => Entrou<Vinculo>(db), async _ =>
            {
                anonimizacao = AnonimizarAsync(equipe, cliente, contato.Id);
                await PresaAsync();
            });
            await using var _ = app;
            aceite = await AceitarAsync(app.GetTestClient());
            await anonimizacao!;
        }
        else
        {
            Task<RespostaDaApi>? aceitando = null;
            var (app, _) = await ApiQueParaAoGravarAsync(api, GravaContato, async _ =>
            {
                aceitando = AceitarAsync(api.NovoHttp());
                await PresaAsync();
            });
            await using var _ = app;
            using var resposta = await PedirAsync(app.GetTestClient(), equipe.Dono, cliente, contato.Id);
            resposta.StatusCode.Should().Be(HttpStatusCode.OK);
            aceite = await aceitando!;
        }

        ((int)aceite.Status).Should().Be(aceiteNoMeio ? 201 : 400, aceite.Texto);
        (await UsuarioAsync(conta)).Length.Should().Match(n => (n > 0) == aceiteNoMeio);
        await using var db = api.DaEquipe(outra.TenantId);
        (await db.Vinculos.CountAsync(v => v.UsuarioId == conta)).Should().Be(aceiteNoMeio ? 1 : 0);
        if (aceiteNoMeio)
            return;

        // Recusado: a conta sumiu, e o mesmo convite vale para criar outra.
        var deNovo = await SegundoFatorNosTestes.PostarAsync(
            api.NovoHttp(), "/api/v1/auth/portal/convite", new { token, nome = Nome, senha = ContatosDoPortal.Senha });
        deNovo.Status.Should().Be(HttpStatusCode.Created, deNovo.Texto);
        (await FotoDaContaAsync(api, conta)).Should().BeEmpty();
    }

    [Theory] // F22-23 na corrida (RNF-SEG-01): nada da conta fica para trás, e nenhum 500
    [InlineData("login", 401)]
    [InlineData("esqueci a senha", 202)]
    [InlineData("redefinir a senha", 401)]
    [InlineData("trocar a senha", 0)]
    [InlineData("renovar", 401)]
    [InlineData("indicar para a demonstração", 400)]
    [InlineData("login com a senha errada", 401)]
    [InlineData("login depois de uma senha errada", 401)]
    [InlineData("código do segundo fator", 401)]
    [InlineData("ligar o segundo fator", 404)]
    [InlineData("trocar de empresa", 0)]
    public async Task UsarAConta_ComAAnonimizacaoAGravar_EsperaENaoDeixaNadaDela(string acao, int status)
    {
        var (equipe, cliente, contato, conta) = await CenarioAsync();
        var operador = string.Empty;
        if (acao == "indicar para a demonstração")
        {
            operador = await OperadorDaOperacao.TokenAsync(api);
            await Demonstracoes.GarantirAsync(api, operador);
        }

        var redefinicao = string.Empty;
        if (acao == "redefinir a senha")
        {
            await SegundoFatorNosTestes.PostarAsync(api.NovoHttp(), "/api/v1/auth/senha/esqueci", new { email = contato.Email });
            redefinicao = api.Emails.TokenDe(contato.Email, "redefinicao-senha");
        }

        var desafio = string.Empty;
        var chave = string.Empty;
        if (acao == "código do segundo fator")
        {
            chave = (await SegundoFatorNosTestes.LigarAsync(api, contato.Token, ContatosDoPortal.Senha)).Chave;
            desafio = (await EntrarAsync(contato.Email)).Json.GetProperty("desafio").GetString()!;
        }

        if (acao == "login depois de uma senha errada")
            (await EntrarAsync(contato.Email, "senha-errada-comprida")).Status.Should().Be(HttpStatusCode.Unauthorized);

        var emails = api.Emails.Para(contato.Email).Count;
        Task<RespostaDaApi>? outra = null;
        var (app, _) = await ApiQueParaAoGravarAsync(api, GravaContato, async _ =>
        {
            outra = AgirAsync();
            // Com falha a zerar, quem espera é o UPDATE da contagem, antes da trava.
            await PresaAsync(acao == "login depois de uma senha errada" ? "usuarios" : "usuarios%FOR UPDATE");
        });
        await using var _ = app;

        using (var resposta = await PedirAsync(app.GetTestClient(), equipe.Dono, cliente, contato.Id))
            resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        var feita = await outra!;

        if (status > 0)
            ((int)feita.Status).Should().Be(status, feita.Texto);
        else
            ((int)feita.Status).Should().BeInRange(400, 499, feita.Texto);
        (await FotoDaContaAsync(api, conta)).Should().BeEmpty();
        api.Emails.Para(contato.Email).Should().HaveCount(emails);
        await using var db = api.DaEquipe(equipe.TenantId);
        (await db.Vinculos.IgnoreQueryFilters().CountAsync(v => v.UsuarioId == conta)).Should().Be(0);

        async Task<RespostaDaApi> AgirAsync()
        {
            switch (acao)
            {
                case "login":
                case "login depois de uma senha errada":
                    return await EntrarAsync(contato.Email);
                case "login com a senha errada":
                    return await EntrarAsync(contato.Email, "senha-errada-comprida");
                case "código do segundo fator":
                    return await SegundoFatorNosTestes.PostarAsync(
                        api.NovoHttp(), "/api/v1/auth/login/codigo", new { desafio, codigo = SegundoFatorNosTestes.CodigoDe(api, chave, 0) });
                case "ligar o segundo fator":
                    return await SegundoFatorNosTestes.PostarAsync(
                        api.NovoHttp(), "/api/v1/auth/conta/segundo-fator/ativacao", new { senha = ContatosDoPortal.Senha }, contato.Token);
                case "trocar de empresa":
                    return await SegundoFatorNosTestes.PostarAsync(
                        api.NovoHttp(), "/api/v1/auth/tenant-ativo", new { tenantId = equipe.TenantId }, contato.Token, contato.Refresh);
                case "esqueci a senha":
                    return await SegundoFatorNosTestes.PostarAsync(api.NovoHttp(), "/api/v1/auth/senha/esqueci", new { email = contato.Email });
                case "redefinir a senha":
                    return await SegundoFatorNosTestes.PostarAsync(
                        api.NovoHttp(), "/api/v1/auth/senha/redefinir", new { token = redefinicao, novaSenha = "outra-senha-comprida" });
                case "trocar a senha":
                    return await SegundoFatorNosTestes.PostarAsync(
                        api.NovoHttp(), "/api/v1/auth/conta/senha", new { senhaAtual = ContatosDoPortal.Senha, senhaNova = "outra-senha-comprida" }, contato.Token);
                case "renovar":
                    return await SegundoFatorNosTestes.PostarAsync(api.NovoHttp(), "/api/v1/auth/refresh", null, refresh: contato.Refresh);
                default:
                    using (var indicacao = await Demonstracoes.EnviarAsync(
                        api, HttpMethod.Post, $"{Demonstracoes.Rota}/indicacoes", operador, new { email = contato.Email }))
                        return new RespostaDaApi(indicacao.StatusCode, await indicacao.Content.ReadAsStringAsync(), null);
            }
        }
    }

    [Fact] // F22-25 na corrida: a indicação para a demonstração, que termina primeiro, segura a conta
    public async Task IndicarParaADemonstracao_ComAAnonimizacaoAEsperar_AContaFica()
    {
        var operador = await OperadorDaOperacao.TokenAsync(api);
        var demonstracao = await Demonstracoes.GarantirAsync(api, operador);
        var (equipe, cliente, contato, conta) = await CenarioAsync();
        Task<JsonElement>? anonimizacao = null;
        var (app, _) = await ApiQueParaAoGravarAsync(api, db => Entrou<Vinculo>(db), async _ =>
        {
            anonimizacao = AnonimizarAsync(equipe, cliente, contato.Id);
            await PresaAsync();
        });
        await using var _ = app;

        using (var indicacao = await OperadorDaOperacao.EnviarAsync(
            app.GetTestClient(), HttpMethod.Post, $"{Demonstracoes.Rota}/indicacoes", operador, JsonContent.Create(new { email = contato.Email })))
            indicacao.StatusCode.Should().Be(HttpStatusCode.OK, await indicacao.Content.ReadAsStringAsync());
        await anonimizacao!;

        (await UsuarioAsync(conta)).Should().NotBeEmpty();
        await using var db = api.DaEquipe(demonstracao);
        (await db.Vinculos.CountAsync(v => v.UsuarioId == conta)).Should().Be(1);
    }

    [Fact] // F22-23, F22-29: tudo ao mesmo tempo, disputando de verdade no banco
    public async Task Anonimizar_JuntoDeLoginERedefinicaoEAceite_Nunca500NemNadaOrfao()
    {
        for (var rodada = 0; rodada < 5; rodada++)
        {
            var (equipe, cliente, contato, conta) = await CenarioAsync();
            var outra = await Equipe.CriarAsync(api);
            var la = await ClienteAsync(outra);
            var convidado = await ContatoAsync(outra, la, contato.Email);
            await outra.EsperarAsync(
                HttpStatusCode.Accepted, HttpMethod.Post, $"/api/v1/clientes/{la}/contatos/{convidado}/acesso-portal", new { escopoPortal = "PROPRIAS" });
            var token = api.Emails.TokenDoConvite(contato.Email);

            var respostas = await Task.WhenAll(
                AnonimizarPelaRotaAsync(),
                EntrarAsync(contato.Email),
                SegundoFatorNosTestes.PostarAsync(api.NovoHttp(), "/api/v1/auth/senha/esqueci", new { email = contato.Email }),
                SegundoFatorNosTestes.PostarAsync(api.NovoHttp(), "/api/v1/auth/refresh", null, refresh: contato.Refresh),
                SegundoFatorNosTestes.PostarAsync(api.NovoHttp(), "/api/v1/auth/portal/convite", new { token, senha = ContatosDoPortal.Senha }));

            respostas.Should().OnlyContain(r => (int)r.Status < 500);
            respostas[0].Status.Should().Be(HttpStatusCode.OK);
            await using var db = api.DaEquipe(outra.TenantId);
            var comVinculo = await db.Vinculos.AnyAsync(v => v.UsuarioId == conta);
            var foto = await FotoDaContaAsync(api, conta);
            if (foto.Length == 0)
                comVinculo.Should().BeFalse("nunca há vínculo sem conta");
            else
                foto.Should().Contain("conta {", "nada da conta fica sem ela");

            async Task<RespostaDaApi> AnonimizarPelaRotaAsync()
            {
                using var resposta = await equipe.EnviarAsync(HttpMethod.Post, Rota(cliente, contato.Id));
                return new RespostaDaApi(resposta.StatusCode, await resposta.Content.ReadAsStringAsync(), null);
            }
        }
    }

    private static bool Entrou<T>(DbContext db)
        where T : class => db.ChangeTracker.Entries<T>().Any(e => e.State == EntityState.Added);

    [Theory] // F22-29, com convite para a equipe de outra empresa
    [InlineData(false)]
    [InlineData(true)]
    public async Task Anonimizar_ConviteDeEquipeDeOutraEmpresaNoMesmoInstante_ContaComVinculoOuAceiteRecusado(bool aceiteNoMeio)
    {
        var (equipe, cliente, contato, conta) = await CenarioAsync();
        var outra = await Equipe.CriarAsync(api);
        var papel = (await outra.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/papeis"))
            .EnumerateArray().First(p => p.GetProperty("nome").GetString() == "Membro").GetProperty("id").GetGuid();
        await outra.EsperarAsync(HttpStatusCode.Accepted, HttpMethod.Post, "/api/v1/convites", new { email = contato.Email, papelId = papel });
        var token = api.Emails.TokenDoConviteEquipe(contato.Email);
        Task<RespostaDaApi> AceitarAsync(HttpClient http) =>
            SegundoFatorNosTestes.PostarAsync(http, "/api/v1/auth/convite", new
            {
                token, senha = ContatosDoPortal.Senha,
                versaoTermos = TextosLegais.VersaoTermos, versaoPrivacidade = TextosLegais.VersaoPrivacidade,
            });

        RespostaDaApi aceite;
        if (aceiteNoMeio)
        {
            Task<JsonElement>? anonimizacao = null;
            var (app, _) = await ApiQueParaAoGravarAsync(api, db => Entrou<Vinculo>(db), async _ =>
            {
                anonimizacao = AnonimizarAsync(equipe, cliente, contato.Id);
                await PresaAsync();
            });
            await using var _ = app;
            aceite = await AceitarAsync(app.GetTestClient());
            anonimizacao.Should().NotBeNull("o aceite tem de chegar à gravação: {0}", aceite.Texto);
            await anonimizacao!;
        }
        else
        {
            Task<RespostaDaApi>? aceitando = null;
            var (app, _) = await ApiQueParaAoGravarAsync(api, GravaContato, async _ =>
            {
                aceitando = AceitarAsync(api.NovoHttp());
                await PresaAsync();
            });
            await using var _ = app;
            using var resposta = await PedirAsync(app.GetTestClient(), equipe.Dono, cliente, contato.Id);
            resposta.StatusCode.Should().Be(HttpStatusCode.OK, await resposta.Content.ReadAsStringAsync());
            aceite = await aceitando!;
        }

        ((int)aceite.Status).Should().Be(aceiteNoMeio ? 201 : 400, aceite.Texto);
        if (!aceiteNoMeio)
            aceite.Campo("senha").Should().NotBeNull("é a recusa da conta que sumiu, não outra: {0}", aceite.Texto);
        (await UsuarioAsync(conta)).Length.Should().Match(n => (n > 0) == aceiteNoMeio);
        await using var db = api.DaEquipe(outra.TenantId);
        (await db.Vinculos.CountAsync(v => v.UsuarioId == conta)).Should().Be(aceiteNoMeio ? 1 : 0);
    }

    /// <summary>
    /// Cada uma, antes da trava, veria o outro contato ainda vivo: sem travar e reler, as duas deixariam a conta para sempre.
    /// </summary>
    [Theory] // F22-83
    [InlineData(true)]
    [InlineData(false)]
    public async Task Anonimizar_OsDoisContatosDaContaAoMesmoTempo_AsDuasValemEAContaSai(bool mesmaEmpresa)
    {
        var (primeiro, segundo, conta) = await DoisContatosAsync(mesmaEmpresa);
        Task<JsonElement>? outra = null;
        var (app, _) = await ApiQueParaAoGravarAsync(api, GravaContato, async _ =>
        {
            outra = AnonimizarAsync(primeiro.Equipe, primeiro.Cliente, primeiro.Contato.Id);
            await PresaAsync();
        });
        await using var _ = app;

        using (var resposta = await PedirAsync(app.GetTestClient(), segundo.Equipe.Dono, segundo.Cliente, segundo.Contato.Id))
            resposta.StatusCode.Should().Be(HttpStatusCode.OK, await resposta.Content.ReadAsStringAsync());
        await outra!;

        (await FotoDaContaAsync(api, conta)).Should().BeEmpty();
    }

    [Fact] // F22-28: no log que a produção escreve, nada diz que a conta saiu; o comando do EF existe, mas não passa
    public async Task Anonimizar_ContaApagada_NenhumaLinhaDoConsoleFalaDaTabelaDeContas()
    {
        var (equipe, cliente, contato, conta) = await CenarioAsync();
        var (app, logs) = await ApiQueParaAoGravarAsync(api, _ => false, _ => Task.CompletedTask);
        await using var _ = app;
        using (var resposta = await PedirAsync(app.GetTestClient(), equipe.Dono, cliente, contato.Id))
            resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        (await FotoDaContaAsync(api, conta)).Should().BeEmpty();

        using var console = new LoggerFactory(
            app.Services.GetServices<ILoggerProvider>().OfType<ConsoleLoggerProvider>(),
            app.Services.GetRequiredService<IOptionsMonitor<LoggerFilterOptions>>());
        Expression<Func<JsonElement, bool>> fala = linha => linha.GetProperty("message").GetString()!.Contains("usuarios", StringComparison.Ordinal);
        var todas = logs.Linhas.ToList();
        var doConsole = todas.Where(l => console.CreateLogger(l.GetProperty("categoria").GetString()!)
            .IsEnabled(Nivel(l.GetProperty("severity").GetString()!))).ToList();

        todas.Should().Contain(fala, "sem isso o teste não prova nada");
        doConsole.Should().Contain(l => l.GetProperty("eventId").GetInt32() == 700)
            .And.NotContain(fala);


        static LogLevel Nivel(string severidade) => severidade switch
        {
            "DEBUG" => LogLevel.Debug,
            "INFO" => LogLevel.Information,
            "WARNING" => LogLevel.Warning,
            "ERROR" => LogLevel.Error,
            _ => LogLevel.Critical,
        };
    }

    /// <summary>Espera alguém ficar preso na trava da conta. Pela condição no Postgres, não por tempo; o limite só protege a suíte.</summary>
    private async Task PresaAsync(string consulta = "usuarios%FOR UPDATE")
    {
        var padrao = $"%{consulta}%";
        var limite = DateTimeOffset.UtcNow.AddSeconds(30);
        await using var db = api.DaEquipe(Guid.NewGuid());
        while (!await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (SELECT 1 FROM pg_stat_activity
             WHERE cardinality(pg_blocking_pids(pid)) > 0 AND query LIKE {padrao}) AS "Value"
            """).SingleAsync())
        {
            if (DateTimeOffset.UtcNow > limite)
                throw new TimeoutException("Ninguém ficou preso na trava da conta.");
            await Task.Yield();
        }
    }

    /// <summary>A linha da conta, com a versão; vazia se ela não existe.</summary>
    private async Task<string> UsuarioAsync(Guid conta) =>
        (await FotoDaContaAsync(api, conta)).Split('\n').SingleOrDefault(l => l.StartsWith("conta ", StringComparison.Ordinal)) ?? string.Empty;

    /// <summary>Uma sessão da conta aberta na empresa dada.</summary>
    private async Task<string> EntrarNaAsync(string email, Guid tenantId)
    {
        var login = await EntrarAsync(email);
        login.Status.Should().Be(HttpStatusCode.OK, login.Texto);
        var troca = await SegundoFatorNosTestes.PostarAsync(
            api.NovoHttp(), "/api/v1/auth/tenant-ativo", new { tenantId }, login.Token, login.Refresh);
        troca.Status.Should().Be(HttpStatusCode.OK, troca.Texto);
        return troca.Token;
    }

    private static async Task<Guid> ContatoAsync(Equipe equipe, Guid cliente, string? email = null) =>
        Id(await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos",
            new { nome = "Rita Alves", email = email ?? $"rita-{Guid.NewGuid():N}@bomgrao.com.br" }));

    private async Task GravarAsync<T>(Guid tenantId, Func<AcorduDbContext, Task<T>> criar)
        where T : class
    {
        await using var db = api.DaEquipe(tenantId);
        db.Add(await criar(db));
        await db.SaveChangesAsync();
    }

    private Task ComoEquipeAsync(Guid tenantId, Guid conta) => GravarAsync(tenantId, async db =>
        Vinculo.Criar(Guid.NewGuid(), conta, (await db.Papeis.ToListAsync()).Single(p => p.EhDono)));

    private Task ConviteDeEquipeAceitoAsync(Guid tenantId, Guid conta) => GravarAsync(tenantId, async db =>
    {
        var convite = ConviteEquipe.Criar(
            Guid.NewGuid(), "ex@bomgrao.com.br", (await db.Papeis.ToListAsync()).Single(p => p.EhDono), Guid.NewGuid(), api.Relogio.Agora);
        convite.Aceitar(convite.GerarToken(api.Relogio.Agora), conta, api.Relogio.Agora);
        convite.LimparEventos();
        return convite;
    });

    private Task ConviteAceitoAsync(Guid tenantId, Guid cliente, Guid contato, Guid conta) => GravarAsync(tenantId, _ =>
    {
        var convite = ConvitePortal.Criar(Guid.NewGuid(), tenantId, cliente, contato, EscopoPortal.Proprias, api.Relogio.Agora);
        convite.Aceitar(convite.GerarToken(api.Relogio.Agora), conta, api.Relogio.Agora);
        convite.LimparEventos();
        return Task.FromResult(convite);
    });

    private static string SemRastro(JsonElement problema) => string.Join('\n', problema.EnumerateObject()
        .Where(p => p.Name is not ("traceId" or "instance")).Select(p => $"{p.Name}={p.Value.GetRawText()}"));
}
