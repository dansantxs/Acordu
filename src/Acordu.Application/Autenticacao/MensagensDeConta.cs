using Acordu.Application.Abstractions;
using Acordu.Application.Empresas;

namespace Acordu.Application.Autenticacao;

/// <summary>
/// Textos dos e-mails da conta (confirmação, redefinição e troca de senha, troca de e-mail, segundo fator). Remetente: o Acordu. Nunca o
/// nome do fornecedor fixo: o canal dele entra pelos marcadores de <see cref="OpcoesFornecedor"/> (ADR 0017).
/// </summary>
public static class MensagensDeConta
{
    public const string CategoriaSenhaTrocada = "senha-trocada";
    public const string CategoriaTrocaEmailConfirmacao = "troca-email-confirmacao";
    public const string CategoriaTrocaEmailPedido = "troca-email-pedido";
    public const string CategoriaTrocaEmailEmUso = "troca-email-em-uso";
    public const string CategoriaTrocaEmailConfirmada = "troca-email-confirmada";
    public const string CategoriaSegundoFatorLigado = "segundo-fator-ligado";
    public const string CategoriaSegundoFatorDesligado = "segundo-fator-desligado";
    public const string CategoriaCodigoRecuperacaoUsado = "codigo-recuperacao-usado";

    /// <summary>
    /// Link de confirmação ao endereço novo (F20-10): a troca só vale quando ele for aberto, dentro do prazo. A página do
    /// link pede um clique antes de confirmar (design D11: o leitor de links do provedor não confirma sozinho).
    /// </summary>
    public static MensagemEmail ConfirmacaoTrocaEmail(string emailNovo, string nome, Uri link, TimeSpan validade)
    {
        ArgumentNullException.ThrowIfNull(link);
        return new MensagemEmail(
            emailNovo,
            "Confirme o novo e-mail da sua conta do Acordu",
            $"""
            Olá, {nome}!

            Foi pedida a troca do e-mail da sua conta do Acordu para este endereço. Para confirmar, acesse o link abaixo
            (válido por {validade.TotalHours:0} horas):
            {link}

            Até a confirmação, nada muda: a conta continua entrando com o e-mail atual.

            Se não foi você que pediu, ignore este e-mail: sem a confirmação, a troca não acontece.
            """,
            CategoriaTrocaEmailConfirmacao);
    }

    /// <summary>
    /// Aviso ao e-mail atual, confirmado, de que foi pedida a troca (F20-11): o endereço novo, o "não fui eu" que cancela o
    /// pedido enquanto ele não for confirmado e o canal do fornecedor pelos marcadores (ADR 0017).
    /// </summary>
    public static MensagemEmail TrocaEmailPedida(
        string emailAtual, string nome, string emailNovo, Uri naoFuiEu, TimeSpan validade, OpcoesFornecedor fornecedor)
    {
        ArgumentNullException.ThrowIfNull(naoFuiEu);
        ArgumentNullException.ThrowIfNull(fornecedor);
        return new MensagemEmail(
            emailAtual,
            "Pedido de troca do e-mail da sua conta do Acordu",
            $"""
            Olá, {nome}!

            Foi pedida, em Minha conta, a troca do e-mail da sua conta do Acordu para {emailNovo}. A troca só vale quando
            esse endereço confirmar, em até {validade.TotalHours:0} horas; até lá, a conta continua entrando com este e-mail.

            Se foi você, não precisa fazer nada.

            Se não foi você, cancele o pedido pelo link abaixo (vale enquanto a troca não for confirmada):
            {naoFuiEu}

            Depois, troque a senha pelo "Esqueci a senha" e, para contar o que aconteceu, {fornecedor.FaleComOFornecedor}.
            """,
            CategoriaTrocaEmailPedido);
    }

