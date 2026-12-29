using System.Text;
using System.Text.Json;
using Acordu.Application.Anexos;
using Acordu.Application.Auditoria;
using Acordu.Application.Clientes.Importacao;
using Acordu.Application.Common;
using Acordu.Application.UnitTests.Exemplos;
using Acordu.Domain.Acesso;
using Acordu.Domain.Entities;

namespace Acordu.Application.UnitTests.Clientes.Importacao;

/// <summary>A confirmação da importação de clientes (design do F21, D3, D8, D13 e §1.4).</summary>
public sealed class ConfirmacaoImportacaoClientesTests
{
    private const string Cnpj = "11222333000181";

    private readonly EmpresaFalsa _empresa = new();

    private readonly Repositorio<Cliente> _clientes = new();

    private readonly AuditoriaFalsa _auditoria = new();

    private readonly UnidadeFalsa _unidade = new();

    private readonly Tenant _tenant = Falsos.EmTeste(Guid.NewGuid());

    private Task<ResultadoImportacaoDto> ConfirmarComAsync(string texto, params string[] permissoes)
    {
        var bytes = Encoding.UTF8.GetBytes(texto);
        return new ConfirmacaoImportacaoClientes(
                new ContextoDoDono(_tenant.Id, Guid.NewGuid(), permissoes), new TenantFixo(_tenant), _empresa, _clientes, _auditoria, _unidade)
            .ConfirmarAsync([new ArquivoRecebido("carteira.csv", bytes.Length, () => new MemoryStream(bytes))]);
    }

    private Task<ResultadoImportacaoDto> ConfirmarAsync(string texto) => ConfirmarComAsync(texto, Permissoes.ClienteGerenciar);

    [Fact] // F21-38, F21-26, F21-24, F21-28
    public async Task Confirmar_LinhaComTudo_ClienteAtivoComTodosOsCampos()
    {
        var responsavel = new PessoaDaEquipe(Guid.NewGuid(), "José da Silva");
        _empresa.Equipe.Add(responsavel);

        await ConfirmarAsync(
            "Nome;Razão social;Documento;Inscrição estadual;E-mail;Telefone;CEP;Logradouro;Número;Complemento;Bairro;Cidade;UF;Observações;Responsável;Etiquetas;Inativo\r\n"
            + " Padaria ;Pão Ltda;11.222.333/0001-81;isento;Ola@Pao.com.br;+55 11;01001-000;Rua A;10;fundos;Sé;São Paulo;sp;Boa;jose da silva;vip, Mensal ,VIP,,;Sim");

        var cliente = _clientes.Itens.Should().ContainSingle().Subject;
        cliente.TenantId.Should().Be(_tenant.Id);
        cliente.Ativo.Should().BeTrue();
        cliente.Exemplo.Should().BeFalse();
        (cliente.Nome, cliente.RazaoSocial, cliente.Documento, cliente.InscricaoEstadual, cliente.Email, cliente.Telefone, cliente.Observacoes)
            .Should().Be(("Padaria", "Pão Ltda", Cnpj, "ISENTO", "ola@pao.com.br", "+55 11", "Boa"));
        cliente.Endereco.Should().Be(new Domain.ValueObjects.Endereco("01001000", "Rua A", "10", "fundos", "Sé", "São Paulo", "SP"));
        cliente.ResponsavelId.Should().Be(responsavel.Id);
        cliente.Etiquetas.Should().Equal("vip", "Mensal");
    }

    [Fact] // F21-38
    public async Task Confirmar_SoONome_RestoVazio()
    {
        await ConfirmarAsync("Nome;Documento;CEP;Responsável;Etiquetas\r\nPadaria;;;;");

        var cliente = _clientes.Itens.Should().ContainSingle().Subject;
        cliente.Documento.Should().BeNull();
        cliente.Endereco.Should().BeNull();
        cliente.ResponsavelId.Should().BeNull();
        cliente.Etiquetas.Should().BeEmpty();
    }

