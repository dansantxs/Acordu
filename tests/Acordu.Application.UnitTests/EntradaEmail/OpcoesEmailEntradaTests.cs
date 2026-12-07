using Acordu.Application.EntradaEmail;
using Acordu.Domain.Entities;

namespace Acordu.Application.UnitTests.EntradaEmail;

/// <summary>
/// Design do F15, D2 e §1.2 (F15-94): o domínio de entrada vem de <c>EmailEntrada__Dominio</c>; sem ele não há endereço,
/// e valor inválido impede a subida.
/// </summary>
public sealed class OpcoesEmailEntradaTests
{
    private static readonly DateTimeOffset Agora = new(2026, 10, 6, 13, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void DaConfiguracao_SemDominio_Indisponivel(string? dominio)
    {
        var opcoes = OpcoesEmailEntrada.DaConfiguracao(dominio);

        opcoes.Disponivel.Should().BeFalse();
        opcoes.Dominio.Should().BeNull();
        opcoes.EnderecoDe(Empresa()).Should().BeNull("sem o domínio, nenhuma empresa tem endereço (F15-94)");
    }

    [Theory]
    [InlineData("entrada.acordu.app.br", "entrada.acordu.app.br")]
    [InlineData(" Entrada.Acordu.App.BR ", "entrada.acordu.app.br")]
    [InlineData("in-box.exemplo.com", "in-box.exemplo.com")]
    public void DaConfiguracao_DominioValido_NormalizadoEmMinusculas(string dominio, string esperado)
    {
        OpcoesEmailEntrada.DaConfiguracao(dominio).Dominio.Should().Be(esperado);
    }

    [Theory]
    [InlineData("entrada")]
    [InlineData("entrada.acordu.app.br/")]
    [InlineData("@entrada.acordu.app.br")]
    [InlineData("https://entrada.acordu.app.br")]
    [InlineData("-entrada.acordu.app.br")]
    [InlineData("entrada..acordu.app.br")]
    [InlineData("entrada acordu.app.br")]
    public void DaConfiguracao_DominioInvalido_ImpedeASubida(string dominio)
    {
        var acao = () => OpcoesEmailEntrada.DaConfiguracao(dominio);

        acao.Should().Throw<InvalidOperationException>().WithMessage("*EmailEntrada__Dominio*");
    }

    [Fact]
    public void EnderecoDe_EmpresaComCodigo_CodigoArrobaDominio() // F15-95
    {
        var empresa = Empresa();

        var endereco = OpcoesEmailEntrada.DaConfiguracao("entrada.acordu.app.br").EnderecoDe(empresa);

        endereco.Should().Be($"{empresa.CodigoEntrada}@entrada.acordu.app.br");
    }

    [Fact]
    public void EnderecoDe_Demonstracao_Nulo() // F15-96
    {
        var demonstracao = Tenant.CriarDemonstracao(Guid.NewGuid(), "Estúdio Aurora", Agora, Guid.NewGuid());

        OpcoesEmailEntrada.DaConfiguracao("entrada.acordu.app.br").EnderecoDe(demonstracao).Should().BeNull();
    }

    [Fact]
    public void DaConfiguracao_SemTamanho_25MiB() // design D12, F15-89
    {
        OpcoesEmailEntrada.DaConfiguracao("entrada.acordu.app.br").TamanhoMaximoBytes.Should().Be(25L * 1024 * 1024);
        OpcoesEmailEntrada.DaConfiguracao(null, " ").TamanhoMaximoBytes.Should().Be(OpcoesEmailEntrada.TamanhoMaximoPadrao);
    }

    [Theory]
    [InlineData("1", 1L)]
    [InlineData(" 1048576 ", 1048576L)]
    [InlineData("26214400", 26214400L)]
    public void DaConfiguracao_TamanhoValido_OProprio(string tamanho, long esperado)
    {
        OpcoesEmailEntrada.DaConfiguracao(null, tamanho).TamanhoMaximoBytes.Should().Be(esperado);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("26214401")]
    [InlineData("25MB")]
    [InlineData("1.5")]
    public void DaConfiguracao_TamanhoInvalido_ImpedeASubida(string tamanho)
    {
        var acao = () => OpcoesEmailEntrada.DaConfiguracao("entrada.acordu.app.br", tamanho);

        acao.Should().Throw<InvalidOperationException>().WithMessage("*EmailEntrada__TamanhoMaximoBytes*");
    }

    [Fact]
    public void DaConfiguracao_SemDiasRegistro_7() // design D6, F15-108
    {
        OpcoesEmailEntrada.DaConfiguracao("entrada.acordu.app.br").DiasRegistro.Should().Be(7);
        OpcoesEmailEntrada.DaConfiguracao(null, null, " ").DiasRegistro.Should().Be(OpcoesEmailEntrada.DiasRegistroPadrao);
    }

    [Theory]
    [InlineData("1", 1)]
    [InlineData(" 14 ", 14)]
    [InlineData("90", 90)]
    public void DaConfiguracao_DiasRegistroValido_OProprio(string dias, int esperado)
    {
        OpcoesEmailEntrada.DaConfiguracao(null, null, dias).DiasRegistro.Should().Be(esperado);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("91")]
    [InlineData("7d")]
    [InlineData("1.5")]
    public void DaConfiguracao_DiasRegistroInvalido_ImpedeASubida(string dias)
    {
        var acao = () => OpcoesEmailEntrada.DaConfiguracao("entrada.acordu.app.br", null, dias);

        acao.Should().Throw<InvalidOperationException>().WithMessage("*EmailEntrada__DiasRegistro*");
    }

    [Fact]
    public void DaConfiguracao_SemDiasTriagem_30() // design D10, F15-77
    {
        OpcoesEmailEntrada.DaConfiguracao("entrada.acordu.app.br").DiasTriagem.Should().Be(30);
        OpcoesEmailEntrada.DaConfiguracao(null, diasTriagem: " ").DiasTriagem.Should().Be(OpcoesEmailEntrada.DiasTriagemPadrao);
    }

    [Theory]
    [InlineData("1", 1)]
    [InlineData(" 45 ", 45)]
    [InlineData("90", 90)]
    public void DaConfiguracao_DiasTriagemValido_OProprio(string dias, int esperado)
    {
        OpcoesEmailEntrada.DaConfiguracao(null, diasTriagem: dias).DiasTriagem.Should().Be(esperado);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("91")]
    [InlineData("30d")]
    public void DaConfiguracao_DiasTriagemInvalido_ImpedeASubida(string dias)
    {
        var acao = () => OpcoesEmailEntrada.DaConfiguracao("entrada.acordu.app.br", diasTriagem: dias);

        acao.Should().Throw<InvalidOperationException>().WithMessage("*EmailEntrada__DiasTriagem*");
    }

    [Theory]
    [InlineData("nao-responda@send.acordu.app.br", "send.acordu.app.br")]
    [InlineData("Acordu <Avisos@Send.Acordu.App.Br>", "send.acordu.app.br")]
    [InlineData("sem-arroba", null)]
    [InlineData("x@sem_ponto", null)]
    [InlineData(null, null)]
    public void DaConfiguracao_RemetenteDosAvisos_SoODominioSemImpedirASubida(string? remetente, string? esperado) // F15-88
    {
        OpcoesEmailEntrada.DaConfiguracao(null, remetenteDosAvisos: remetente).DominioDosAvisos.Should().Be(esperado);
    }

    [Fact] // F15-90 a F15-92 (pergunta 10 do G2)
    public void DaConfiguracao_SemLimites_10PorRemetente300PorEmpresa30PorSolicitacao()
    {
        var opcoes = OpcoesEmailEntrada.DaConfiguracao("entrada.acordu.app.br");

        opcoes.NovasPorRemetentePorHora.Should().Be(10);
        opcoes.PorEmpresaPorDia.Should().Be(300);
        opcoes.RespostasPorSolicitacaoPorHora.Should().Be(30);
    }

    [Theory]
    [InlineData("1", "1", "1")]
    [InlineData(" 25 ", "1000", "5")]
    [InlineData("1000", "100000", "1000")]
    public void DaConfiguracao_LimitesValidos_OsConfigurados(string remetente, string empresa, string solicitacao)
    {
        var opcoes = OpcoesEmailEntrada.DaConfiguracao(
            "entrada.acordu.app.br", novasPorRemetentePorHora: remetente, porEmpresaPorDia: empresa,
            respostasPorSolicitacaoPorHora: solicitacao);

        opcoes.NovasPorRemetentePorHora.Should().Be(int.Parse(remetente, System.Globalization.CultureInfo.InvariantCulture));
        opcoes.PorEmpresaPorDia.Should().Be(int.Parse(empresa, System.Globalization.CultureInfo.InvariantCulture));
        opcoes.RespostasPorSolicitacaoPorHora.Should().Be(int.Parse(solicitacao, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory] // dado inválido de configuração: impede a subida, com o nome da variável
    [InlineData("remetente", "0", "EmailEntrada__NovasPorRemetentePorHora")]
    [InlineData("remetente", "1001", "EmailEntrada__NovasPorRemetentePorHora")]
    [InlineData("remetente", "dez", "EmailEntrada__NovasPorRemetentePorHora")]
    [InlineData("empresa", "-1", "EmailEntrada__PorEmpresaPorDia")]
    [InlineData("empresa", "100001", "EmailEntrada__PorEmpresaPorDia")]
    [InlineData("empresa", "3.5", "EmailEntrada__PorEmpresaPorDia")]
    [InlineData("solicitacao", "0", "EmailEntrada__RespostasPorSolicitacaoPorHora")]
    [InlineData("solicitacao", "1e3", "EmailEntrada__RespostasPorSolicitacaoPorHora")]
    [InlineData("solicitacao", "99999999999", "EmailEntrada__RespostasPorSolicitacaoPorHora")]
    public void DaConfiguracao_LimiteInvalido_ImpedeASubida(string limite, string valor, string chave)
    {
        var acao = () => OpcoesEmailEntrada.DaConfiguracao(
            "entrada.acordu.app.br",
            novasPorRemetentePorHora: limite == "remetente" ? valor : null,
            porEmpresaPorDia: limite == "empresa" ? valor : null,
            respostasPorSolicitacaoPorHora: limite == "solicitacao" ? valor : null);

        acao.Should().Throw<InvalidOperationException>().WithMessage($"*{chave}*");
    }

    [Theory] // valor vazio ou em branco é valor ausente: vale o padrão, como nas outras variáveis
    [InlineData("")]
    [InlineData("   ")]
    public void DaConfiguracao_LimitesEmBranco_Padroes(string valor)
    {
        var opcoes = OpcoesEmailEntrada.DaConfiguracao(
            "entrada.acordu.app.br", novasPorRemetentePorHora: valor, porEmpresaPorDia: valor, respostasPorSolicitacaoPorHora: valor);

        opcoes.NovasPorRemetentePorHora.Should().Be(10);
        opcoes.PorEmpresaPorDia.Should().Be(300);
        opcoes.RespostasPorSolicitacaoPorHora.Should().Be(30);
    }

    [Theory]
    [InlineData(0, 300, 30, "novasPorRemetentePorHora")]
    [InlineData(10, 0, 30, "porEmpresaPorDia")]
    [InlineData(10, 300, 1001, "respostasPorSolicitacaoPorHora")]
    public void Construtor_LimiteForaDaFaixa_ArgumentOutOfRange(int remetente, int empresa, int solicitacao, string parametro)
    {
        var acao = () => new OpcoesEmailEntrada(
            novasPorRemetentePorHora: remetente, porEmpresaPorDia: empresa, respostasPorSolicitacaoPorHora: solicitacao);

        acao.Should().Throw<ArgumentOutOfRangeException>().WithParameterName(parametro);
    }

    [Fact]
    public void Construtor_DominioInvalido_ArgumentException()
    {
        var acao = () => new OpcoesEmailEntrada("sem ponto");

        acao.Should().Throw<ArgumentException>().WithParameterName("dominio");
    }

    [Fact]
    public void EnderecoDaConversa_EmpresaComCodigo_CodigoMaisTokenArrobaDominio() // F15-51 (design D3)
    {
        var empresa = Empresa();
        var conversa = Conversa(empresa);

        var endereco = OpcoesEmailEntrada.DaConfiguracao("entrada.acordu.app.br").EnderecoDaConversa(empresa, conversa);

        endereco.Should().Be($"{empresa.CodigoEntrada}+{conversa.Token}@entrada.acordu.app.br");
    }

    [Fact]
    public void EnderecoDaConversa_SemDominio_Nulo()
    {
        var empresa = Empresa();

        OpcoesEmailEntrada.DaConfiguracao(null).EnderecoDaConversa(empresa, Conversa(empresa)).Should().BeNull();
    }

    [Fact]
    public void EnderecoDaConversa_ConversaDeOutraEmpresa_LancaExcecao()
    {
        var acao = () => OpcoesEmailEntrada.DaConfiguracao("entrada.acordu.app.br").EnderecoDaConversa(Empresa(), Conversa(Empresa()));

        acao.Should().Throw<ArgumentException>().WithParameterName("conversa");
    }

    [Theory]
    [InlineData("entrada.acordu.app.br", true, true)]
    [InlineData("entrada.acordu.app.br", false, false)]
    [InlineData(null, true, false)]
    public void AvisosPelaConversa_DominioERecebimento_SoComOsDois(string? dominio, bool ligado, bool esperado) // F15-51, F15-52
    {
        var empresa = Empresa();
        if (ligado)
            empresa.LigarRecebimentoEmail();

        OpcoesEmailEntrada.DaConfiguracao(dominio).AvisosPelaConversa(empresa).Should().Be(esperado);
    }

    [Fact]
    public void AvisosPelaConversa_Demonstracao_Falso()
    {
        var demonstracao = Tenant.CriarDemonstracao(Guid.NewGuid(), "Estúdio Aurora", Agora, Guid.NewGuid());

        OpcoesEmailEntrada.DaConfiguracao("entrada.acordu.app.br").AvisosPelaConversa(demonstracao).Should().BeFalse();
    }

    private static ConversaPorEmail Conversa(Tenant empresa) =>
        ConversaPorEmail.Criar(Guid.NewGuid(), empresa.Id, Guid.NewGuid(), Guid.NewGuid(), Agora);

    private static Tenant Empresa() => Tenant.Criar(Guid.NewGuid(), "Estúdio Traço", Agora, Guid.NewGuid(), TimeSpan.FromDays(30));
}