    /// <summary>
    /// Aviso ao endereço que já é de outra conta (F20-20): alguém tentou usá-lo, ele já tem conta, nada mudou. Sem link: a
    /// troca para ele nunca é confirmada, e quem pediu recebe a mesma resposta do e-mail livre (não revela que ele tem conta).
    /// </summary>
    public static MensagemEmail TrocaEmailEmUso(string email, string nome)
    {
        return new MensagemEmail(
            email,
            "Tentativa de usar o seu e-mail no Acordu",
            $"""
            Olá, {nome}!

            Alguém pediu para usar este endereço como o e-mail de outra conta do Acordu. Ele já é o e-mail da sua conta,
            então nada mudou: nenhuma conta passou a usá-lo, e a sua continua como estava.

            Se foi você, tentando juntar duas contas, entre com este e-mail e a senha dele. Se não foi, pode ignorar este
            e-mail.
            """,
            CategoriaTrocaEmailEmUso);
    }

    /// <summary>
    /// Aviso ao e-mail antigo, que era confirmado, de que a troca foi confirmada (F20-13): o endereço novo, que as sessões
    /// abertas continuam e o canal do fornecedor, se não foi a pessoa.
    /// </summary>
    public static MensagemEmail TrocaEmailConfirmada(string emailAntigo, string nome, string emailNovo, OpcoesFornecedor fornecedor)
    {
        ArgumentNullException.ThrowIfNull(fornecedor);
        return new MensagemEmail(
            emailAntigo,
            "O e-mail da sua conta do Acordu foi trocado",
            $"""
            Olá, {nome}!

            O e-mail da sua conta do Acordu foi trocado para {emailNovo}: o novo endereço confirmou o pedido. A partir de
            agora, a conta entra só com ele; este endereço deixa de entrar. As sessões abertas continuam.

            Se foi você, não precisa fazer nada.

            Se não foi você, {fornecedor.FaleComOFornecedor}.
            """,
            CategoriaTrocaEmailConfirmada);
    }

