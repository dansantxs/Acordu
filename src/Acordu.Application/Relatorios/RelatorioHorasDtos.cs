using Acordu.Application.Common;
using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.Relatorios;

/// <summary>
/// Relatório de horas (contrato §11g, read side §6b): o período usado, o agrupamento, o total geral (a soma das linhas) e
/// uma linha por grupo, do maior total para o menor. Tempos sempre em minutos inteiros (ADR 0004).
/// <see cref="ComparacaoVisivel"/>: a resposta traz a comparação com o contratado (agrupamento por contrato e
/// <c>contrato.ver</c>); falso diz à tela que "sem comparação" é falta de permissão, não contrato sem franquia.
/// </summary>
public sealed record RelatorioHorasDto(
    DateOnly De,
    DateOnly Ate,
    AgrupamentoHoras Agrupamento,
    TotaisHorasDto Total,
    bool ComparacaoVisivel,
    IReadOnlyList<LinhaRelatorioHorasDto> Linhas);

/// <summary><see cref="TotalMinutos"/> = <see cref="FaturavelMinutos"/> + <see cref="NaoFaturavelMinutos"/>.</summary>
public sealed record TotaisHorasDto(int TotalMinutos, int FaturavelMinutos, int NaoFaturavelMinutos);

/// <summary>
/// Uma linha do agrupamento: <see cref="Pessoa"/> no agrupamento por pessoa; <see cref="Cliente"/> no por cliente, com
/// <c>null</c> = "Sem cliente" (tarefa avulsa); no por contrato, <see cref="Contrato"/> e o cliente dele, com
/// <c>Contrato</c> nulo = "Sem contrato" daquele cliente (ou "Sem cliente"). O campo que não é do agrupamento vem nulo; o
/// rótulo é do front. <see cref="Passou"/> e <see cref="Comparacoes"/> só no agrupamento por contrato, com
/// <c>contrato.ver</c>, em contrato com franquia (MENSAL_FIXO) ou saldo (BANCO_HORAS); senão nulos.
/// </summary>
public sealed record LinhaRelatorioHorasDto(
    Referencia? Pessoa,
    Referencia? Cliente,
    ContratoDaLinhaDto? Contrato,
    int TotalMinutos,
    int FaturavelMinutos,
    int NaoFaturavelMinutos,
    bool? Passou,
    IReadOnlyList<ComparacaoContratoDto>? Comparacoes);

/// <summary>Contrato congelado nos apontamentos da linha (ADR 0004), qualquer que seja o status dele hoje.</summary>
public sealed record ContratoDaLinhaDto(Guid Id, TipoContrato Tipo, DateOnly Inicio);

/// <summary>
/// Consumido × contratado de um contrato (read side §3 e §6b; design do F16, D3 e D4), com os números do
/// <c>CalculoConsumo</c>. <see cref="ReferenciaComparacao.Mes"/>: MENSAL_FIXO, o mês civil <see cref="Mes"/>
/// (<c>yyyy-MM</c>) inteiro; <see cref="ReferenciaComparacao.Acumulado"/>: BANCO_HORAS, o saldo acumulado até
/// <see cref="Ate"/> (o menor entre o fim do período e hoje). <see cref="Passou"/> = saldo negativo.
/// </summary>
public sealed record ComparacaoContratoDto(
    ReferenciaComparacao Referencia,
    string? Mes,
    DateOnly? Ate,
    int ContratadoMinutos,
    int ConsumidoMinutos,
    int SaldoMinutos,
    int? Percentual,
    bool Passou);

/// <summary>Sobre o que a comparação é: o mês civil (MENSAL_FIXO) ou o acumulado até o corte (BANCO_HORAS).</summary>
public enum ReferenciaComparacao
{
    Mes = 1,
    Acumulado = 2,
}

/// <summary>Dimensão das linhas do relatório; uma por vez (pergunta 3 da spec do F16).</summary>
public enum AgrupamentoHoras
{
    Pessoa = 1,
    Cliente = 2,
    Contrato = 3,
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

/// <summary>
/// Soma de um grupo lida do banco, já na ordem do relatório. <see cref="Id"/> nulo: apontamentos sem cliente. No
/// agrupamento por contrato, <see cref="Id"/> e <see cref="Nome"/> são do cliente e <see cref="Contrato"/> o contrato
/// (nulo = "Sem contrato").
/// </summary>
public sealed record SomaHorasGrupo(
    Guid? Id, string? Nome, int FaturavelMinutos, int NaoFaturavelMinutos, ContratoDaSoma? Contrato = null);

/// <summary>O contrato de uma linha, com o que a comparação precisa: tipo, vigência e franquia de hoje.</summary>
public sealed record ContratoDaSoma(Guid Id, TipoContrato Tipo, DateOnly Inicio, DateOnly? Fim, int? FranquiaMinutos);

/// <summary>
/// Somas para a comparação (design do F16, D2): por contrato MENSAL_FIXO e mês, e acumuladas até o corte por contrato
/// BANCO_HORAS. Só faturáveis (RF-CTR-05); os ajustes com a data no mês ou até o corte.
/// </summary>
public sealed record SomasComparacao(IReadOnlyList<SomaConsumoMes> Meses, IReadOnlyList<SomaConsumoAcumulado> Acumulados)
{
    public static readonly SomasComparacao Nenhuma = new([], []);
}

/// <summary>Faturáveis e ajustes de um contrato num mês civil.</summary>
public sealed record SomaConsumoMes(Guid ContratoId, MesReferencia Mes, int ConsumidoMinutos, int AjustesMinutos);

/// <summary>Faturáveis e ajustes de um contrato com data até o corte, desde o início.</summary>
public sealed record SomaConsumoAcumulado(Guid ContratoId, int ConsumidoMinutos, int AjustesMinutos);
