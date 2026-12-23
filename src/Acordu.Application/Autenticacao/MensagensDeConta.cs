using Acordu.Application.Abstractions;
using Acordu.Application.Empresas;

namespace Acordu.Application.Autenticacao;

/// <summary>
/// Textos dos e-mails da conta (confirmação, redefinição e troca de senha). Remetente: o Acordu. Nunca o nome do fornecedor
/// fixo: o canal dele entra pelos marcadores de <see cref="OpcoesFornecedor"/> (ADR 0017).
/// </summary>
public static class MensagensDeConta
{
    public const string CategoriaSenhaTrocada = "senha-trocada";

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
