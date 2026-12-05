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
/// Spec do F15, F15m (F15-75, F15-100, F15-106; RF-SOL-15; design D10; contrato §18): a junção de um item da triagem a uma
/// solicitação aberta à conversa pela rota <c>POST /triagem-email/{id}/juncao</c>: o texto e os anexos entram como
/// mensagem EXTERNA do contato escolhido, no canal E-mail, com os efeitos da resposta por e-mail (retomada, avisos à equipe,
/// nada ao contato), e o item sai da triagem. As regras comuns das três ações estão em
/// <see cref="RegrasComunsTriagemEmailTests"/>. Os itens nascem pelo banco, como nas rotas do F15k.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class JuncaoTriagemEmailTests(ApiFixture api)
{
    private const string Rota = "/api/v1/triagem-email";
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

    /// <summary>Um item na triagem da empresa, com os anexos já no storage e um arquivo recusado na chegada.</summary>
    private async Task<ItemTriagemEmail> ItemAsync(Guid tenantId, int anexos = 0, string? texto = "O modelo é o FX-200.")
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
            id, tenantId, $"pedro-{Guid.NewGuid():N}@outro.com.br", "Pedro Araújo", "Re: Forno parou de novo", texto,
            MotivoTriagem.Desconhecido, [], novos,
            new AnexosRecusados([new AnexoRecusado("programa.exe", MotivoRecusaAnexo.TipoNaoPermitido)]),
            RecebimentoAnexos.Politica, api.Relogio.Agora);
        await using var db = api.DaEquipe(tenantId);
        db.Add(item);
        await db.SaveChangesAsync();
        return item;
    }

    /// <summary>Empresa com um cliente, o contato dele (com e-mail próprio) e uma solicitação dele, com responsável opcional.</summary>
    private static async Task<Cenario> CenarioAsync(Equipe equipe, Guid? responsavel = null)
    {
        var cliente = await Cenarios.ClienteAsync(equipe);
        var email = $"carlos-{Guid.NewGuid():N}@bomgrao.com.br";
        var contato = Cenarios.Id(await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos", new { nome = "Carlos Prado", email }));
        var solicitacao = Cenarios.Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/solicitacoes", new
        {
            clienteId = cliente,
            contatoId = contato,
            titulo = "Forno parou de novo",
            prioridade = "MEDIA",
            responsavelId = responsavel,
        }));
        return new Cenario(equipe, cliente, contato, email, solicitacao);
    }

    private static async Task ComentarAsync(Equipe equipe, Guid solicitacao) =>
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/solicitacoes/{solicitacao}/interacoes",
            new { texto = "Qual o modelo do forno?", visibilidade = "EXTERNA" });

    private static async Task<List<JsonElement>> InteracoesAsync(Equipe equipe, Guid solicitacao) =>
        [.. (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/solicitacoes/{solicitacao}/interacoes"))
            .EnumerateArray()];

    private static async Task<JsonElement> DetalheAsync(Equipe equipe, Guid solicitacao) =>
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/solicitacoes/{solicitacao}");

    private static async Task<List<JsonElement>> SeguidasAsync(Equipe equipe, string? token = null) =>
        [.. (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/notificacoes", token: token))
            .GetProperty("itens").EnumerateArray().Where(n => n.GetProperty("categoria").GetString() == "SEGUIDAS")];

    private async Task<bool> NaTriagemAsync(Guid tenantId, Guid itemId)
    {
        await using var db = api.DaEquipe(tenantId);
        return await db.ItensTriagemEmail.AsNoTracking().AnyAsync(i => i.Id == itemId);
    }

    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>();

    /// <summary>Nada da junção recusada ficou: o item na triagem com os arquivos, nenhuma mensagem nem cópia.</summary>
    private async Task NadaMudouAsync(Cenario c, ItemTriagemEmail item)
    {
        (await NaTriagemAsync(c.Equipe.TenantId, item.Id)).Should().BeTrue("o item fica na triagem");
        await using (var db = api.DaEquipe(c.Equipe.TenantId))
            (await db.Interacoes.AsNoTracking().CountAsync(i => i.SolicitacaoId == c.Solicitacao && i.AutorEhCliente))
                .Should().Be(0, "nada entra na conversa");
        item.Anexos.Should().OnlyContain(a => api.Arquivos.Existe(a.ChaveArmazenamento), "os arquivos do item ficam");
        api.Arquivos.ComPrefixo($"{c.Equipe.TenantId}/").Should().Be(item.Anexos.Count, "nenhuma cópia fica no storage");
    }

    [Fact] // F15-75 (com os efeitos do F15-30)
    public async Task Juntar_SolicitacaoAberta_MensagemExternaDoContatoNoCanalEmailComOsAnexosEItemSaiDaTriagem()
    {
        var equipe = await Equipe.CriarAsync(api);
        var c = await CenarioAsync(equipe);
        var item = await ItemAsync(equipe.TenantId, anexos: 2);

        using var resposta = await equipe.EnviarAsync(
            HttpMethod.Post, $"{Rota}/{item.Id}/juncao", new { solicitacaoId = c.Solicitacao, contatoId = c.Contato });

        resposta.StatusCode.Should().Be(HttpStatusCode.Created, await resposta.Content.ReadAsStringAsync());
        var interacao = (await CorpoAsync(resposta)).GetProperty("interacaoId").GetGuid();
        resposta.Headers.Location!.ToString().Should().Be($"/api/v1/solicitacoes/{c.Solicitacao}/interacoes");
        var linha = await InteracoesAsync(equipe, c.Solicitacao);
        var mensagem = linha.Should().ContainSingle(i => i.GetProperty("autorEhCliente").GetBoolean()).Subject;
        Cenarios.Id(mensagem).Should().Be(interacao);
        mensagem.GetProperty("visibilidade").GetString().Should().Be("EXTERNA");
        mensagem.GetProperty("canal").GetString().Should().Be("EMAIL");
        mensagem.GetProperty("autor").GetProperty("nome").GetString().Should().Be("Carlos Prado", "a mensagem é do contato escolhido");
        mensagem.GetProperty("texto").GetString().Should().Be("O modelo é o FX-200.");
        mensagem.GetProperty("anexos").EnumerateArray().Select(a => a.GetProperty("nomeArquivo").GetString())
            .Should().Equal("foto-0.png", "foto-1.png");
        var nota = linha.Should().ContainSingle(i => i.GetProperty("autorSistema").GetBoolean()).Subject;
        nota.GetProperty("visibilidade").GetString().Should().Be("INTERNA");
        nota.GetProperty("texto").GetString().Should().Contain("programa.exe", "os recusados na chegada não se perdem com o item");

        await using (var db = api.DaEquipe(equipe.TenantId))
        {
            var anexos = (await db.Interacoes.AsNoTracking().SingleAsync(i => i.Id == interacao)).Anexos;
            anexos.Should().OnlyContain(a => a.ChaveArmazenamento.StartsWith($"{equipe.TenantId}/{c.Solicitacao}/", StringComparison.Ordinal));
            anexos.Should().OnlyContain(a => api.Arquivos.Conteudo(a.ChaveArmazenamento).SequenceEqual(Png));
        }

        (await NaTriagemAsync(equipe.TenantId, item.Id)).Should().BeFalse("o item sai da triagem");
        item.Anexos.Should().OnlyContain(a => !api.Arquivos.Existe(a.ChaveArmazenamento), "os arquivos da triagem saem");
        await equipe.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Get, $"{Rota}/{item.Id}");
        (await DetalheAsync(equipe, c.Solicitacao)).GetProperty("contato").GetProperty("id").GetGuid().Should().Be(c.Contato);
        api.Emails.Para(item.RemetenteEmail!).Should().BeEmpty("nada é respondido ao remetente");
    }

    [Fact] // F15-75 com o F15-31: a solicitação AGUARDANDO_CLIENTE volta a EM_ANDAMENTO
    public async Task Juntar_AguardandoCliente_MensagemEntraEVoltaAEmAndamento()
    {
        var equipe = await Equipe.CriarAsync(api);
        var c = await CenarioAsync(equipe);
        await ComentarAsync(equipe, c.Solicitacao);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/solicitacoes/{c.Solicitacao}/aguardando-cliente");
        var item = await ItemAsync(equipe.TenantId);

        await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"{Rota}/{item.Id}/juncao", new { solicitacaoId = c.Solicitacao, contatoId = c.Contato });

        (await DetalheAsync(equipe, c.Solicitacao)).GetProperty("status").GetString().Should().Be("EM_ANDAMENTO", "como no F15-31");
    }

    [Fact] // F15-75: a solicitação RESOLVIDA recebe a mensagem e continua RESOLVIDA, como no F15-32
    public async Task Juntar_Resolvida_MensagemEntraEContinuaResolvida()
    {
        var equipe = await Equipe.CriarAsync(api);
        var c = await CenarioAsync(equipe);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/solicitacoes/{c.Solicitacao}/resolucao",
            new { solucao = new { texto = "Resistência trocada" } });
        var item = await ItemAsync(equipe.TenantId);

        await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"{Rota}/{item.Id}/juncao", new { solicitacaoId = c.Solicitacao, contatoId = c.Contato });

        (await DetalheAsync(equipe, c.Solicitacao)).GetProperty("status").GetString().Should().Be("RESOLVIDA");
        (await InteracoesAsync(equipe, c.Solicitacao)).Should().Contain(i => i.GetProperty("autorEhCliente").GetBoolean());
    }

    [Fact] // F15-75: o colega do cliente (qualquer contato ativo dele) pode ser o autor; o contato da solicitação não muda
    public async Task Juntar_ColegaDoCliente_MensagemDoColega()
    {
        var equipe = await Equipe.CriarAsync(api);
        var c = await CenarioAsync(equipe);
        var colega = Cenarios.Id(await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{c.Cliente}/contatos",
            new { nome = "Ana Prado", email = $"ana-{Guid.NewGuid():N}@bomgrao.com.br" }));
        var item = await ItemAsync(equipe.TenantId);

        await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"{Rota}/{item.Id}/juncao", new { solicitacaoId = c.Solicitacao, contatoId = colega });

        (await InteracoesAsync(equipe, c.Solicitacao)).Should().ContainSingle(i => i.GetProperty("autorEhCliente").GetBoolean())
            .Which.GetProperty("autor").GetProperty("nome").GetString().Should().Be("Ana Prado");
        (await DetalheAsync(equipe, c.Solicitacao)).GetProperty("contato").GetProperty("id").GetGuid().Should().Be(c.Contato);
    }

    [Fact] // F15-106 (empresa liberada): nada ao contato; o responsável e os seguidores no sino e por e-mail pela preferência
    public async Task Juntar_EmpresaLiberada_NadaAoContatoEResponsavelESeguidoresAvisadosComoNoF15_30()
    {
        var equipe = await Equipe.CriarAsync(api);
        var membro = await equipe.ComPapelAsync(Papel.NomeMembro);
        var eu = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu", token: membro);
        var c = await CenarioAsync(equipe, eu.GetProperty("usuarioId").GetGuid());
        await ComentarAsync(equipe, c.Solicitacao);
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Put, "/api/v1/notificacoes/preferencias", new
        {
            categorias = new[] { new { categoria = "SEGUIDAS", email = true } },
        }, membro);
        var numero = (await DetalheAsync(equipe, c.Solicitacao)).GetProperty("numero").GetInt32();
        var antes = api.Emails.Para(c.Email).Count;
        var item = await ItemAsync(equipe.TenantId);

        await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"{Rota}/{item.Id}/juncao", new { solicitacaoId = c.Solicitacao, contatoId = c.Contato });

        api.Emails.Para(c.Email).Should().HaveCount(antes, "a mensagem é do contato: nenhum aviso sai a ele (F15-56)");
        var titulo = $"O cliente respondeu em #{numero} Forno parou de novo";
        (await SeguidasAsync(equipe, membro)).Should().ContainSingle(n => n.GetProperty("titulo").GetString() == titulo, "o responsável");
        (await SeguidasAsync(equipe)).Should().ContainSingle(n => n.GetProperty("titulo").GetString() == titulo, "quem abriu e comentou segue");
        api.Emails.Para(eu.GetProperty("email").GetString()!)
            .Should().ContainSingle(m => m.Categoria == "aviso-seguidas" && m.Assunto == titulo, "o e-mail respeita a preferência (RF-NOT-04)");
    }

    [Fact] // F15-106 (empresa não liberada): o sino sempre; o e-mail ao responsável não sai (RF-AUT-06); nada ao contato
    public async Task Juntar_EmpresaNaoLiberada_SinoAoResponsavelSemEmailENadaAoContato()
    {
        var equipe = await Equipe.CriarAsync(api, confirmar: false);
        var membro = await equipe.ComPapelAsync(Papel.NomeMembro);
        var eu = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu", token: membro);
        var c = await CenarioAsync(equipe, eu.GetProperty("usuarioId").GetGuid());
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Put, "/api/v1/notificacoes/preferencias", new
        {
            categorias = new[] { new { categoria = "SEGUIDAS", email = true } },
        }, membro);
        var numero = (await DetalheAsync(equipe, c.Solicitacao)).GetProperty("numero").GetInt32();
        var item = await ItemAsync(equipe.TenantId);

        await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"{Rota}/{item.Id}/juncao", new { solicitacaoId = c.Solicitacao, contatoId = c.Contato });

        var titulo = $"O cliente respondeu em #{numero} Forno parou de novo";
        (await SeguidasAsync(equipe, membro)).Should().ContainSingle(n => n.GetProperty("titulo").GetString() == titulo, "o sino sempre");
        api.Emails.Para(eu.GetProperty("email").GetString()!).Should().NotContain(m => m.Categoria == "aviso-seguidas",
            "sem a liberação, o e-mail interno só vai a quem criou a empresa");
        api.Emails.Para(c.Email).Should().BeEmpty("nada ao contato");
    }

    [Theory] // F15-100
    [InlineData("CANCELADA")]
    [InlineData("FECHADA")]
    public async Task Juntar_SolicitacaoEncerrada_409SolicitacaoEncerradaENadaEntra(string status)
    {
        var equipe = await Equipe.CriarAsync(api);
        var c = await CenarioAsync(equipe);
        if (status == "CANCELADA")
        {
            await equipe.EsperarAsync(
                HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/solicitacoes/{c.Solicitacao}/cancelamento", new { motivo = "Cliente desistiu" });
        }
        else
        {
            await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/solicitacoes/{c.Solicitacao}/resolucao",
                new { solucao = new { texto = "Resistência trocada" } });
            await using var db = api.DaEquipe(equipe.TenantId);
            (await db.Solicitacoes.SingleAsync(s => s.Id == c.Solicitacao)).Fechar(api.Relogio.Agora);
            await db.SaveChangesAsync();
        }

        (await DetalheAsync(equipe, c.Solicitacao)).GetProperty("status").GetString().Should().Be(status);
        var item = await ItemAsync(equipe.TenantId, anexos: 1);

        using var resposta = await equipe.EnviarAsync(
            HttpMethod.Post, $"{Rota}/{item.Id}/juncao", new { solicitacaoId = c.Solicitacao, contatoId = c.Contato });

        resposta.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CorpoAsync(resposta)).GetProperty("type").GetString().Should().EndWith("/solicitacao-encerrada");
        await NadaMudouAsync(c, item);
    }

    [Fact] // permissão negada (403): solicitacao.criar sem solicitacao.comentar (D10), o Leitor e o contato do portal
    public async Task Juntar_SemSolicitacaoComentarLeitorOuContatoDoPortal_403SemMudarNada()
    {
        var equipe = await Equipe.CriarAsync(api);
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/papeis", new
        {
            nome = "Atendente",
            permissoes = new[] { Permissoes.SolicitacaoVer, Permissoes.SolicitacaoCriar, Permissoes.ClienteVer },
        });
        var atendente = await equipe.ComPapelAsync("Atendente");
        var leitor = await equipe.ComPapelAsync(Papel.NomeLeitor);
        var c = await CenarioAsync(equipe);
        var portal = await ContatosDoPortal.CriarAsync(api, equipe, c.Cliente);
        var item = await ItemAsync(equipe.TenantId, anexos: 1);

        foreach (var token in new[] { atendente, leitor, portal.Token })
        {
            using var resposta = await equipe.EnviarAsync(
                HttpMethod.Post, $"{Rota}/{item.Id}/juncao", new { solicitacaoId = c.Solicitacao, contatoId = c.Contato }, token);
            resposta.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        await NadaMudouAsync(c, item);
    }

    [Fact] // dado inválido (400 com errors): sem a solicitação ou sem o contato
    public async Task Juntar_CorpoInvalido_400ComOCampoEmErrors()
    {
        var equipe = await Equipe.CriarAsync(api);
        var c = await CenarioAsync(equipe);
        var item = await ItemAsync(equipe.TenantId, anexos: 1);
        var casos = new (object Corpo, string Campo)[]
        {
            (new { contatoId = c.Contato }, "solicitacaoId"),
            (new { solicitacaoId = c.Solicitacao }, "contatoId"),
            (new { solicitacaoId = Guid.Empty, contatoId = c.Contato }, "solicitacaoId"),
        };

        foreach (var (corpo, campo) in casos)
        {
            using var resposta = await equipe.EnviarAsync(HttpMethod.Post, $"{Rota}/{item.Id}/juncao", corpo);
            var problema = await CorpoAsync(resposta);
            resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest, "{0}", JsonSerializer.Serialize(corpo));
            problema.GetProperty("type").GetString().Should().EndWith("/validacao");
            problema.GetProperty("errors").TryGetProperty(campo, out _).Should().BeTrue("{0} → {1}", JsonSerializer.Serialize(corpo), campo);
        }

        await NadaMudouAsync(c, item);
    }

    [Fact] // plano-2, ressalva 6: a solicitação de um cliente inativo não recebe a junção (422, como a conversão no F15-84)
    public async Task Juntar_ClienteInativo_422TransicaoInvalidaENadaMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var c = await CenarioAsync(equipe);
        var item = await ItemAsync(equipe.TenantId, anexos: 1);
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{c.Cliente}");

        using var resposta = await equipe.EnviarAsync(
            HttpMethod.Post, $"{Rota}/{item.Id}/juncao", new { solicitacaoId = c.Solicitacao, contatoId = c.Contato });

        resposta.StatusCode.Should().Be((HttpStatusCode)422);
        (await CorpoAsync(resposta)).GetProperty("type").GetString().Should().EndWith("/transicao-invalida");
        await NadaMudouAsync(c, item);
    }

    [Fact] // o item sem texto nem anexo não vira mensagem (422)
    public async Task Juntar_ItemSemTextoNemAnexo_422TransicaoInvalidaENadaMuda()
    {
        var equipe = await Equipe.CriarAsync(api);
        var c = await CenarioAsync(equipe);
        var item = await ItemAsync(equipe.TenantId, texto: null);

        using var resposta = await equipe.EnviarAsync(
            HttpMethod.Post, $"{Rota}/{item.Id}/juncao", new { solicitacaoId = c.Solicitacao, contatoId = c.Contato });

        resposta.StatusCode.Should().Be((HttpStatusCode)422);
        (await CorpoAsync(resposta)).GetProperty("type").GetString().Should().EndWith("/transicao-invalida");
        await NadaMudouAsync(c, item);
    }

    [Fact] // outro tenant (404): o item de B visto de A, e o contato de B escolhido por A; nada muda em A nem em B
    public async Task Juntar_ItemOuContatoDeOutraEmpresa_404NoItemE400NoContatoENadaMuda()
    {
        var a = await Equipe.CriarAsync(api);
        var b = await Equipe.CriarAsync(api);
        var ca = await CenarioAsync(a);
        var cb = await CenarioAsync(b);
        var itemA = await ItemAsync(a.TenantId, anexos: 1);
        var itemB = await ItemAsync(b.TenantId, anexos: 1);

        using var doutro = await a.EnviarAsync(
            HttpMethod.Post, $"{Rota}/{itemB.Id}/juncao", new { solicitacaoId = ca.Solicitacao, contatoId = ca.Contato });
        using var contatoDeB = await a.EnviarAsync(
            HttpMethod.Post, $"{Rota}/{itemA.Id}/juncao", new { solicitacaoId = ca.Solicitacao, contatoId = cb.Contato });

        doutro.StatusCode.Should().Be(HttpStatusCode.NotFound, "o item de B não existe para A");
        (await CorpoAsync(doutro)).GetProperty("type").GetString().Should().EndWith("/nao-encontrado");
        contatoDeB.StatusCode.Should().Be(HttpStatusCode.BadRequest, "o contato de B não é do cliente de A");
        (await CorpoAsync(contatoDeB)).GetProperty("errors").TryGetProperty("contatoId", out _).Should().BeTrue();
        await NadaMudouAsync(ca, itemA);
        await NadaMudouAsync(cb, itemB);
    }

    [Fact] // portal sem item interno: o contato vê a mensagem com os anexos, nunca a nota do sistema dos recusados
    public async Task Portal_ContatoEscolhidoComConta_VeAMensagemSemANotaDoSistema()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var portal = await ContatosDoPortal.CriarAsync(api, equipe, cliente);
        var solicitacao = Cenarios.Id(await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/solicitacoes", new
        {
            clienteId = cliente,
            contatoId = portal.Id,
            titulo = "Forno parou de novo",
            prioridade = "MEDIA",
        }));
        var item = await ItemAsync(equipe.TenantId, anexos: 1);

        await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"{Rota}/{item.Id}/juncao", new { solicitacaoId = solicitacao, contatoId = portal.Id });

        var linha = await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/portal/solicitacoes/{solicitacao}/interacoes", token: portal.Token);
        var mensagem = linha.EnumerateArray().Should().ContainSingle("só a mensagem do contato; a nota é INTERNA").Subject;
        mensagem.GetProperty("anexos").GetArrayLength().Should().Be(1);
        mensagem.GetProperty("canal").GetString().Should().Be("EMAIL");
        mensagem.GetProperty("texto").GetString().Should().Be("O modelo é o FX-200.");
        linha.GetRawText().Should().NotContain("programa.exe");
    }

    [Fact] // portal sem item interno: o contrato do portal não ganha a rota nem o corpo da junção
    public async Task ContratoDoPortal_SemJuncaoDaTriagem()
    {
        using var http = api.NovoHttp();
        using var resposta = await http.GetAsync(new Uri("/openapi/portal.json", UriKind.Relative));

        var documento = await resposta.Content.ReadAsStringAsync();

        documento.Should().NotContainEquivalentOf("juncao").And.NotContainEquivalentOf("JuncaoTriagem");
    }

    private sealed record Cenario(Equipe Equipe, Guid Cliente, Guid Contato, string Email, Guid Solicitacao);
}
