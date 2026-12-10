using Acordu.Domain.Common;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.Exceptions;
using Acordu.Domain.ValueObjects;
using static Acordu.Domain.UnitTests.Calendarios;

namespace Acordu.Domain.UnitTests.Entities;

/// <summary>Invariantes da marca de entrega formal (F17, design D1; modelo de domínio §4.5.2).</summary>
public sealed class EntregaFormalTests
{
    private static readonly Guid Solicitacao = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid Equipe = Guid.Parse("88888888-8888-8888-8888-888888888888");
    private static readonly Guid QuemMarca = Guid.Parse("99999999-9999-9999-9999-999999999999");
    private static readonly PoliticaAnexos Politica = new(20L * 1024 * 1024, ["image/png", "application/pdf"], 5);

    private static NovoAnexo Pdf(string nome = "proposta.pdf") =>
        new(nome, "application/pdf", 2048, $"tenant/anexos/{Guid.NewGuid()}");

    private static Interacao Mensagem(
        Visibilidade visibilidade = Visibilidade.Externa, bool autorEhCliente = false, int anexos = 2) =>
        Interacao.Registrar(
            Guid.NewGuid(), Calendarios.Tenant, Contratos.Cliente, Solicitacao, Equipe, autorEhCliente, "Segue o contrato.",
            visibilidade, autorEhCliente ? CanalMensagem.Portal : CanalMensagem.Acordu,
            Enumerable.Range(0, anexos).Select(i => Pdf($"arquivo-{i}.pdf")).ToList(), Politica, Brasilia(6, 11));

    [Fact] // F17-01, F17-02: herda da mensagem; "enviada em" é a mensagem, "marcada em" é a marcação
    public void Marcar_AnexoDeRespostaExternaDaEquipe_HerdaDaMensagemECopiaEnviadaEm()
    {
        var mensagem = Mensagem();
        var anexo = mensagem.Anexos[1];
        var id = Guid.NewGuid();

        var entrega = EntregaFormal.Marcar(id, mensagem, anexo.Id, QuemMarca, Brasilia(8, 9));

        entrega.Id.Should().Be(id);
        entrega.TenantId.Should().Be(mensagem.TenantId);
        entrega.ClienteId.Should().Be(mensagem.ClienteId);
        entrega.SolicitacaoId.Should().Be(Solicitacao);
        entrega.InteracaoId.Should().Be(mensagem.Id);
        entrega.AnexoId.Should().Be(anexo.Id);
        entrega.EnviadaEm.Should().Be(mensagem.RegistradaEm);
        entrega.MarcadaPorId.Should().Be(QuemMarca);
        entrega.MarcadaEm.Should().Be(Brasilia(8, 9));
        entrega.MarcadaEm.Offset.Should().Be(TimeSpan.Zero, "instante sempre em UTC");
        entrega.Eventos.Should().BeEmpty("marcar não avisa ninguém; o aviso é da primeira leitura (F17e)");
    }

    [Fact] // F17-01: marcar ao enviar, "marcada em" igual a "enviada em"
    public void Marcar_NoMomentoDaMensagem_MarcadaEmIgualAEnviadaEm()
    {
        var mensagem = Mensagem();

        var entrega = EntregaFormal.Marcar(Guid.NewGuid(), mensagem, mensagem.Anexos[0].Id, QuemMarca, mensagem.RegistradaEm);

        entrega.MarcadaEm.Should().Be(entrega.EnviadaEm);
    }

    [Fact] // F17-06
    public void Marcar_AnexoDeNotaInterna_LancaEntregaNaoPermitida()
    {
        var nota = Mensagem(Visibilidade.Interna);

        var acao = () => EntregaFormal.Marcar(Guid.NewGuid(), nota, nota.Anexos[0].Id, QuemMarca, Brasilia(8, 9));

        acao.Should().Throw<EntregaNaoPermitidaException>();
    }

