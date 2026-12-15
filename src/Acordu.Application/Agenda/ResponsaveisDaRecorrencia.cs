using Acordu.Application.Common;
using Acordu.Application.Recorrencias;

namespace Acordu.Application.Agenda;

/// <summary>
/// Quem seria responsável pelas tarefas de uma ocorrência por etiqueta, com o alvo de hoje (F18, D6, pergunta 2): para
/// cada cliente do alvo, a regra da <see cref="ResponsavelDaOcorrencia"/> com a equipe que a agenda já lê. Usada pela
/// agenda (faixas e filtro por responsável) e pelo calendário assinado.
/// </summary>
internal static class ResponsaveisDaRecorrencia
{
    /// <summary>As pessoas da equipe que teriam ao menos uma tarefa, na ordem da equipe (por nome); vazia se ninguém.</summary>
    public static IReadOnlyList<Referencia> PorEtiqueta(RecorrenciaAgenda recorrencia, IReadOnlyList<Referencia> equipe)
    {
        ArgumentNullException.ThrowIfNull(recorrencia);
        ArgumentNullException.ThrowIfNull(equipe);
        var daEquipe = equipe.Select(p => p.Id).ToHashSet();
        var escolhidos = (recorrencia.Alvo ?? [])
            .Select(c => ResponsavelDaOcorrencia.Escolher(c.ResponsavelId, recorrencia.Responsavel?.Id, daEquipe.Contains))
            .OfType<Guid>()
            .ToHashSet();
        return [.. equipe.Where(p => escolhidos.Contains(p.Id))];
    }
}
