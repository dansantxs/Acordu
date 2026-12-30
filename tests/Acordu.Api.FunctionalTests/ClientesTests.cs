using System.Net;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Domain.Entities;

namespace Acordu.Api.FunctionalTests;

/// <summary>Contrato §4.1–4.2: clientes e contatos, com permissão, isolamento e If-Match.</summary>
[Collection(ColecaoApi.Nome)]
public sealed class ClientesTests(ApiFixture api)
{
    private const string Base = "https://acordu.app.br/erros/";

    private static readonly string[] EtiquetasCondominio = ["Condomínio"];

    private static object Padaria(string nome = "Padaria Bom Grão") =>
        new { nome, documento = "12.345.678/0001-95", observacoes = "Entrega às terças" };

    [Fact]
    public async Task Criar_DevolveODetalheComVersao()
    {
        var equipe = await Equipe.CriarAsync(api);

        var cliente = await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", Padaria());

        cliente.GetProperty("nome").GetString().Should().Be("Padaria Bom Grão");
        cliente.GetProperty("documento").GetString().Should().Be("12345678000195");
        cliente.GetProperty("ativo").GetBoolean().Should().BeTrue();
        cliente.GetProperty("versao").GetString().Should().NotBeNullOrEmpty();
        cliente.GetProperty("contatos").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Criar_DocumentoInvalido_400NoCampo()
    {
        var equipe = await Equipe.CriarAsync(api);

        var erro = await equipe.EsperarAsync(
            HttpStatusCode.BadRequest, HttpMethod.Post, "/api/v1/clientes", new { nome = "X", documento = "123" });

        erro.GetProperty("errors").TryGetProperty("documento", out _).Should().BeTrue();
    }

    [Fact]
    public async Task Criar_CnpjAlfanumerico_GuardaEmMaiusculas_EAchaNaBusca() // F10-25, F10-26, F10-28
    {
        var equipe = await Equipe.CriarAsync(api);

        var cliente = await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", new { nome = "Empresa Nova", documento = "12.abc.345/01de-35" });

        cliente.GetProperty("documento").GetString().Should().Be("12ABC34501DE35");
        foreach (var trecho in new[] { "abc.345", "ABC345", "01DE-35" })
        {
            var achados = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/clientes?busca={Uri.EscapeDataString(trecho)}");
            achados.GetProperty("itens").EnumerateArray()
                .Should().Contain(c => c.GetProperty("id").GetGuid() == cliente.GetProperty("id").GetGuid(), "busca por {0}", trecho);
        }

        var soLetras = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/clientes?busca=abc");
        soLetras.GetProperty("itens").EnumerateArray()
            .Should().NotContain(c => c.GetProperty("id").GetGuid() == cliente.GetProperty("id").GetGuid(), "termo sem dígito não compara o documento");

        await equipe.EsperarAsync(
            HttpStatusCode.BadRequest, HttpMethod.Post, "/api/v1/clientes", new { nome = "Errada", documento = "12.ABC.345/01DE-36" });
    }

    [Fact]
    public async Task Listar_BuscaPorNomeOuDocumento_EFiltroDeAtivo()
    {
        var equipe = await Equipe.CriarAsync(api);
        var padaria = await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", Padaria());
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", new { nome = "Oficina do Zé" });
        var inativo = await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", new { nome = "Padaria Fechada" });
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{inativo.GetProperty("id").GetGuid()}");

        var porNome = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/clientes?busca=padaria&ativo=true");
        var porDocumento = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/clientes?busca=345.678");
        var todos = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/clientes?tamanhoPagina=2");

        porNome.GetProperty("total").GetInt32().Should().Be(1);
        porNome.GetProperty("itens")[0].GetProperty("id").GetGuid().Should().Be(padaria.GetProperty("id").GetGuid());
        porDocumento.GetProperty("total").GetInt32().Should().Be(1);
        todos.GetProperty("total").GetInt32().Should().Be(3);
        todos.GetProperty("itens").GetArrayLength().Should().Be(2);
        todos.GetProperty("tamanhoPagina").GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task Editar_ComIfMatch_EVersaoVelha409()
    {
        var equipe = await Equipe.CriarAsync(api);
        var criado = await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", Padaria());
        var id = criado.GetProperty("id").GetGuid();
        var versao = criado.GetProperty("versao").GetString();

        var editado = await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Patch, $"/api/v1/clientes/{id}", new { nome = "Padaria Bom Grão Ltda" }, ifMatch: versao);
        var conflito = await equipe.EsperarAsync(
            HttpStatusCode.Conflict, HttpMethod.Patch, $"/api/v1/clientes/{id}", new { nome = "Outro nome" }, ifMatch: versao);

        editado.GetProperty("nome").GetString().Should().Be("Padaria Bom Grão Ltda");
        editado.GetProperty("documento").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null, "o PATCH recebe o formulário inteiro");
        editado.GetProperty("versao").GetString().Should().NotBe(versao);
        conflito.GetProperty("type").GetString().Should().Be(Base + "conflito-versao");
    }

