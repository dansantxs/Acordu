using Acordu.Application.Common;

namespace Acordu.Application.Relatorios;

/// <summary>
/// Relatório de horas (contrato §11g, read side §6b): o período usado, o agrupamento, o total geral (a soma das linhas) e
/// uma linha por grupo, do maior total para o menor. Tempos sempre em minutos inteiros (ADR 0004).
/// </summary>
public sealed record RelatorioHorasDto(
    DateOnly De,
    DateOnly Ate,
    AgrupamentoHoras Agrupamento,
    TotaisHorasDto Total,
    IReadOnlyList<LinhaRelatorioHorasDto> Linhas);

/// <summary><see cref="TotalMinutos"/> = <see cref="FaturavelMinutos"/> + <see cref="NaoFaturavelMinutos"/>.</summary>
public sealed record TotaisHorasDto(int TotalMinutos, int FaturavelMinutos, int NaoFaturavelMinutos);

/// <summary>
/// Uma linha do agrupamento: <see cref="Pessoa"/> no agrupamento por pessoa; <see cref="Cliente"/> no por cliente, com
/// <c>null</c> = "Sem cliente" (tarefa avulsa). O campo que não é do agrupamento vem nulo; o rótulo é do front.
/// </summary>
public sealed record LinhaRelatorioHorasDto(
    Referencia? Pessoa,
    Referencia? Cliente,
    int TotalMinutos,
    int FaturavelMinutos,
    int NaoFaturavelMinutos);

/// <summary>Dimensão das linhas do relatório; uma por vez (pergunta 3 da spec do F16). <c>CONTRATO</c> chega no F16d.</summary>
public enum AgrupamentoHoras
{
    Pessoa = 1,
    Cliente = 2,
}

/// <summary>
/// Filtros do relatório pelo cliente do apontamento (contrato §11g, read side §6b; F16b). Os três se combinam (E). Com
/// qualquer um deles, os apontamentos sem cliente ficam fora. <see cref="Etiqueta"/> pela grafia exata, como a lista de
/// clientes; <see cref="ResponsavelId"/> é o responsável interno do cliente (RF-CLI-06), mesmo que tenha saído da equipe.
/// </summary>
public sealed record FiltroRelatorioHoras(Guid? ClienteId, string? Etiqueta, Guid? ResponsavelId)
{
    public static readonly FiltroRelatorioHoras Nenhum = new(null, null, null);
}

/// <summary>Soma de um grupo lida do banco, já na ordem do relatório. <see cref="Id"/> nulo: apontamentos sem cliente.</summary>
public sealed record SomaHorasGrupo(Guid? Id, string? Nome, int FaturavelMinutos, int NaoFaturavelMinutos);
