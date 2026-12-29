using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Application.Anexos;
using Acordu.Domain.Acesso;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F15, F15l (F15-73, F15-74, F15-78, F15-82, F15-84, F15-99, F15-105; RF-SOL-15; design D10; contrato §18): a
/// conversão de um item da triagem em solicitação pela rota <c>POST /triagem-email/{id}/conversao</c>, com um contato que
/// já existe ou com o remetente cadastrado como contato novo (que pede também <c>cliente.gerenciar</c>), os anexos levados
/// à chave da solicitação, os avisos como na abertura por e-mail, o item fora da triagem e o isolamento entre empresas.
/// Os itens nascem pelo banco, como nas rotas do F15k.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class ConversaoTriagemEmailTests(ApiFixture api)
{
    private const string Rota = "/api/v1/triagem-email";
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

    /// <summary>Um item na triagem da empresa, com os anexos já no storage e um arquivo recusado na chegada.</summary>
    private async Task<ItemTriagemEmail> ItemAsync(
        Guid tenantId, int anexos = 0, string? remetente = null, string? nome = "Pedro Araújo", string? assunto = "Re: Orçamento do forno")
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
            id, tenantId, remetente ?? $"pedro-{Guid.NewGuid():N}@outro.com.br", nome, assunto,
            "Quanto custa a troca da resistência?", MotivoTriagem.Desconhecido, [], novos,
            new AnexosRecusados([new AnexoRecusado("programa.exe", MotivoRecusaAnexo.TipoNaoPermitido)]),
            RecebimentoAnexos.Politica, api.Relogio.Agora);
        await using var db = api.DaEquipe(tenantId);
        db.Add(item);
        await db.SaveChangesAsync();
        return item;
    }

    private static async Task<Guid> ContatoAsync(Equipe equipe, Guid cliente, string? email = null) =>
        Cenarios.Id(await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos",
            new { nome = "Carlos Prado", email = email ?? $"carlos-{Guid.NewGuid():N}@bomgrao.com.br" }));

    /// <summary>Uma pessoa com <c>solicitacao.criar</c> e sem <c>cliente.gerenciar</c> (o papel do F15-82).</summary>
    private static async Task<string> AtendenteAsync(Equipe equipe)
    {
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/papeis", new
        {
            nome = "Atendente",
            permissoes = new[] { Permissoes.SolicitacaoVer, Permissoes.SolicitacaoCriar, Permissoes.ClienteVer },
        });
        return await equipe.ComPapelAsync("Atendente");
    }

    private async Task<bool> NaTriagemAsync(Guid tenantId, Guid itemId)
    {
        await using var db = api.DaEquipe(tenantId);
        return await db.ItensTriagemEmail.AsNoTracking().AnyAsync(i => i.Id == itemId);
    }

    private async Task<int> SolicitacoesAsync(Guid tenantId)
    {
        await using var db = api.DaEquipe(tenantId);
        return await db.Solicitacoes.AsNoTracking().CountAsync();
    }

    private async Task<List<string>> EmailsDosContatosAsync(Guid tenantId, Guid cliente)
    {
        await using var db = api.DaEquipe(tenantId);
        return (await db.Clientes.AsNoTracking().SingleAsync(c => c.Id == cliente)).Contatos.Select(c => c.Email).ToList();
    }

    private static async Task<JsonElement> ProblemaAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>();

    /// <summary>Nada da conversão recusada ficou: o item na triagem com os arquivos, nenhuma solicitação nem cópia.</summary>
    private async Task NadaMudouAsync(Guid tenantId, ItemTriagemEmail item)
    {
        (await NaTriagemAsync(tenantId, item.Id)).Should().BeTrue("o item fica na triagem");
        (await SolicitacoesAsync(tenantId)).Should().Be(0, "nenhuma solicitação nasce");
        item.Anexos.Should().OnlyContain(a => api.Arquivos.Existe(a.ChaveArmazenamento), "os arquivos do item ficam");
        api.Arquivos.ComPrefixo($"{tenantId}/").Should().Be(item.Anexos.Count, "nenhuma cópia fica no storage");
    }

    [Fact] // F15-73
    public async Task Converter_ContatoEscolhido_SolicitacaoComoAAbertaPorEmailEItemSaiDaTriagem()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var email = $"carlos-{Guid.NewGuid():N}@bomgrao.com.br";
        var contato = await ContatoAsync(equipe, cliente, email);
        var anterior = await Cenarios.SolicitacaoAsync(equipe, cliente);
        var numeroAnterior = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/solicitacoes/{anterior}"))
            .GetProperty("numero").GetInt32();
        var item = await ItemAsync(equipe.TenantId, anexos: 2);

        using var resposta = await equipe.EnviarAsync(
            HttpMethod.Post, $"{Rota}/{item.Id}/conversao", new { clienteId = cliente, contatoId = contato });

        resposta.StatusCode.Should().Be(HttpStatusCode.Created, await resposta.Content.ReadAsStringAsync());
        var solicitacao = (await ProblemaAsync(resposta)).GetProperty("solicitacaoId").GetGuid();
        resposta.Headers.Location!.ToString().Should().Be($"/api/v1/solicitacoes/{solicitacao}");
        var detalhe = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/solicitacoes/{solicitacao}");
        detalhe.GetProperty("numero").GetInt32().Should().Be(numeroAnterior + 1, "o próximo protocolo da empresa");
        detalhe.GetProperty("status").GetString().Should().Be("ABERTA");
        detalhe.GetProperty("origem").GetString().Should().Be("EMAIL");
        detalhe.GetProperty("titulo").GetString().Should().Be("Orçamento do forno", "o assunto sem os prefixos (F15-11)");
        detalhe.GetProperty("descricao").GetString().Should().Be("Quanto custa a troca da resistência?");
        detalhe.GetProperty("cliente").GetProperty("id").GetGuid().Should().Be(cliente);
        detalhe.GetProperty("contato").GetProperty("id").GetGuid().Should().Be(contato);
        detalhe.GetProperty("prioridade").GetString().Should().Be("MEDIA");
        detalhe.GetProperty("responsavel").ValueKind.Should().Be(JsonValueKind.Null);
        detalhe.GetProperty("contratoId").ValueKind.Should().Be(JsonValueKind.Null, "sem contrato vigente, como no portal");

        var linha = (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/solicitacoes/{solicitacao}/interacoes"))
            .EnumerateArray().ToList();
        var mensagem = linha.Should().ContainSingle(i => i.GetProperty("autorEhCliente").GetBoolean()).Subject;
        mensagem.GetProperty("visibilidade").GetString().Should().Be("EXTERNA");
        mensagem.GetProperty("canal").GetString().Should().Be("EMAIL");
        mensagem.GetProperty("autor").GetProperty("nome").GetString().Should().Be("Carlos Prado", "a mensagem é do contato escolhido");
        mensagem.GetProperty("anexos").EnumerateArray().Select(a => a.GetProperty("nomeArquivo").GetString())
            .Should().Equal("foto-0.png", "foto-1.png");
        var nota = linha.Should().ContainSingle(i => i.GetProperty("autorSistema").GetBoolean()).Subject;
        nota.GetProperty("visibilidade").GetString().Should().Be("INTERNA");
        nota.GetProperty("texto").GetString().Should().Contain("programa.exe", "os recusados na chegada não se perdem com o item");

        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            var anexos = (await db.Interacoes.AsNoTracking().SingleAsync(i => i.SolicitacaoId == solicitacao && i.Anexos.Count > 0)).Anexos;
            anexos.Should().OnlyContain(a => a.ChaveArmazenamento.StartsWith($"{equipe.TenantId}/{solicitacao}/", StringComparison.Ordinal));
            anexos.Should().OnlyContain(a => api.Arquivos.Conteudo(a.ChaveArmazenamento).SequenceEqual(Png));
        }

        (await NaTriagemAsync(equipe.TenantId, item.Id)).Should().BeFalse("o item sai da triagem");
        item.Anexos.Should().OnlyContain(a => !api.Arquivos.Existe(a.ChaveArmazenamento), "os arquivos da triagem saem");
        await equipe.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Get, $"{Rota}/{item.Id}");
        var recebida = api.Emails.Para(email).Should().ContainSingle(m => m.Categoria == "aviso-recebida", "o aviso vai ao contato escolhido").Subject;
        recebida.Texto.Should().Contain($"#{numeroAnterior + 1}");
        api.Emails.Para(item.RemetenteEmail!).Should().BeEmpty("nada vai ao remetente, que não é o contato escolhido");
    }

    [Fact] // F15-73: o contrato como no portal (F15-10)
    public async Task Converter_ClienteComUmContratoAtivoVigente_SolicitacaoComOContratoEOSla()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var contato = await ContatoAsync(equipe, cliente);
        var contrato = await Cenarios.ContratoAsync(equipe, cliente);
        var item = await ItemAsync(equipe.TenantId);

        var criada = await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"{Rota}/{item.Id}/conversao", new { clienteId = cliente, contatoId = contato });

        var detalhe = await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/solicitacoes/{criada.GetProperty("solicitacaoId").GetGuid()}");
        detalhe.GetProperty("contratoId").GetGuid().Should().Be(contrato);
        detalhe.GetProperty("sla").ValueKind.Should().Be(JsonValueKind.Object);
    }

    [Fact] // F15-73 e F15-17: o aviso à equipe como na abertura por e-mail
    public async Task Converter_ContatoEscolhido_AvisoAEquipeComoNaAberturaPorEmail()
    {
        var equipe = await Equipe.CriarAsync(api);
        var membro = await equipe.ComPapelAsync(Papel.NomeMembro);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var contato = await ContatoAsync(equipe, cliente);
        var item = await ItemAsync(equipe.TenantId);

        await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"{Rota}/{item.Id}/conversao", new { clienteId = cliente, contatoId = contato });

        api.Emails.Para(equipe.EmailDono).Should().ContainSingle(m => m.Categoria == "aviso-nova-solicitacao")
            .Which.Texto.Should().Contain("pelo cliente, por e-mail");
        var sino = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/notificacoes", token: membro);
        sino.GetProperty("itens").EnumerateArray()
            .Should().ContainSingle(n => n.GetProperty("categoria").GetString() == "NOVA_SOLICITACAO");
    }

    [Fact] // F15-74
    public async Task Converter_CadastrarRemetente_ContatoNovoComNomeEEmailESolicitacaoComEle()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var remetente = $"pedro-{Guid.NewGuid():N}@outro.com.br";
        var item = await ItemAsync(equipe.TenantId, remetente: remetente);

        var criada = await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"{Rota}/{item.Id}/conversao", new { clienteId = cliente, cadastrarRemetente = true });

        var detalheCliente = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/clientes/{cliente}");
        var novo = detalheCliente.GetProperty("contatos").EnumerateArray().Should()
            .ContainSingle(c => c.GetProperty("email").GetString() == remetente).Subject;
        novo.GetProperty("nome").GetString().Should().Be("Pedro Araújo");
        novo.GetProperty("ativo").GetBoolean().Should().BeTrue();
        var solicitacao = await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/solicitacoes/{criada.GetProperty("solicitacaoId").GetGuid()}");
        solicitacao.GetProperty("contato").GetProperty("id").GetGuid().Should().Be(Cenarios.Id(novo));
        api.Emails.Para(remetente).Should().ContainSingle(m => m.Categoria == "aviso-recebida", "agora ele é o contato da solicitação");
    }

    [Fact] // F15-74: os próximos e-mails dele são de remetente conhecido
    public async Task Converter_CadastrarRemetente_ProximoEmailDeleAbreSolicitacaoSemIrATriagem()
    {
        var equipe = await Equipe.CriarAsync(api);
        await EntradaPorEmail.LigarAsync(equipe);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var remetente = $"pedro-{Guid.NewGuid():N}@outro.com.br";
        var item = await ItemAsync(equipe.TenantId, remetente: remetente);
        var criada = await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"{Rota}/{item.Id}/conversao", new { clienteId = cliente, cadastrarRemetente = true });

        await EntradaPorEmail.EntregarAsync(
            api, await EntradaPorEmail.EnderecoAsync(api, equipe.TenantId),
            EntradaPorEmail.Mime($"Pedro Araújo <{remetente}>", "Outro pedido", EntradaPorEmail.NovoMessageId()), remetente);

        var lista = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/solicitacoes");
        lista.GetProperty("total").GetInt32().Should().Be(2, "a convertida e a do e-mail novo");
        var nova = lista.GetProperty("itens").EnumerateArray()
            .Single(s => Cenarios.Id(s) != criada.GetProperty("solicitacaoId").GetGuid());
        nova.GetProperty("origem").GetString().Should().Be("EMAIL");
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota + "/resumo"))
            .GetProperty("pendentes").GetInt32().Should().Be(0, "o remetente agora é conhecido");
    }

    [Fact] // F15-82
    public async Task Converter_CadastrarSemClienteGerenciar_403SemPermissaoENadaMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var atendente = await AtendenteAsync(equipe);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var item = await ItemAsync(equipe.TenantId, anexos: 1);

        using var resposta = await equipe.EnviarAsync(
            HttpMethod.Post, $"{Rota}/{item.Id}/conversao", new { clienteId = cliente, cadastrarRemetente = true }, atendente);

        resposta.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ProblemaAsync(resposta)).GetProperty("type").GetString().Should().EndWith("/sem-permissao");
        (await EmailsDosContatosAsync(equipe.TenantId, cliente)).Should().NotContain(item.RemetenteEmail!, "nenhum contato nasce");
        await NadaMudouAsync(equipe.TenantId, item);
    }

    [Fact] // F15-82: com um contato que já existe, a mesma pessoa converte
    public async Task Converter_ContatoExistenteSemClienteGerenciar_201()
    {
        var equipe = await Equipe.CriarAsync(api);
        var atendente = await AtendenteAsync(equipe);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var contato = await ContatoAsync(equipe, cliente);
        var item = await ItemAsync(equipe.TenantId);

        await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"{Rota}/{item.Id}/conversao", new { clienteId = cliente, contatoId = contato },
            atendente);

        (await NaTriagemAsync(equipe.TenantId, item.Id)).Should().BeFalse();
    }

    [Fact] // permissão negada (403): sem solicitacao.criar (Leitor) e o contato do portal
    public async Task Converter_LeitorOuContatoDoPortal_403SemMudarNada()
    {
        var equipe = await Equipe.CriarAsync(api);
        var leitor = await equipe.ComPapelAsync(Papel.NomeLeitor);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var portal = await ContatosDoPortal.CriarAsync(api, equipe, cliente);
        var item = await ItemAsync(equipe.TenantId, anexos: 1);

        foreach (var token in new[] { leitor, portal.Token })
        {
            using var resposta = await equipe.EnviarAsync(
                HttpMethod.Post, $"{Rota}/{item.Id}/conversao", new { clienteId = cliente, contatoId = portal.Id }, token);
            resposta.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        await NadaMudouAsync(equipe.TenantId, item);
    }

    [Fact] // F15-84
    public async Task Converter_ClienteInativo_422TransicaoInvalidaENadaMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var contato = await ContatoAsync(equipe, cliente);
        var item = await ItemAsync(equipe.TenantId, anexos: 1);
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{cliente}");

        foreach (var corpo in new object[] { new { clienteId = cliente, contatoId = contato }, new { clienteId = cliente, cadastrarRemetente = true } })
        {
            using var resposta = await equipe.EnviarAsync(HttpMethod.Post, $"{Rota}/{item.Id}/conversao", corpo);
            resposta.StatusCode.Should().Be((HttpStatusCode)422);
            (await ProblemaAsync(resposta)).GetProperty("type").GetString().Should().EndWith("/transicao-invalida");
        }

        (await EmailsDosContatosAsync(equipe.TenantId, cliente)).Should().HaveCount(1, "nenhum contato nasce");
        await NadaMudouAsync(equipe.TenantId, item);
    }

    [Fact] // F15-99
    public async Task Converter_CadastrarRemetenteQueJaEContatoAtivo_422ENadaMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var remetente = $"pedro-{Guid.NewGuid():N}@outro.com.br";
        await ContatoAsync(equipe, cliente, remetente.ToUpperInvariant());
        var item = await ItemAsync(equipe.TenantId, anexos: 1, remetente: remetente);

        using var resposta = await equipe.EnviarAsync(
            HttpMethod.Post, $"{Rota}/{item.Id}/conversao", new { clienteId = cliente, cadastrarRemetente = true });

        resposta.StatusCode.Should().Be((HttpStatusCode)422, "como no cadastro do contato (RF-CLI-02)");
        (await EmailsDosContatosAsync(equipe.TenantId, cliente)).Should().ContainSingle();
        await NadaMudouAsync(equipe.TenantId, item);
    }

    [Fact] // #401: outra pessoa cadastra o remetente entre a leitura e a gravação da conversão
    public async Task Converter_RemetenteCadastradoNoMeioPorOutraPessoa_422ENadaMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var remetente = $"pedro-{Guid.NewGuid():N}@outro.com.br";
        var item = await ItemAsync(equipe.TenantId, anexos: 1, remetente: remetente);

        var (status, corpo) = await ContatoEmDisputa.ComOutraTransacaoAsync(api, equipe, cliente, remetente, gravou: true, () =>
            equipe.EnviarAsync(HttpMethod.Post, $"{Rota}/{item.Id}/conversao", new { clienteId = cliente, cadastrarRemetente = true }));

        status.Should().Be(HttpStatusCode.UnprocessableEntity, "corpo: {0}", corpo);
        corpo!.Value.GetProperty("detail").GetString().Should().Be($"Já existe contato ativo deste cliente com o e-mail {remetente}.");
        (await EmailsDosContatosAsync(equipe.TenantId, cliente)).Should().ContainSingle();
        await NadaMudouAsync(equipe.TenantId, item);
    }

    [Fact] // F15-81, #401: quem cadastrou o remetente no meio foi outra conversão do mesmo item
    public async Task Converter_MesmoItemConvertidoNoMeioCadastrandoORemetente_409JaTratada()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var remetente = $"pedro-{Guid.NewGuid():N}@outro.com.br";
        var item = await ItemAsync(equipe.TenantId, anexos: 1, remetente: remetente);
        var solicitacoes = await SolicitacoesAsync(equipe.TenantId);

        var (status, corpo) = await ContatoEmDisputa.ComOutraTransacaoAsync(
            api, equipe, cliente, remetente, gravou: true,
            () => equipe.EnviarAsync(HttpMethod.Post, $"{Rota}/{item.Id}/conversao", new { clienteId = cliente, cadastrarRemetente = true }),
            async outra => outra.Remove(await outra.ItensTriagemEmail.SingleAsync(i => i.Id == item.Id)));

        status.Should().Be(HttpStatusCode.Conflict, "corpo: {0}", corpo);
        corpo!.Value.GetProperty("type").GetString().Should().EndWith("/triagem-ja-tratada");
        (await EmailsDosContatosAsync(equipe.TenantId, cliente)).Should().ContainSingle();
        (await SolicitacoesAsync(equipe.TenantId)).Should().Be(solicitacoes);
    }

    [Fact] // F15-78 (isolamento entre tenants): o item de B pelo id, a partir de A
    public async Task Converter_ItemDeOutraEmpresa_404ENadaMudaEmNenhuma()
    {
        var a = await Equipe.CriarAsync(api);
        var b = await Equipe.CriarAsync(api);
        var clienteA = await Cenarios.ClienteAsync(a);
        var contatoA = await ContatoAsync(a, clienteA);
        var deB = await ItemAsync(b.TenantId, anexos: 1);

        using var resposta = await a.EnviarAsync(
            HttpMethod.Post, $"{Rota}/{deB.Id}/conversao", new { clienteId = clienteA, contatoId = contatoA });

        resposta.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ProblemaAsync(resposta)).GetProperty("type").GetString().Should().EndWith("/nao-encontrado");
        (await SolicitacoesAsync(a.TenantId)).Should().Be(0);
        await NadaMudouAsync(b.TenantId, deB);
    }

    [Fact] // isolamento entre tenants no cliente escolhido (a regra do F15-101 no caminho da conversão)
    public async Task Converter_ClienteDeOutraEmpresa_404ENadaMuda()
    {
        var a = await Equipe.CriarAsync(api);
        var b = await Equipe.CriarAsync(api);
        var clienteB = await Cenarios.ClienteAsync(b);
        var contatoB = await ContatoAsync(b, clienteB);
        var item = await ItemAsync(a.TenantId, anexos: 1);

        foreach (var corpo in new object[] { new { clienteId = clienteB, contatoId = contatoB }, new { clienteId = clienteB, cadastrarRemetente = true } })
        {
            using var resposta = await a.EnviarAsync(HttpMethod.Post, $"{Rota}/{item.Id}/conversao", corpo);
            resposta.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        await NadaMudouAsync(a.TenantId, item);
        (await SolicitacoesAsync(b.TenantId)).Should().Be(0);
        (await EmailsDosContatosAsync(b.TenantId, clienteB)).Should().HaveCount(1);
    }

    [Fact] // dado inválido (400 com errors): plano-2, ressalva 6, e o contato que não serve (a regra do F15-102)
    public async Task Converter_CorpoInvalido_400ComOCampoEmErrors()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var outroCliente = await Cenarios.ClienteAsync(equipe, "Mercado Central");
        var contato = await ContatoAsync(equipe, cliente);
        var deOutro = await ContatoAsync(equipe, outroCliente);
        var inativo = await ContatoAsync(equipe, cliente);
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{cliente}/contatos/{inativo}");
        var item = await ItemAsync(equipe.TenantId, anexos: 1);
        var casos = new (object Corpo, string Campo)[]
        {
            (new { contatoId = contato }, "clienteId"),
            (new { clienteId = cliente }, "contatoId"),
            (new { clienteId = cliente, cadastrarRemetente = false }, "contatoId"),
            (new { clienteId = cliente, contatoId = contato, cadastrarRemetente = true }, "cadastrarRemetente"),
            (new { clienteId = cliente, contatoId = deOutro }, "contatoId"),
            (new { clienteId = cliente, contatoId = inativo }, "contatoId"),
            (new { clienteId = cliente, contatoId = Guid.NewGuid() }, "contatoId"),
        };

        foreach (var (corpo, campo) in casos)
        {
            using var resposta = await equipe.EnviarAsync(HttpMethod.Post, $"{Rota}/{item.Id}/conversao", corpo);
            var problema = await ProblemaAsync(resposta);
            resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest, "{0}", JsonSerializer.Serialize(corpo));
            problema.GetProperty("type").GetString().Should().EndWith("/validacao");
            problema.GetProperty("errors").TryGetProperty(campo, out _).Should().BeTrue("{0} → {1}", JsonSerializer.Serialize(corpo), campo);
        }

        await NadaMudouAsync(equipe.TenantId, item);
    }

    [Fact] // isolamento entre tenants no contato escolhido: o contato de B não existe para A (400 no campo, nada muda)
    public async Task Converter_ContatoDeOutraEmpresa_400NoContatoIdENadaMuda()
    {
        var a = await Equipe.CriarAsync(api);
        var b = await Equipe.CriarAsync(api);
        var clienteA = await Cenarios.ClienteAsync(a);
        var clienteB = await Cenarios.ClienteAsync(b);
        var contatoB = await ContatoAsync(b, clienteB);
        var item = await ItemAsync(a.TenantId, anexos: 1);

        using var resposta = await a.EnviarAsync(
            HttpMethod.Post, $"{Rota}/{item.Id}/conversao", new { clienteId = clienteA, contatoId = contatoB });

        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ProblemaAsync(resposta)).GetProperty("errors").TryGetProperty("contatoId", out _).Should().BeTrue();
        await NadaMudouAsync(a.TenantId, item);
        (await SolicitacoesAsync(b.TenantId)).Should().Be(0);
    }

    [Fact] // F15-105 (e F15-17): sem liberação, nasce, sem aviso ao contato, e o e-mail interno só ao criador
    public async Task Converter_EmpresaNaoLiberada_SemAvisoDeRecebidaEEmailInternoSoAoCriador()
    {
        var equipe = await Equipe.CriarAsync(api, confirmar: false);
        var outroDono = await equipe.ComPapelAsync(Papel.NomeDono);
        var eu = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu", token: outroDono);
        var emailOutro = eu.GetProperty("email").GetString()!;
        var cliente = await Cenarios.ClienteAsync(equipe);
        var email = $"carlos-{Guid.NewGuid():N}@bomgrao.com.br";
        var contato = await ContatoAsync(equipe, cliente, email);
        var item = await ItemAsync(equipe.TenantId);

        var criada = await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"{Rota}/{item.Id}/conversao", new { clienteId = cliente, contatoId = contato });

        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/solicitacoes/{criada.GetProperty("solicitacaoId").GetGuid()}"))
            .GetProperty("origem").GetString().Should().Be("EMAIL", "a solicitação nasce como no F15-73");
        api.Emails.Para(email).Should().BeEmpty("o aviso de recebida não sai, como no F15-18");
        api.Emails.Para(equipe.EmailDono).Should().ContainSingle(m => m.Categoria == "aviso-nova-solicitacao");
        api.Emails.Para(emailOutro).Should().NotContain(m => m.Categoria == "aviso-nova-solicitacao");
        var sino = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/notificacoes", token: outroDono);
        sino.GetProperty("itens").EnumerateArray().Should().Contain(n => n.GetProperty("categoria").GetString() == "NOVA_SOLICITACAO");
    }

    [Fact] // F15-73 (F15-104 no caminho da conversão): a trilha sem o endereço nem o texto
    public async Task Converter_CadastrarRemetente_TrilhaTriagemConversaoComMotivoEResultado()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var remetente = $"pedro-{Guid.NewGuid():N}@outro.com.br";
        var item = await ItemAsync(equipe.TenantId, remetente: remetente);

        var criada = await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"{Rota}/{item.Id}/conversao", new { clienteId = cliente, cadastrarRemetente = true });

        var trilha = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auditoria?acao=triagem.conversao");
        var registro = trilha.GetProperty("itens").EnumerateArray().Should().ContainSingle().Subject;
        registro.GetProperty("alvoTipo").GetString().Should().Be("triagem-email");
        registro.GetProperty("alvoId").GetGuid().Should().Be(item.Id);
        var dados = registro.GetProperty("dados");
        dados.GetProperty("motivo").GetString().Should().Be("DESCONHECIDO");
        dados.GetProperty("solicitacaoId").GetGuid().Should().Be(criada.GetProperty("solicitacaoId").GetGuid());
        dados.GetProperty("contatoCadastrado").GetBoolean().Should().BeTrue();
        dados.GetProperty("contatoId").GetGuid().Should().NotBeEmpty();
        dados.GetRawText().Should().NotContain(remetente).And.NotContain("Quanto custa").And.NotContain("Orçamento");
    }

    [Fact] // portal sem item interno: o contato vê a mensagem com os anexos, nunca a nota do sistema dos recusados
    public async Task Portal_ContatoEscolhidoComConta_VeAMensagemSemANotaDoSistema()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var portal = await ContatosDoPortal.CriarAsync(api, equipe, cliente);
        var item = await ItemAsync(equipe.TenantId, anexos: 1);

        var criada = await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"{Rota}/{item.Id}/conversao", new { clienteId = cliente, contatoId = portal.Id });

        var linha = await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/portal/solicitacoes/{criada.GetProperty("solicitacaoId").GetGuid()}/interacoes",
            token: portal.Token);
        var mensagem = linha.EnumerateArray().Should().ContainSingle("só a mensagem do contato; a nota é INTERNA").Subject;
        mensagem.GetProperty("anexos").GetArrayLength().Should().Be(1);
        mensagem.GetProperty("canal").GetString().Should().Be("EMAIL");
        linha.GetRawText().Should().NotContain("programa.exe");
    }

    [Fact] // portal sem item interno: o contrato do portal não ganha a rota nem o corpo da conversão
    public async Task ContratoDoPortal_SemConversaoDaTriagem()
    {
        using var http = api.NovoHttp();
        using var resposta = await http.GetAsync(new Uri("/openapi/portal.json", UriKind.Relative));

        var documento = await resposta.Content.ReadAsStringAsync();

        documento.Should().NotContainEquivalentOf("conversao").And.NotContainEquivalentOf("cadastrarRemetente");
    }
}
