using Acordu.Domain.Common;

namespace Acordu.Domain.Events;

/// <summary>
/// A primeira leitura de uma entrega formal (RF-POR-10; F17, design D7; F17-34): emitido pela <c>LeituraEntrega</c> que a
/// entrega passou de não lida para lida, conferido com a trava da entrega (F17-36). Reação (pós-commit): o aviso
/// <c>ENTREGAS</c> a quem marcou e ao responsável (<c>AvisosDeEntrega</c>). <see cref="Em"/> é o momento da leitura.
/// </summary>
public sealed record EntregaLida(
    Guid TenantId,
    Guid EntregaId,
    Guid SolicitacaoId,
    Guid ContatoId,
    DateTimeOffset Em) : IEventoDominio;
