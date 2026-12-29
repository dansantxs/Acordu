using System.Text;
using System.Text.Json;
using Acordu.Application.Abstractions;
using Acordu.Application.Anexos;
using Acordu.Application.Auditoria;
using Acordu.Application.Clientes.Importacao;
using Acordu.Application.Common;
using Acordu.Application.UnitTests.Exemplos;
using Acordu.Domain.Acesso;
using Acordu.Domain.Entities;

namespace Acordu.Application.UnitTests.Clientes.Importacao;

/// <summary>A confirmação da importação de contatos (design do F21, D3, D8, D13 e §1.4).</summary>
public sealed class ConfirmacaoImportacaoContatosTests
{
    private const string Cnpj = "11222333000181";

    private const string Cabecalho = "Documento do cliente;Cliente;Nome do contato;E-mail;Telefone;Cargo\r\n";

    private readonly EmpresaFalsa _empresa = new();

    private readonly AuditoriaFalsa _auditoria = new();

    private readonly UnidadeFalsa _unidade = new();

    private readonly Tenant _tenant = Falsos.EmTeste(Guid.NewGuid());

    private Task<ResultadoImportacaoContatosDto> ConfirmarArquivoAsync(string texto, string permissao, IUnitOfWork? unidade = null)
    {
        var bytes = Encoding.UTF8.GetBytes(texto);
        return new ConfirmacaoImportacaoContatos(
                new ContextoDoDono(_tenant.Id, Guid.NewGuid(), permissao), new TenantFixo(_tenant), _empresa, _auditoria, unidade ?? _unidade)
            .ConfirmarAsync([new ArquivoRecebido("contatos.csv", bytes.Length, () => new MemoryStream(bytes))]);
    }

    private Task<ResultadoImportacaoContatosDto> ConfirmarAsync(params string[] linhas) =>
        ConfirmarArquivoAsync(Cabecalho + string.Join("\r\n", linhas), Permissoes.ClienteGerenciar);

    [Fact] // F21-39, F21-40, F21-53
    public async Task Confirmar_TresSituacoes_GravaAsNovasNoClienteDelasEUmRegistroSoComAsQuantidades()
    {
        var padaria = _empresa.Cliente("Padaria", Cnpj);
        var oficina = _empresa.Cliente("Oficina");
        _empresa.ContatoAtivo(padaria, "ana@x.com");

        var resultado = await ConfirmarAsync(
            $"{Cnpj};;Outra Ana;ANA@x.com;2;Dona", $"{Cnpj};; Bia ; BIA@x.com ;+55 11; Sócia ", ";oficina;Caio;caio@x.com;;", ";Bar;Davi;d@x.com;;",
            ";Oficina;Repetido;CAIO@x.com;;");

        (resultado.Gravadas, resultado.Puladas, resultado.Recusadas).Should().Be((2, 1, 2));
        resultado.Linhas.Select(l => (l.Numero, l.Cliente, l.Situacao)).Should().Equal(
            (2, "Padaria", SituacaoDaLinha.JaExiste), (3, "Padaria", SituacaoDaLinha.Gravada), (4, "Oficina", SituacaoDaLinha.Gravada),
            (5, null, SituacaoDaLinha.ComErro), (6, "Oficina", SituacaoDaLinha.ComErro));
        resultado.ArquivoRecusadas.Should().NotBeNull();
        _empresa.Carregados.Single(c => c.Id == padaria.Id).Contatos.Select(c => (c.Nome, c.Email, c.Telefone, c.Cargo, c.Ativo, c.UsuarioId))
            .Should().Equal(("Cadastrado", "ana@x.com", "1", null, true, null), ("Bia", "bia@x.com", "+55 11", "Sócia", true, null));
        _empresa.Carregados.Single(c => c.Id == oficina.Id).Contatos.Select(c => (c.Nome, c.Email, c.Telefone, c.Cargo, c.Ativo))
            .Should().Equal(("Caio", "caio@x.com", null, null, true));
        _empresa.Carregados.Should().AllSatisfy(c => c.Eventos.Should().BeEmpty());
        var registro = _auditoria.Registros.Should().ContainSingle().Subject;
        (registro.Acao, registro.AlvoTipo, registro.AlvoId).Should().Be((AcoesAuditoria.ClienteImportacao, "importacao", null));
        JsonSerializer.Serialize(registro.Dados).Should().Be("""{"tipo":"CONTATOS","gravadas":2,"puladas":1,"recusadas":2}""");
        _unidade.Gravacoes.Should().Be(1);
    }

    [Fact] // design §1.4: sem linha nova, a transação termina (e solta a trava) sem registro na trilha
    public async Task Confirmar_SemLinhaNova_EncerraATransacaoSemTrilha()
    {
        _empresa.ContatoAtivo(_empresa.Cliente("Padaria"), "ana@x.com");

        var resultado = await ConfirmarAsync(";Padaria;Ana;ana@x.com;;", ";Bar;Bia;bia@x.com;;");

        (resultado.Gravadas, resultado.Puladas, resultado.Recusadas).Should().Be((0, 1, 1));
        _auditoria.Registros.Should().BeEmpty();
        _unidade.Gravacoes.Should().Be(1);
    }

