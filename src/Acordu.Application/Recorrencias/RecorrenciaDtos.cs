using Acordu.Application.Common;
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

/// <summary>
/// Item da listagem de recorrências. Na por etiqueta (F18f, design D5), <c>etiqueta</c>, <c>tipoContrato</c> e
/// <c>quantidadeClientes</c> (os clientes ativos no alvo hoje) no lugar do cliente, que vem nulo.
/// </summary>
public sealed record RecorrenciaResumoDto(
    Guid Id,
    TipoAlvoRecorrencia TipoAlvo,
    Guid? ClienteId,
    string? ClienteNome,
    string? Etiqueta,
    int? QuantidadeClientes,
    Guid? ContratoId,
    TipoContrato? TipoContrato,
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
/// por etiqueta (F18e), <c>etiqueta</c> e <c>tipoContrato</c> (nulo = sem contrato), com o cliente nulo, e
/// <c>quantidadeClientes</c>, os clientes ativos no alvo hoje (F18f; zero quando nenhum tem a etiqueta, F18-05).
/// </summary>
public sealed record RecorrenciaDto(
    Guid Id,
    TipoAlvoRecorrencia TipoAlvo,
    Guid? ClienteId,
    string? ClienteNome,
    string? Etiqueta,
    int? QuantidadeClientes,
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

/// <summary>
/// Clientes no alvo de uma recorrência, ou de uma etiqueta ainda não salva (prévia do alvo), hoje (F18f, design D5): os
/// ativos da empresa, pelo nome, e a quantidade.
/// </summary>
public sealed record ClientesNoAlvoDto(int Quantidade, IReadOnlyList<ClienteNoAlvoDto> Itens);

/// <summary>
/// Um cliente no alvo. <c>temContrato</c> diz se ele tem hoje contrato do tipo da recorrência (falso = "horas avulsas",
/// F18-21) e vem sempre; <c>contrato</c> só vem com <c>contrato.ver</c>, e é nulo sem ela mesmo com <c>temContrato</c>
/// verdadeiro (F18-75). <c>responsavel</c>: o que a tarefa teria hoje (pergunta 2 do F18).
/// </summary>
public sealed record ClienteNoAlvoDto(Referencia Cliente, bool TemContrato, ContratoNoAlvoDto? Contrato, Referencia? Responsavel);

/// <summary>O contrato que as horas do cliente consumiriam hoje.</summary>
public sealed record ContratoNoAlvoDto(Guid Id, TipoContrato Tipo, DateOnly Inicio, DateOnly? Fim);

/// <summary>Uma tarefa gerada pela recorrência, no histórico das ocorrências (F18-52).</summary>
public sealed record TarefaDaRecorrenciaDto(
    Guid TarefaId, DateOnly DataReferencia, string Titulo, StatusTarefa Status, Referencia Cliente);
