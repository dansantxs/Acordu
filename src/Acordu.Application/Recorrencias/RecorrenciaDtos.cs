using Acordu.Domain.Enums;

namespace Acordu.Application.Recorrencias;

/// <summary>Molde das tarefas geradas (RF-REC-01).</summary>
public sealed record ModeloTarefaDto(
    string Titulo,
    string? Descricao,
    Guid? ResponsavelId,
    int? EstimativaMinutos,
    bool VisivelCliente,
    IReadOnlyList<string>? Checklist);

/// <summary>Quando a tarefa acontece (RF-REC-02). <c>Inicio</c> ausente: hoje (criação) ou o atual (edição).</summary>
public sealed record RegraRecorrenciaDto(
    Periodicidade Periodicidade,
    int DiaReferencia,
    int AntecedenciaDias,
    DateOnly? Inicio,
    DateOnly? Fim);

/// <summary>Prévia de uma regra ainda não salva (F4c, 21/10): as próximas datas para conferir antes de gravar.</summary>
public sealed record PreviaRegraRequest(RegraRecorrenciaDto? Regra, int? Quantidade);

/// <summary>Item da listagem de recorrências.</summary>
public sealed record RecorrenciaResumoDto(
    Guid Id,
    Guid ClienteId,
    string ClienteNome,
    Guid? ContratoId,
    string Titulo,
    Guid? ResponsavelId,
    Periodicidade Periodicidade,
    DateOnly? ProximaData,
    StatusRecorrencia Status);

/// <summary>Alvo da recorrência (F18, design D5): um cliente ou os clientes ativos com uma etiqueta.</summary>
public enum TipoAlvoRecorrencia
{
    Cliente,
    Etiqueta,
}

/// <summary>
/// Detalhe da recorrência (contrato §10). Na por cliente, <c>clienteId</c>, <c>clienteNome</c> e <c>contratoId</c>; na
/// por etiqueta (F18e), <c>etiqueta</c> e <c>tipoContrato</c> (nulo = sem contrato), com o cliente nulo.
/// </summary>
public sealed record RecorrenciaDto(
    Guid Id,
    TipoAlvoRecorrencia TipoAlvo,
    Guid? ClienteId,
    string? ClienteNome,
    string? Etiqueta,
    Guid? ContratoId,
    TipoContrato? TipoContrato,
    ModeloTarefaDto Modelo,
    RegraRecorrenciaDto Regra,
    DateOnly? ProximaData,
    StatusRecorrencia Status,
    string Versao);

/// <summary>
/// Corpo do <c>POST /recorrencias</c>: o alvo é <c>clienteId</c> (com o <c>contratoId</c> opcional) ou <c>etiqueta</c>
/// (com o <c>tipoContrato</c> opcional, nulo = sem contrato), um dos dois (F18e, design D5). <c>tipoContrato</c> é lido
/// como texto para o valor desconhecido dar <c>400</c> no campo, e não o <c>400</c> sem <c>errors</c> do binding.
/// </summary>
public sealed record NovaRecorrenciaRequest(
    ModeloTarefaDto Modelo,
    RegraRecorrenciaDto Regra,
    Guid? ClienteId = null,
    Guid? ContratoId = null,
    string? Etiqueta = null,
    string? TipoContrato = null);

/// <summary>
/// Corpo do <c>PATCH /recorrencias/{id}</c>: modelo e regra completos e, conforme o alvo (que não muda), o contrato (por
/// cliente) ou a etiqueta e o tipo de contrato (por etiqueta). <c>clienteId</c> só existe para ser recusado na por
/// etiqueta (trocar o tipo do alvo, F18-10); na por cliente é ignorado, como antes (o cliente não muda).
/// </summary>
public sealed record EdicaoRecorrenciaRequest(
    ModeloTarefaDto Modelo,
    RegraRecorrenciaDto Regra,
    Guid? ContratoId = null,
    string? Etiqueta = null,
    string? TipoContrato = null,
    Guid? ClienteId = null);
