using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Api.Jobs;
using Acordu.Application.Anexos;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F15, F15k (F15-71, F15-72, F15-76, F15-77, F15-79, F15-107; RF-SOL-15; design D10 e D16; contrato §18): as
/// rotas da triagem (lista do mais novo, resumo, detalhe, anexo e descarte), a permissão <c>solicitacao.criar</c>, o
/// contato do portal barrado, o isolamento entre empresas e o expurgo de 30 dias do diário, inclusive na empresa só
/// leitura. Os itens nascem pelo banco, com o instante de chegada escolhido; a chegada pela rota de entrada é do F15h.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class RotasTriagemEmailTests(ApiFixture api)
{
    private const string Rota = "/api/v1/triagem-email";
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

    /// <summary>Um item na triagem da empresa, chegado em <paramref name="recebidoEm"/>, com os anexos já no storage.</summary>
    private async Task<ItemTriagemEmail> ItemAsync(
        Guid tenantId,
        DateTimeOffset recebidoEm,
        MotivoTriagem motivo = MotivoTriagem.Desconhecido,
        int anexos = 0,
        string remetente = "pedro@outro.com.br",
        IReadOnlyList<Guid>? clientes = null,
        Guid? respondida = null)
    {
        var id = Guid.NewGuid();
        var novos = new List<NovoAnexo>();
        for (var n = 0; n < anexos; n++)
        {
            var anexoId = Guid.NewGuid();
            var chave = RecebimentoAnexos.ChaveDaTriagem(tenantId, id, anexoId);
            using var conteudo = new MemoryStream(Png);
            await api.Arquivos.EnviarAsync(chave, conteudo, Png.Length, "image/png");
            novos.Add(new NovoAnexo($"foto-{n}.png", "image/png", Png.Length, chave, anexoId));
        }

        var item = ItemTriagemEmail.Receber(
            id, tenantId, remetente, "Pedro Araújo", "Orçamento do forno", "Quanto custa a troca da resistência?", motivo,
            clientes ?? [], novos,
            new AnexosRecusados([new AnexoRecusado("programa.exe", MotivoRecusaAnexo.TipoNaoPermitido)]),
            RecebimentoAnexos.Politica, recebidoEm, respondida);
        await using var db = api.DaEquipe(tenantId);
        db.Add(item);
        await db.SaveChangesAsync();
        return item;
    }

    private async Task<int> ItensNoBancoAsync(Guid tenantId)
    {
        await using var db = api.DaEquipe(tenantId);
        return await db.ItensTriagemEmail.CountAsync();
    }

    private async Task SituacaoAsync(Guid tenantId, string situacao)
    {
        var desde = api.Relogio.Agora.ToUniversalTime();
        await using var db = api.DaEquipe(tenantId);
        await db.Database.ExecuteSqlAsync(
            $"UPDATE tenants SET situacao = {situacao}, somente_leitura_desde = {desde} WHERE id = {tenantId}");
    }

    private static async Task<string?> TipoDoProblemaAsync(HttpResponseMessage resposta) =>
        (await resposta.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("type").GetString();

    private async Task<JsonElement> DiarioAsync()
    {
        using var http = api.NovoHttp();
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, new Uri("/internal/jobs/diario", UriKind.Relative));
        requisicao.Headers.Add(JobsEndpoints.CabecalhoToken, ApiFixture.TokenJobs);
        using var resposta = await http.SendAsync(requisicao);
        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        return await resposta.Content.ReadFromJsonAsync<JsonElement>();
    }

    /// <summary>As cinco rotas da triagem para um item e um anexo dele.</summary>
    private static IEnumerable<(HttpMethod Metodo, string Rota)> Rotas(Guid item, Guid anexo) =>
    [
        (HttpMethod.Get, Rota),
        (HttpMethod.Get, Rota + "/resumo"),
        (HttpMethod.Get, $"{Rota}/{item}"),
        (HttpMethod.Get, $"{Rota}/{item}/anexos/{anexo}"),
        (HttpMethod.Delete, $"{Rota}/{item}"),
    ];

    [Fact] // F15-71
    public async Task Listar_ItensNaTriagem_DoMaisNovoComOMotivoEOResumoComOsPendentes()
    {
        var equipe = await Equipe.CriarAsync(api);
        var agora = api.Relogio.Agora;
        var antigo = await ItemAsync(equipe.TenantId, agora.AddDays(-2), MotivoTriagem.ContatoInativo, anexos: 1);
        var novo = await ItemAsync(equipe.TenantId, agora.AddMinutes(-5), MotivoTriagem.Desconhecido);
        var meio = await ItemAsync(equipe.TenantId, agora.AddHours(-3), MotivoTriagem.RemetenteNaoConfirmado);

        var lista = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota);
        var resumo = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota + "/resumo");

        lista.GetProperty("total").GetInt32().Should().Be(3);
        var itens = lista.GetProperty("itens").EnumerateArray().ToList();
        itens.Select(i => i.GetProperty("id").GetGuid()).Should().Equal([novo.Id, meio.Id, antigo.Id], "do mais novo");
        itens.Select(i => i.GetProperty("motivo").GetString())
            .Should().Equal("DESCONHECIDO", "REMETENTE_NAO_CONFIRMADO", "CONTATO_INATIVO");
        var primeiro = itens[2];
        primeiro.GetProperty("remetenteEmail").GetString().Should().Be("pedro@outro.com.br");
        primeiro.GetProperty("remetenteNome").GetString().Should().Be("Pedro Araújo");
        primeiro.GetProperty("assunto").GetString().Should().Be("Orçamento do forno");
        primeiro.GetProperty("recebidoEm").GetDateTimeOffset().Should().Be(antigo.RecebidoEm);
        primeiro.GetProperty("quantidadeAnexos").GetInt32().Should().Be(1);
        primeiro.TryGetProperty("texto", out _).Should().BeFalse("o texto fica no detalhe");
        resumo.GetProperty("pendentes").GetInt32().Should().Be(3, "a casca mostra quantos aguardam");
    }

    [Fact] // F15-71 (paginação do contrato §1)
    public async Task Listar_Paginado_PaginaPedidaComOTotal()
    {
        var equipe = await Equipe.CriarAsync(api);
        var agora = api.Relogio.Agora;
        for (var n = 0; n < 3; n++)
            await ItemAsync(equipe.TenantId, agora.AddMinutes(-n));

        var pagina = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota + "?pagina=2&tamanhoPagina=2");

        pagina.GetProperty("total").GetInt32().Should().Be(3);
        pagina.GetProperty("pagina").GetInt32().Should().Be(2);
        pagina.GetProperty("itens").GetArrayLength().Should().Be(1);
    }

    [Fact] // F15-71: o detalhe que a tela do F15o mostra
    public async Task Detalhar_ItemNaTriagem_TudoOQueChegouComClientesESolicitacaoRespondida()
    {
        var equipe = await Equipe.CriarAsync(api);
        var a = await Cenarios.ClienteAsync(equipe, "Padaria Bom Grão");
        var b = await Cenarios.ClienteAsync(equipe, "Mercado Central");
        var duplo = await ItemAsync(
            equipe.TenantId, api.Relogio.Agora, MotivoTriagem.MaisDeUmCliente, anexos: 1, clientes: [a, b]);

        var item = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}/{duplo.Id}");

        item.GetProperty("texto").GetString().Should().Be("Quanto custa a troca da resistência?");
        item.GetProperty("motivo").GetString().Should().Be("MAIS_DE_UM_CLIENTE");
        item.GetProperty("clientesPossiveis").EnumerateArray()
            .Select(c => (c.GetProperty("id").GetGuid(), c.GetProperty("nome").GetString()))
            .Should().Equal((a, "Padaria Bom Grão"), (b, "Mercado Central"));
        item.GetProperty("solicitacaoRespondida").ValueKind.Should().Be(JsonValueKind.Null);
        var anexo = item.GetProperty("anexos").EnumerateArray().Should().ContainSingle().Subject;
        anexo.GetProperty("id").GetGuid().Should().Be(duplo.Anexos[0].Id);
        anexo.GetProperty("nomeArquivo").GetString().Should().Be("foto-0.png");
        anexo.TryGetProperty("entrega", out _).Should().BeFalse("a triagem continua com o AnexoDto, sem entrega (F17c)");
        var recusado = item.GetProperty("recusados").EnumerateArray().Should().ContainSingle().Subject;
        recusado.GetProperty("nomeArquivo").GetString().Should().Be("programa.exe");
        recusado.GetProperty("motivo").GetString().Should().Be("TIPO_NAO_PERMITIDO");
    }

    [Fact] // F15-71 (F15-39: a solicitação respondida no detalhe)
    public async Task Detalhar_RespostaDeQuemNaoEContato_ComASolicitacaoRespondida()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var solicitacao = await Cenarios.SolicitacaoAsync(equipe, cliente);
        var resposta = await ItemAsync(
            equipe.TenantId, api.Relogio.Agora, MotivoTriagem.NaoContatoDaSolicitacao, respondida: solicitacao);
        var esperada = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/solicitacoes/{solicitacao}");

        var item = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}/{resposta.Id}");

        var respondida = item.GetProperty("solicitacaoRespondida");
        respondida.GetProperty("id").GetGuid().Should().Be(solicitacao);
        respondida.GetProperty("numero").GetInt32().Should().Be(esperada.GetProperty("numero").GetInt32());
        respondida.GetProperty("titulo").GetString().Should().Be(esperada.GetProperty("titulo").GetString());
    }

    [Fact] // F15-71, plano-2 ressalva 6
    public async Task BaixarAnexo_AnexoDoItem_UrlAssinadaDaChaveDaTriagem()
    {
        var equipe = await Equipe.CriarAsync(api);
        var item = await ItemAsync(equipe.TenantId, api.Relogio.Agora, anexos: 1);
        var anexo = item.Anexos[0];

        var link = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}/{item.Id}/anexos/{anexo.Id}");

        var url = link.GetProperty("url").GetString()!;
        url.Should().StartWith(ArmazenamentoDeTeste.Base + anexo.ChaveArmazenamento);
        url.Should().Contain("nome=foto-0.png").And.Contain("validade=5", "a URL de 5 minutos dos anexos (segurança §7)");
    }

    [Fact] // plano-2 ressalva 6: anexo de outro item da mesma empresa
    public async Task BaixarAnexo_AnexoDeOutroItem_404()
    {
        var equipe = await Equipe.CriarAsync(api);
        var item = await ItemAsync(equipe.TenantId, api.Relogio.Agora, anexos: 1);
        var outro = await ItemAsync(equipe.TenantId, api.Relogio.Agora, anexos: 1);

        using var resposta = await equipe.GetAsync($"{Rota}/{item.Id}/anexos/{outro.Anexos[0].Id}");

        resposta.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact] // F15-72
    public async Task Rotas_LeitorSemSolicitacaoCriar_403SemPermissaoSemMudarNada()
    {
        var equipe = await Equipe.CriarAsync(api);
        var leitor = await equipe.ComPapelAsync(Papel.NomeLeitor);
        var item = await ItemAsync(equipe.TenantId, api.Relogio.Agora, anexos: 1);

        foreach (var (metodo, rota) in Rotas(item.Id, item.Anexos[0].Id))
        {
            using var resposta = await equipe.EnviarAsync(metodo, rota, token: leitor);
            resposta.StatusCode.Should().Be(HttpStatusCode.Forbidden, "{0} {1}", metodo, rota);
            (await TipoDoProblemaAsync(resposta)).Should().EndWith("/sem-permissao", "{0} {1}", metodo, rota);
        }

        (await ItensNoBancoAsync(equipe.TenantId)).Should().Be(1, "o descarte recusado não apaga");
        api.Arquivos.Existe(item.Anexos[0].ChaveArmazenamento).Should().BeTrue();
    }

    [Fact] // F15-72: o menu some pela permissão, que vem no /auth/eu (a tela confere em casca.test)
    public async Task Eu_Leitor_SemSolicitacaoCriarNasPermissoes()
    {
        var equipe = await Equipe.CriarAsync(api);
        var leitor = await equipe.ComPapelAsync(Papel.NomeLeitor);

        using var eu = await equipe.GetAsync("/api/v1/auth/eu", leitor);
        var permissoes = (await Equipe.JsonAsync(eu)).GetProperty("permissoes").EnumerateArray().Select(p => p.GetString());

        permissoes.Should().NotContain("solicitacao.criar");
    }

    [Fact] // F15-79: contato com conta no portal
    public async Task Rotas_ContatoDoPortalComConta_403()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var contato = await ContatosDoPortal.CriarAsync(api, equipe, cliente);
        var item = await ItemAsync(equipe.TenantId, api.Relogio.Agora, anexos: 1);

        foreach (var (metodo, rota) in Rotas(item.Id, item.Anexos[0].Id))
        {
            using var resposta = await equipe.EnviarAsync(metodo, rota, token: contato.Token);
            resposta.StatusCode.Should().Be(HttpStatusCode.Forbidden, "{0} {1}", metodo, rota);
        }

        (await ItensNoBancoAsync(equipe.TenantId)).Should().Be(1);
    }

    [Fact] // F15-79: sessão de link de uma solicitação
    public async Task Rotas_SessaoDeLinkDoPortal_403()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var solicitacao = await Cenarios.SolicitacaoAsync(equipe, cliente);
        var contato = Cenarios.Id(await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos",
            new { nome = "Carlos Prado", email = $"carlos-{Guid.NewGuid():N}@bomgrao.com.br" }));
        var emitido = await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/acessos-portal", new { contatoId = contato });
        var link = emitido.GetProperty("link").GetString()!;
        using var http = api.NovoHttp();
        using var troca = await http.PostAsJsonAsync(
            new Uri("/api/v1/auth/portal/link", UriKind.Relative), new { token = link[(link.LastIndexOf('/') + 1)..] });
        troca.StatusCode.Should().Be(HttpStatusCode.OK);
        var sessao = (await troca.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
        var item = await ItemAsync(equipe.TenantId, api.Relogio.Agora, anexos: 1);

        foreach (var (metodo, rota) in Rotas(item.Id, item.Anexos[0].Id))
        {
            using var resposta = await equipe.EnviarAsync(metodo, rota, token: sessao);
            resposta.StatusCode.Should().Be(HttpStatusCode.Forbidden, "{0} {1}", metodo, rota);
        }

        (await ItensNoBancoAsync(equipe.TenantId)).Should().Be(1);
    }

    [Fact] // F15-76
    public async Task Descartar_ItemNaTriagem_204ApagaItemEAnexosSemResponderAoRemetente()
    {
        var equipe = await Equipe.CriarAsync(api);
        var remetente = $"pedro-{Guid.NewGuid():N}@outro.com.br";
        var item = await ItemAsync(equipe.TenantId, api.Relogio.Agora, anexos: 2, remetente: remetente);
        var fica = await ItemAsync(equipe.TenantId, api.Relogio.Agora, anexos: 1);

        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"{Rota}/{item.Id}");

        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            (await db.ItensTriagemEmail.AsNoTracking().Select(i => i.Id).ToListAsync()).Should().Equal(fica.Id);
            (await db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM anexos_triagem_email WHERE item_triagem_id = {item.Id}")
                .SingleAsync()).Should().Be(0, "os anexos saem do banco com o item");
        }

        item.Anexos.Should().OnlyContain(a => !api.Arquivos.Existe(a.ChaveArmazenamento), "os arquivos saem do storage");
        api.Arquivos.Existe(fica.Anexos[0].ChaveArmazenamento).Should().BeTrue("o outro item não muda");
        api.Emails.Para(remetente).Should().BeEmpty("nada é respondido ao remetente");
        var resumo = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota + "/resumo");
        resumo.GetProperty("pendentes").GetInt32().Should().Be(1);
    }

    [Fact] // F15-76 (F15-104: a trilha do descarte, sem o endereço nem o texto)
    public async Task Descartar_ItemNaTriagem_TrilhaTriagemDescarteComOMotivo()
    {
        var equipe = await Equipe.CriarAsync(api);
        var remetente = $"pedro-{Guid.NewGuid():N}@outro.com.br";
        var item = await ItemAsync(equipe.TenantId, api.Relogio.Agora, MotivoTriagem.RemetenteNaoConfirmado, remetente: remetente);

        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"{Rota}/{item.Id}");

        var trilha = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auditoria?acao=triagem.descarte");
        var registro = trilha.GetProperty("itens").EnumerateArray().Should().ContainSingle().Subject;
        registro.GetProperty("alvoTipo").GetString().Should().Be("triagem-email");
        registro.GetProperty("alvoId").GetGuid().Should().Be(item.Id);
        registro.GetProperty("dados").GetProperty("motivo").GetString().Should().Be("REMETENTE_NAO_CONFIRMADO");
        var dados = registro.GetProperty("dados").GetRawText();
        dados.Should().NotContain(remetente).And.NotContain("Quanto custa").And.NotContain("Orçamento");
    }

    [Fact] // F15-76 e o 404 de quem chega depois (D10; F15-83 no descarte)
    public async Task Descartar_ItemJaDescartado_404EmTodasAsRotas()
    {
        var equipe = await Equipe.CriarAsync(api);
        var item = await ItemAsync(equipe.TenantId, api.Relogio.Agora, anexos: 1);
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"{Rota}/{item.Id}");

        foreach (var (metodo, rota) in Rotas(item.Id, item.Anexos[0].Id).Skip(2))
        {
            using var resposta = await equipe.EnviarAsync(metodo, rota);
            resposta.StatusCode.Should().Be(HttpStatusCode.NotFound, "{0} {1}", metodo, rota);
            (await TipoDoProblemaAsync(resposta)).Should().EndWith("/nao-encontrado");
        }
    }

    [Fact] // F15-81 no descarte (D10): dois descartes ao mesmo tempo, um só vale
    public async Task Descartar_DoisAoMesmoTempo_UmValeEOOutro409Ou404()
    {
        var equipe = await Equipe.CriarAsync(api);
        var item = await ItemAsync(equipe.TenantId, api.Relogio.Agora, anexos: 1);

        var respostas = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => equipe.EnviarAsync(HttpMethod.Delete, $"{Rota}/{item.Id}")));
        try
        {
            var status = respostas.Select(r => r.StatusCode).ToList();
            status.Count(s => s == HttpStatusCode.NoContent).Should().Be(1, "só um descarte vale");
            status.Should().OnlyContain(s => s == HttpStatusCode.NoContent || s == HttpStatusCode.Conflict || s == HttpStatusCode.NotFound);
            foreach (var conflito in respostas.Where(r => r.StatusCode == HttpStatusCode.Conflict))
                (await TipoDoProblemaAsync(conflito)).Should().EndWith("/triagem-ja-tratada");
        }
        finally
        {
            foreach (var resposta in respostas)
                resposta.Dispose();
        }

        var trilha = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auditoria?acao=triagem.descarte");
        trilha.GetProperty("total").GetInt32().Should().Be(1, "nada do descarte que perdeu é gravado");
    }

    [Fact] // design D10: quem perde a corrida recebe 409 triagem-ja-tratada (o tipo novo do contrato §13)
    public void Classificar_TriagemJaTratada_409TriagemJaTratada()
    {
        var problema = Api.Erros.ManipuladorExcecoes.Classificar(new Application.EntradaEmail.Triagem.TriagemJaTratadaException());

        problema.Status.Should().Be(409);
        problema.Type.Should().Be(Api.Erros.ManipuladorExcecoes.BaseTipos + "triagem-ja-tratada");
    }

    [Fact] // F15-80 no descarte: a leitura segue e o descarte é gravação da empresa
    public async Task Rotas_EmpresaSoLeitura_LeituraSegueEDescarte422()
    {
        var equipe = await Equipe.CriarAsync(api);
        var item = await ItemAsync(equipe.TenantId, api.Relogio.Agora, anexos: 1);
        await SituacaoAsync(equipe.TenantId, "VENCIDA");

        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}/{item.Id}");
        using var resposta = await equipe.EnviarAsync(HttpMethod.Delete, $"{Rota}/{item.Id}");

        resposta.StatusCode.Should().Be((HttpStatusCode)422);
        (await TipoDoProblemaAsync(resposta)).Should().EndWith("/empresa-somente-leitura");
        (await ItensNoBancoAsync(equipe.TenantId)).Should().Be(1);
        api.Arquivos.Existe(item.Anexos[0].ChaveArmazenamento).Should().BeTrue();
    }

    [Fact] // F15-78 (isolamento entre tenants) nas rotas do F15k
    public async Task Rotas_ItemDeOutraEmpresa_ListaSemEleE404PeloId()
    {
        var a = await Equipe.CriarAsync(api);
        var b = await Equipe.CriarAsync(api);
        var deA = await ItemAsync(a.TenantId, api.Relogio.Agora);
        var deB = await ItemAsync(b.TenantId, api.Relogio.Agora, anexos: 1);

        var lista = await a.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota);
        var resumo = await a.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota + "/resumo");

        lista.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).Should().Equal(deA.Id);
        resumo.GetProperty("pendentes").GetInt32().Should().Be(1);
        foreach (var (metodo, rota) in Rotas(deB.Id, deB.Anexos[0].Id).Skip(2))
        {
            using var resposta = await a.EnviarAsync(metodo, rota);
            resposta.StatusCode.Should().Be(HttpStatusCode.NotFound, "{0} {1}", metodo, rota);
        }

        (await ItensNoBancoAsync(b.TenantId)).Should().Be(1, "o descarte de A não alcança o item de B");
        api.Arquivos.Existe(deB.Anexos[0].ChaveArmazenamento).Should().BeTrue();
    }

    [Fact] // plano-2 ressalva 6: anexo de outra empresa pelo id de um item de A
    public async Task BaixarAnexo_AnexoDeOutraEmpresaPeloItemDeA_404()
    {
        var a = await Equipe.CriarAsync(api);
        var b = await Equipe.CriarAsync(api);
        var deA = await ItemAsync(a.TenantId, api.Relogio.Agora, anexos: 1);
        var deB = await ItemAsync(b.TenantId, api.Relogio.Agora, anexos: 1);

        using var resposta = await a.GetAsync($"{Rota}/{deA.Id}/anexos/{deB.Anexos[0].Id}");

        resposta.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact] // id fora do formato: a rota não casa (contrato §1, como as outras rotas com {id:guid})
    public async Task Detalhar_IdForaDoFormato_404()
    {
        var equipe = await Equipe.CriarAsync(api);

        using var resposta = await equipe.GetAsync($"{Rota}/nao-e-um-id");

        resposta.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact] // F15-77
    public async Task Diario_ItemCom30DiasSemTratar_ApagadoComOsAnexos()
    {
        var equipe = await Equipe.CriarAsync(api);
        var agora = api.Relogio.Agora;
        var vencido = await ItemAsync(equipe.TenantId, agora.AddDays(-30).AddMinutes(-1), anexos: 2);
        var recente = await ItemAsync(equipe.TenantId, agora.AddDays(-30).AddMinutes(1), anexos: 1);

        var resultado = await DiarioAsync();

        resultado.GetProperty("triagemRemovida").GetInt32().Should().BeGreaterThanOrEqualTo(1);
        resultado.GetProperty("falhas").GetInt32().Should().Be(0);
        await using (var db = api.DaEquipe(equipe.TenantId))
            (await db.ItensTriagemEmail.AsNoTracking().Select(i => i.Id).ToListAsync()).Should().Equal(recente.Id);
        vencido.Anexos.Should().OnlyContain(a => !api.Arquivos.Existe(a.ChaveArmazenamento), "os anexos saem do storage");
        api.Arquivos.Existe(recente.Anexos[0].ChaveArmazenamento).Should().BeTrue("o de menos de 30 dias fica inteiro");
    }

    [Theory] // F15-107
    [InlineData("VENCIDA")]
    [InlineData("CANCELADA")]
    public async Task Diario_EmpresaSoLeituraComItemDe30Dias_ApagadoComOsAnexos(string situacao)
    {
        var equipe = await Equipe.CriarAsync(api);
        var agora = api.Relogio.Agora;
        var vencido = await ItemAsync(equipe.TenantId, agora.AddDays(-31), anexos: 1);
        var recente = await ItemAsync(equipe.TenantId, agora.AddDays(-1));
        await SituacaoAsync(equipe.TenantId, situacao);

        var resultado = await DiarioAsync();

        resultado.GetProperty("triagemRemovida").GetInt32().Should().BeGreaterThanOrEqualTo(1);
        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            (await db.ItensTriagemEmail.AsNoTracking().Select(i => i.Id).ToListAsync())
                .Should().Equal([recente.Id], "o expurgo por prazo segue na empresa só leitura");
        }

        api.Arquivos.Existe(vencido.Anexos[0].ChaveArmazenamento).Should().BeFalse();
    }

    [Fact] // dado inválido: a paginação é normalizada (contrato §1) e o que não é número é recusado
    public async Task Listar_PaginacaoInvalida_NormalizadaOuRecusada()
    {
        var equipe = await Equipe.CriarAsync(api);
        for (var n = 0; n < 2; n++)
            await ItemAsync(equipe.TenantId, api.Relogio.Agora.AddMinutes(-n));

        var fora = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota + "?pagina=0&tamanhoPagina=1000");
        var negativo = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota + "?pagina=-3&tamanhoPagina=-1");
        using var texto = await equipe.GetAsync(Rota + "?pagina=abc");

        fora.GetProperty("pagina").GetInt32().Should().Be(1);
        fora.GetProperty("tamanhoPagina").GetInt32().Should().Be(200, "o teto do contrato §1");
        negativo.GetProperty("pagina").GetInt32().Should().Be(1);
        negativo.GetProperty("tamanhoPagina").GetInt32().Should().Be(50, "o padrão");
        negativo.GetProperty("itens").GetArrayLength().Should().Be(2);
        texto.StatusCode.Should().Be(HttpStatusCode.BadRequest, "texto no lugar do número não chega a consultar");
    }

    [Fact] // portal sem item interno: o contrato do portal não conhece a triagem
    public async Task ContratoDoPortal_SemRotaNemSchemaDaTriagem()
    {
        using var http = api.NovoHttp();
        using var resposta = await http.GetAsync(new Uri("/openapi/portal.json", UriKind.Relative));
        resposta.StatusCode.Should().Be(HttpStatusCode.OK);

        var documento = await resposta.Content.ReadAsStringAsync();

        documento.Should().NotContainEquivalentOf("triagem");
    }

    [Fact] // F15-77: a borda do prazo, 29 dias fica e 31 sai
    public async Task Diario_ItemsCom29E31Dias_SaiSoOQueTem31()
    {
        var equipe = await Equipe.CriarAsync(api);
        var agora = api.Relogio.Agora;
        var de29 = await ItemAsync(equipe.TenantId, agora.AddDays(-29), anexos: 1);
        var de31 = await ItemAsync(equipe.TenantId, agora.AddDays(-31), anexos: 1);

        await DiarioAsync();

        await using (var db = api.DaEquipe(equipe.TenantId))
            (await db.ItensTriagemEmail.AsNoTracking().Select(i => i.Id).ToListAsync()).Should().Equal(de29.Id);
        api.Arquivos.Existe(de29.Anexos[0].ChaveArmazenamento).Should().BeTrue();
        api.Arquivos.Existe(de31.Anexos[0].ChaveArmazenamento).Should().BeFalse();
    }

    [Theory] // F15-107: a borda do prazo na empresa só leitura
    [InlineData("VENCIDA")]
    [InlineData("CANCELADA")]
    public async Task Diario_EmpresaSoLeituraComItemDe29Dias_Fica(string situacao)
    {
        var equipe = await Equipe.CriarAsync(api);
        var de29 = await ItemAsync(equipe.TenantId, api.Relogio.Agora.AddDays(-29), anexos: 1);
        await SituacaoAsync(equipe.TenantId, situacao);

        await DiarioAsync();

        (await ItensNoBancoAsync(equipe.TenantId)).Should().Be(1);
        api.Arquivos.Existe(de29.Anexos[0].ChaveArmazenamento).Should().BeTrue();
    }
}
