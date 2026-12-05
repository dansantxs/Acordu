using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Api.Jobs;
using Acordu.Application.Anexos;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;
using Acordu.Infrastructure.Persistence.Auditoria;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F15, F15m (F15-80, F15-81, F15-83, F15-101, F15-102, F15-104; RF-SOL-15; design D10, nota "cenários que valem
/// para mais de um caminho"; contrato §18): as regras comuns das três ações da triagem (converter, juntar, descartar),
/// cada teste percorrendo os três caminhos: só leitura, corrida, item que já saiu, ids de outra empresa, contato que não
/// serve e a trilha.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class RegrasComunsTriagemEmailTests(ApiFixture api)
{
    private const string Rota = "/api/v1/triagem-email";
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

    private async Task<ItemTriagemEmail> ItemAsync(Guid tenantId, int anexos = 1, DateTimeOffset? recebidoEm = null, string? remetente = null)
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
            id, tenantId, remetente ?? $"pedro-{Guid.NewGuid():N}@outro.com.br", "Pedro Araújo", "Orçamento do forno",
            "Quanto custa a troca da resistência?", MotivoTriagem.ContatoInativo, [], novos, null, RecebimentoAnexos.Politica,
            recebidoEm ?? api.Relogio.Agora);
        await using var db = api.DaEquipe(tenantId);
        db.Add(item);
        await db.SaveChangesAsync();
        return item;
    }

    /// <summary>Empresa com um cliente, um contato ativo dele e uma solicitação aberta desse cliente.</summary>
    private async Task<Cenario> CenarioAsync(bool confirmar = true)
    {
        var equipe = await Equipe.CriarAsync(api, confirmar);
        var cliente = await Cenarios.ClienteAsync(equipe);
        var contato = Cenarios.Id(await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{cliente}/contatos",
            new { nome = "Carlos Prado", email = $"carlos-{Guid.NewGuid():N}@bomgrao.com.br" }));
        var solicitacao = await Cenarios.SolicitacaoAsync(equipe, cliente);
        return new Cenario(equipe, cliente, contato, solicitacao);
    }

    private static (HttpMethod Metodo, string Rota, object? Corpo) Converter(Cenario c, Guid item) =>
        (HttpMethod.Post, $"{Rota}/{item}/conversao", new { clienteId = c.Cliente, contatoId = c.Contato });

    private static (HttpMethod Metodo, string Rota, object? Corpo) Juntar(Cenario c, Guid item) =>
        (HttpMethod.Post, $"{Rota}/{item}/juncao", new { solicitacaoId = c.Solicitacao, contatoId = c.Contato });

    private static (HttpMethod Metodo, string Rota, object? Corpo) Descartar(Guid item) => (HttpMethod.Delete, $"{Rota}/{item}", null);

    /// <summary>As três ações sobre o mesmo item.</summary>
    private static IEnumerable<(string Acao, HttpMethod Metodo, string Rota, object? Corpo)> TresAcoes(Cenario c, Guid item)
    {
        var (mc, rc, cc) = Converter(c, item);
        var (mj, rj, cj) = Juntar(c, item);
        var (md, rd, cd) = Descartar(item);
        return [("converter", mc, rc, cc), ("juntar", mj, rj, cj), ("descartar", md, rd, cd)];
    }

    private static async Task<HttpResponseMessage> EnviarAsync(Equipe equipe, HttpMethod metodo, string rota, object? corpo) =>
        corpo is null ? await equipe.EnviarAsync(metodo, rota) : await equipe.EnviarAsync(metodo, rota, corpo);

    private static async Task<string?> TipoAsync(HttpResponseMessage resposta) =>
        (await resposta.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("type").GetString();

    private async Task<Estado> EstadoAsync(Cenario c)
    {
        await using var db = api.DaEquipe(c.Equipe.TenantId);
        return new Estado(
            await db.ItensTriagemEmail.AsNoTracking().CountAsync(),
            await db.Solicitacoes.AsNoTracking().CountAsync(),
            await db.Interacoes.AsNoTracking().CountAsync(),
            (await db.Clientes.AsNoTracking().SingleAsync(x => x.Id == c.Cliente)).Contatos.Count,
            await db.Set<RegistroAuditoria>().AsNoTracking().CountAsync(r => r.Acao.StartsWith("triagem.")),
            api.Arquivos.ComPrefixo($"{c.Equipe.TenantId}/"));
    }

    [Theory] // F15-80: a leitura segue; converter, juntar e descartar são gravação da empresa (422) e nada muda
    [InlineData("VENCIDA")]
    [InlineData("CANCELADA")]
    public async Task Acoes_EmpresaSoLeitura_LeituraSegueEAsTresAcoes422SemMudarNada(string situacao)
    {
        var c = await CenarioAsync();
        var item = await ItemAsync(c.Equipe.TenantId, anexos: 2);
        var antes = await EstadoAsync(c);
        var desde = api.Relogio.Agora.ToUniversalTime();
        await using (var db = api.DaEquipe(c.Equipe.TenantId))
        {
            await db.Database.ExecuteSqlAsync(
                $"UPDATE tenants SET situacao = {situacao}, somente_leitura_desde = {desde} WHERE id = {c.Equipe.TenantId}");
        }

        await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota);
        await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, Rota + "/resumo");
        await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Rota}/{item.Id}");
        foreach (var (acao, metodo, rota, corpo) in TresAcoes(c, item.Id))
        {
            using var resposta = await EnviarAsync(c.Equipe, metodo, rota, corpo);
            resposta.StatusCode.Should().Be((HttpStatusCode)422, acao);
            (await TipoAsync(resposta)).Should().EndWith("/empresa-somente-leitura", acao);
        }

        (await EstadoAsync(c)).Should().Be(antes, "nada muda: item, solicitações, mensagens, contatos, trilha e arquivos");
        item.Anexos.Should().OnlyContain(a => api.Arquivos.Existe(a.ChaveArmazenamento));
    }

    [Fact] // F15-81: converter, juntar e descartar o mesmo item ao mesmo tempo; só uma vale e nada das outras é gravado
    public async Task Acoes_TresAoMesmoTempo_SoUmaValeEAsOutras409Ou404SemGravarNada()
    {
        var c = await CenarioAsync();
        var item = await ItemAsync(c.Equipe.TenantId, anexos: 2);
        var antes = await EstadoAsync(c);
        var acoes = TresAcoes(c, item.Id).Concat(TresAcoes(c, item.Id)).ToList();

        var respostas = await Task.WhenAll(acoes.Select(a => EnviarAsync(c.Equipe, a.Metodo, a.Rota, a.Corpo)));
        string vencedora;
        try
        {
            var venceram = acoes.Zip(respostas).Where(p => p.Second.IsSuccessStatusCode).ToList();
            venceram.Should().ContainSingle("só uma ação vale");
            vencedora = venceram[0].First.Acao;
            respostas.Where(r => !r.IsSuccessStatusCode).Should()
                .OnlyContain(r => r.StatusCode == HttpStatusCode.Conflict || r.StatusCode == HttpStatusCode.NotFound);
            foreach (var conflito in respostas.Where(r => r.StatusCode == HttpStatusCode.Conflict))
                (await TipoAsync(conflito)).Should().EndWith("/triagem-ja-tratada");
        }
        finally
        {
            foreach (var resposta in respostas)
                resposta.Dispose();
        }

        var depois = await EstadoAsync(c);
        depois.Itens.Should().Be(antes.Itens - 1, "o item saiu uma vez");
        depois.Solicitacoes.Should().Be(antes.Solicitacoes + (vencedora == "converter" ? 1 : 0), "nem segunda solicitação");
        depois.Interacoes.Should().Be(antes.Interacoes + (vencedora == "descartar" ? 0 : 1), "nem segunda mensagem");
        depois.Contatos.Should().Be(antes.Contatos, "nem contato");
        depois.Trilha.Should().Be(antes.Trilha + 1, "uma linha de trilha, a da ação que valeu");
        depois.Arquivos.Should().Be(vencedora == "descartar" ? 0 : 2, "só as cópias da ação que valeu ficam; os da triagem saem");
    }

    [Theory] // F15-83: o item que já saiu (convertido, juntado, descartado ou apagado pelo diário) é 404 em todas as ações
    [InlineData("converter")]
    [InlineData("juntar")]
    [InlineData("descartar")]
    [InlineData("diario")]
    public async Task Acoes_ItemQueJaSaiu_404AoAbrirEEmCadaAcaoSemGravarNada(string comoSaiu)
    {
        var c = await CenarioAsync();
        var item = await ItemAsync(
            c.Equipe.TenantId, recebidoEm: comoSaiu == "diario" ? api.Relogio.Agora.AddDays(-31) : api.Relogio.Agora);
        if (comoSaiu == "diario")
        {
            await DiarioAsync();
        }
        else
        {
            var (_, metodo, rota, corpo) = TresAcoes(c, item.Id).Single(a => a.Acao == comoSaiu);
            using var primeira = await EnviarAsync(c.Equipe, metodo, rota, corpo);
            primeira.IsSuccessStatusCode.Should().BeTrue(await primeira.Content.ReadAsStringAsync());
        }

        var antes = await EstadoAsync(c);

        await c.Equipe.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Get, $"{Rota}/{item.Id}");
        foreach (var (acao, metodo, rota, corpo) in TresAcoes(c, item.Id))
        {
            using var resposta = await EnviarAsync(c.Equipe, metodo, rota, corpo);
            resposta.StatusCode.Should().Be(HttpStatusCode.NotFound, acao);
            (await TipoAsync(resposta)).Should().EndWith("/nao-encontrado", acao);
        }

        (await EstadoAsync(c)).Should().Be(antes, "nada é gravado");
    }

    [Fact] // F15-101: converter com um cliente de B ou juntar a uma solicitação de B, a partir de A, é 404; nada muda em A nem em B
    public async Task Acoes_ClienteOuSolicitacaoDeOutraEmpresa_404ENadaMudaEmAEmB()
    {
        var a = await CenarioAsync();
        var b = await CenarioAsync();
        var item = await ItemAsync(a.Equipe.TenantId, anexos: 1);
        var antesA = await EstadoAsync(a);
        var antesB = await EstadoAsync(b);

        foreach (var (metodo, rota, corpo) in new[] { Converter(b, item.Id), Juntar(b, item.Id) })
        {
            using var resposta = await EnviarAsync(a.Equipe, metodo, rota, corpo);
            resposta.StatusCode.Should().Be(HttpStatusCode.NotFound, rota);
            (await TipoAsync(resposta)).Should().EndWith("/nao-encontrado", rota);
        }

        (await EstadoAsync(a)).Should().Be(antesA, "o item fica e nada nasce em A");
        (await EstadoAsync(b)).Should().Be(antesB, "nada entra em B");
    }

    [Fact] // F15-102: contato inativo, de outro cliente (ou do cliente da solicitação, na junção) é 400 no campo; nada muda
    public async Task Acoes_ContatoInativoOuDeOutroCliente_400NoContatoIdENadaMuda()
    {
        var c = await CenarioAsync();
        var outroCliente = await Cenarios.ClienteAsync(c.Equipe, "Mercado Central");
        var deOutro = Cenarios.Id(await c.Equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{outroCliente}/contatos",
            new { nome = "Marta Lima", email = $"marta-{Guid.NewGuid():N}@mercado.com.br" }));
        var inativo = Cenarios.Id(await c.Equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{c.Cliente}/contatos",
            new { nome = "Ana Prado", email = $"ana-{Guid.NewGuid():N}@bomgrao.com.br" }));
        await c.Equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{c.Cliente}/contatos/{inativo}");
        var item = await ItemAsync(c.Equipe.TenantId, anexos: 1);
        var antes = await EstadoAsync(c);

        foreach (var contato in new[] { deOutro, inativo })
        {
            foreach (var (metodo, rota, corpo) in new[]
            {
                Converter(c with { Contato = contato }, item.Id),
                Juntar(c with { Contato = contato }, item.Id),
            })
            {
                using var resposta = await EnviarAsync(c.Equipe, metodo, rota, corpo);
                var problema = await resposta.Content.ReadFromJsonAsync<JsonElement>();
                resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest, rota);
                problema.GetProperty("type").GetString().Should().EndWith("/validacao");
                problema.GetProperty("errors").TryGetProperty("contatoId", out _).Should().BeTrue(rota);
            }
        }

        (await EstadoAsync(c)).Should().Be(antes, "nada muda e o item fica");
    }

    [Fact] // F15-104: a trilha das três ações, com quem e quando, o motivo e o resultado, sem o endereço nem o texto
    public async Task Acoes_ConverterJuntarDescartar_TrilhaDeCadaUmaComQuemQuandoMotivoEResultado()
    {
        var c = await CenarioAsync();
        var usuario = (await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu")).GetProperty("usuarioId").GetGuid();
        var remetente = $"pedro-{Guid.NewGuid():N}@outro.com.br";
        var paraConverter = await ItemAsync(c.Equipe.TenantId, remetente: remetente);
        var paraJuntar = await ItemAsync(c.Equipe.TenantId, remetente: remetente);
        var paraDescartar = await ItemAsync(c.Equipe.TenantId, remetente: remetente);

        var convertida = await c.Equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"{Rota}/{paraConverter.Id}/conversao", new { clienteId = c.Cliente, contatoId = c.Contato });
        var juntada = await c.Equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"{Rota}/{paraJuntar.Id}/juncao", new { solicitacaoId = c.Solicitacao, contatoId = c.Contato });
        await c.Equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"{Rota}/{paraDescartar.Id}");

        var conversao = await RegistroAsync(c, "triagem.conversao", paraConverter.Id, usuario, remetente);
        conversao.GetProperty("solicitacaoId").GetGuid().Should().Be(convertida.GetProperty("solicitacaoId").GetGuid());
        conversao.GetProperty("contatoId").GetGuid().Should().Be(c.Contato);
        conversao.GetProperty("contatoCadastrado").GetBoolean().Should().BeFalse();
        var juncao = await RegistroAsync(c, "triagem.juncao", paraJuntar.Id, usuario, remetente);
        juncao.GetProperty("solicitacaoId").GetGuid().Should().Be(c.Solicitacao);
        juncao.GetProperty("interacaoId").GetGuid().Should().Be(juntada.GetProperty("interacaoId").GetGuid());
        juncao.GetProperty("contatoId").GetGuid().Should().Be(c.Contato);
        await RegistroAsync(c, "triagem.descarte", paraDescartar.Id, usuario, remetente);
    }

    /// <summary>A única linha da <paramref name="acao"/>: o item no alvo, quem e quando, o motivo, sem endereço nem texto; devolve os dados.</summary>
    private async Task<JsonElement> RegistroAsync(Cenario c, string acao, Guid item, Guid usuario, string remetente)
    {
        var trilha = await c.Equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/auditoria?acao={acao}");
        var registro = trilha.GetProperty("itens").EnumerateArray().Should().ContainSingle(acao).Subject;
        registro.GetProperty("alvoTipo").GetString().Should().Be("triagem-email");
        registro.GetProperty("alvoId").GetGuid().Should().Be(item);
        registro.GetProperty("usuario").GetProperty("id").GetGuid().Should().Be(usuario, "quem");
        registro.GetProperty("ocorridoEm").GetDateTimeOffset().Should().BeCloseTo(api.Relogio.Agora, TimeSpan.FromSeconds(1), "quando");
        var dados = registro.GetProperty("dados");
        dados.GetProperty("motivo").GetString().Should().Be("CONTATO_INATIVO");
        dados.GetRawText().Should().NotContain(remetente).And.NotContain("@").And.NotContain("Quanto custa").And.NotContain("Orçamento");
        return dados;
    }

    private async Task DiarioAsync()
    {
        using var http = api.NovoHttp();
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, new Uri("/internal/jobs/diario", UriKind.Relative));
        requisicao.Headers.Add(JobsEndpoints.CabecalhoToken, ApiFixture.TokenJobs);
        using var resposta = await http.SendAsync(requisicao);
        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private sealed record Cenario(Equipe Equipe, Guid Cliente, Guid Contato, Guid Solicitacao);

    private sealed record Estado(int Itens, int Solicitacoes, int Interacoes, int Contatos, int Trilha, int Arquivos);
}
