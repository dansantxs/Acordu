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