    [Fact] // F21-38, F21-53
    public async Task Confirmar_TresSituacoes_GravaAsNovasEUmRegistroSoComAsQuantidades()
    {
        _empresa.Cliente("Oficina", Cnpj);

        var resultado = await ConfirmarAsync($"Nome;Documento\r\nPadaria;\r\nOutra;{Cnpj}\r\nBar;123\r\nPADARIA;\r\nMercado;\r\n");

        (resultado.Gravadas, resultado.Puladas, resultado.Recusadas).Should().Be((2, 1, 2));
        resultado.Linhas.Select(l => (l.Numero, l.Situacao)).Should().Equal(
            (2, SituacaoDaLinha.Gravada), (3, SituacaoDaLinha.JaExiste), (4, SituacaoDaLinha.ComErro),
            (5, SituacaoDaLinha.ComErro), (6, SituacaoDaLinha.Gravada));
        resultado.ArquivoRecusadas.Should().NotBeNull();
        _clientes.Itens.Select(c => c.Nome).Should().Equal("Padaria", "Mercado");
        var registro = _auditoria.Registros.Should().ContainSingle().Subject;
        (registro.Acao, registro.AlvoTipo, registro.AlvoId).Should().Be((AcoesAuditoria.ClienteImportacao, "importacao", null));
        JsonSerializer.Serialize(registro.Dados).Should().Be("""{"tipo":"CLIENTES","gravadas":2,"puladas":1,"recusadas":2}""");
        _unidade.Gravacoes.Should().Be(1);
    }

    [Fact] // design §1.4: sem linha nova, a transação termina (e solta a trava) sem registro na trilha
    public async Task Confirmar_SemLinhaNova_EncerraATransacaoSemTrilha()
    {
        _empresa.Cliente("Padaria");

        var resultado = await ConfirmarAsync("Nome;UF\r\nPadaria;\r\nBar;XX");

        (resultado.Gravadas, resultado.Puladas, resultado.Recusadas).Should().Be((0, 1, 1));
        _clientes.Itens.Should().BeEmpty();
        _auditoria.Registros.Should().BeEmpty();
        _unidade.Gravacoes.Should().Be(1);
    }

    [Fact] // F21-42, F21-43 (design D8): o que foi lido antes da trava não veria a importação anterior
    public async Task Confirmar_LeituraDaEmpresa_DepoisDaTrava()
    {
        await ConfirmarAsync("Nome\r\nPadaria");

        _empresa.Chamadas.Should().Equal("trava", "clientes", "equipe");
    }

    [Fact] // F21-52: também sem linha nova, em que a guarda da gravação não agiria
    public async Task Confirmar_EmpresaSoLeitura_RecusaAntesDaTravaEDepoisDoArquivo()
    {
        _empresa.Cliente("Padaria");
        _tenant.Cancelar(Falsos.Agora);

        await FluentActions.Awaiting(() => ConfirmarAsync("Nome\r\nPadaria")).Should().ThrowAsync<EmpresaSomenteLeituraException>();
        await FluentActions.Awaiting(() => ConfirmarAsync("Documento\r\n1")).Should().ThrowAsync<ArgumentException>();

        _empresa.Chamadas.Should().BeEmpty();
        _unidade.Gravacoes.Should().Be(0);
    }

    [Fact] // F21-47, F21-71
    public async Task Confirmar_SemPermissaoOuArquivoRecusado_NadaLidoNemGravado()
    {
        await FluentActions.Awaiting(() => ConfirmarComAsync("", Permissoes.ClienteVer)).Should().ThrowAsync<AcessoNegadoException>();
        await FluentActions.Awaiting(() => ConfirmarAsync("Documento\r\n1")).Should().ThrowAsync<ArgumentException>();

        _empresa.Chamadas.Should().BeEmpty();
        _unidade.Gravacoes.Should().Be(0);
    }
}
