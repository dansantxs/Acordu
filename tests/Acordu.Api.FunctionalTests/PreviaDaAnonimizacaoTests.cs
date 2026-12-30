using System.Net;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using static Acordu.Api.FunctionalTests.Apoio.Anonimizacao;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F22, F22d (F22-56 a F22-58, F22-75 a F22-78, F22-28; design D7; contrato §4.2): a prévia que a confirmação mostra antes
/// de anonimizar um contato.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class PreviaDaAnonimizacaoTests(ApiFixture api)
{
    private const string Nome = "Marina Souza";

    private static string NovoEmail() => $"marina-{Guid.NewGuid():N}@bomgrao.com.br";

    private static async Task<Guid> ContatoAsync(Equipe equipe, Guid cliente, string email, string nome = Nome) =>
        Id(await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos", new { nome, email }));

    private static async Task InativarAsync(Equipe equipe, Guid cliente, Guid? contato = null) =>
        await equipe.EsperarAsync(
            HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{cliente}{(contato is { } c ? $"/contatos/{c}" : "")}");

    private static async Task<Guid> PedidoAsync(Equipe equipe, Guid cliente, Guid contato) =>
        Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/solicitacoes", new
        {
            clienteId = cliente, contatoId = contato, titulo = "Trocar a logo do site", prioridade = "MEDIA",
        }));

    private async Task EscreverAsync(Equipe equipe, string email)
    {
        var destino = await EntradaPorEmail.EnderecoAsync(api, equipe.TenantId);
        await EntradaPorEmail.EntregarAsync(
            api, destino, EntradaPorEmail.Mime(email, "Orçamento", EntradaPorEmail.NovoMessageId(), para: destino), email, "fail");
    }

    private static Task<JsonElement> PreviaAsync(Equipe equipe, Guid cliente, Guid contato) =>
        equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota(cliente, contato));

    private static List<(string Cliente, Guid Id, bool Ativo)> Outros(JsonElement previa) =>
    [
        .. previa.GetProperty("outrosCadastros").EnumerateArray().Select(o => (
            o.GetProperty("cliente").GetProperty("nome").GetString()!, Id(o.GetProperty("cliente")), o.GetProperty("ativo").GetBoolean())),
    ];

    [Fact] // F22-56
    public async Task Previa_SolicitacoesEmTodosOsStatus_ContaSoAsEmAbertoDoContato()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var contato = await ContatoAsync(equipe, cliente, NovoEmail());
        var colega = await ContatoAsync(equipe, cliente, NovoEmail(), "Rita Alves");
        string[] status = ["ABERTA", "EM_ANDAMENTO", "AGUARDANDO_CLIENTE", "AGUARDANDO_TERCEIRO", "RESOLVIDA", "FECHADA", "CANCELADA"];
        Enum.GetNames<Domain.Enums.StatusSolicitacao>().Should().HaveCount(status.Length, "status novo precisa de uma decisão aqui");
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            foreach (var s in status)
            {
                var pedido = await PedidoAsync(equipe, cliente, contato);
                await db.Database.ExecuteSqlAsync($"UPDATE solicitacoes SET status = {s} WHERE id = {pedido}");
            }
        }

        await PedidoAsync(equipe, cliente, colega);
        await SolicitacaoAsync(equipe, cliente);

        (await PreviaAsync(equipe, cliente, contato)).GetProperty("solicitacoesEmAberto").GetInt32().Should().Be(4);
        (await PreviaAsync(equipe, cliente, colega)).GetProperty("solicitacoesEmAberto").GetInt32().Should().Be(1);
    }

    [Fact] // F22-57
    public async Task Previa_ItensDaTriagem_SoOsDoEmailDeleNestaEmpresa()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        await EntradaPorEmail.LigarAsync(equipe);
        await EntradaPorEmail.LigarAsync(outra);
        var cliente = await ClienteAsync(equipe);
        var email = NovoEmail();
        var contato = await ContatoAsync(equipe, cliente, email);
        await EscreverAsync(equipe, email);
        await EscreverAsync(equipe, email.ToUpperInvariant());
        await EscreverAsync(equipe, NovoEmail());
        await EscreverAsync(outra, email);

        var previa = await PreviaAsync(equipe, cliente, contato);

        previa.GetProperty("itensNaTriagem").GetInt32().Should().Be(2);
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/triagem-email")).GetProperty("total").GetInt32().Should().Be(3);
    }

    [Fact] // F22-58, F22-28 (isolamento entre empresas)
    public async Task Previa_MesmoEmailEmOutrosCadastros_ListaOsDaEmpresaENuncaOsDeOutra()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var email = NovoEmail();
        await InativarAsync(equipe, cliente, await ContatoAsync(equipe, cliente, email, "Marina S."));
        var contato = await ContatoAsync(equipe, cliente, email);
        var ativo = await ClienteAsync(equipe, "Academia Vigor");
        await ContatoAsync(equipe, ativo, email.ToUpperInvariant());
        var inativo = await ClienteAsync(equipe, "Bar do Porto");
        await InativarAsync(equipe, inativo, await ContatoAsync(equipe, inativo, email));
        var doInativo = await ClienteAsync(equipe, "Cartório Central");
        await ContatoAsync(equipe, doInativo, email);
        await InativarAsync(equipe, doInativo);
        var doAnonimizado = await ClienteAsync(equipe, "Doceria Fina");
        await AnonimizarAsync(equipe, doAnonimizado, await ContatoAsync(equipe, doAnonimizado, email));
        await ContatoAsync(equipe, doAnonimizado, NovoEmail(), Nome);
        var outra = await Equipe.CriarAsync(api);
        await ContatoAsync(outra, await ClienteAsync(outra, "Cliente de outra empresa"), email);

        var previa = await PreviaAsync(equipe, cliente, contato);

        Outros(previa).Should().Equal(
            ("Academia Vigor", ativo, true), ("Bar do Porto", inativo, false), ("Cartório Central", doInativo, true),
            ("Padaria Bom Grão", cliente, false));
        previa.GetRawText().Should().NotContain("outra empresa").And.NotContain(email).And.NotContain(Nome);
    }

    [Theory] // F22-28, F22-54: com a conta usada em outra empresa ou só aqui, a prévia é a mesma
    [InlineData(false)]
    [InlineData(true)]
    public async Task Previa_ContaDoPortalComOuSemOutroUso_NadaNaRespostaDiz(bool outroUso)
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: Nome);
        if (outroUso)
        {
            var outra = await Equipe.CriarAsync(api);
            await ContatosDoPortal.CriarAsync(api, outra, await ClienteAsync(outra), nome: Nome, email: contato.Email);
        }

        (await PreviaAsync(equipe, cliente, contato.Id)).GetRawText()
            .Should().Be("""{"solicitacoesEmAberto":0,"itensNaTriagem":0,"outrosCadastros":[]}""");
    }

    [Fact] // F22-57, F22-58: o e-mail vazio não casa com o de ninguém
    public async Task Previa_ContatoSemEmail_NaoListaTriagemNemCadastros()
    {
        var equipe = await Equipe.CriarAsync(api);
        await EntradaPorEmail.LigarAsync(equipe);
        var cliente = await ClienteAsync(equipe);
        var contato = await ContatoAsync(equipe, cliente, NovoEmail());
        var outro = await ContatoAsync(equipe, await ClienteAsync(equipe, "Academia Vigor"), NovoEmail());
        await PedidoAsync(equipe, cliente, contato);
        await EscreverAsync(equipe, NovoEmail());
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            await db.Database.ExecuteSqlAsync($"UPDATE contatos SET email = '' WHERE id IN ({contato}, {outro})");
            await db.Database.ExecuteSqlAsync($"UPDATE itens_triagem_email SET remetente_email = '' WHERE tenant_id = {equipe.TenantId}");
        }

        (await PreviaAsync(equipe, cliente, contato)).GetRawText()
            .Should().Be("""{"solicitacoesEmAberto":1,"itensNaTriagem":0,"outrosCadastros":[]}""");
    }

    [Fact] // F22-75, F22-76
    public async Task Previa_LeitorOuContatoDoPortal_403SemOsDados()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: Nome);
        var solicitacao = await PedidoAsync(equipe, cliente, contato.Id);
        await ContatoAsync(equipe, await ClienteAsync(equipe, "Academia Vigor"), contato.Email);
        var link = (await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/acessos-portal", new { contatoId = contato.Id }))
            .GetProperty("link").GetString()!.Split('/')[^1];
        var sessaoDeLink = (await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Post, "/api/v1/auth/portal/link", new { token = link })).GetProperty("accessToken").GetString()!;

        foreach (var token in new[] { await equipe.ComPapelAsync(Papel.NomeLeitor), contato.Token, sessaoDeLink })
        {
            var recusa = await equipe.EsperarAsync(HttpStatusCode.Forbidden, HttpMethod.Get, Rota(cliente, contato.Id), token: token);
            recusa.GetProperty("type").GetString().Should().EndWith("/sem-permissao");
            recusa.GetRawText().Should().NotContain("solicitacoesEmAberto").And.NotContain("itensNaTriagem").And.NotContain("Academia Vigor");
        }
    }

    [Fact] // F22-77 (isolamento entre empresas e entre clientes)
    public async Task Previa_DeOutraEmpresaOuDeOutroCliente_404IgualAoInexistente()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var deOutroCliente = await ContatoAsync(equipe, await ClienteAsync(equipe, "Oficina do Zé"), NovoEmail());
        var outra = await Equipe.CriarAsync(api);
        var clienteDeLa = await ClienteAsync(outra);
        var deLa = await ContatoAsync(outra, clienteDeLa, NovoEmail());

        var clienteInexistente = await RecusaAsync(Guid.NewGuid(), Guid.NewGuid());
        var contatoInexistente = await RecusaAsync(cliente, Guid.NewGuid());

        (await RecusaAsync(clienteDeLa, deLa)).Should().Be(clienteInexistente);
        (await RecusaAsync(cliente, deLa)).Should().Be(contatoInexistente);
        (await RecusaAsync(cliente, deOutroCliente)).Should().Be(contatoInexistente);

        async Task<string> RecusaAsync(Guid c, Guid contato) => string.Join('\n',
            (await equipe.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Get, Rota(c, contato))).EnumerateObject()
                .Where(p => p.Name is not ("traceId" or "instance")).Select(p => $"{p.Name}={p.Value.GetRawText()}"));
    }

    [Theory] // F22-78
    [InlineData("TESTE")]
    [InlineData("VENCIDA")]
    [InlineData("CANCELADA")]
    public async Task Previa_PedidaSemConfirmar_RespondeENadaEGravado(string situacao)
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente, nome: Nome);
        await PedidoAsync(equipe, cliente, contato.Id);
        var conta = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu", token: contato.Token))
            .GetProperty("usuarioId").GetGuid();
        if (situacao != "TESTE")
        {
            var desde = api.Relogio.Agora.ToUniversalTime();
            await using var db = api.DaEquipe(equipe.TenantId);
            await db.Database.ExecuteSqlAsync(
                $"UPDATE tenants SET situacao = {situacao}, somente_leitura_desde = {desde} WHERE id = {equipe.TenantId}");
        }

        var antes = await FotoAsync(api, equipe.TenantId, conta);

        (await PreviaAsync(equipe, cliente, contato.Id)).GetProperty("solicitacoesEmAberto").GetInt32().Should().Be(1);

        (await FotoAsync(api, equipe.TenantId, conta)).Should().Be(antes);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/portal/eu", token: contato.Token);
    }

    [Theory] // F22-53: a ação existe também no contato inativo e no cliente inativo, e a janela depende da prévia
    [InlineData(false)]
    [InlineData(true)]
    public async Task Previa_ContatoOuClienteInativo_Responde(bool clienteInativo)
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var contato = await ContatoAsync(equipe, cliente, NovoEmail());
        await PedidoAsync(equipe, cliente, contato);
        await InativarAsync(equipe, cliente, clienteInativo ? null : contato);

        (await PreviaAsync(equipe, cliente, contato)).GetProperty("solicitacoesEmAberto").GetInt32().Should().Be(1);
    }

    [Fact] // Design D7: não há o que confirmar
    public async Task Previa_ContatoJaAnonimizado_422()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var contato = await ContatoAsync(equipe, cliente, NovoEmail());
        await AnonimizarAsync(equipe, cliente, contato);

        var recusa = await equipe.EsperarAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Get, Rota(cliente, contato));

        recusa.GetProperty("type").GetString().Should().EndWith("/transicao-invalida");
    }
}
