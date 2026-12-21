using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.Contratos;

/// <summary>
/// Evolução do consumo de um contrato (contrato §5, <c>GET /contratos/{id}/evolucao</c>; read side §3.6; design do F19,
/// D6): o mês pedido (<see cref="Ate"/>) e, do mais antigo ao mais novo, cada mês de <c>[ate − 11, ate]</c> que cai na
/// vigência, cada um igual ao <c>GET /contratos/{id}/consumo</c> daquele mês. Sem mês na vigência, lista vazia.
/// </summary>
public sealed record EvolucaoConsumoDto(
    Guid ContratoId,
    TipoContrato Tipo,
    MesReferencia Ate,
    IReadOnlyList<ConsumoContratoDto> Meses);
