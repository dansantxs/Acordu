using Acordu.Application.EntradaEmail;
using Acordu.Application.Notificacoes.Canais;

namespace Acordu.Application.UnitTests.EntradaEmail;

/// <summary>
/// Spec do F15, F15-35, F15-36 e F15-46 (design D13; pergunta 7): da resposta a um aviso fica só o texto novo, sem a
/// citação do e-mail anterior; a assinatura fica.
/// </summary>
public sealed class CitacaoDaRespostaTests
{
    private const string Assinatura = "--\nAna Souza\nPadaria Bom Grão";

    [Theory] // F15-46: a marcadora, como o aviso a escreve, citada com ">", com hífens no lugar dos travessões ou com outros espaços
    [InlineData("— Escreva sua resposta acima desta linha —")]
    [InlineData("> — Escreva sua resposta acima desta linha —")]
    [InlineData(">> - Escreva sua resposta acima desta linha -")]
    [InlineData("  --  ESCREVA sua resposta   acima desta linha --")]
    [InlineData("– Escreva sua resposta acima desta linha –")]
    public void TextoNovo_ComAMarcadora_SoOQueEstaAcimaDela(string marcadora)
    {
        var texto = $"Resolvido, obrigado!\n{Assinatura}\n\n{marcadora}\n> Recebemos sua solicitação #7";

        CitacaoDaResposta.TextoNovo(texto).Should().Be($"Resolvido, obrigado!\n{Assinatura}");
    }

    [Fact] // F15-46: a atribuição que o programa põe logo acima da marcadora citada também sai
    public void TextoNovo_AtribuicaoAcimaDaMarcadora_SaiComACitacao()
    {
        var texto = "Resolvido!\n\nEm qua., 25 de nov. de 2026 às 10:00, Acordu <a+b@entrada.acordu.app.br> escreveu:\n\n"
            + "> — Escreva sua resposta acima desta linha —\n> Olá";

        CitacaoDaResposta.TextoNovo(texto).Should().Be("Resolvido!");
    }

    [Fact] // a constante da marcadora é a mesma que os avisos escrevem (F15c)
    public void EhMarcadora_LinhaDoAviso_Verdadeiro()
    {
        CitacaoDaResposta.EhMarcadora(CanalEmail.LinhaMarcadora).Should().BeTrue();
        CitacaoDaResposta.EhMarcadora("Escreva sua resposta abaixo desta linha").Should().BeFalse();
    }

    [Theory] // F15-35: sem a marcadora, as regras conhecidas (atribuição numa linha ou em duas, separador, cabeçalho De:/Enviado:)
    [InlineData("Em qua., 25 de nov. de 2026 às 10:00, Fulano <f@x.com.br> escreveu:\n> texto antigo")]
    [InlineData("Em 25/11/2026 10:00, Fulano escreveu:\n> texto antigo")]
    [InlineData("On Wed, Nov 25, 2026 at 10:00 AM Fulano <f@x.com>\nwrote:\n> old text")]
    [InlineData("On Wed, Nov 25, 2026 at 10:00 AM Fulano <f@x.com> wrote:\n\n> old text")]
    [InlineData("-----Mensagem original-----\nDe: Fulano\ntexto antigo")]
    [InlineData("----- Original Message -----\nFrom: Fulano\nold text")]
    [InlineData("De: Acordu <a@entrada.acordu.app.br>\nEnviado: quarta-feira, 25 de novembro de 2026 10:00\nPara: Ana\nAssunto: Re: Forno\n\ntexto antigo")]
    [InlineData("From: Acordu <a@entrada.acordu.app.br>\nSent: Wednesday, November 25, 2026 10:00 AM\nTo: Ana\n\nold text")]
    [InlineData("*De:* Acordu\n*Enviada em:* quarta-feira\n\ntexto antigo")]
    [InlineData("________________________________\nDe: Acordu\nEnviado: quarta-feira\n\ntexto antigo")]
    public void TextoNovo_CitacaoSemMarcadora_SoOTextoNovoComAAssinatura(string citacao)
    {
        var texto = $"Liguei de novo e nada.\n\n{Assinatura}\n\n{citacao}";

        CitacaoDaResposta.TextoNovo(texto).Should().Be($"Liguei de novo e nada.\n\n{Assinatura}");
    }

    [Fact] // D13: as linhas começadas por ">" que sobram no fim saem
    public void TextoNovo_LinhasCitadasNoFim_Saem()
    {
        CitacaoDaResposta.TextoNovo("Ok, combinado.\r\n\r\n> Podemos ir amanhã?\r\n>\r\n> Equipe").Should().Be("Ok, combinado.");
    }

    [Fact] // a assinatura fica (não há marca confiável dela, pergunta 7), e o texto sem citação fica inteiro
    public void TextoNovo_SemCitacao_TextoInteiro()
    {
        var texto = $"Liguei de novo e nada.\nDe manhã funcionou.\n\n{Assinatura}";

        CitacaoDaResposta.TextoNovo(texto).Should().Be(texto);
    }

    [Theory] // texto do contato que parece, mas não é, citação: sem data na atribuição, "De:" sem o "Enviado:" logo abaixo
    [InlineData("Em resposta ao que o técnico escreveu:\nnão funcionou.")]
    [InlineData("De: amanhã em diante, atendo à tarde.\nObrigada.")]
    public void TextoNovo_ParecidoComCitacao_Fica(string texto)
    {
        CitacaoDaResposta.TextoNovo(texto).Should().Be(texto);
    }

    [Theory] // F15-36: só a citação → nada de texto novo
    [InlineData("— Escreva sua resposta acima desta linha —\nRecebemos sua solicitação #7")]
    [InlineData("\n\n> — Escreva sua resposta acima desta linha —\n> Recebemos")]
    [InlineData("> Olá, Ana!\n> Recebemos sua solicitação")]
    public void TextoNovo_SoACitacao_Vazio(string texto)
    {
        CitacaoDaResposta.TextoNovo(texto).Should().BeEmpty();
    }

    [Fact]
    public void TextoNovo_Nulo_Nulo()
    {
        CitacaoDaResposta.TextoNovo(null).Should().BeNull();
    }
}
