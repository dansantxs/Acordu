using Acordu.Application.AcessosPortal;
using Microsoft.Extensions.Logging;

namespace Acordu.Infrastructure.Email;

/// <summary>Log do acerto dos links que falhou depois do envio de um aviso (F23b): só o Id da solicitação e o erro.</summary>
public sealed partial class FalhasNosLinks : IFalhasNosLinks
{
    private readonly ILogger<FalhasNosLinks> _logger;

    public FalhasNosLinks(ILogger<FalhasNosLinks> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
    }

    public void Registrar(Guid solicitacaoId, Exception erro) => Falhou(_logger, erro, solicitacaoId);

    [LoggerMessage(EventId = 111, Level = LogLevel.Warning,
        Message = "Os links da solicitação {SolicitacaoId} não foram acertados depois do envio do aviso; o aviso não se repete por isso.")]
    private static partial void Falhou(ILogger logger, Exception erro, Guid solicitacaoId);
}
