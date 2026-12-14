using Acordu.Application.Contratos;
using Acordu.Domain.Enums;

namespace Acordu.Application.Recorrencias;

/// <summary>
/// Contrato que as horas de uma tarefa gerada por recorrência por etiqueta consomem (F18, pergunta 1; design D4): entre os
/// contratos do tipo da recorrência do cliente da tarefa vigentes na data (<see cref="IConsultasContrato.DoTipoNaDataAsync"/>),
/// nenhum → avulso (nulo); mais de um (um ENCERRADO e um ATIVO cujas vigências se cruzam, que o RF-CTR-02 não impede) → o
/// ATIVO, depois o de início mais recente. SUSPENSO nunca é escolhido. Função pura, usada pelo apontamento e, depois, pelos
/// clientes no alvo com a data de hoje.
/// </summary>
public static class ContratoDaOcorrencia
{
    public static Guid? Escolher(IEnumerable<ContratoDoTipo> candidatos)
    {
        ArgumentNullException.ThrowIfNull(candidatos);
        return candidatos
            .Where(c => c.Status != StatusContrato.Suspenso)
            .OrderBy(c => c.Status == StatusContrato.Ativo ? 0 : 1)
            .ThenByDescending(c => c.Inicio)
            .ThenBy(c => c.Id)
            .Select(c => (Guid?)c.Id)
            .FirstOrDefault();
    }
}