    /// <summary>
    /// Aviso de senha trocada em Minha conta (F20-07): quando (no fuso da empresa da sessão, <paramref name="quando"/> já
    /// convertido), em que navegador e, se não foi a pessoa, o "esqueci a senha" e o canal do fornecedor. Obrigatório: não
    /// passa pelas preferências (RF-NOT-04).
    /// </summary>
    public static MensagemEmail SenhaTrocada(
        string email, string nome, DateTimeOffset quando, string navegador, Uri esqueciSenha, OpcoesFornecedor fornecedor)
    {
        ArgumentNullException.ThrowIfNull(esqueciSenha);
        ArgumentNullException.ThrowIfNull(fornecedor);
        var dia = quando.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);
        var hora = quando.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        return new MensagemEmail(
            email,
            "A senha da sua conta do Acordu foi trocada",
            $"""
            Olá, {nome}!

            A senha da sua conta do Acordu foi trocada em {dia}, às {hora}.
            Navegador: {navegador}.

            As outras sessões abertas da conta foram encerradas; a desse navegador continua.

            Se foi você, não precisa fazer nada.

            Se não foi você, crie uma senha nova agora pelo "Esqueci a senha":
            {esqueciSenha}

            Depois, para contar o que aconteceu, {fornecedor.FaleComOFornecedor}.
            """,
            CategoriaSenhaTrocada);
    }

    /// <summary>
    /// Aviso de segundo fator ligado (F20-45): a próxima entrada pede o código, os códigos de recuperação foram mostrados uma
    /// vez e, se não foi a pessoa, o canal do fornecedor pelos marcadores (ADR 0017).
    /// </summary>
    public static MensagemEmail SegundoFatorLigado(string email, string nome, OpcoesFornecedor fornecedor)
    {
        ArgumentNullException.ThrowIfNull(fornecedor);
        return new MensagemEmail(
            email,
            "O segundo fator da sua conta do Acordu foi ligado",
            $"""
            Olá, {nome}!

            O segundo fator da sua conta do Acordu foi ligado em Minha conta: além da senha, a conta passa a pedir o código
            do aplicativo autenticador ou um dos códigos de recuperação. Guarde os códigos de recuperação num lugar seguro;
            eles não são mostrados de novo.

            Se foi você, não precisa fazer nada.

            Se não foi você, troque a senha pelo "Esqueci a senha" e {fornecedor.FaleComOFornecedor}.
            """,
            CategoriaSegundoFatorLigado);
    }

    /// <summary>
    /// Aviso de segundo fator desligado, pela própria pessoa (F20-54) ou pela área de operação (F20-65): a conta volta a entrar só com a senha e os códigos de recuperação deixaram
    /// de valer; se não foi a pessoa, o canal do fornecedor.
    /// </summary>
    public static MensagemEmail SegundoFatorDesligado(string email, string nome, OpcoesFornecedor fornecedor)
    {
        ArgumentNullException.ThrowIfNull(fornecedor);
        return new MensagemEmail(
            email,
            "O segundo fator da sua conta do Acordu foi desligado",
            $"""
            Olá, {nome}!

            O segundo fator da sua conta do Acordu foi desligado: a conta volta a entrar só com a senha, e os códigos de
            recuperação deixaram de valer.

            Se foi você, não precisa fazer nada.

            Se não foi você, troque a senha pelo "Esqueci a senha", ligue o segundo fator de novo em Minha conta e
            {fornecedor.FaleComOFornecedor}.
            """,
            CategoriaSegundoFatorDesligado);
    }

    /// <summary>
    /// Aviso de código de recuperação usado (design §1.2, "E-mails da conta"; F20-52 no login): quantos ainda valem e, se não
    /// foi a pessoa, o canal do fornecedor. Nunca o código.
    /// </summary>
    public static MensagemEmail CodigoRecuperacaoUsado(string email, string nome, int restantes, OpcoesFornecedor fornecedor)
    {
        ArgumentNullException.ThrowIfNull(fornecedor);
        var quantos = restantes switch
        {
            0 => "Era o último: a conta não tem mais códigos de recuperação. Gere códigos novos em Minha conta.",
            1 => "Resta um código de recuperação. Gere códigos novos em Minha conta.",
            _ => $"Restam {restantes} códigos de recuperação.",
        };
        return new MensagemEmail(
            email,
            "Um código de recuperação da sua conta do Acordu foi usado",
            $"""
            Olá, {nome}!

            Um código de recuperação da sua conta do Acordu foi usado no lugar do código do aplicativo autenticador. Ele não
            vale mais. {quantos}

            Se foi você, não precisa fazer nada.

            Se não foi você, troque a senha pelo "Esqueci a senha", gere códigos novos em Minha conta e
            {fornecedor.FaleComOFornecedor}.
            """,
            CategoriaCodigoRecuperacaoUsado);
    }

    public static MensagemEmail Confirmacao(string email, string nome, Uri link, TimeSpan validade)
    {
        ArgumentNullException.ThrowIfNull(link);
        return new MensagemEmail(
            email,
            "Confirme seu e-mail no Acordu",
            $"""
            Olá, {nome}!

            Para confirmar este e-mail na sua conta do Acordu, acesse o link abaixo (válido por {validade.TotalHours:0} horas):
            {link}

            Se não foi você que criou a conta, pode ignorar este e-mail.
            """,
            "confirmacao-email");
    }

    public static MensagemEmail Redefinicao(string email, string nome, Uri link, TimeSpan validade)
    {
        ArgumentNullException.ThrowIfNull(link);
        return new MensagemEmail(
            email,
            "Redefinição de senha do Acordu",
            $"""
            Olá, {nome}!

            Recebemos um pedido para redefinir a senha da sua conta do Acordu. Para criar uma senha nova, acesse o link
            abaixo (válido por {validade.TotalMinutes:0} minutos):
            {link}

            Ao redefinir, todas as sessões abertas são encerradas. Se não foi você que pediu, ignore este e-mail: a senha
            atual continua valendo.
            """,
            "redefinicao-senha");
    }
}
