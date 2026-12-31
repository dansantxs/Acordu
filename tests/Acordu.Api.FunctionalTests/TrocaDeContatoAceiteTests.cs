using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;
using static Acordu.Api.FunctionalTests.Apoio.TrocaDeContato;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F23, F23a: o que o "então" pede além do caso principal (F23-64, F23-68, F23-73, F23-81, F23-83, F23-85) e as
/// corridas com o link gerado à mão e com o corte do antigo (inativação, anonimização, cliente inativo).
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class TrocaDeContatoAceiteTests(ApiFixture api)
{
    private sealed record Cenario(Equipe Equipe, Guid Cliente, Guid Antigo, Guid Novo, Guid Solicitacao);

    private async Task<Cenario> CenarioAsync()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var antigo = await ContatoAsync(equipe, cliente, "Carlos Prado");
        var novo = await ContatoAsync(equipe, cliente, "Bia Lima");
        return new Cenario(equipe, cliente, antigo.Id, novo.Id, await SolicitacaoDeAsync(equipe, cliente, antigo.Id));
    }

    private async Task<string> LinhaAsync(Cenario c)
    {
        await using var db = api.DaEquipe(c.Equipe.TenantId);
        return await db.Database.SqlQuery<string>($"""
            SELECT (to_jsonb(s) - 'contato_id' - 'contato_trocado_em')::text AS "Value" FROM solicitacoes s WHERE s.id = {c.Solicitacao}
            """).SingleAsync();
    }

    [Theory] // F23-64: coluna a coluna no banco, com responsável, contrato, SLA e, na resolvida, a data de que sai o prazo
    [InlineData(StatusSolicitacao.Aberta)]
    [InlineData(StatusSolicitacao.EmAndamento)]
    [InlineData(StatusSolicitacao.AguardandoCliente)]
    [InlineData(StatusSolicitacao.AguardandoTerceiro)]
    [InlineData(StatusSolicitacao.Resolvida)]
    public async Task Trocar_ComResponsavelEContrato_NenhumaOutraColunaDaSolicitacaoMuda(StatusSolicitacao status)
    {
        var equipe = await Equipe.CriarAsync(api);
        var eu = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu")).GetProperty("usuarioId").GetGuid();
        var cliente = await ClienteAsync(equipe);
        var antigo = await ContatoAsync(equipe, cliente, "Carlos Prado");
        var novo = await ContatoAsync(equipe, cliente, "Bia Lima");
        var solicitacao = Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/solicitacoes", new
        {
            clienteId = cliente,
            contatoId = antigo.Id,
            contratoId = await ContratoAsync(equipe, cliente),
            responsavelId = eu,
            titulo = "Trocar a logo do site",
            prioridade = "ALTA",
        }));
        await PorEmAsync(equipe, solicitacao, status);
        var c = new Cenario(equipe, cliente, antigo.Id, novo.Id, solicitacao);
        var antes = await LinhaAsync(c);
        antes.Should().Contain(eu.ToString());

        await TrocarAsync(equipe, solicitacao, novo.Id);

        (await LinhaAsync(c)).Should().Be(antes);
    }

    private static string SemRastro(JsonElement problema)
    {
        var objeto = JsonNode.Parse(problema.GetRawText())!.AsObject();
        objeto.Remove("traceId");
        objeto.Remove("instance");
        return objeto.ToJsonString();
    }

    private async Task<Resposta> TentarAsync(Guid solicitacao, Guid contato, string token)
    {
        using var http = api.NovoHttp();
        return await PedirAsync(http, HttpMethod.Put, Rota(solicitacao), token, new { contatoId = contato });
    }

    [Fact] // F23-68: o corpo inteiro, e não só a mensagem, é o mesmo para quem existe em outro lugar e para quem não existe
    public async Task Trocar_ContatoDeFora_CorpoDaRespostaIgualAoDoInexistente()
    {
        var c = await CenarioAsync();
        var inativo = await ContatoAsync(c.Equipe, c.Cliente, "Davi Rocha");
        await c.Equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{c.Cliente}/contatos/{inativo.Id}");
        var deOutroCliente = await ContatoAsync(c.Equipe, await ClienteAsync(c.Equipe, "Oficina do Zé"), "Fábio Reis");
        var outra = await Equipe.CriarAsync(api);
        var deOutraEmpresa = await ContatoAsync(outra, await ClienteAsync(outra), "Gil Torres");

        var inexistente = SemRastro((await TentarAsync(c.Solicitacao, Guid.NewGuid(), c.Equipe.Dono)).Corpo);

        foreach (var contato in new[] { inativo.Id, deOutroCliente.Id, deOutraEmpresa.Id })
            SemRastro((await TentarAsync(c.Solicitacao, contato, c.Equipe.Dono)).Corpo).Should().Be(inexistente);
    }

    [Fact] // F23-73
    public async Task Trocar_SolicitacaoDeOutraEmpresa_CorpoIgualAoDaInexistente()
    {
        var c = await CenarioAsync();
        var outra = await Equipe.CriarAsync(api);

        var deOutra = await TentarAsync(c.Solicitacao, c.Novo, outra.Dono);
        var inexistente = await TentarAsync(Guid.NewGuid(), c.Novo, outra.Dono);

        deOutra.Status.Should().Be(HttpStatusCode.NotFound);
        SemRastro(deOutra.Corpo).Should().Be(SemRastro(inexistente.Corpo));
    }

    private async Task<Guid> EntregaAsync(Equipe equipe, Guid solicitacao)
    {
        using var http = api.NovoHttp();
        using var corpo = ComAnexo("Entrega");
        corpo.Add(new StringContent("EXTERNA"), "visibilidade");
        var resposta = await PedirAsync(http, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/interacoes", equipe.Dono, corpo);
        var anexo = Id(resposta.Corpo.GetProperty("anexos")[0]);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Put, $"/api/v1/anexos/{anexo}/entrega");
        return anexo;
    }

    [Theory] // F23-81 e F23-83: o link aberto ou não, a sessão dele em todas as leituras, e a entrega sem leitura nova
    [InlineData(true)]
    [InlineData(false)]
    public async Task Trocar_LinkDoAntigoAbertoOuNao_NadaMaisELidoNemFicaLeitura(bool aberto)
    {
        var c = await CenarioAsync();
        var anexo = await EntregaAsync(c.Equipe, c.Solicitacao);
        var emitido = await c.Equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/solicitacoes/{c.Solicitacao}/acessos-portal",
            new { contatoId = c.Antigo, enviarEmail = false });
        var segredo = emitido.GetProperty("link").GetString()!.Split("/portal/l/")[1];
        string? sessao = null;
        if (aberto)
        {
            sessao = (await AbrirLinkAsync(api, segredo)).Corpo.GetProperty("accessToken").GetString();
            await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Portal}/solicitacoes/{c.Solicitacao}", token: sessao);
        }

        await TrocarAsync(c.Equipe, c.Solicitacao, c.Novo);

        (await AbrirLinkAsync(api, segredo)).Status.Should().Be(HttpStatusCode.Unauthorized);
        if (sessao is not null)
        {
            foreach (var rota in new[] { $"/solicitacoes/{c.Solicitacao}", $"/solicitacoes/{c.Solicitacao}/interacoes", $"/anexos/{anexo}/download" })
                await c.Equipe.EsperarAsync(HttpStatusCode.Unauthorized, HttpMethod.Get, Portal + rota, token: sessao);
        }

        var entrega = await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/anexos/{anexo}/entrega");
        entrega.GetProperty("primeiraLeitura").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact] // F23-81: a entrega não lida, pela conta do antigo: 404 e continua não lida
    public async Task Trocar_EntregaNaoLida_ContaDoAntigoRecebe404ENadaEMarcado()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var antigo = await ContatosDoPortal.CriarAsync(api, equipe, cliente, "PROPRIAS");
        var novo = await ContatoAsync(equipe, cliente, "Bia Lima");
        var solicitacao = await SolicitacaoDeAsync(equipe, cliente, antigo.Id);
        var anexo = await EntregaAsync(equipe, solicitacao);

        await TrocarAsync(equipe, solicitacao, novo.Id);

        await equipe.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Get, $"{Portal}/anexos/{anexo}/download", token: antigo.Token);
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/anexos/{anexo}/entrega"))
            .GetProperty("primeiraLeitura").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact] // F23-85: o anexo de nota interna não abre para o novo, e a lista dele não fala da troca
    public async Task Trocar_NotaInternaComAnexo_NovoNaoBaixaNemVeNaLista()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await ClienteAsync(equipe);
        var antigo = await ContatoAsync(equipe, cliente, "Carlos Prado");
        var novo = await ContatosDoPortal.CriarAsync(api, equipe, cliente, "PROPRIAS", "Bia Lima");
        var solicitacao = await SolicitacaoDeAsync(equipe, cliente, antigo.Id);
        using var http = api.NovoHttp();
        using var corpo = ComAnexo("O Carlos saiu");
        corpo.Add(new StringContent("INTERNA"), "visibilidade");
        var nota = await PedirAsync(http, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/interacoes", equipe.Dono, corpo);
        var anexo = Id(nota.Corpo.GetProperty("anexos")[0]);

        await TrocarAsync(equipe, solicitacao, novo.Id);

        await equipe.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Get, $"{Portal}/anexos/{anexo}/download", token: novo.Token);
        var lista = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Portal}/solicitacoes", token: novo.Token);
        lista.GetProperty("total").GetInt32().Should().Be(1);
        foreach (var interno in new[] { "Carlos", "trocad", "trocou", antigo.Id.ToString() })
            lista.GetRawText().Should().NotContain(interno);
    }

    // ---- corridas ------------------------------------------------------------------------------------------------------

    private static bool GravaTroca(DbContext db) =>
        db.ChangeTracker.Entries<Solicitacao>().Any(e => e.Property(s => s.ContatoId).IsModified);

    private static Func<HttpClient, Task<Resposta>> Trocar(Cenario c) =>
        http => PedirAsync(http, HttpMethod.Put, Rota(c.Solicitacao), c.Equipe.Dono, new { contatoId = c.Novo });

    [Fact] // design D7: o link gerado à mão que chega durante a troca espera por ela e não perde para ela
    public async Task GerarLinkETrocar_TrocaGravaAntes_LinkEsperaEVale()
    {
        var c = await CenarioAsync();
        var (velho, _) = await LinkAsync(api, c.Equipe, c.Solicitacao, c.Antigo);

        await using var pausa = await PausaAntesDoCommit.CriarAsync(api, GravaTroca);
        var (troca, emissao) = await pausa.CorrerAsync(
            Trocar(c),
            http => PedirAsync(http, HttpMethod.Post, $"/api/v1/solicitacoes/{c.Solicitacao}/acessos-portal", c.Equipe.Dono,
                new { contatoId = c.Antigo, enviarEmail = false }));

        troca.Status.Should().Be(HttpStatusCode.OK);
        emissao.Status.Should().Be(HttpStatusCode.Created);
        (await AbrirLinkAsync(api, velho)).Status.Should().Be(HttpStatusCode.Unauthorized);
        var novo = emissao.Corpo.GetProperty("link").GetString()!.Split("/portal/l/")[1];
        (await AbrirLinkAsync(api, novo)).Status.Should().Be(HttpStatusCode.OK, "gerar à mão vale para qualquer contato ativo (D7)");
    }

    /// <summary>
    /// Troca e corte do antigo disputam o mesmo link: um espera o outro no banco, ninguém recebe 500 (impasse), e o que
    /// perdeu (409) passa ao repetir.
    /// </summary>
    [Theory] // F23-77 a F23-79: sem impasse entre a troca, a inativação e a anonimização
    [InlineData("inativar contato", true)]
    [InlineData("inativar contato", false)]
    [InlineData("anonimizar", true)]
    [InlineData("anonimizar", false)]
    [InlineData("inativar cliente", true)]
    [InlineData("inativar cliente", false)]
    public async Task TrocarECortarOAntigo_AoMesmoTempo_SemImpasseESemLinkQueFuncione(string corte, bool trocaAntes)
    {
        var c = await CenarioAsync();
        var (segredo, _) = await LinkAsync(api, c.Equipe, c.Solicitacao, c.Antigo);
        Func<HttpClient, Task<Resposta>> cortar = http => corte switch
        {
            "anonimizar" => PedirAsync(http, HttpMethod.Post, Anonimizacao.Rota(c.Cliente, c.Antigo), c.Equipe.Dono),
            "inativar contato" => PedirAsync(http, HttpMethod.Delete, $"/api/v1/clientes/{c.Cliente}/contatos/{c.Antigo}", c.Equipe.Dono),
            _ => PedirAsync(http, HttpMethod.Delete, $"/api/v1/clientes/{c.Cliente}", c.Equipe.Dono),
        };
        Func<DbContext, bool> gravaCorte = db =>
            db.ChangeTracker.Entries<AcessoPortal>().Any(e => e.State == EntityState.Modified);

        await using var pausa = await PausaAntesDoCommit.CriarAsync(api, trocaAntes ? GravaTroca : gravaCorte);
        var (primeiro, segundo) = trocaAntes
            ? await pausa.CorrerAsync(Trocar(c), cortar)
            : await pausa.CorrerAsync(cortar, Trocar(c));

        primeiro.Status.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.NoContent);
        segundo.Status.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.NoContent, HttpStatusCode.Conflict, HttpStatusCode.UnprocessableEntity);
        if (segundo.Status is HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity)
        {
            using var http = api.NovoHttp();
            var deNovo = await (trocaAntes ? cortar : Trocar(c))(http);
            // Com o cliente já inativo, a troca é recusada de vez (F23-69).
            deNovo.Status.Should().BeOneOf(
                trocaAntes || corte != "inativar cliente"
                    ? [HttpStatusCode.OK, HttpStatusCode.NoContent]
                    : [HttpStatusCode.UnprocessableEntity]);
        }

        (await LinksAsync(api, c.Equipe, c.Solicitacao)).Should().OnlyContain(l => l.Revogado);
        (await AbrirLinkAsync(api, segredo)).Status.Should().Be(HttpStatusCode.Unauthorized);
    }
}
