using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Domain.Acesso;
using Acordu.Domain.Entities;
using Acordu.Infrastructure.Persistence.Notificacoes;
using Microsoft.EntityFrameworkCore;
using static Acordu.Api.FunctionalTests.Apoio.Cenarios;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F17, F17e (design D7; contrato §11 e §12b): o aviso da primeira leitura de uma entrega, pelo download do portal,
/// no sino e por e-mail, na categoria ENTREGAS, a quem marcou e ao responsável; nada na releitura, no só leitura nem ao
/// contato; sem e-mail na demonstração.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class AvisosDeEntregaTests(ApiFixture api)
{
    private const string Categoria = "aviso-entrega-lida";
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\nproposta assinada");

    private sealed record Pessoa(Guid Id, string Email, string Token);

    /// <summary>Solicitação com o membro como responsável, e a resposta de quem marca com proposta.pdf como entrega.</summary>
    private sealed record Cenario(Equipe Equipe, Pessoa Dono, Pessoa Membro, Guid Cliente, Guid Solicitacao, int Numero, Guid Entrega);

    private static async Task<Pessoa> PessoaAsync(Equipe equipe, string token)
    {
        var eu = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu", token: token);
        return new Pessoa(eu.GetProperty("usuarioId").GetGuid(), eu.GetProperty("email").GetString()!, token);
    }

    /// <param name="marcaODono">Quem responde e marca: o Dono (padrão) ou o membro.</param>
    /// <param name="responsavelODono">Responsável da solicitação: o membro (padrão) ou o Dono.</param>
    private async Task<Cenario> CenarioAsync(bool marcaODono = true, bool responsavelODono = false)
    {
        var equipe = await Equipe.CriarAsync(api);
        var dono = await PessoaAsync(equipe, equipe.Dono);
        var membro = await PessoaAsync(equipe, await equipe.ComPapelAsync(Papel.NomeMembro));
        var cliente = await ClienteAsync(equipe);
        var solicitacao = await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/solicitacoes", new
        {
            clienteId = cliente, titulo = "Proposta do evento", prioridade = "MEDIA", responsavelId = responsavelODono ? dono.Id : membro.Id,
        });
        var entrega = await RespostaAsync(equipe, Id(solicitacao), marcaODono ? dono.Token : membro.Token);
        return new Cenario(equipe, dono, membro, cliente, Id(solicitacao), solicitacao.GetProperty("numero").GetInt32(), entrega);
    }

    /// <summary>Resposta EXTERNA com proposta.pdf marcada como entrega no envio e arte.png comum; devolve o Id da entrega.</summary>
    private async Task<Guid> RespostaAsync(Equipe equipe, Guid solicitacao, string token)
    {
        using var formulario = new MultipartFormDataContent
        {
            { new StringContent("Segue a proposta"), "texto" },
            { new StringContent("EXTERNA"), "visibilidade" },
            { new StringContent("1"), "entregas" },
        };
        foreach (var (nome, conteudo) in new[] { ("arte.png", Png), ("proposta.pdf", Pdf) })
        {
            var parte = new ByteArrayContent(conteudo);
            parte.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            formulario.Add(parte, "anexos", nome);
        }

        using var http = api.NovoHttp();
        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri($"/api/v1/solicitacoes/{solicitacao}/interacoes", UriKind.Relative))
        {
            Content = formulario,
        };
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var resposta = await http.SendAsync(pedido);
        var texto = await resposta.Content.ReadAsStringAsync();
        resposta.StatusCode.Should().Be(HttpStatusCode.Created, "corpo: {0}", texto);
        return JsonDocument.Parse(texto).RootElement.GetProperty("anexos").EnumerateArray()
            .Single(a => a.GetProperty("nomeArquivo").GetString() == "proposta.pdf").GetProperty("id").GetGuid();
    }

    private static Task<JsonElement> BaixarAsync(Equipe equipe, Guid anexo, string token) =>
        equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/portal/anexos/{anexo}/download", token: token);

    /// <summary>Os avisos ENTREGAS no sino da pessoa, lidos direto do banco (vale também para quem saiu da equipe).</summary>
    private async Task<List<Notificacao>> SinoAsync(Guid tenant, Guid usuario)
    {
        await using var db = api.DaEquipe(tenant);
        return await db.Set<Notificacao>().AsNoTracking()
            .Where(n => n.UsuarioId == usuario && n.Categoria == "ENTREGAS").ToListAsync();
    }

    /// <summary>Os títulos ENTREGAS como a pessoa os vê: o nome de quem leu entra na leitura do sino (F22, D6).</summary>
    private static async Task<List<string>> TitulosAsync(Equipe equipe, Pessoa pessoa) =>
        [.. (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/notificacoes", token: pessoa.Token))
            .GetProperty("itens").EnumerateArray()
            .Where(n => n.GetProperty("categoria").GetString() == "ENTREGAS")
            .Select(n => n.GetProperty("titulo").GetString()!)];

    private IReadOnlyList<Application.Abstractions.MensagemEmail> Emails(string para) =>
        [.. api.Emails.Para(para).Where(m => m.Categoria == Categoria)];

    [Fact] // F17-34
    public async Task Baixar_PrimeiraLeitura_QuemMarcouEResponsavelRecebemNoSinoEPorEmailEOContatoNada()
    {
        var c = await CenarioAsync();
        var contato = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente);

        await BaixarAsync(c.Equipe, c.Entrega, contato.Token);

        var titulo = $"Entrega lida em #{c.Numero}: proposta.pdf, por Marina Souza";
        foreach (var pessoa in new[] { c.Dono, c.Membro })
        {
            var sino = await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/notificacoes", token: pessoa.Token);
            var item = sino.GetProperty("itens").EnumerateArray().Should()
                .ContainSingle(n => n.GetProperty("categoria").GetString() == "ENTREGAS").Subject;
            item.GetProperty("titulo").GetString().Should().Be(titulo);
            item.GetProperty("link").GetString().Should().EndWith($"/solicitacoes/{c.Solicitacao}");
            var email = Emails(pessoa.Email).Should().ContainSingle().Subject;
            email.Assunto.Should().Be(titulo);
            email.Texto.Should().Contain($"#{c.Numero} — Proposta do evento").And.Contain("proposta.pdf").And.Contain("Marina Souza")
                .And.Contain($"/solicitacoes/{c.Solicitacao}");
        }

        api.Emails.Para(contato.Email).Should().NotContain(m => m.Categoria == Categoria, "o contato não recebe nada");
    }

    [Fact] // F17-34: quem marcou é o responsável: um aviso só
    public async Task Baixar_QuemMarcouEOResponsavel_UmAvisoSo()
    {
        var c = await CenarioAsync(marcaODono: true, responsavelODono: true);
        var contato = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente);

        await BaixarAsync(c.Equipe, c.Entrega, contato.Token);

        (await SinoAsync(c.Equipe.TenantId, c.Dono.Id)).Should().ContainSingle();
        Emails(c.Dono.Email).Should().ContainSingle();
        (await SinoAsync(c.Equipe.TenantId, c.Membro.Id)).Should().BeEmpty();
        Emails(c.Membro.Email).Should().BeEmpty();
    }

    [Fact] // F17-35: o mesmo contato de novo e outro contato depois: nenhum aviso a mais
    public async Task Baixar_EntregaJaLida_MesmoContatoOuOutro_NenhumAvisoAMais()
    {
        var c = await CenarioAsync();
        var contato = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente);
        var colega = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente, nome: "Rita Alves");
        await BaixarAsync(c.Equipe, c.Entrega, contato.Token);

        await BaixarAsync(c.Equipe, c.Entrega, contato.Token);
        await BaixarAsync(c.Equipe, c.Entrega, colega.Token);

        foreach (var pessoa in new[] { c.Dono, c.Membro })
        {
            (await TitulosAsync(c.Equipe, pessoa)).Should().ContainSingle().Which.Should().EndWith("por Marina Souza");
            Emails(pessoa.Email).Should().ContainSingle();
        }
    }

    [Fact] // F17-36: dois contatos leem ao mesmo tempo: um aviso só para cada destinatário, o da primeira leitura gravada
    public async Task Baixar_DoisContatosAoMesmoTempo_UmAvisoSo()
    {
        var c = await CenarioAsync();
        var contato = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente);
        var colega = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente, nome: "Rita Alves");

        await Task.WhenAll(BaixarAsync(c.Equipe, c.Entrega, contato.Token), BaixarAsync(c.Equipe, c.Entrega, colega.Token));

        await using var db = api.DaEquipe(c.Equipe.TenantId);
        (await db.LeiturasEntrega.CountAsync()).Should().Be(2, "as duas leituras são gravadas");
        var titulos = new List<string>();
        foreach (var pessoa in new[] { c.Dono, c.Membro })
        {
            var titulo = (await TitulosAsync(c.Equipe, pessoa)).Should().ContainSingle().Subject;
            titulos.Add(titulo);
            // O sino monta o nome na leitura (F22, D6); o assunto do e-mail é o da leitura que avisou. Têm de ser a mesma.
            Emails(pessoa.Email).Should().ContainSingle().Which.Assunto.Should().Be(titulo);
        }

        titulos.Distinct().Should().ContainSingle("o aviso é um só, da leitura que entrou primeiro")
            .Which.Should().Match(t => t.EndsWith("por Marina Souza", StringComparison.Ordinal) || t.EndsWith("por Rita Alves", StringComparison.Ordinal));
    }

    [Theory] // F17-37: quem marcou saiu da equipe ou perdeu solicitacao.ver: nada para ele; o responsável recebe normalmente
    [InlineData("saiu")]
    [InlineData("perdeu")]
    public async Task Baixar_QuemMarcouSaiuOuPerdeuAPermissao_NadaParaEleEOResponsavelNormal(string caso)
    {
        var c = await CenarioAsync(marcaODono: false, responsavelODono: true);
        var contato = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente);
        if (caso == "saiu")
        {
            await c.Equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/usuarios/{c.Membro.Id}");
        }
        else
        {
            var papel = await c.Equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/papeis", new
            {
                nome = "Só tarefas", permissoes = new[] { Permissoes.TarefaVer },
            });
            await c.Equipe.EsperarAsync(
                HttpStatusCode.OK, HttpMethod.Patch, $"/api/v1/usuarios/{c.Membro.Id}/papel", new { papelId = Id(papel) });
        }

        await BaixarAsync(c.Equipe, c.Entrega, contato.Token);

        (await SinoAsync(c.Equipe.TenantId, c.Membro.Id)).Should().BeEmpty();
        Emails(c.Membro.Email).Should().BeEmpty();
        (await SinoAsync(c.Equipe.TenantId, c.Dono.Id)).Should().ContainSingle();
        Emails(c.Dono.Email).Should().ContainSingle();
    }

    [Fact] // F17-37 e RF-NOT-04: quem desligou o e-mail da ENTREGAS recebe só no sino; o outro, normalmente
    public async Task Baixar_EmailDaCategoriaDesligado_SoNoSinoEOOutroNormal()
    {
        var c = await CenarioAsync();
        var contato = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente);
        var preferencias = await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Put, "/api/v1/notificacoes/preferencias", new
        {
            categorias = new[] { new { categoria = "ENTREGAS", email = false } },
        });
        preferencias.GetProperty("categorias").EnumerateArray()
            .Single(p => p.GetProperty("categoria").GetString() == "ENTREGAS").GetProperty("email").GetBoolean().Should().BeFalse();

        await BaixarAsync(c.Equipe, c.Entrega, contato.Token);

        (await SinoAsync(c.Equipe.TenantId, c.Dono.Id)).Should().ContainSingle();
        Emails(c.Dono.Email).Should().BeEmpty();
        (await SinoAsync(c.Equipe.TenantId, c.Membro.Id)).Should().ContainSingle();
        Emails(c.Membro.Email).Should().ContainSingle();
    }

    [Fact] // F17-38: empresa de demonstração: o sino recebe e nenhum e-mail sai
    public async Task Baixar_EmpresaDeDemonstracao_SinoSemEmail()
    {
        var c = await CenarioAsync();
        var contato = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente);
        await using (var db = api.DaEquipe(c.Equipe.TenantId))
            await db.Database.ExecuteSqlAsync($"UPDATE tenants SET demonstracao = TRUE WHERE id = {c.Equipe.TenantId}");

        await BaixarAsync(c.Equipe, c.Entrega, contato.Token);

        foreach (var pessoa in new[] { c.Dono, c.Membro })
        {
            (await SinoAsync(c.Equipe.TenantId, pessoa.Id)).Should().ContainSingle();
            Emails(pessoa.Email).Should().BeEmpty();
        }
    }

    [Theory] // F17-53 (e o "só leitura" do F17-38): a leitura é gravada, mas nenhum aviso sai, nem no sino nem por e-mail
    [InlineData("VENCIDA")]
    [InlineData("CANCELADA")]
    public async Task Baixar_EmpresaSomenteLeitura_LeituraGravadaENenhumAviso(string situacao)
    {
        var c = await CenarioAsync();
        var contato = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente);
        var desde = api.Relogio.Agora.ToUniversalTime();
        await using (var db = api.DaEquipe(c.Equipe.TenantId))
        {
            await db.Database.ExecuteSqlAsync(
                $"UPDATE tenants SET situacao = {situacao}, somente_leitura_desde = {desde} WHERE id = {c.Equipe.TenantId}");
        }

        await BaixarAsync(c.Equipe, c.Entrega, contato.Token);

        await using var conferencia = api.DaEquipe(c.Equipe.TenantId);
        (await conferencia.LeiturasEntrega.CountAsync()).Should().Be(1, "a leitura é rastro e grava (F17-28)");
        foreach (var pessoa in new[] { c.Dono, c.Membro })
        {
            (await SinoAsync(c.Equipe.TenantId, pessoa.Id)).Should().BeEmpty();
            Emails(pessoa.Email).Should().BeEmpty();
        }

        api.Emails.Para(contato.Email).Should().NotContain(m => m.Categoria == Categoria);
    }

    [Fact] // F17-39: o sino e o e-mail não escrevem o nome do fornecedor
    public async Task Baixar_TextosDoAviso_SemONomeDoFornecedor()
    {
        var c = await CenarioAsync();
        var contato = await ContatosDoPortal.CriarAsync(api, c.Equipe, c.Cliente);

        await BaixarAsync(c.Equipe, c.Entrega, contato.Token);

        var sino = await SinoAsync(c.Equipe.TenantId, c.Dono.Id);
        var email = Emails(c.Dono.Email).Should().ContainSingle().Subject;
        foreach (var texto in new[] { sino.Single().Titulo, email.Assunto, email.Texto })
            texto.Should().NotContain("Acordu").And.NotContain("{{");
    }
}
