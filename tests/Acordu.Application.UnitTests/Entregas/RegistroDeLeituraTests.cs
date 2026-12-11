using Acordu.Application.Abstractions;
using Acordu.Application.Entregas;
using Acordu.Application.UnitTests.Exemplos;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.Events;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.UnitTests.Entregas;

/// <summary>
/// Spec do F17, F17d (design D2, D3 e D4): o registro da leitura de uma entrega, com a trava antes, a chave (entrega,
/// contato, via), a primeira e a última leitura, o anexo comum sem transação e a entrega desmarcada enquanto a trava esperava.
/// </summary>
public sealed class RegistroDeLeituraTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid Cliente = Guid.NewGuid();
    private static readonly DateTimeOffset Agora = Falsos.Agora;

    private readonly EntregasEmMemoria _entregas = new();
    private readonly UnidadeFalsa _unidade = new();

    private RegistroDeLeitura Registro(DateTimeOffset? agora = null, IUnitOfWork? unidade = null) =>
        new(_entregas, unidade ?? _unidade, new RelogioFixo(agora ?? Agora));

    /// <summary>Uma resposta EXTERNA da equipe com dois anexos; o primeiro é entrega.</summary>
    private Interacao Mensagem(bool marcada = true)
    {
        var interacao = Interacao.Registrar(
            Guid.NewGuid(), Empresa, Cliente, Guid.NewGuid(), Guid.NewGuid(), false, "Segue a proposta", Visibilidade.Externa,
            CanalMensagem.Acordu,
            [new NovoAnexo("proposta.pdf", "application/pdf", 2048, "k/1"), new NovoAnexo("arte.png", "image/png", 1024, "k/2")],
            new PoliticaAnexos(20L * 1024 * 1024, ["image/png", "application/pdf"], 5), Agora.AddDays(-1));
        if (marcada)
            _entregas.Itens.Add(EntregaFormal.Marcar(Guid.NewGuid(), interacao, interacao.Anexos[0].Id, Guid.NewGuid(), Agora.AddDays(-1)));
        return interacao;
    }

    [Fact] // F17-16
    public async Task RegistrarAsync_PrimeiraLeituraDoContato_GravaComPrimeiraEUltimaAgora()
    {
        var mensagem = Mensagem();
        var contato = Guid.NewGuid();

        var gravada = await Registro().RegistrarAsync(mensagem.Anexos[0].Id, contato, ViaLeitura.Portal);

        gravada.Should().BeTrue();
        var leitura = _entregas.Leituras.Should().ContainSingle().Subject;
        leitura.EntregaId.Should().Be(_entregas.Itens[0].Id);
        leitura.ContatoId.Should().Be(contato);
        leitura.Via.Should().Be(ViaLeitura.Portal);
        leitura.ClienteId.Should().Be(Cliente);
        leitura.SolicitacaoId.Should().Be(mensagem.SolicitacaoId);
        leitura.PrimeiraEm.Should().Be(Agora);
        leitura.UltimaEm.Should().Be(Agora);
        _entregas.Travadas.Should().Equal(mensagem.Anexos[0].Id);
        _unidade.Gravacoes.Should().Be(1);
    }

    [Fact] // F17-17
    public async Task RegistrarAsync_MesmoContatoPedeDeNovo_PrimeiraFicaEUltimaPassaAAgora()
    {
        var mensagem = Mensagem();
        var contato = Guid.NewGuid();
        await Registro().RegistrarAsync(mensagem.Anexos[0].Id, contato, ViaLeitura.Portal);

        await Registro(Agora.AddHours(2)).RegistrarAsync(mensagem.Anexos[0].Id, contato, ViaLeitura.Portal);

        var leitura = _entregas.Leituras.Should().ContainSingle().Subject;
        leitura.PrimeiraEm.Should().Be(Agora);
        leitura.UltimaEm.Should().Be(Agora.AddHours(2));
        _unidade.Gravacoes.Should().Be(2);
        leitura.Eventos.OfType<EntregaLida>().Should().ContainSingle("só o da primeira leitura; a releitura não avisa (F17-35)")
            .Which.Em.Should().Be(Agora);
    }

    [Fact] // F17-34: a primeira leitura da entrega emite o evento do aviso, com a entrega, a solicitação, o contato e o momento
    public async Task RegistrarAsync_PrimeiraLeituraDaEntrega_EmiteEntregaLida()
    {
        var mensagem = Mensagem();
        var contato = Guid.NewGuid();

        await Registro().RegistrarAsync(mensagem.Anexos[0].Id, contato, ViaLeitura.Link);

        var entrega = _entregas.Itens[0];
        _entregas.Leituras.Should().ContainSingle().Which.Eventos.Should().ContainSingle().Which.Should().Be(
            new EntregaLida(Empresa, entrega.Id, mensagem.SolicitacaoId, contato, Agora));
    }

    [Fact] // F17-35: outro contato, ou o mesmo pela outra via, numa entrega já lida: leitura nova, sem evento
    public async Task RegistrarAsync_EntregaJaLidaPorOutroOuPelaOutraVia_SemEvento()
    {
        var mensagem = Mensagem();
        var contato = Guid.NewGuid();
        await Registro().RegistrarAsync(mensagem.Anexos[0].Id, contato, ViaLeitura.Portal);

        await Registro(Agora.AddHours(1)).RegistrarAsync(mensagem.Anexos[0].Id, Guid.NewGuid(), ViaLeitura.Portal);
        await Registro(Agora.AddHours(2)).RegistrarAsync(mensagem.Anexos[0].Id, contato, ViaLeitura.Link);

        _entregas.Leituras.Should().HaveCount(3);
        _entregas.Leituras.SelectMany(l => l.Eventos).Should().ContainSingle().Which.Should().BeOfType<EntregaLida>()
            .Which.ContatoId.Should().Be(contato);
    }

    [Fact] // F17-35: a leitura marcada antes (sem evento, como a semeada) também conta: a primeira desta via não avisa
    public async Task RegistrarAsync_EntregaComLeituraAnterior_SemEvento()
    {
        var mensagem = Mensagem();
        _entregas.Lidas.Add(_entregas.Itens[0].Id);

        await Registro().RegistrarAsync(mensagem.Anexos[0].Id, Guid.NewGuid(), ViaLeitura.Portal);

        _entregas.Leituras.Should().ContainSingle().Which.Eventos.Should().BeEmpty();
    }

    [Fact] // F17-19 e design D4: outro contato do cliente, ou o mesmo pela outra via, é outra leitura
    public async Task RegistrarAsync_ColegaOuOutraVia_OutraLeituraComAsSuasDatas()
    {
        var mensagem = Mensagem();
        var contato = Guid.NewGuid();
        var colega = Guid.NewGuid();
        await Registro().RegistrarAsync(mensagem.Anexos[0].Id, contato, ViaLeitura.Portal);

        await Registro(Agora.AddHours(1)).RegistrarAsync(mensagem.Anexos[0].Id, colega, ViaLeitura.Portal);
        await Registro(Agora.AddHours(2)).RegistrarAsync(mensagem.Anexos[0].Id, contato, ViaLeitura.Link);

        _entregas.Leituras.Select(l => (l.ContatoId, l.Via, l.PrimeiraEm)).Should().BeEquivalentTo(
        [
            (contato, ViaLeitura.Portal, Agora),
            (colega, ViaLeitura.Portal, Agora.AddHours(1)),
            (contato, ViaLeitura.Link, Agora.AddHours(2)),
        ]);
    }

    [Fact] // F17-20
    public async Task RegistrarAsync_AnexoSemMarca_NadaGravadoSemTravaNemTransacao()
    {
        var mensagem = Mensagem();

        var gravada = await Registro().RegistrarAsync(mensagem.Anexos[1].Id, Guid.NewGuid(), ViaLeitura.Portal);

        gravada.Should().BeFalse();
        _entregas.Leituras.Should().BeEmpty();
        _entregas.Travadas.Should().BeEmpty();
        _unidade.Gravacoes.Should().Be(0);
    }

    [Fact] // F17-14: a desmarcação venceu enquanto a trava esperava; o pedido é de anexo comum
    public async Task RegistrarAsync_EntregaSumiuDepoisDaTrava_SemLeituraEFechaATransacao()
    {
        var mensagem = Mensagem();
        _entregas.SomeNaTrava = true;

        var gravada = await Registro().RegistrarAsync(mensagem.Anexos[0].Id, Guid.NewGuid(), ViaLeitura.Portal);

        gravada.Should().BeFalse();
        _entregas.Leituras.Should().BeEmpty();
        _unidade.Gravacoes.Should().Be(1, "só fecha a transação aberta pela trava, sem nada a gravar");
    }

    [Fact] // design D3: falha na gravação sobe, para a URL não sair
    public async Task RegistrarAsync_FalhaNaGravacao_Relanca()
    {
        var mensagem = Mensagem();
        var falha = new InvalidOperationException("banco fora do ar");

        var acao = () => Registro(unidade: new UnidadeQueFalha(falha)).RegistrarAsync(mensagem.Anexos[0].Id, Guid.NewGuid(), ViaLeitura.Portal);

        (await acao.Should().ThrowAsync<InvalidOperationException>()).Which.Should().BeSameAs(falha);
    }

    private sealed class UnidadeQueFalha(Exception falha) : IUnitOfWork
    {
        public Task SalvarAsync(CancellationToken cancellationToken = default) => Task.FromException(falha);
    }
}
