using Acordu.Application.Common;
using Acordu.Application.Common.Csv;
using Acordu.Application.Recorrencias;
using Acordu.Domain.Enums;

namespace Acordu.Application.UnitTests.Recorrencias;

/// <summary>
/// Colunas da lista de recorrências no CSV (design do F19, §1.2): cabeçalhos do catálogo sem repetir (F19-28); o alvo, a
/// quantidade de clientes e o aviso de alvo vazio em campos próprios da coluna Tarefa (F19-32); o responsável pelo nome,
/// como a tela; a próxima data só na ativa (F19-31).
/// </summary>
public sealed class CsvRecorrenciasTests
{
    private static readonly ContextoCsv Contexto = new(TimeZoneInfo.Utc, new DateOnly(2026, 12, 17));

    private static readonly Guid Ana = Guid.NewGuid();

    private static RecorrenciaResumoDto PorCliente(Guid? responsavel = null, StatusRecorrencia status = StatusRecorrencia.Ativa) =>
        new(Guid.NewGuid(), TipoAlvoRecorrencia.Cliente, Guid.NewGuid(), "Padaria Bom Grão", null, null, null, null,
            "Fechamento mensal", responsavel, Periodicidade.Mensal, new DateOnly(2027, 1, 15), status);

    private static RecorrenciaResumoDto PorEtiqueta(int quantidade, StatusRecorrencia status = StatusRecorrencia.Ativa) =>
        new(Guid.NewGuid(), TipoAlvoRecorrencia.Etiqueta, null, null, "condomínio", quantidade, null, TipoContrato.MensalFixo,
            "Vistoria", null, Periodicidade.Trimestral, new DateOnly(2027, 2, 1), status);

    private static string Linha(RecorrenciaResumoDto r, string responsavel = "Ana Lima") =>
        CsvRecorrencias.Catalogo.Escrever(CsvRecorrencias.Catalogo.Colunas, [new LinhaRecorrenciaCsv(r, responsavel)], Contexto)
            .ToString().Split("\r\n")[1];

    [Fact] // F19-28 (catálogo)
    public void Catalogo_TodasAsColunas_CabecalhosDoDesignSemRepetir()
    {
        CsvRecorrencias.Catalogo.Ids.Should().Equal("titulo", "periodicidade", "proximaData", "responsavel", "status");
        CsvRecorrencias.Catalogo.Fixa.Should().Be("titulo");
        var cabecalhos = CsvRecorrencias.Catalogo.Colunas.SelectMany(c => c.Cabecalhos).ToList();
        cabecalhos.Should().Equal(
            "Tarefa", "Alvo", "Cliente", "Etiqueta", "Clientes no alvo", "Alvo vazio", "Repete", "Próxima", "Responsável", "Status");
        cabecalhos.Should().OnlyHaveUniqueItems();
    }

    [Fact] // F19-32 e F19-31: por cliente, o cliente no campo dele; etiqueta, quantidade e aviso vazios
    public void Escrever_PorCliente_ClienteNoCampoDeleERotulos() =>
        Linha(PorCliente(Ana)).Should().Be("Fechamento mensal;Cliente;Padaria Bom Grão;;;;Todo mês;15/01/2027;Ana Lima;Ativa");

    [Theory] // F19-32: por etiqueta, a etiqueta, a quantidade e o aviso de alvo vazio (só na não encerrada)
    [InlineData(3, StatusRecorrencia.Ativa, "3;Não", "01/02/2027", "Ativa")]
    [InlineData(0, StatusRecorrencia.Ativa, "0;Sim", "01/02/2027", "Ativa")]
    [InlineData(0, StatusRecorrencia.Pausada, "0;Sim", "", "Pausada")]
    [InlineData(0, StatusRecorrencia.Encerrada, "0;", "", "Encerrada")]
    public void Escrever_PorEtiqueta_EtiquetaQuantidadeEAlvoVazio(int quantidade, StatusRecorrencia status, string alvo, string proxima, string rotulo) =>
        Linha(PorEtiqueta(quantidade, status), Rotulos.ResponsavelDeCadaCliente).Should().Be(
            $"Vistoria;Etiqueta;;condomínio;{alvo};A cada 3 meses;{proxima};O de cada cliente;{rotulo}");

