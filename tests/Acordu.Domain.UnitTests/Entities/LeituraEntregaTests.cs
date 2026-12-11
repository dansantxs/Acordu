using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.Events;
using Acordu.Domain.ValueObjects;
using static Acordu.Domain.UnitTests.Calendarios;

namespace Acordu.Domain.UnitTests.Entities;

/// <summary>Invariantes da leitura de uma entrega formal (F17, design D1 e D4; modelo de domínio §4.5.2).</summary>
public sealed class LeituraEntregaTests
{
    private static readonly Guid Contato = Guid.Parse("77777777-7777-7777-7777-777777777777");

    private static EntregaFormal Entrega()
    {
        var mensagem = Interacao.Registrar(
            Guid.NewGuid(), Calendarios.Tenant, Contratos.Cliente, Guid.NewGuid(), Guid.NewGuid(), false, null,
            Visibilidade.Externa, CanalMensagem.Acordu,
            [new NovoAnexo("proposta.pdf", "application/pdf", 2048, $"tenant/anexos/{Guid.NewGuid()}")],
            new PoliticaAnexos(20L * 1024 * 1024, ["application/pdf"], 5), Brasilia(6, 11));
        return EntregaFormal.Marcar(Guid.NewGuid(), mensagem, mensagem.Anexos[0].Id, Guid.NewGuid(), Brasilia(6, 11));
    }

    [Theory] // F17-16, F17-18, F17-47: só a entrega, o contato, as datas e a via
    [InlineData(ViaLeitura.Portal)]
    [InlineData(ViaLeitura.Link)]
    public void Registrar_PrimeiraLeitura_HerdaDaEntregaComPrimeiraEUltimaIguais(ViaLeitura via)
    {
        var entrega = Entrega();
        var id = Guid.NewGuid();

        var leitura = LeituraEntrega.Registrar(id, entrega, Contato, via, Brasilia(7, 15));

        leitura.Id.Should().Be(id);
        leitura.TenantId.Should().Be(entrega.TenantId);
        leitura.ClienteId.Should().Be(entrega.ClienteId);
        leitura.SolicitacaoId.Should().Be(entrega.SolicitacaoId);
        leitura.EntregaId.Should().Be(entrega.Id);
        leitura.ContatoId.Should().Be(Contato);
        leitura.Via.Should().Be(via);
        leitura.PrimeiraEm.Should().Be(Brasilia(7, 15));
        leitura.UltimaEm.Should().Be(leitura.PrimeiraEm);
        leitura.PrimeiraEm.Offset.Should().Be(TimeSpan.Zero, "instante sempre em UTC");
    }

    [Fact] // F17-47: nada além do contato (nem nome, e-mail, IP, navegador ou token)
    public void Registrar_Propriedades_SoAsDoDesign()
    {
        typeof(LeituraEntrega).GetProperties().Select(p => p.Name).Should().BeEquivalentTo(
        [
            nameof(LeituraEntrega.Id), nameof(LeituraEntrega.TenantId), nameof(LeituraEntrega.ClienteId),
            nameof(LeituraEntrega.SolicitacaoId), nameof(LeituraEntrega.EntregaId), nameof(LeituraEntrega.ContatoId),
            nameof(LeituraEntrega.Via), nameof(LeituraEntrega.PrimeiraEm), nameof(LeituraEntrega.UltimaEm),
            nameof(LeituraEntrega.Eventos),
        ]);
    }

    [Fact] // F17-34: a primeira leitura da entrega emite o evento do aviso, com o contato e o momento
    public void Registrar_PrimeiraDaEntrega_EmiteEntregaLida()
    {
        var entrega = Entrega();

        var leitura = LeituraEntrega.Registrar(Guid.NewGuid(), entrega, Contato, ViaLeitura.Link, Brasilia(7, 15), primeiraDaEntrega: true);

        leitura.Eventos.Should().ContainSingle().Which.Should().Be(
            new EntregaLida(entrega.TenantId, entrega.Id, entrega.SolicitacaoId, Contato, Brasilia(7, 15).ToUniversalTime()));
    }

    [Fact] // F17-35: a leitura de outro contato (ou pela outra via) numa entrega já lida não emite nada
    public void Registrar_EntregaJaLida_SemEvento()
    {
        var leitura = LeituraEntrega.Registrar(Guid.NewGuid(), Entrega(), Contato, ViaLeitura.Portal, Brasilia(7, 15), primeiraDaEntrega: false);

        leitura.Eventos.Should().BeEmpty();
    }

    [Fact] // F17-17 e F17-35: o mesmo contato de novo só muda a última, sem evento
    public void RegistrarDeNovo_PrimeiraJaFoiAvisada_SemEvento()
    {
        var leitura = LeituraEntrega.Registrar(Guid.NewGuid(), Entrega(), Contato, ViaLeitura.Portal, Brasilia(7, 15), primeiraDaEntrega: true);
        leitura.LimparEventos();

        leitura.RegistrarDeNovo(Brasilia(9, 10));

        leitura.Eventos.Should().BeEmpty();
    }

    [Fact]
    public void Registrar_SemContato_LancaArgumentException()
    {
        var acao = () => LeituraEntrega.Registrar(Guid.NewGuid(), Entrega(), Guid.Empty, ViaLeitura.Portal, Brasilia(7, 15));

        acao.Should().Throw<ArgumentException>().WithParameterName("contatoId");
    }

    [Fact]
    public void Registrar_ViaInvalida_LancaArgumentOutOfRange()
    {
        var acao = () => LeituraEntrega.Registrar(Guid.NewGuid(), Entrega(), Contato, (ViaLeitura)99, Brasilia(7, 15));

        acao.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("via");
    }

    [Fact]
    public void Registrar_SemEntrega_LancaArgumentNullException()
    {
        var acao = () => LeituraEntrega.Registrar(Guid.NewGuid(), null!, Contato, ViaLeitura.Portal, Brasilia(7, 15));

        acao.Should().Throw<ArgumentNullException>();
    }

    [Fact] // F17-17
    public void RegistrarDeNovo_Depois_SoAUltimaMuda()
    {
        var leitura = LeituraEntrega.Registrar(Guid.NewGuid(), Entrega(), Contato, ViaLeitura.Portal, Brasilia(7, 15));

        leitura.RegistrarDeNovo(Brasilia(9, 10));

        leitura.PrimeiraEm.Should().Be(Brasilia(7, 15));
        leitura.UltimaEm.Should().Be(Brasilia(9, 10));
    }

    [Fact] // pedidos simultâneos gravados fora de ordem: a última não volta
    public void RegistrarDeNovo_AntesDaUltima_NaoMuda()
    {
        var leitura = LeituraEntrega.Registrar(Guid.NewGuid(), Entrega(), Contato, ViaLeitura.Portal, Brasilia(7, 15));
        leitura.RegistrarDeNovo(Brasilia(9, 10));

        leitura.RegistrarDeNovo(Brasilia(8, 10));

        leitura.PrimeiraEm.Should().Be(Brasilia(7, 15));
        leitura.UltimaEm.Should().Be(Brasilia(9, 10));
    }
}
