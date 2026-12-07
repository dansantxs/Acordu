using Acordu.Domain.Common;

namespace Acordu.Domain.Events;

/// <summary>
/// A resposta por e-mail a uma solicitação trouxe anexos fora da política (F15-34; design do F15, §1.2, "Recusados"):
/// emitido pelo registro de entrada da resposta (<c>EmailRecebido.RegistrarResposta</c>), que guarda a lista. Reação
/// (pós-commit): o aviso <c>aviso-anexos-recusados</c> a quem respondeu (<see cref="ContatoId"/>, o contato da solicitação
/// ou o colega do mesmo cliente, F15-38), com os arquivos que não entraram, lidos do registro.
/// </summary>
public sealed record AnexosDoEmailRecusados(
    Guid EmailRecebidoId,
    Guid TenantId,
    Guid SolicitacaoId,
    Guid ContatoId,
    DateTimeOffset Em) : IEventoDominio;

/// <summary>
/// O primeiro e-mail retido pelos limites de entrada na hora, na empresa (F15-90 a F15-92; design do F15, D12): emitido
/// pelo registro de entrada do retido (<c>EmailRecebido.Reter</c>). Reação (pós-commit): o aviso no sino a quem tem
/// <c>solicitacao.criar</c>, uma vez por hora na empresa. Sem nada do e-mail: nem remetente, nem assunto, nem o limite.
/// </summary>
public sealed record EmailsRetidosPeloLimite(
    Guid EmailRecebidoId,
    Guid TenantId,
    DateTimeOffset Em) : IEventoDominio;