    [Fact] // a próxima data só aparece na ativa, como a tela ("—" nas outras)
    public void Escrever_PausadaPorCliente_ProximaVazia() =>
        Linha(PorCliente(status: StatusRecorrencia.Pausada), Rotulos.SemResponsavel).Should().Be(
            "Fechamento mensal;Cliente;Padaria Bom Grão;;;;Todo mês;;Sem responsável;Pausada");

    [Fact]
    public void Responsavel_CadaCaso_TextoDaTela()
    {
        var equipe = new Dictionary<Guid, string> { [Ana] = "Ana Lima" };

        CsvRecorrencias.Responsavel(PorCliente(Ana), equipe).Should().Be("Ana Lima");
        CsvRecorrencias.Responsavel(PorCliente(Guid.NewGuid()), equipe).Should().Be("Pessoa que saiu");
        CsvRecorrencias.Responsavel(PorCliente(), equipe).Should().Be("Sem responsável");
        CsvRecorrencias.Responsavel(PorEtiqueta(2), equipe).Should().Be("O de cada cliente");
    }

    [Fact] // a mesma leitura da lista; a equipe só quando alguma linha tem responsável
    public async Task LerAsync_ComESemResponsavel_LeAEquipeSoQuandoPrecisa()
    {
        var consultas = new Consultas([PorCliente(Ana), PorEtiqueta(1)]);

        var comResponsavel = await CsvRecorrencias.LerAsync(consultas, null, null, "-proximaData", Paginacao.Exportacao(11));
        var leiturasDaEquipe = consultas.LeiturasDaEquipe;
        consultas.Itens = [PorEtiqueta(1), PorCliente()];
        var semResponsavel = await CsvRecorrencias.LerAsync(consultas, null, null, null, Paginacao.Exportacao(11));

        comResponsavel.Itens.Select(l => l.Responsavel).Should().Equal("Ana Lima", "O de cada cliente");
        consultas.Pedido.Should().Be(((Guid?)null, (StatusRecorrencia?)null, (string?)"-proximaData", Paginacao.Exportacao(11)));
        leiturasDaEquipe.Should().Be(1);
        semResponsavel.Itens.Select(l => l.Responsavel).Should().Equal("O de cada cliente", "Sem responsável");
        consultas.LeiturasDaEquipe.Should().Be(1, "sem responsável em nenhuma linha, a equipe não é lida");
    }

    private sealed class Consultas(RecorrenciaResumoDto[] itens) : IConsultasRecorrencia
    {
        public RecorrenciaResumoDto[] Itens { get; set; } = itens;

        public int LeiturasDaEquipe { get; private set; }

        public (Guid?, StatusRecorrencia?, string?, Paginacao)? Pedido { get; private set; }

        public Task<ResultadoPaginado<RecorrenciaResumoDto>> ListarAsync(
            Guid? clienteId, StatusRecorrencia? status, string? ordem, Paginacao paginacao, CancellationToken cancellationToken = default)
        {
            Pedido ??= (clienteId, status, ordem, paginacao);
            return Task.FromResult(new ResultadoPaginado<RecorrenciaResumoDto>(Itens, 1, paginacao.TamanhoPagina, Itens.Length));
        }

        public Task<IReadOnlyList<Referencia>> EquipeAsync(CancellationToken cancellationToken = default)
        {
            LeiturasDaEquipe++;
            return Task.FromResult<IReadOnlyList<Referencia>>([new Referencia(Ana, "Ana Lima")]);
        }

        public Task<RecorrenciaDto?> DetalharAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<Guid>> DevidasAsync(DateOnly hoje, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<ClienteNoAlvo>> ClientesNoAlvoAsync(string etiqueta, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlySet<Guid>> ClientesComTarefaAsync(
            Guid recorrenciaId, DateOnly dataReferencia, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<ClienteDoAlvo>> ClientesDoAlvoAsync(
            string? etiqueta, Guid? clienteId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<ContratoDoAlvo>> ContratosDoTipoAsync(
            IReadOnlyCollection<Guid> clienteIds, TipoContrato tipo, DateOnly data, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ContratoDoAlvo?> ContratoAsync(Guid contratoId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> ExisteAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool> ClienteExisteAsync(Guid clienteId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<ResultadoPaginado<TarefaDaRecorrenciaDto>> TarefasAsync(
            Guid recorrenciaId, Guid? clienteId, Paginacao paginacao, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
