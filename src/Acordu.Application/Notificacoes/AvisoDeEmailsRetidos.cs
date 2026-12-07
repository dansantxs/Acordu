using System.Globalization;
using Acordu.Application.Abstractions;
using Acordu.Application.Abstractions.Eventos;
using Acordu.Domain.Acesso;
using Acordu.Domain.Events;

namespace Acordu.Application.Notificacoes;

/// <summary>
/// O aviso no sino dos e-mails retidos pelos limites de entrada (F15-90 a F15-92; design do F15, D12), depois do commit
/// do primeiro retido da hora na empresa (<see cref="EmailsRetidosPeloLimite"/>): a quem tem <c>solicitacao.criar</c>
/// (quem trata o que chega por e-mail), só no sino, sem e-mail, e sem nada do e-mail retido (nem remetente, nem assunto,
/// nem qual limite reteve). A chave tem a hora cheia (UTC): o sino não duplica na corrida de dois "primeiros" da mesma
/// hora (a notificação é única por pessoa e chave), e a empresa é avisada no máximo uma vez por hora. Categoria
/// <see cref="CategoriaAviso.NovaSolicitacao"/>: é sobre o que chega à empresa, e o sino não tem preferência a respeitar.
/// </summary>
public sealed class AvisoDeEmailsRetidos : IManipuladorPosCommit<EmailsRetidosPeloLimite>
{
    /// <summary>O texto do sino (sem o nome do fornecedor, ADR 0017).</summary>
    public const string Titulo =
        "E-mails recebidos foram retidos pelo limite de recebimento: não abriram solicitação nem foram à triagem";

    private readonly IPessoasDaEquipe _pessoas;
    private readonly INotificacoes _notificacoes;

    public AvisoDeEmailsRetidos(IPessoasDaEquipe pessoas, INotificacoes notificacoes)
    {
        ArgumentNullException.ThrowIfNull(pessoas);
        ArgumentNullException.ThrowIfNull(notificacoes);
        _pessoas = pessoas;
        _notificacoes = notificacoes;
    }

    /// <summary>A chave do sino na hora cheia (UTC) do retido.</summary>
    public static string Chave(DateTimeOffset em) =>
        "emails-retidos:" + em.ToUniversalTime().ToString("yyyyMMddHH", CultureInfo.InvariantCulture);

    public async Task TratarAsync(EmailsRetidosPeloLimite evento, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(evento);
        var chave = Chave(evento.Em);
        foreach (var pessoa in await _pessoas.ComPermissaoAsync(Permissoes.SolicitacaoCriar, cancellationToken))
            await _notificacoes.RegistrarAsync(pessoa.UsuarioId, CategoriaAviso.NovaSolicitacao, chave, Titulo, null, cancellationToken);
    }
}
