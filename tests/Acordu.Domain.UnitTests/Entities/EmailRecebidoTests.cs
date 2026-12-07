using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.Events;
using Acordu.Domain.ValueObjects;

namespace Acordu.Domain.UnitTests.Entities;

/// <summary>Design do F15, D6 (ADR 0016, item 8): o registro de entrada guarda só hashes, o instante e o resultado.</summary>
public sealed class EmailRecebidoTests
{
    private static readonly DateTimeOffset Agora = new(2026, 10, 6, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly string Chave = new('a', EmailRecebido.TamanhoHash);
    private static readonly string Remetente = new('b', EmailRecebido.TamanhoHash);

    [Fact]
    public void Registrar_Valido_GuardaHashesInstanteEmUtcEResultado()
    {
        var tenant = Guid.NewGuid();

        var registro = EmailRecebido.Registrar(Guid.NewGuid(), tenant, Chave, Remetente, ResultadoEntradaEmail.Ignorado, Agora);

        registro.TenantId.Should().Be(tenant);
        registro.ChaveEntrada.Should().Be(Chave);
        registro.RemetenteHash.Should().Be(Remetente);
        registro.Resultado.Should().Be(ResultadoEntradaEmail.Ignorado);
        registro.RecebidoEm.Should().Be(Agora);
        registro.RecebidoEm.Offset.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void Registrar_SemRemetente_RemetenteNulo()
    {
        EmailRecebido.Registrar(Guid.NewGuid(), Guid.NewGuid(), Chave, null, ResultadoEntradaEmail.Ignorado, Agora)
            .RemetenteHash.Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("gggggggggggggggggggggggggggggggggggggggggggggggggggggggggggggggg")]
    [InlineData("ana@cliente.com.br")]
    public void Registrar_ChaveForaDoFormato_ArgumentException(string chave)
    {
        var registrar = () => EmailRecebido.Registrar(Guid.NewGuid(), Guid.NewGuid(), chave, null, ResultadoEntradaEmail.Ignorado, Agora);

        registrar.Should().Throw<ArgumentException>().WithParameterName("chaveEntrada");
    }

    [Fact]
    public void Registrar_RemetenteEmClaro_ArgumentException()
    {
        var registrar = () => EmailRecebido.Registrar(
            Guid.NewGuid(), Guid.NewGuid(), Chave, "ana@cliente.com.br", ResultadoEntradaEmail.Ignorado, Agora);

        registrar.Should().Throw<ArgumentException>().WithParameterName("remetenteHash");
    }

    [Fact]
    public void Registrar_ResultadoDesconhecido_ArgumentOutOfRange()
    {
        var registrar = () => EmailRecebido.Registrar(Guid.NewGuid(), Guid.NewGuid(), Chave, null, (ResultadoEntradaEmail)99, Agora);

        registrar.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("resultado");
    }

    [Fact]
    public void Registrar_TenantVazio_ArgumentException()
    {
        var registrar = () => EmailRecebido.Registrar(Guid.NewGuid(), Guid.Empty, Chave, null, ResultadoEntradaEmail.Ignorado, Agora);

        registrar.Should().Throw<ArgumentException>();
    }

    private static readonly AnexosRecusados Recusados = new([new AnexoRecusado("a.exe", MotivoRecusaAnexo.TipoNaoPermitido)]);

    [Fact] // F15g (design D6): a abertura guarda a solicitação e os anexos recusados
    public void Registrar_Solicitacao_GuardaASolicitacaoEOsRecusados()
    {
        var solicitacao = Guid.NewGuid();

        var registro = EmailRecebido.Registrar(
            Guid.NewGuid(), Guid.NewGuid(), Chave, Remetente, ResultadoEntradaEmail.Solicitacao, Agora, solicitacao, Recusados);

        registro.SolicitacaoId.Should().Be(solicitacao);
        registro.Recusados.Should().Be(Recusados);
    }

    [Fact]
    public void Registrar_SolicitacaoSemOId_ArgumentException()
    {
        var registrar = () => EmailRecebido.Registrar(Guid.NewGuid(), Guid.NewGuid(), Chave, null, ResultadoEntradaEmail.Solicitacao, Agora);

        registrar.Should().Throw<ArgumentException>().WithParameterName("solicitacaoId");
    }

    [Fact]
    public void Registrar_OutroResultadoComSolicitacao_ArgumentException()
    {
        var registrar = () => EmailRecebido.Registrar(
            Guid.NewGuid(), Guid.NewGuid(), Chave, null, ResultadoEntradaEmail.Ignorado, Agora, Guid.NewGuid());

        registrar.Should().Throw<ArgumentException>().WithParameterName("solicitacaoId");
    }

    [Fact]
    public void Registrar_RecusadosSemAbertura_ArgumentException()
    {
        var registrar = () => EmailRecebido.Registrar(
            Guid.NewGuid(), Guid.NewGuid(), Chave, null, ResultadoEntradaEmail.Ignorado, Agora, null, Recusados);

        registrar.Should().Throw<ArgumentException>().WithParameterName("recusados");
    }

    [Fact] // F15h (design D6): a chegada à triagem guarda o item
    public void Registrar_Triagem_GuardaOItem()
    {
        var item = Guid.NewGuid();

        var registro = EmailRecebido.Registrar(
            Guid.NewGuid(), Guid.NewGuid(), Chave, Remetente, ResultadoEntradaEmail.Triagem, Agora, itemTriagemId: item);

        registro.ItemTriagemId.Should().Be(item);
        registro.SolicitacaoId.Should().BeNull();
    }

    [Fact]
    public void Registrar_TriagemSemOItem_ArgumentException()
    {
        var registrar = () => EmailRecebido.Registrar(Guid.NewGuid(), Guid.NewGuid(), Chave, null, ResultadoEntradaEmail.Triagem, Agora);

        registrar.Should().Throw<ArgumentException>().WithParameterName("itemTriagemId");
    }

    [Fact]
    public void Registrar_OutroResultadoComItem_ArgumentException()
    {
        var registrar = () => EmailRecebido.Registrar(
            Guid.NewGuid(), Guid.NewGuid(), Chave, null, ResultadoEntradaEmail.Ignorado, Agora, itemTriagemId: Guid.NewGuid());

        registrar.Should().Throw<ArgumentException>().WithParameterName("itemTriagemId");
    }

    [Fact] // F15i (design D6): a resposta na conversa guarda a solicitação, sem recusados
    public void Registrar_Mensagem_GuardaASolicitacao()
    {
        var solicitacao = Guid.NewGuid();

        var registro = EmailRecebido.Registrar(
            Guid.NewGuid(), Guid.NewGuid(), Chave, Remetente, ResultadoEntradaEmail.Mensagem, Agora, solicitacao);

        registro.SolicitacaoId.Should().Be(solicitacao);
        registro.Recusados.Should().BeNull();
        registro.ItemTriagemId.Should().BeNull();
    }

    [Fact]
    public void Registrar_MensagemSemSolicitacao_ArgumentException()
    {
        var registrar = () => EmailRecebido.Registrar(Guid.NewGuid(), Guid.NewGuid(), Chave, null, ResultadoEntradaEmail.Mensagem, Agora);

        registrar.Should().Throw<ArgumentException>().WithParameterName("solicitacaoId");
    }

    [Fact] // os recusados da resposta vão pelo RegistrarResposta, que avisa quem respondeu (F15-34)
    public void Registrar_MensagemComRecusados_ArgumentException()
    {
        var registrar = () => EmailRecebido.Registrar(
            Guid.NewGuid(), Guid.NewGuid(), Chave, null, ResultadoEntradaEmail.Mensagem, Agora, Guid.NewGuid(), Recusados);

        registrar.Should().Throw<ArgumentException>().WithParameterName("recusados");
    }

    [Fact] // F15-34 (design §1.2): a resposta com recusados guarda a lista e avisa quem respondeu
    public void RegistrarResposta_ComRecusados_GuardaEEmiteAnexosDoEmailRecusados()
    {
        var (id, tenant, solicitacao, contato) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        var registro = EmailRecebido.RegistrarResposta(id, tenant, Chave, Remetente, Agora, solicitacao, contato, Recusados);

        registro.Resultado.Should().Be(ResultadoEntradaEmail.Mensagem);
        registro.SolicitacaoId.Should().Be(solicitacao);
        registro.Recusados.Should().Be(Recusados);
        registro.Eventos.Should().ContainSingle().Which.Should().Be(
            new AnexosDoEmailRecusados(id, tenant, solicitacao, contato, Agora.ToUniversalTime()));
    }

    [Fact] // F15-30: sem recusados, ninguém é avisado
    public void RegistrarResposta_SemRecusados_SemEvento()
    {
        var registro = EmailRecebido.RegistrarResposta(
            Guid.NewGuid(), Guid.NewGuid(), Chave, Remetente, Agora, Guid.NewGuid(), Guid.NewGuid(), null);

        registro.Resultado.Should().Be(ResultadoEntradaEmail.Mensagem);
        registro.Recusados.Should().BeNull();
        registro.Eventos.Should().BeEmpty();
    }

    [Fact]
    public void RegistrarResposta_ContatoOuSolicitacaoVazios_ArgumentException()
    {
        var semContato = () => EmailRecebido.RegistrarResposta(
            Guid.NewGuid(), Guid.NewGuid(), Chave, null, Agora, Guid.NewGuid(), Guid.Empty, Recusados);
        var semSolicitacao = () => EmailRecebido.RegistrarResposta(
            Guid.NewGuid(), Guid.NewGuid(), Chave, null, Agora, Guid.Empty, Guid.NewGuid(), null);

        semContato.Should().Throw<ArgumentException>().WithParameterName("contatoId");
        semSolicitacao.Should().Throw<ArgumentException>().WithParameterName("solicitacaoId");
    }

    [Fact] // F15-90 a F15-92 (D12): o primeiro retido da hora avisa no sino
    public void Reter_PrimeiroDaHora_RetidoSemSolicitacaoEEmiteEmailsRetidosPeloLimite()
    {
        var (id, tenant) = (Guid.NewGuid(), Guid.NewGuid());

        var registro = EmailRecebido.Reter(id, tenant, Chave, Remetente, Agora, primeiroDaHora: true);

        registro.Resultado.Should().Be(ResultadoEntradaEmail.Retido);
        registro.RemetenteHash.Should().Be(Remetente);
        registro.SolicitacaoId.Should().BeNull();
        registro.ItemTriagemId.Should().BeNull();
        registro.Recusados.Should().BeNull();
        registro.Eventos.Should().ContainSingle().Which.Should().Be(
            new EmailsRetidosPeloLimite(id, tenant, Agora.ToUniversalTime()));
    }

    [Fact] // F15-90: no máximo um aviso por hora na empresa
    public void Reter_NaoPrimeiroDaHora_RetidoSemEvento()
    {
        var registro = EmailRecebido.Reter(Guid.NewGuid(), Guid.NewGuid(), Chave, null, Agora, primeiroDaHora: false);

        registro.Resultado.Should().Be(ResultadoEntradaEmail.Retido);
        registro.RemetenteHash.Should().BeNull();
        registro.Eventos.Should().BeEmpty();
    }

    [Fact]
    public void Reter_ChaveForaDoFormato_ArgumentException()
    {
        var reter = () => EmailRecebido.Reter(Guid.NewGuid(), Guid.NewGuid(), "abc", null, Agora, primeiroDaHora: true);

        reter.Should().Throw<ArgumentException>().WithParameterName("chaveEntrada");
    }
}
