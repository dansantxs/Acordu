using Acordu.Application.Clientes;
using Microsoft.Extensions.Logging;

namespace Acordu.Infrastructure.Persistence.Clientes;

/// <summary>
/// A linha de log de cada anonimização (F22-67; segurança §8). O texto e o <c>EventId</c> são contrato: quem opera acha as
/// linhas por eles e as refaz depois de restaurar um backup, então não mudam sem que o refazer continue lendo as antigas.
/// </summary>
internal sealed partial class RegistroDeAnonimizacao : IRegistroDeAnonimizacao
{
    private readonly ILogger<RegistroDeAnonimizacao> _logger;

    public RegistroDeAnonimizacao(ILogger<RegistroDeAnonimizacao> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
    }

    public void Registrar(AnonimizacaoFeita anonimizacao)
    {
        ArgumentNullException.ThrowIfNull(anonimizacao);
        ContatoAnonimizado(
            _logger, anonimizacao.TenantId, anonimizacao.ClienteId, anonimizacao.ContatoId, anonimizacao.AutorId,
            anonimizacao.Numero, anonimizacao.Em);
    }

    [LoggerMessage(EventId = 700, Level = LogLevel.Information,
        Message = "Contato anonimizado: empresa={TenantId} cliente={ClienteId} contato={ContatoId} autor={AutorId} numero={Numero} em={Em:O}")]
    private static partial void ContatoAnonimizado(
        ILogger logger, Guid tenantId, Guid clienteId, Guid contatoId, Guid autorId, int numero, DateTimeOffset em);
}