    [Fact] // F21-42, F21-43, F21-70 (design D8): tudo depois da trava, e o contato que entra entre as leituras é visto
    public async Task Confirmar_ContatoCadastradoEntreAsLeituras_JaExiste()
    {
        var padaria = _empresa.Cliente("Padaria");
        _empresa.CadastradosNoMeio.Add(new(padaria.Id, "ana@x.com"));

        var resultado = await ConfirmarAsync(";Padaria;Ana;ana@x.com;;");

        resultado.Linhas.Should().ContainSingle().Which.Situacao.Should().Be(SituacaoDaLinha.JaExiste);
        _empresa.Chamadas.Should().Equal("trava", "clientes", "clientes com contatos");
    }

    [Fact] // F21-70
    public async Task Confirmar_ContatoSimultaneo_PedeParaTentarDeNovoSemOsDados()
    {
        _empresa.Cliente("Padaria");
        var falha = new InvalidOperationException("ana@x.com");
        _empresa.FalhaDoContatoSimultaneo = falha;

        var erro = (await FluentActions
            .Awaiting(() => ConfirmarArquivoAsync(
                Cabecalho + ";Padaria;Ana;ana@x.com;;", Permissoes.ClienteGerenciar, new UnidadeQueFalha(falha)))
            .Should().ThrowAsync<ListaDesatualizadaException>()).Which;

        erro.Message.Should().Be("Os dados mudaram durante a importação. Nada foi gravado; tente de novo.");
    }

    [Fact] // design D8: só a corrida reconhecida vira 409
    public async Task Confirmar_OutraFalhaDaGravacao_SobeComoVeio()
    {
        _empresa.Cliente("Padaria");
        var falha = new InvalidOperationException("outra");

        (await FluentActions
            .Awaiting(() => ConfirmarArquivoAsync(
                Cabecalho + ";Padaria;Ana;ana@x.com;;", Permissoes.ClienteGerenciar, new UnidadeQueFalha(falha)))
            .Should().ThrowAsync<InvalidOperationException>()).Which.Should().BeSameAs(falha);
    }

    [Fact] // premissa 3 do F21e
    public async Task Confirmar_ClienteSumiuEntreAsLeituras_PedeParaTentarDeNovo()
    {
        _empresa.SumidoNoMeio = _empresa.Cliente("Padaria").Id;

        await FluentActions.Awaiting(() => ConfirmarAsync(";Padaria;Ana;ana@x.com;;"))
            .Should().ThrowAsync<ListaDesatualizadaException>();

        _unidade.Gravacoes.Should().Be(0);
    }

    [Fact] // #394: ao enviar de novo, a linha sai com o erro do cliente inativo (F21-33)
    public async Task Confirmar_ClienteInativadoEntreAsLeituras_PedeParaTentarDeNovo()
    {
        _empresa.InativadoNoMeio = _empresa.Cliente("Padaria").Id;

        (await FluentActions.Awaiting(() => ConfirmarAsync(";Padaria;Ana;ana@x.com;;"))
            .Should().ThrowAsync<ListaDesatualizadaException>())
            .WithMessage("Os dados mudaram durante a importação. Nada foi gravado; tente de novo.");

        _unidade.Gravacoes.Should().Be(0);
    }

    [Fact] // F21-52: também sem linha nova, em que a guarda da gravação não agiria
    public async Task Confirmar_EmpresaSoLeitura_RecusaAntesDaTravaEDepoisDoArquivo()
    {
        _empresa.ContatoAtivo(_empresa.Cliente("Padaria"), "ana@x.com");
        _tenant.Cancelar(Falsos.Agora);

        await FluentActions.Awaiting(() => ConfirmarAsync(";Padaria;Ana;ana@x.com;;")).Should().ThrowAsync<EmpresaSomenteLeituraException>();
        await FluentActions.Awaiting(() => ConfirmarArquivoAsync("Nome\r\nA", Permissoes.ClienteGerenciar)).Should().ThrowAsync<ArgumentException>();

        _empresa.Chamadas.Should().BeEmpty();
        _unidade.Gravacoes.Should().Be(0);
    }

    [Fact] // F21-47, F21-71
    public async Task Confirmar_SemPermissaoOuArquivoRecusado_NadaLidoNemGravado()
    {
        await FluentActions.Awaiting(() => ConfirmarArquivoAsync("", Permissoes.ClienteVer)).Should().ThrowAsync<AcessoNegadoException>();
        await FluentActions.Awaiting(() => ConfirmarArquivoAsync("Nome\r\nA", Permissoes.ClienteGerenciar)).Should().ThrowAsync<ArgumentException>();

        _empresa.Chamadas.Should().BeEmpty();
        _unidade.Gravacoes.Should().Be(0);
    }

    private sealed class UnidadeQueFalha(Exception falha) : IUnitOfWork
    {
        public Task SalvarAsync(CancellationToken cancellationToken = default) => Task.FromException(falha);
    }
}
