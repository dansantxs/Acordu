using Acordu.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace Acordu.Infrastructure.Seguranca;

/// <summary>
/// E-mail da conta que sai de uma ação da área de operação (F20h; design do F20, §1.2, "E-mails da conta"): na requisição,
/// depois do commit, fora da outbox, do envio a terceiros e da guarda de só leitura, sem o token da requisição. Conta em
/// <c>.invalid</c> não recebe; a falha fica no log e não muda a resposta da ação já feita.
/// </summary>
internal static partial class AvisoDaConta
{
    public static async Task EnviarAsync(
        IEnviadorEmail email, ILogger logger, Usuario usuario, Func<string, string, MensagemEmail> mensagem)
    {
        if (string.IsNullOrWhiteSpace(usuario.Email) || Domain.Common.Email.NuncaEntregue(usuario.Email))
            return;
        var texto = mensagem(usuario.Email, usuario.Nome);
        try
        {
            await email.EnviarAsync(texto, CancellationToken.None);
        }
#pragma warning disable CA1031 // Falha no aviso depois do commit não pode virar erro da ação já feita.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FalhaNoEmail(logger, texto.Categoria, ex);
        }
    }

    [LoggerMessage(EventId = 306, Level = LogLevel.Warning, Message = "Falha ao enviar o e-mail '{Categoria}' da conta.")]
    private static partial void FalhaNoEmail(ILogger logger, string categoria, Exception excecao);
}
