namespace Acordu.Application.Entregas;

/// <summary>Leitura da entrega formal para a equipe (F17, design §1.2 "DTOs da equipe"), sob os filtros do contexto.</summary>
public interface IConsultasEntrega
{
    /// <summary>O detalhe da entrega do anexo, com as leituras, ou nulo se o anexo não é entrega ou não é visível.</summary>
    Task<EntregaDto?> DetalharAsync(Guid anexoId, CancellationToken cancellationToken = default);
}
