using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Application.Auditoria;
using Acordu.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F14, F14-70 (F14p; design D14; ADR 0014, item 6; ADR 0008): toda ação do fornecedor na área (situação, convite,
/// lista de espera, liberação de documento, demonstração) fica na trilha sem tenant, com quem (o operador), quando, a empresa ou o e-mail
/// afetado e o antes e o depois. A conferência cobre todas as ações: uma ação <c>operacao.*</c> ou uma rota de ação nova da
/// área sem caso aqui quebra os testes de cobertura.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class TrilhaOperacaoTests(ApiFixture api)
{
    private const string Area = "/api/v1/operacao";
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    /// <summary>As ações da área que mudam algo, cada uma com a rota que a faz (a sessão de operação não é ação sobre alvo).</summary>
    public static TheoryData<string> Acoes => new()
    {
        AcoesAuditoria.OperacaoEmpresaAtivacao,
        AcoesAuditoria.OperacaoEmpresaProrrogacao,
        AcoesAuditoria.OperacaoEmpresaCancelamento,
        AcoesAuditoria.OperacaoEmpresaReativacao,
        AcoesAuditoria.OperacaoDocumentoLiberacao,
        AcoesAuditoria.OperacaoContaSegundoFatorDesligamento,
        AcoesAuditoria.OperacaoConviteEmissao,
        AcoesAuditoria.OperacaoConviteReenvio,
        AcoesAuditoria.OperacaoConviteRevogacao,
        AcoesAuditoria.OperacaoListaConvite,
        AcoesAuditoria.OperacaoListaDescarte,
        AcoesAuditoria.OperacaoDemonstracaoCriacao,
        AcoesAuditoria.OperacaoDemonstracaoRestauracao,
        AcoesAuditoria.OperacaoDemonstracaoIndicacao,
        AcoesAuditoria.OperacaoDemonstracaoRetirada,
    };

    /// <summary>A rota (método e caminho do OpenAPI da área) de cada ação conferida aqui.</summary>
    private static readonly Dictionary<string, string> RotaDaAcao = new(StringComparer.Ordinal)
    {
        [AcoesAuditoria.OperacaoEmpresaAtivacao] = "POST /api/v1/operacao/empresas/{id}/ativacao",
        [AcoesAuditoria.OperacaoEmpresaProrrogacao] = "POST /api/v1/operacao/empresas/{id}/prorrogacao",
        [AcoesAuditoria.OperacaoEmpresaCancelamento] = "POST /api/v1/operacao/empresas/{id}/cancelamento",
        [AcoesAuditoria.OperacaoEmpresaReativacao] = "POST /api/v1/operacao/empresas/{id}/reativacao",
        [AcoesAuditoria.OperacaoDocumentoLiberacao] = "POST /api/v1/operacao/documentos/liberacao",
        [AcoesAuditoria.OperacaoContaSegundoFatorDesligamento] = "POST /api/v1/operacao/contas/segundo-fator/desligamento",
        [AcoesAuditoria.OperacaoConviteEmissao] = "POST /api/v1/operacao/convites",
        [AcoesAuditoria.OperacaoConviteReenvio] = "POST /api/v1/operacao/convites/{id}/reenvio",
        [AcoesAuditoria.OperacaoConviteRevogacao] = "POST /api/v1/operacao/convites/{id}/revogacao",
        [AcoesAuditoria.OperacaoListaConvite] = "POST /api/v1/operacao/lista-espera/{id}/convite",
        [AcoesAuditoria.OperacaoListaDescarte] = "DELETE /api/v1/operacao/lista-espera/{id}",
        [AcoesAuditoria.OperacaoDemonstracaoCriacao] = "POST /api/v1/operacao/demonstracao",
        [AcoesAuditoria.OperacaoDemonstracaoRestauracao] = "POST /api/v1/operacao/demonstracao/restauracao",
        [AcoesAuditoria.OperacaoDemonstracaoIndicacao] = "POST /api/v1/operacao/demonstracao/indicacoes",
        [AcoesAuditoria.OperacaoDemonstracaoRetirada] = "DELETE /api/v1/operacao/demonstracao/indicacoes/{usuarioId}",
    };

    // ---------- F14-70: cada ação, na trilha ----------

    [Theory]
    [MemberData(nameof(Acoes))]
    public async Task Acao_Feita_TrilhaSemTenantComOperadorInstanteAfetadoEAntesEDepois(string acao) // F14-70
    {
        var operador = await OperadorDaOperacao.ContaAsync(api.App, OperadorDaOperacao.Email);
        var token = await OperadorDaOperacao.TokenAsync(api);
        var alvo = await PrepararAsync(acao, token);
        var antes = await IdsDaTrilhaAsync();

        await FazerAsync(acao, token, alvo);

        var novas = (await TrilhaAsync()).Where(l => !antes.Contains(l.Id)).ToList();
        var linha = novas.Should().ContainSingle(l => l.Acao == acao, "a ação deixa a sua linha").Which;
        linha.TenantId.Should().BeNull("a trilha da área fica fora do alcance de qualquer empresa");
        linha.UsuarioId.Should().Be(operador, "quem fez é o operador da sessão");
        linha.OcorridoEm.Should().Be(api.Relogio.Agora, "quando");
        novas.Should().OnlyContain(
            l => l.UsuarioId == operador && l.TenantId == null,
            "a ação não deixa outra linha fora da trilha da operação");
        if (acao == AcoesAuditoria.OperacaoContaSegundoFatorDesligamento)
        {
            // Só a conta no alvo: nem o e-mail nem código nenhum, e o antes e o depois estão no nome da ação (design do F20, D12).
            (linha.AlvoTipo, linha.AlvoId, linha.Dados).Should().Be(("usuario", (Guid?)alvo.Id, (string?)null));
            return;
        }

        var dados = JsonDocument.Parse(linha.Dados ?? "{}").RootElement;
        dados.TryGetProperty("antes", out _).Should().BeTrue("o antes, nulo quando o alvo não existia ({0})", linha.Dados);
        dados.TryGetProperty("depois", out _).Should().BeTrue("o depois, nulo quando o alvo deixou de existir ({0})", linha.Dados);
        ConferirAfetado(acao, alvo, linha, dados);
    }

    [Fact] // F14-70: o convite a partir da lista deixa também a emissão do convite, no mesmo formato
    public async Task ConviteDaLista_Feito_EmissaoDoConviteTambemNaTrilha()
    {
        var operador = await OperadorDaOperacao.ContaAsync(api.App, OperadorDaOperacao.Email);
        var token = await OperadorDaOperacao.TokenAsync(api);
        var alvo = await PrepararAsync(AcoesAuditoria.OperacaoListaConvite, token);
        var antes = await IdsDaTrilhaAsync();

        await FazerAsync(AcoesAuditoria.OperacaoListaConvite, token, alvo);

        var emissao = (await TrilhaAsync()).Where(l => !antes.Contains(l.Id))
            .Should().ContainSingle(l => l.Acao == AcoesAuditoria.OperacaoConviteEmissao).Which;
        emissao.UsuarioId.Should().Be(operador);
        emissao.AlvoTipo.Should().Be("convite");
        var dados = JsonDocument.Parse(emissao.Dados!).RootElement;
        dados.GetProperty("email").GetString().Should().Be(alvo.Email);
        dados.GetProperty("entradaListaEspera").GetGuid().Should().Be(alvo.Id);
        dados.GetProperty("antes").ValueKind.Should().Be(JsonValueKind.Null);
        dados.GetProperty("depois").GetProperty("situacao").GetString().Should().Be("PENDENTE");
    }

    [Fact] // F14-70: a ação recusada não deixa linha
    public async Task Acao_Recusada_NadaNaTrilha()
    {
        var token = await OperadorDaOperacao.TokenAsync(api);
        var alvo = await PrepararAsync(AcoesAuditoria.OperacaoEmpresaReativacao, token);
        await FazerAsync(AcoesAuditoria.OperacaoEmpresaReativacao, token, alvo);
        var antes = await IdsDaTrilhaAsync();

        using var resposta = await PostAsync(token, $"{Area}/empresas/{alvo.Id}/reativacao");

        ((int)resposta.StatusCode).Should().Be(422, "a empresa já está ativa");
        (await TrilhaAsync()).Where(l => !antes.Contains(l.Id)).Should().BeEmpty();
    }

    // ---------- F14-70: todas as ações da área estão conferidas ----------

    [Fact]
    public void Acoes_TodaAcaoOperacaoDaAuditoria_TemCasoNaConferencia()
    {
        var declaradas = typeof(AcoesAuditoria)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .Where(a => a.StartsWith("operacao.", StringComparison.Ordinal))
            .Except([AcoesAuditoria.OperacaoSessao, AcoesAuditoria.OperacaoSessaoFalha]);

        // TheoryData<T> do xUnit 2.9 enumera mais de um tipo de linha; a vista de object[] é a que o MemberData lê.
        ((IEnumerable<object[]>)Acoes).Select(linha => (string)linha[0]).Should().BeEquivalentTo(
            declaradas, "toda ação nova da área ganha um caso em Acao_Feita_TrilhaSemTenantComOperadorInstanteAfetadoEAntesEDepois");
    }

    [Fact]
    public async Task Rotas_TodaRotaQueMudaAlgoNaArea_TemCasoNaConferencia()
    {
        using var http = api.NovoHttp();
        var documento = JsonDocument.Parse(await http.GetStringAsync(new Uri("/openapi/operacao.json", UriKind.Relative))).RootElement;

        var rotas = documento.GetProperty("paths").EnumerateObject()
            .SelectMany(caminho => caminho.Value.EnumerateObject().Select(metodo => $"{metodo.Name.ToUpperInvariant()} {caminho.Name}"))
            .Where(r => !r.StartsWith("GET ", StringComparison.Ordinal) && !r.StartsWith("POST /api/v1/operacao/sessao", StringComparison.Ordinal));

        rotas.Should().BeEquivalentTo(
            RotaDaAcao.Values, "toda rota de ação da área tem a trilha conferida aqui (a sessão tem a sua, no F14k e no F20h)");
    }

    // ---------- apoio ----------

    /// <summary>
    /// O alvo da ação: a empresa, o convite ou a entrada (com o e-mail), ou o documento (sem id). Na demonstração, a
    /// empresa dela, com o e-mail e a conta da pessoa indicada.
    /// </summary>
    private sealed record Alvo(Guid Id, string? Email = null, string? Documento = null, Guid? Usuario = null);

    /// <summary>Cria o alvo no estado em que a ação vale, sem deixar linha depois da foto da trilha.</summary>
    private async Task<Alvo> PrepararAsync(string acao, string token)
    {
        switch (acao)
        {
            case AcoesAuditoria.OperacaoEmpresaAtivacao or AcoesAuditoria.OperacaoEmpresaProrrogacao or AcoesAuditoria.OperacaoEmpresaCancelamento:
                return new Alvo((await Equipe.CriarAsync(api)).TenantId);
            case AcoesAuditoria.OperacaoEmpresaReativacao:
            {
                var empresa = (await Equipe.CriarAsync(api)).TenantId;
                (await PostAsync(token, $"{Area}/empresas/{empresa}/cancelamento")).Dispose();
                return new Alvo(empresa);
            }

            case AcoesAuditoria.OperacaoDocumentoLiberacao:
            {
                var cpf = DocumentosDeTeste.NovoCpf();
                using var http = api.NovoHttp();
                using var registro = await http.PostAsJsonAsync(new Uri("/api/v1/auth/registro", UriKind.Relative), new
                {
                    nome = "Ana Souza", email = NovoEmail(), senha = Equipe.Senha, nomeEmpresa = "Estúdio Traço", documento = cpf,
                    versaoTermos = TextosAceitos.Termos, versaoPrivacidade = TextosAceitos.Privacidade,
                });
                registro.StatusCode.Should().Be(HttpStatusCode.Created, "o documento precisa ter tido teste");
                return new Alvo(Guid.Empty, Documento: cpf);
            }

            case AcoesAuditoria.OperacaoContaSegundoFatorDesligamento:
            {
                var email = NovoEmail();
                return new Alvo(await OperadorDaOperacao.ComSegundoFatorAsync(api.App, email), email);
            }

            case AcoesAuditoria.OperacaoConviteEmissao:
                return new Alvo(Guid.Empty, NovoEmail());
            case AcoesAuditoria.OperacaoConviteReenvio or AcoesAuditoria.OperacaoConviteRevogacao:
            {
                var email = NovoEmail();
                using var emissao = await PostAsync(token, $"{Area}/convites", new { email });
                emissao.StatusCode.Should().Be(HttpStatusCode.Created);
                var corpo = await emissao.Content.ReadFromJsonAsync<JsonElement>();
                return new Alvo(corpo.GetProperty("convite").GetProperty("id").GetGuid(), email);
            }

            case AcoesAuditoria.OperacaoListaConvite or AcoesAuditoria.OperacaoListaDescarte:
            {
                var email = NovoEmail();
                using var http = api.NovoHttp();
                using var inscricao = await http.PostAsJsonAsync(
                    new Uri("/api/v1/lista-espera", UriKind.Relative), new { nome = "Ana Souza", email, nomeEmpresa = "Estúdio Traço" });
                inscricao.StatusCode.Should().Be(HttpStatusCode.Accepted);
                await using var db = api.DaEquipe(Guid.NewGuid());
                return new Alvo(await db.Set<EntradaListaEspera>().Where(e => e.Email == email).Select(e => e.Id).SingleAsync(), email);
            }

            case AcoesAuditoria.OperacaoDemonstracaoCriacao:
                await Demonstracoes.ApagarAsync(api);
                return new Alvo(Guid.Empty);
            case AcoesAuditoria.OperacaoDemonstracaoRestauracao:
                return new Alvo(await Demonstracoes.GarantirAsync(api, token));
            case AcoesAuditoria.OperacaoDemonstracaoIndicacao or AcoesAuditoria.OperacaoDemonstracaoRetirada:
            {
                var demonstracao = await Demonstracoes.GarantirAsync(api, token);
                var pessoa = await Equipe.CriarAsync(api);
                using var eu = await pessoa.GetAsync("/api/v1/auth/eu");
                var usuario = (await Equipe.JsonAsync(eu)).GetProperty("usuarioId").GetGuid();
                if (acao == AcoesAuditoria.OperacaoDemonstracaoRetirada)
                    await Demonstracoes.IndicarAsync(api, token, pessoa.EmailDono);
                return new Alvo(demonstracao, pessoa.EmailDono, Usuario: usuario);
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(acao), acao, "Ação sem preparo na conferência da trilha.");
        }
    }

    private async Task FazerAsync(string acao, string token, Alvo alvo)
    {
        using var resposta = acao switch
        {
            AcoesAuditoria.OperacaoEmpresaAtivacao => await PostAsync(token, $"{Area}/empresas/{alvo.Id}/ativacao"),
            AcoesAuditoria.OperacaoEmpresaProrrogacao => await PostAsync(
                token, $"{Area}/empresas/{alvo.Id}/prorrogacao", new { ate = Dia(Hoje().AddDays(5)) }),
            AcoesAuditoria.OperacaoEmpresaCancelamento => await PostAsync(token, $"{Area}/empresas/{alvo.Id}/cancelamento"),
            AcoesAuditoria.OperacaoEmpresaReativacao => await PostAsync(token, $"{Area}/empresas/{alvo.Id}/reativacao"),
            AcoesAuditoria.OperacaoDocumentoLiberacao => await PostAsync(token, $"{Area}/documentos/liberacao", new { documento = alvo.Documento }),
            AcoesAuditoria.OperacaoContaSegundoFatorDesligamento => await PostAsync(
                token, $"{Area}/contas/segundo-fator/desligamento", new { email = alvo.Email }),
            AcoesAuditoria.OperacaoConviteEmissao => await PostAsync(token, $"{Area}/convites", new { email = alvo.Email }),
            AcoesAuditoria.OperacaoConviteReenvio => await PostAsync(token, $"{Area}/convites/{alvo.Id}/reenvio"),
            AcoesAuditoria.OperacaoConviteRevogacao => await PostAsync(token, $"{Area}/convites/{alvo.Id}/revogacao"),
            AcoesAuditoria.OperacaoListaConvite => await PostAsync(token, $"{Area}/lista-espera/{alvo.Id}/convite"),
            AcoesAuditoria.OperacaoListaDescarte => await OperadorDaOperacao.EnviarAsync(
                api.NovoHttp(), HttpMethod.Delete, $"{Area}/lista-espera/{alvo.Id}", token),
            AcoesAuditoria.OperacaoDemonstracaoCriacao => await PostAsync(token, $"{Area}/demonstracao"),
            AcoesAuditoria.OperacaoDemonstracaoRestauracao => await PostAsync(token, $"{Area}/demonstracao/restauracao"),
            AcoesAuditoria.OperacaoDemonstracaoIndicacao => await PostAsync(token, $"{Area}/demonstracao/indicacoes", new { email = alvo.Email }),
            AcoesAuditoria.OperacaoDemonstracaoRetirada => await OperadorDaOperacao.EnviarAsync(
                api.NovoHttp(), HttpMethod.Delete, $"{Area}/demonstracao/indicacoes/{alvo.Usuario}", token),
            _ => throw new ArgumentOutOfRangeException(nameof(acao), acao, "Ação sem rota na conferência da trilha."),
        };
        resposta.IsSuccessStatusCode.Should().BeTrue("{0} → {1}: {2}", acao, resposta.StatusCode, await resposta.Content.ReadAsStringAsync());
    }

    /// <summary>A empresa afetada no alvo, o e-mail afetado nos dados ou, na liberação, nada que identifique o documento.</summary>
    private static void ConferirAfetado(string acao, Alvo alvo, LinhaTrilha linha, JsonElement dados)
    {
        if (acao.StartsWith("operacao.empresa.", StringComparison.Ordinal))
        {
            linha.AlvoTipo.Should().Be("empresa");
            linha.AlvoId.Should().Be(alvo.Id);
            dados.GetProperty("antes").GetProperty("situacao").ValueKind.Should().Be(JsonValueKind.String);
            dados.GetProperty("depois").GetProperty("situacao").ValueKind.Should().Be(JsonValueKind.String);
            return;
        }

        if (acao.StartsWith("operacao.demonstracao.", StringComparison.Ordinal))
        {
            linha.AlvoTipo.Should().Be("empresa", "a demonstração é a empresa afetada");
            if (alvo.Id != Guid.Empty)
                linha.AlvoId.Should().Be(alvo.Id);
            else
                linha.AlvoId.Should().NotBeNull("a demonstração criada");
            switch (acao)
            {
                case AcoesAuditoria.OperacaoDemonstracaoCriacao:
                    dados.GetProperty("antes").ValueKind.Should().Be(JsonValueKind.Null, "a demonstração não existia");
                    dados.GetProperty("depois").GetProperty("situacao").GetString().Should().Be("ATIVA");
                    break;
                case AcoesAuditoria.OperacaoDemonstracaoRestauracao:
                    dados.GetProperty("antes").GetProperty("nome").ValueKind.Should().Be(JsonValueKind.String);
                    dados.GetProperty("depois").GetProperty("clientes").GetInt32().Should().BePositive();
                    break;
                case AcoesAuditoria.OperacaoDemonstracaoIndicacao:
                    dados.GetProperty("email").GetString().Should().Be(alvo.Email, "o e-mail afetado");
                    dados.GetProperty("antes").ValueKind.Should().Be(JsonValueKind.Null, "a pessoa não estava na demonstração");
                    dados.GetProperty("depois").GetProperty("papel").GetString().Should().Be("Dono");
                    break;
                case AcoesAuditoria.OperacaoDemonstracaoRetirada:
                    dados.GetProperty("email").GetString().Should().Be(alvo.Email, "o e-mail afetado");
                    dados.GetProperty("antes").GetProperty("papel").GetString().Should().Be("Dono");
                    dados.GetProperty("depois").ValueKind.Should().Be(JsonValueKind.Null, "a pessoa saiu da demonstração");
                    break;
            }

            return;
        }

        if (acao == AcoesAuditoria.OperacaoDocumentoLiberacao)
        {
            linha.AlvoTipo.Should().Be("documento");
            linha.AlvoId.Should().BeNull("o documento não tem id, e ele nem o HMAC vão para a trilha");
            linha.Dados.Should().NotContain(alvo.Documento!).And.NotContain(DocumentosDeTeste.Hash(alvo.Documento!));
            dados.GetProperty("antes").GetProperty("liberadoEm").ValueKind.Should().Be(JsonValueKind.Null);
            dados.GetProperty("depois").GetProperty("liberadoEm").GetDateTimeOffset().Should().Be(linha.OcorridoEm);
            return;
        }

        dados.GetProperty("email").GetString().Should().Be(alvo.Email, "o e-mail afetado");
        if (alvo.Id != Guid.Empty)
            linha.AlvoId.Should().Be(alvo.Id);
        switch (acao)
        {
            case AcoesAuditoria.OperacaoConviteEmissao:
                dados.GetProperty("antes").ValueKind.Should().Be(JsonValueKind.Null, "o convite não existia");
                dados.GetProperty("depois").GetProperty("situacao").GetString().Should().Be("PENDENTE");
                break;
            case AcoesAuditoria.OperacaoConviteReenvio:
                dados.GetProperty("antes").GetProperty("situacao").GetString().Should().Be("PENDENTE");
                dados.GetProperty("depois").GetProperty("situacao").GetString().Should().Be("PENDENTE");
                break;
            case AcoesAuditoria.OperacaoConviteRevogacao:
                dados.GetProperty("antes").GetProperty("situacao").GetString().Should().Be("PENDENTE");
                dados.GetProperty("depois").GetProperty("situacao").GetString().Should().Be("REVOGADO");
                break;
            case AcoesAuditoria.OperacaoListaConvite:
                dados.GetProperty("antes").GetProperty("situacao").GetString().Should().Be("AGUARDANDO");
                dados.GetProperty("depois").GetProperty("situacao").GetString().Should().Be("CONVIDADA");
                break;
            case AcoesAuditoria.OperacaoListaDescarte:
                dados.GetProperty("antes").GetProperty("situacao").GetString().Should().Be("AGUARDANDO");
                dados.GetProperty("depois").ValueKind.Should().Be(JsonValueKind.Null, "a entrada foi apagada");
                break;
        }
    }

    private async Task<HttpResponseMessage> PostAsync(string token, string rota, object? corpo = null)
    {
        using var http = api.NovoHttp();
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, new Uri(rota, UriKind.Relative));
        requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (corpo is not null)
            requisicao.Content = JsonContent.Create(corpo);
        return await http.SendAsync(requisicao);
    }

    private async Task<HashSet<Guid>> IdsDaTrilhaAsync() => [.. (await TrilhaAsync()).Select(l => l.Id)];

    /// <summary>As linhas <c>operacao.*</c> da trilha (lidas fora dos filtros), menos as da sessão de operação.</summary>
    private async Task<List<LinhaTrilha>> TrilhaAsync()
    {
        await using var db = api.DaEquipe(Guid.NewGuid());
        return await db.Database.SqlQuery<LinhaTrilha>($"""
            SELECT id, tenant_id, usuario_id, acao, alvo_tipo, alvo_id, dados::text AS dados, ocorrido_em FROM auditoria
            WHERE acao LIKE 'operacao.%' AND acao NOT LIKE 'operacao.sessao%'
            """).ToListAsync();
    }

    private DateOnly Hoje() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(api.Relogio.Agora, SaoPaulo).DateTime);

    private static string Dia(DateOnly dia) => dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string NovoEmail() => $"trilha-{Guid.NewGuid():N}@exemplo.com";

    private sealed class LinhaTrilha
    {
        // Colunas pelo nome em snake_case (a convenção do contexto vale também para o tipo não mapeado).
        public Guid Id { get; set; }

        public Guid? TenantId { get; set; }

        public Guid? UsuarioId { get; set; }

        public string Acao { get; set; } = "";

        public string? AlvoTipo { get; set; }

        public Guid? AlvoId { get; set; }

        public string? Dados { get; set; }

        public DateTimeOffset OcorridoEm { get; set; }
    }
}