    [Fact] // F17-07
    public void Marcar_AnexoEnviadoPeloContato_LancaEntregaNaoPermitida()
    {
        var doContato = Mensagem(autorEhCliente: true);

        var acao = () => EntregaFormal.Marcar(Guid.NewGuid(), doContato, doContato.Anexos[0].Id, QuemMarca, Brasilia(8, 9));

        acao.Should().Throw<EntregaNaoPermitidaException>();
    }

    [Fact] // design D1: a nota do sistema (F15) nunca vira entrega
    public void Marcar_NotaDoSistema_LancaEntregaNaoPermitida()
    {
        var nota = Interacao.RegistrarNotaDoSistema(
            Guid.NewGuid(), Calendarios.Tenant, Contratos.Cliente, Solicitacao, AutoresDoSistema.EntradaEmail,
            "Anexos recusados", CanalMensagem.Email, Brasilia(6, 11));

        var acao = () => EntregaFormal.Marcar(Guid.NewGuid(), nota, Guid.NewGuid(), QuemMarca, Brasilia(8, 9));

        acao.Should().Throw<EntregaNaoPermitidaException>();
    }

    [Fact] // design D1: o anexo precisa ser da mensagem
    public void Marcar_AnexoDeOutraMensagem_LancaEntregaNaoPermitida()
    {
        var mensagem = Mensagem();
        var outra = Mensagem();

        var acao = () => EntregaFormal.Marcar(Guid.NewGuid(), mensagem, outra.Anexos[0].Id, QuemMarca, Brasilia(8, 9));

        acao.Should().Throw<EntregaNaoPermitidaException>();
    }

    [Fact]
    public void Marcar_SemQuemMarca_LancaArgumentException()
    {
        var mensagem = Mensagem();

        var acao = () => EntregaFormal.Marcar(Guid.NewGuid(), mensagem, mensagem.Anexos[0].Id, Guid.Empty, Brasilia(8, 9));

        acao.Should().Throw<ArgumentException>().WithParameterName("marcadaPorId");
    }

    [Fact]
    public void Marcar_AnexoVazio_LancaArgumentException()
    {
        var acao = () => EntregaFormal.Marcar(Guid.NewGuid(), Mensagem(), Guid.Empty, QuemMarca, Brasilia(8, 9));

        acao.Should().Throw<ArgumentException>().WithParameterName("anexoId");
    }

    [Fact]
    public void Marcar_SemMensagem_LancaArgumentNullException()
    {
        var acao = () => EntregaFormal.Marcar(Guid.NewGuid(), null!, Guid.NewGuid(), QuemMarca, Brasilia(8, 9));

        acao.Should().Throw<ArgumentNullException>();
    }

    [Fact] // design D6: a desmarcação confere a mesma regra antes das demais
    public void GarantirPermitida_AnexoDeRespostaExternaDaEquipe_NaoLanca()
    {
        var mensagem = Mensagem();

        var acao = () => EntregaFormal.GarantirPermitida(mensagem, mensagem.Anexos[1].Id);

        acao.Should().NotThrow();
    }

    [Theory] // F17-06, F17-07 pela regra usada nas duas rotas
    [InlineData(Visibilidade.Interna, false)]
    [InlineData(Visibilidade.Externa, true)]
    public void GarantirPermitida_NotaInternaOuMensagemDoContato_LancaEntregaNaoPermitida(Visibilidade visibilidade, bool doContato)
    {
        var mensagem = Mensagem(visibilidade, doContato);

        var acao = () => EntregaFormal.GarantirPermitida(mensagem, mensagem.Anexos[0].Id);

        acao.Should().Throw<EntregaNaoPermitidaException>();
    }

    [Fact] // F17-03
    public void GarantirDesmarcavel_SemLeitura_NaoLanca()
    {
        var acao = () => EntregaFormal.GarantirDesmarcavel(lida: false);

        acao.Should().NotThrow();
    }

    [Fact] // F17-04
    public void GarantirDesmarcavel_ComLeitura_LancaEntregaLida()
    {
        var acao = () => EntregaFormal.GarantirDesmarcavel(lida: true);

        acao.Should().Throw<EntregaLidaException>();
    }
}
