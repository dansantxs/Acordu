using Acordu.Application.Abstractions;
using Acordu.Application.Auditoria;
using Acordu.Application.Common;
using Acordu.Application.Entregas;
using Acordu.Application.UnitTests.Exemplos;
using Acordu.Domain.Acesso;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.Exceptions;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.UnitTests.Entregas;

/// <summary>
/// Spec do F17, F17b (design D2, D6 e §1.2 "Marcar duas vezes ao mesmo tempo" e "Trilha"): marcar e desmarcar um anexo
/// como entrega, a ordem das conferências, o mesmo estado sem gravar, a corrida de duas marcações e a trilha.
/// </summary>
public sealed class ComandosEntregaTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid Cliente = Guid.NewGuid();
    private static readonly Guid Pessoa = Guid.NewGuid();
    private static readonly DateTimeOffset Agora = Falsos.Agora;

    private readonly EntregasEmMemoria _entregas = new();
    private readonly Repositorio<Solicitacao> _solicitacoes = new();
    private readonly AuditoriaFalsa _auditoria = new();
    private readonly UnidadeFalsa _unidade = new();

    private ComandosEntrega Comandos(IUnitOfWork? unidade = null, params string[] permissoes) => new(
        new ContextoDoDono(Empresa, Pessoa, permissoes.Length == 0 ? [Permissoes.SolicitacaoVer, Permissoes.SolicitacaoComentar] : permissoes),
        _entregas,
        _solicitacoes,
        _auditoria,
        unidade ?? _unidade,
        new RelogioFixo(Agora));

    /// <summary>Solicitação com uma mensagem da equipe ou do contato (com dois anexos), registrada ontem.</summary>
    private Interacao Mensagem(Visibilidade visibilidade = Visibilidade.Externa, bool doContato = false, Action<Solicitacao>? status = null)
    {
        var solicitacao = Solicitacao.Abrir(
            Guid.NewGuid(), Empresa, Cliente, 7, "Arte da campanha", null, Prioridade.Media, OrigemSolicitacao.Interna, null, null,
            null, null, null, Agora.AddDays(-2), CalendarioUtil.Padrao(Empresa));
        status?.Invoke(solicitacao);
        _solicitacoes.Adicionar(solicitacao);
        var interacao = Interacao.Registrar(
            Guid.NewGuid(), Empresa, Cliente, solicitacao.Id, doContato ? Guid.NewGuid() : Pessoa, doContato, "Segue a arte",
            visibilidade, doContato ? CanalMensagem.Portal : CanalMensagem.Acordu,
            [new NovoAnexo("arte.png", "image/png", 1024, "k/1"), new NovoAnexo("contrato.pdf", "application/pdf", 2048, "k/2")],
            new PoliticaAnexos(20L * 1024 * 1024, ["image/png", "application/pdf"], 5), Agora.AddDays(-1));
        _entregas.Interacoes.Add(interacao);
        return interacao;
    }

    private EntregaFormal Marcada(Interacao interacao, bool lida = false)
    {
        var entrega = EntregaFormal.Marcar(Guid.NewGuid(), interacao, interacao.Anexos[0].Id, Pessoa, Agora.AddHours(-3));
        _entregas.Itens.Add(entrega);
        if (lida)
            _entregas.Lidas.Add(entrega.Id);
        return entrega;
    }

    [Fact] // F17-02
    public async Task MarcarAsync_AnexoJaEnviado_EntregaNaoLidaComEnviadaEmDaMensagemEMarcadaEmAgora()
    {
        var mensagem = Mensagem();

        await Comandos().MarcarAsync(mensagem.Anexos[1].Id);

        var entrega = _entregas.Itens.Should().ContainSingle().Subject;
        entrega.AnexoId.Should().Be(mensagem.Anexos[1].Id);
        entrega.InteracaoId.Should().Be(mensagem.Id);
        entrega.SolicitacaoId.Should().Be(mensagem.SolicitacaoId);
        entrega.EnviadaEm.Should().Be(mensagem.RegistradaEm);
        entrega.MarcadaEm.Should().Be(Agora);
        entrega.MarcadaPorId.Should().Be(Pessoa);
        _entregas.Lidas.Should().BeEmpty("pedidos anteriores à marcação não contam como leitura");
        _unidade.Gravacoes.Should().Be(1);
    }

    [Fact] // F17-13
    public async Task MarcarAsync_MudaOEstado_TrilhaComAlvoSolicitacaoEAnexoEInteracao()
    {
        var mensagem = Mensagem();

        await Comandos().MarcarAsync(mensagem.Anexos[0].Id);

        var registro = _auditoria.Registros.Should().ContainSingle().Subject;
        registro.Acao.Should().Be(AcoesAuditoria.EntregaMarcacao).And.Be("entrega.marcacao");
        registro.AlvoTipo.Should().Be("solicitacao");
        registro.AlvoId.Should().Be(mensagem.SolicitacaoId);
        registro.Dados.Should().BeEquivalentTo(new { anexoId = mensagem.Anexos[0].Id, interacaoId = mensagem.Id });
    }

    [Fact] // F17-05
    public async Task MarcarAsync_JaMarcada_SucessoSemGravarNemTrilha()
    {
        var entrega = Marcada(Mensagem());

        await Comandos().MarcarAsync(entrega.AnexoId);

        _entregas.Itens.Should().ContainSingle().Which.Should().BeSameAs(entrega);
        _unidade.Gravacoes.Should().Be(0);
        _auditoria.Registros.Should().BeEmpty();
    }

    [Fact] // F17-05, design §1.2: a outra marcação gravou primeiro; o índice único recusa e é o "já marcada"
    public async Task MarcarAsync_OutraMarcacaoGravouAoMesmoTempo_SucessoSemErro()
    {
        var mensagem = Mensagem();
        var corrida = new InvalidOperationException("índice único");
        _entregas.Disputa = corrida;

        var acao = () => Comandos(new UnidadeQueFalha(corrida)).MarcarAsync(mensagem.Anexos[0].Id);

        await acao.Should().NotThrowAsync();
    }

    [Fact] // só a violação do índice da marcação vira "já marcada"; o resto passa como veio
    public async Task MarcarAsync_GravacaoFalhaPorOutroMotivo_Relanca()
    {
        var mensagem = Mensagem();
        _entregas.Disputa = new InvalidOperationException("índice único");

        var acao = () => Comandos(new UnidadeQueFalha(new InvalidOperationException("outra"))).MarcarAsync(mensagem.Anexos[0].Id);

        await acao.Should().ThrowAsync<InvalidOperationException>().WithMessage("outra");
    }

    [Fact] // F17-03, F17-13
    public async Task DesmarcarAsync_SemLeitura_RemoveComTrilhaEMensagemIntacta()
    {
        var mensagem = Mensagem();
        var entrega = Marcada(mensagem);

        await Comandos().DesmarcarAsync(entrega.AnexoId);

        _entregas.Itens.Should().BeEmpty();
        _entregas.Travadas.Should().Equal(entrega.AnexoId);
        _entregas.Interacoes.Should().ContainSingle().Which.Anexos.Should().HaveCount(2);
        _unidade.Gravacoes.Should().Be(1);
        var registro = _auditoria.Registros.Should().ContainSingle().Subject;
        registro.Acao.Should().Be("entrega.desmarcacao");
        registro.AlvoTipo.Should().Be("solicitacao");
        registro.AlvoId.Should().Be(mensagem.SolicitacaoId);
        registro.Dados.Should().BeEquivalentTo(new { anexoId = entrega.AnexoId, interacaoId = mensagem.Id });
    }

    [Fact] // F17-04: a leitura é conferida depois da trava (design D2)
    public async Task DesmarcarAsync_ComLeitura_EntregaLidaSemRemoverNemGravar()
    {
        var entrega = Marcada(Mensagem(), lida: true);

        var acao = () => Comandos().DesmarcarAsync(entrega.AnexoId);

        await acao.Should().ThrowAsync<EntregaLidaException>();
        _entregas.Itens.Should().ContainSingle();
        _entregas.Travadas.Should().Equal(entrega.AnexoId);
        _unidade.Gravacoes.Should().Be(0);
        _auditoria.Registros.Should().BeEmpty();
    }

    [Fact] // F17-05
    public async Task DesmarcarAsync_AnexoSemMarca_SucessoSemTrilha()
    {
        var mensagem = Mensagem();

        await Comandos().DesmarcarAsync(mensagem.Anexos[0].Id);

        _entregas.Itens.Should().BeEmpty();
        _auditoria.Registros.Should().BeEmpty();
    }

    [Theory] // F17-06, F17-07 (as duas rotas, design D6)
    [InlineData(Visibilidade.Interna, false, true)]
    [InlineData(Visibilidade.Interna, false, false)]
    [InlineData(Visibilidade.Externa, true, true)]
    [InlineData(Visibilidade.Externa, true, false)]
    public async Task MarcarOuDesmarcar_NotaInternaOuAnexoDoContato_EntregaNaoPermitida(Visibilidade visibilidade, bool doContato, bool marcar)
    {
        var mensagem = Mensagem(visibilidade, doContato);
        var comandos = Comandos();

        var acao = () => marcar ? comandos.MarcarAsync(mensagem.Anexos[0].Id) : comandos.DesmarcarAsync(mensagem.Anexos[0].Id);

        await acao.Should().ThrowAsync<EntregaNaoPermitidaException>();
        _entregas.Itens.Should().BeEmpty();
        _entregas.Travadas.Should().BeEmpty();
        _unidade.Gravacoes.Should().Be(0);
    }

    [Theory] // F17-10
    [InlineData(true)]
    [InlineData(false)]
    public async Task MarcarOuDesmarcar_SolicitacaoCancelada_SolicitacaoEncerradaSemMudarNada(bool marcar)
    {
        var mensagem = Mensagem(status: s => s.Cancelar("Cliente desistiu", Agora.AddHours(-1)));
        var entrega = marcar ? null : Marcada(mensagem);
        var comandos = Comandos();

        var acao = () => marcar ? comandos.MarcarAsync(mensagem.Anexos[0].Id) : comandos.DesmarcarAsync(entrega!.AnexoId);

        await acao.Should().ThrowAsync<SolicitacaoEncerradaException>();
        _entregas.Itens.Should().HaveCount(marcar ? 0 : 1);
        _entregas.Travadas.Should().BeEmpty();
        _unidade.Gravacoes.Should().Be(0);
    }

    [Fact] // F17-10
    public async Task MarcarAsync_SolicitacaoFechada_SolicitacaoEncerrada()
    {
        var mensagem = Mensagem(status: s =>
        {
            s.Resolver(new Solucao("Arte entregue"), Agora.AddHours(-3), CalendarioUtil.Padrao(Empresa));
            s.Fechar(Agora.AddHours(-1));
        });

        var acao = () => Comandos().MarcarAsync(mensagem.Anexos[0].Id);

        await acao.Should().ThrowAsync<SolicitacaoEncerradaException>();
        _entregas.Itens.Should().BeEmpty();
    }

    [Fact] // F17-10: na RESOLVIDA, marcar e desmarcar funcionam
    public async Task MarcarEDesmarcar_SolicitacaoResolvida_Funcionam()
    {
        var mensagem = Mensagem(status: s => s.Resolver(new Solucao("Arte entregue"), Agora.AddHours(-3), CalendarioUtil.Padrao(Empresa)));

        await Comandos().MarcarAsync(mensagem.Anexos[0].Id);
        _entregas.Itens.Should().ContainSingle();
        await Comandos().DesmarcarAsync(mensagem.Anexos[0].Id);

        _entregas.Itens.Should().BeEmpty();
    }

    [Theory] // F17-11: 403 antes de qualquer conferência, mesmo de anexo que não existe
    [InlineData(true)]
    [InlineData(false)]
    public async Task MarcarOuDesmarcar_SemComentar_AcessoNegadoAntesDoAnexo(bool marcar)
    {
        var comandos = Comandos(null, Permissoes.SolicitacaoVer);

        var acao = () => marcar ? comandos.MarcarAsync(Guid.NewGuid()) : comandos.DesmarcarAsync(Guid.NewGuid());

        await acao.Should().ThrowAsync<AcessoNegadoException>();
        _unidade.Gravacoes.Should().Be(0);
    }

    [Theory] // F17-12: o anexo não é de interação visível (outra empresa, comentário de tarefa, inexistente)
    [InlineData(true)]
    [InlineData(false)]
    public async Task MarcarOuDesmarcar_AnexoSemInteracaoVisivel_NaoEncontrado(bool marcar)
    {
        var comandos = Comandos();

        var acao = () => marcar ? comandos.MarcarAsync(Guid.NewGuid()) : comandos.DesmarcarAsync(Guid.NewGuid());

        await acao.Should().ThrowAsync<NaoEncontradoException>();
        _entregas.Travadas.Should().BeEmpty();
        _unidade.Gravacoes.Should().Be(0);
        _auditoria.Registros.Should().BeEmpty();
    }

    [Fact] // F17-15: a guarda de só leitura recusa na gravação, depois das outras conferências
    public async Task MarcarAsync_EmpresaSomenteLeitura_Relanca()
    {
        var mensagem = Mensagem();

        var acao = () => Comandos(new UnidadeQueFalha(new EmpresaSomenteLeituraException())).MarcarAsync(mensagem.Anexos[0].Id);

        await acao.Should().ThrowAsync<EmpresaSomenteLeituraException>();
    }

    /// <summary>As entregas e as mensagens em memória, com a trava anotada e a leitura marcada à mão.</summary>
    private sealed class EntregasEmMemoria : IEntregasFormais
    {
        public List<Interacao> Interacoes { get; } = [];

        public List<EntregaFormal> Itens { get; } = [];

        public HashSet<Guid> Lidas { get; } = [];

        /// <summary>Os anexos travados, na ordem.</summary>
        public List<Guid> Travadas { get; } = [];

        /// <summary>A exceção que conta como marcação simultânea.</summary>
        public Exception? Disputa { get; set; }

        public Task<Interacao?> InteracaoDoAnexoAsync(Guid anexoId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Interacoes.Find(i => i.Anexos.Any(a => a.Id == anexoId)));

        public Task<bool> MarcadoAsync(Guid anexoId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Itens.Exists(e => e.AnexoId == anexoId));

        public Task<EntregaFormal?> TravarAsync(Guid anexoId, CancellationToken cancellationToken = default)
        {
            Travadas.Add(anexoId);
            return Task.FromResult(Itens.Find(e => e.AnexoId == anexoId));
        }

        public Task<bool> LidaAsync(Guid entregaId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Lidas.Contains(entregaId));

        public void Adicionar(EntregaFormal entrega) => Itens.Add(entrega);

        public void Remover(EntregaFormal entrega) => Itens.Remove(entrega);

        public bool MarcacaoSimultanea(Exception excecao) => ReferenceEquals(excecao, Disputa);
    }

    private sealed class UnidadeQueFalha(Exception falha) : IUnitOfWork
    {
        public Task SalvarAsync(CancellationToken cancellationToken = default) => Task.FromException(falha);
    }
}