    [Theory] // contrato §1: a versão velha também é recusada quando a ação só muda o contato, e não o cliente
    [InlineData("PATCH", "")]
    [InlineData("DELETE", "")]
    [InlineData("POST", "/reativacao")]
    public async Task GravarContato_VersaoVelhaDoCliente_409SemMudarOContato(string metodo, string acao)
    {
        var equipe = await Equipe.CriarAsync(api);
        var criado = await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", Padaria());
        var rota = $"/api/v1/clientes/{criado.GetProperty("id").GetGuid()}";
        var contato = (await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"{rota}/contatos", new { nome = "Marina", email = "marina@bomgrao.com.br" })).GetProperty("id").GetGuid();
        if (acao.Length > 0)
            await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"{rota}/contatos/{contato}");
        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Patch, rota, new { nome = "Padaria Bom Grão Ltda" });
        var antes = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, rota);

        var conflito = await equipe.EsperarAsync(
            HttpStatusCode.Conflict, new HttpMethod(metodo), $"{rota}/contatos/{contato}{acao}",
            metodo == "PATCH" ? new { nome = "Outra", email = "outra@bomgrao.com.br" } : null,
            ifMatch: criado.GetProperty("versao").GetString());

        conflito.GetProperty("type").GetString().Should().Be(Base + "conflito-versao");
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, rota)).GetRawText().Should().Be(antes.GetRawText());
    }

    [Fact] // contrato §1: quem relê o cliente depois de cada gravação, como a ficha, não recebe 409
    public async Task GravarContatos_UmDepoisDoOutroComAVersaoRelida_SemConflito()
    {
        var equipe = await Equipe.CriarAsync(api);
        var criado = await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", Padaria());
        var rota = $"/api/v1/clientes/{criado.GetProperty("id").GetGuid()}";
        var contatos = new List<Guid>();
        foreach (var email in new[] { "marina@bomgrao.com.br", "joao@bomgrao.com.br" })
            contatos.Add((await equipe.EsperarAsync(
                HttpStatusCode.Created, HttpMethod.Post, $"{rota}/contatos", new { nome = "Pessoa", email })).GetProperty("id").GetGuid());
        async Task<string?> VersaoAsync() =>
            (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, rota)).GetProperty("versao").GetString();

        var lida = await VersaoAsync();
        await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Patch, $"{rota}/contatos/{contatos[0]}", new { nome = "Marina", email = "marina@bomgrao.com.br" }, ifMatch: lida);
        var relida = await VersaoAsync();
        relida.Should().NotBe(lida, "a gravação do contato muda a versão do cliente");
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"{rota}/contatos/{contatos[1]}", ifMatch: relida);
        await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Post, $"{rota}/contatos/{contatos[1]}/reativacao", ifMatch: await VersaoAsync());
        // Sem nada mudado, com a versão atual, também passa.
        await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Patch, $"{rota}/contatos/{contatos[0]}", new { nome = "Marina", email = "marina@bomgrao.com.br" },
            ifMatch: await VersaoAsync());
    }

    [Fact]
    public async Task Contatos_AdicionarEditarInativar_EEmailRepetido422()
    {
        var equipe = await Equipe.CriarAsync(api);
        var id = (await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", Padaria())).GetProperty("id").GetGuid();

        var contato = await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{id}/contatos",
            new { nome = "Marina", email = "Marina@Padaria.com", cargo = "Gerente" });
        var contatoId = contato.GetProperty("id").GetGuid();
        var repetido = await equipe.EsperarAsync(
            HttpStatusCode.UnprocessableEntity, HttpMethod.Post, $"/api/v1/clientes/{id}/contatos",
            new { nome = "Outra Marina", email = "marina@padaria.com" });
        var editado = await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Patch, $"/api/v1/clientes/{id}/contatos/{contatoId}",
            new { nome = "Marina Souza", email = "marina@padaria.com", telefone = "14 99999-0000" });
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{id}/contatos/{contatoId}");
        var detalhe = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/clientes/{id}");

        contato.GetProperty("email").GetString().Should().Be("marina@padaria.com");
        contato.GetProperty("temConta").GetBoolean().Should().BeFalse();
        repetido.GetProperty("type").GetString().Should().Be(Base + "validacao");
        editado.GetProperty("nome").GetString().Should().Be("Marina Souza");
        editado.GetProperty("cargo").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
        detalhe.GetProperty("contatos")[0].GetProperty("ativo").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task ContatoInexistente_404()
    {
        var equipe = await Equipe.CriarAsync(api);
        var id = (await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", Padaria())).GetProperty("id").GetGuid();

        var erro = await equipe.EsperarAsync(
            HttpStatusCode.NotFound, HttpMethod.Patch, $"/api/v1/clientes/{id}/contatos/{Guid.NewGuid()}",
            new { nome = "X", email = "x@x.com" });

        erro.GetProperty("type").GetString().Should().Be(Base + "nao-encontrado");
    }

    [Fact]
    public async Task OutroTenant_404EmLeituraEEscrita()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);
        var id = (await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", Padaria())).GetProperty("id").GetGuid();

        await outra.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Get, $"/api/v1/clientes/{id}");
        await outra.EsperarAsync(HttpStatusCode.NotFound, HttpMethod.Patch, $"/api/v1/clientes/{id}", Padaria("Invasão"));
        var lista = await outra.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/clientes");

        lista.GetProperty("total").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task Leitor_LeMasNaoEdita()
    {
        var equipe = await Equipe.CriarAsync(api);
        var leitor = await equipe.ComPapelAsync(Papel.NomeLeitor);
        var id = (await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", Padaria())).GetProperty("id").GetGuid();

        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/clientes/{id}", token: leitor);
        var erro = await equipe.EsperarAsync(HttpStatusCode.Forbidden, HttpMethod.Post, "/api/v1/clientes", Padaria(), token: leitor);

        erro.GetProperty("type").GetString().Should().Be(Base + "sem-permissao");
    }

    private static object Completo(Guid? responsavelId, params string[] etiquetas) => new
    {
        nome = "Padaria Bom Grão",
        documento = "12.345.678/0001-95",
        observacoes = (string?)null,
        razaoSocial = "Bom Grão Panificadora Ltda",
        inscricaoEstadual = "isento",
        email = "Contato@BomGrao.com",
        telefone = "(18) 3333-0000",
        endereco = new
        {
            cep = "19700-000",
            logradouro = "Rua das Flores",
            numero = "120",
            complemento = (string?)null,
            bairro = "Centro",
            cidade = "Bastos",
            uf = "sp",
        },
        responsavelId,
        etiquetas,
    };

    private static async Task<Guid> EuAsync(Equipe equipe)
    {
        using var resposta = await equipe.GetAsync("/api/v1/auth/eu");
        return (await Equipe.JsonAsync(resposta)).GetProperty("usuarioId").GetGuid();
    }

    [Fact]
    public async Task CadastroAmpliado_GuardaNormalizadoEDevolveNoDetalhe()
    {
        var equipe = await Equipe.CriarAsync(api);
        var dono = await EuAsync(equipe);

        var cliente = await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", Completo(dono, " Varejo ", "varejo", "Centro"));

        cliente.GetProperty("razaoSocial").GetString().Should().Be("Bom Grão Panificadora Ltda");
        cliente.GetProperty("inscricaoEstadual").GetString().Should().Be("ISENTO");
        cliente.GetProperty("email").GetString().Should().Be("contato@bomgrao.com");
        cliente.GetProperty("telefone").GetString().Should().Be("(18) 3333-0000");
        var endereco = cliente.GetProperty("endereco");
        endereco.GetProperty("cep").GetString().Should().Be("19700000");
        endereco.GetProperty("uf").GetString().Should().Be("SP");
        endereco.GetProperty("complemento").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
        cliente.GetProperty("responsavel").GetProperty("id").GetGuid().Should().Be(dono);
        cliente.GetProperty("responsavel").GetProperty("nome").GetString().Should().NotBeNullOrEmpty();
        cliente.GetProperty("etiquetas").EnumerateArray().Select(e => e.GetString()).Should().Equal("Varejo", "Centro");
    }

    [Fact]
    public async Task CadastroAmpliado_PatchSemOsCamposApaga()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", Completo(await EuAsync(equipe), "Varejo"));
        var id = cliente.GetProperty("id").GetGuid();

        var editado = await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Patch, $"/api/v1/clientes/{id}", new { nome = "Padaria Bom Grão" },
            ifMatch: cliente.GetProperty("versao").GetString());

        editado.GetProperty("razaoSocial").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
        editado.GetProperty("endereco").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
        editado.GetProperty("responsavel").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
        editado.GetProperty("etiquetas").GetArrayLength().Should().Be(0);
    }

    [Theory]
    [InlineData("cep", "1970", "endereco.cep")]
    [InlineData("uf", "XX", "endereco.uf")]
    public async Task EnderecoInvalido_400NoCampoAninhado(string campo, string valor, string erroEsperado)
    {
        var equipe = await Equipe.CriarAsync(api);
        var endereco = new Dictionary<string, object?>
        {
            ["cep"] = "19700-000", ["logradouro"] = "Rua A", ["cidade"] = "Bastos", ["uf"] = "SP",
        };
        endereco[campo] = valor;

        var erro = await equipe.EsperarAsync(
            HttpStatusCode.BadRequest, HttpMethod.Post, "/api/v1/clientes", new { nome = "X", endereco });

        erro.GetProperty("errors").TryGetProperty(erroEsperado, out _).Should().BeTrue();
    }

    [Fact]
    public async Task ResponsavelForaDaEquipe_400NoCampo()
    {
        var equipe = await Equipe.CriarAsync(api);
        var outra = await Equipe.CriarAsync(api);

        var erro = await equipe.EsperarAsync(
            HttpStatusCode.BadRequest, HttpMethod.Post, "/api/v1/clientes", Completo(await EuAsync(outra)));

        erro.GetProperty("errors").TryGetProperty("responsavelId", out _).Should().BeTrue();
    }

    [Fact]
    public async Task Listar_FiltraPorEtiquetaEResponsavel_EEtiquetasEmUso()
    {
        var equipe = await Equipe.CriarAsync(api);
        var dono = await EuAsync(equipe);
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", Completo(dono, "Varejo", "Centro"));
        await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", new { nome = "Condomínio Azul", etiquetas = EtiquetasCondominio });

        var varejo = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/clientes?etiqueta=Varejo");
        var doDono = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/clientes?responsavelId={dono}");
        var etiquetas = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/clientes/etiquetas");

        varejo.GetProperty("total").GetInt32().Should().Be(1);
        varejo.GetProperty("itens")[0].GetProperty("etiquetas").GetArrayLength().Should().Be(2);
        doDono.GetProperty("total").GetInt32().Should().Be(1);
        doDono.GetProperty("itens")[0].GetProperty("responsavel").GetProperty("id").GetGuid().Should().Be(dono);
        etiquetas.EnumerateArray().Select(e => e.GetString()).Should().Equal("Centro", "Condomínio", "Varejo");
    }

    [Fact]
    public async Task Reativar_ClienteEContato_VoltamAtivosSemAcessoAoPortal()
    {
        var equipe = await Equipe.CriarAsync(api);
        var cliente = await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", Padaria());
        var id = cliente.GetProperty("id").GetGuid();
        var contato = await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{id}/contatos", new { nome = "Marta", email = "marta@bomgrao.com" });
        var contatoId = contato.GetProperty("id").GetGuid();
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{id}/contatos/{contatoId}");
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{id}");

        // Contato de cliente inativo não volta antes do cliente.
        var erro = await equipe.EsperarAsync(
            HttpStatusCode.UnprocessableEntity, HttpMethod.Post, $"/api/v1/clientes/{id}/contatos/{contatoId}/reativacao");
        var reativado = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/clientes/{id}/reativacao");
        var contatoReativado = await equipe.EsperarAsync(
            HttpStatusCode.OK, HttpMethod.Post, $"/api/v1/clientes/{id}/contatos/{contatoId}/reativacao");

        erro.GetProperty("type").GetString().Should().Be(Base + "transicao-invalida");
        reativado.GetProperty("ativo").GetBoolean().Should().BeTrue();
        contatoReativado.GetProperty("ativo").GetBoolean().Should().BeTrue();
        contatoReativado.GetProperty("acessoPortal").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
    }

    [Fact] // #394
    public async Task AdicionarContato_ClienteInativo_422SemCriarEDepoisDeReativarEntra()
    {
        var equipe = await Equipe.CriarAsync(api);
        var id = (await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", Padaria())).GetProperty("id").GetGuid();
        var rota = $"/api/v1/clientes/{id}";
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, rota);
        var novo = new { nome = "Marta", email = "marta@bomgrao.com" };

        var erro = await equipe.EsperarAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Post, $"{rota}/contatos", novo);

        erro.GetProperty("type").GetString().Should().Be(Base + "transicao-invalida");
        erro.GetProperty("detail").GetString().Should().Be("Reative o cliente antes de cadastrar um contato nele.");
        (await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, rota)).GetProperty("contatos").GetArrayLength().Should().Be(0);

        await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Post, $"{rota}/reativacao");
        await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, $"{rota}/contatos", novo);
    }

    [Fact]
    public async Task ReativarContato_ComEmailJaUsado_422()
    {
        var equipe = await Equipe.CriarAsync(api);
        var id = (await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", Padaria())).GetProperty("id").GetGuid();
        var antigo = (await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{id}/contatos", new { nome = "Marta", email = "marta@bomgrao.com" }))
            .GetProperty("id").GetGuid();
        await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/v1/clientes/{id}/contatos/{antigo}");
        await equipe.EsperarAsync(
            HttpStatusCode.Created, HttpMethod.Post, $"/api/v1/clientes/{id}/contatos", new { nome = "Marta Souza", email = "marta@bomgrao.com" });

        await equipe.EsperarAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Post, $"/api/v1/clientes/{id}/contatos/{antigo}/reativacao");
    }

    [Theory] // #401: outra pessoa grava o mesmo e-mail entre a leitura e a gravação da ficha
    [InlineData("cadastra", true)]
    [InlineData("cadastra", false)]
    [InlineData("reativa", true)]
    [InlineData("troca o e-mail", true)]
    public async Task Contato_OutraPessoaGravaOMesmoEmailNoMeio_422ComOMotivoEUmSoAtivo(string naFicha, bool gravou)
    {
        const string email = "marta@bomgrao.com";
        var equipe = await Equipe.CriarAsync(api);
        var id = (await equipe.EsperarAsync(HttpStatusCode.Created, HttpMethod.Post, "/api/v1/clientes", Padaria())).GetProperty("id").GetGuid();
        var rota = $"/api/v1/clientes/{id}/contatos";
        var contato = Guid.Empty;
        if (naFicha != "cadastra")
        {
            contato = (await equipe.EsperarAsync(
                HttpStatusCode.Created, HttpMethod.Post, rota, new { nome = "Marta", email = naFicha == "reativa" ? email : "outro@bomgrao.com" }))
                .GetProperty("id").GetGuid();
        }

        if (naFicha == "reativa")
            await equipe.EsperarAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"{rota}/{contato}");

        var (status, corpo) = await ContatoEmDisputa.ComOutraTransacaoAsync(api, equipe, id, email, gravou, () => naFicha switch
        {
            "cadastra" => equipe.EnviarAsync(HttpMethod.Post, rota, new { nome = "Marta", email = "Marta@BomGrao.com" }),
            "reativa" => equipe.EnviarAsync(HttpMethod.Post, $"{rota}/{contato}/reativacao"),
            _ => equipe.EnviarAsync(HttpMethod.Patch, $"{rota}/{contato}", new { nome = "Marta", email }),
        });

        status.Should().Be(gravou ? HttpStatusCode.UnprocessableEntity : HttpStatusCode.Created, "corpo: {0}", corpo);
        if (gravou)
        {
            corpo!.Value.GetProperty("type").GetString().Should().Be(Base + "validacao");
            corpo.Value.GetProperty("detail").GetString().Should().Be($"Já existe contato ativo deste cliente com o e-mail {email}.");
        }

        var detalhe = await equipe.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/clientes/{id}");
        detalhe.GetProperty("contatos").EnumerateArray()
            .Where(c => c.GetProperty("ativo").GetBoolean() && c.GetProperty("email").GetString() == email)
            .Should().ContainSingle().Which.GetProperty("nome").GetString().Should().Be(gravou ? "Da outra pessoa" : "Marta");
    }
}
