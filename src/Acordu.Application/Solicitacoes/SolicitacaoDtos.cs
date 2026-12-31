using Acordu.Application.Anexos;
using Acordu.Application.Common;
using Acordu.Application.Entregas;
using Acordu.Application.Tarefas;
using Acordu.Domain.Enums;

namespace Acordu.Application.Solicitacoes;

/// <summary>Item da fila de solicitações, com a origem (a equipe vê na lista o que veio por e-mail, F15-29).</summary>
public sealed record SolicitacaoResumoDto(
    Guid Id,
    int Numero,
    string Titulo,
    Referencia Cliente,
    Prioridade Prioridade,
    StatusSolicitacao Status,
    StatusExterno StatusExterno,
    OrigemSolicitacao Origem,
    Referencia? Responsavel,
    DateTimeOffset AbertaEm,
    DateTimeOffset? PrazoResolucao,
    SituacaoSla SituacaoSla);

/// <summary>Detalhe da solicitação (contrato §7), com o SLA calculado no instante da consulta.</summary>
public sealed record SolicitacaoDto(
    Guid Id,
    int Numero,
    string Versao,
    string Titulo,
    string? Descricao,
    Referencia Cliente,
    Referencia? Contato,
    Guid? ContratoId,
    Guid? CategoriaId,
    Prioridade Prioridade,
    StatusSolicitacao Status,
    StatusExterno StatusExterno,
    OrigemSolicitacao Origem,
    Referencia? Responsavel,
    DateTimeOffset AbertaEm,
    SlaDto? Sla,
    SituacaoSla SituacaoSla,
    int TempoApontadoMinutos,
    IReadOnlyList<TarefaDaSolicitacaoDto> Tarefas,
    SolucaoDto? Solucao,
    DateTimeOffset? ResolvidaEm,
    DateTimeOffset? FechadaEm,
    DateTimeOffset? CanceladaEm,
    string? MotivoCancelamento);


/// <summary>Prazos e situação do SLA; nulo quando a solicitação não tem contrato.</summary>
public sealed record SlaDto(
    DateTimeOffset PrazoPrimeiraResposta,
    DateTimeOffset? PrimeiraRespostaEm,
    DateTimeOffset PrazoResolucao,
    bool Pausado,
    SituacaoSla Situacao,
    int PercentualConsumido);

/// <summary><see cref="ProjetoId"/>: para levar ao projeto só as que ainda não têm (F11-22).</summary>
public sealed record TarefaDaSolicitacaoDto(Guid Id, string Titulo, StatusTarefa Status, Guid? ProjetoId);

public sealed record SolucaoDto(string? Problema, string? Causa, string Texto);

/// <summary>
/// Item da linha do tempo (internas e externas), com o canal por onde entrou (RF-SOL-14, F15-60). <see cref="AutorSistema"/>:
/// a nota do sistema (design do F15, D15), escrita pelo próprio Acordu, com o nome fixo do autor (ex.: "Acordu (e-mail
/// recebido)") no lugar do de uma pessoa.
/// </summary>
public sealed record InteracaoDto(
    Guid Id,
    Referencia Autor,
    bool AutorEhCliente,
    bool AutorSistema,
    string? Texto,
    Visibilidade Visibilidade,
    CanalMensagem Canal,
    DateTimeOffset RegistradaEm,
    IReadOnlyList<AnexoConversaDto> Anexos);

/// <summary>
/// Anexo na conversa da solicitação para a equipe: o <see cref="AnexoDto"/> mais a situação de entrega formal (F17c;
/// design §1.2 "DTOs da equipe"). <see cref="Entrega"/> nulo: anexo comum (nunca foi entrega ou foi desmarcado). Só aqui:
/// comentários de tarefa e triagem continuam com o <see cref="AnexoDto"/>, e o portal tem DTO próprio (ADR 0002).
/// </summary>
public sealed record AnexoConversaDto(Guid Id, string NomeArquivo, string TipoConteudo, long TamanhoBytes, EntregaNaConversaDto? Entrega);

/// <summary>Corpo do <c>POST /solicitacoes</c> (origem INTERNA).</summary>
public sealed record NovaSolicitacaoRequest(
    Guid ClienteId,
    Guid? ContatoId,
    Guid? ContratoId,
    string Titulo,
    string? Descricao,
    Prioridade Prioridade,
    Guid? CategoriaId,
    Guid? ResponsavelId);

/// <summary>
/// Corpo do <c>PATCH /solicitacoes/{id}</c>: o formulário inteiro. Trocar o contrato (com recálculo de SLA) fica
/// para um marco posterior (modelo §4.3).
/// </summary>
public sealed record EdicaoSolicitacaoRequest(
    string Titulo, string? Descricao, Prioridade Prioridade, Guid? CategoriaId, Guid? ResponsavelId);

/// <summary>Resolver; <see cref="Tarefas"/>: só <c>MANTER</c> (padrão) ou <c>CONCLUIR</c>.</summary>
public sealed record ResolucaoRequest(SolucaoDto? Solucao, TarefasAbertasRequest? Tarefas = null);

/// <summary>Cancelar; <see cref="Tarefas"/>: só <c>MANTER</c> (padrão) ou <c>CANCELAR</c>.</summary>
public sealed record CancelamentoRequest(string Motivo, TarefasAbertasRequest? Tarefas = null);

public sealed record MotivoRequest(string Motivo);

/// <summary>
/// Corpo do <c>POST /solicitacoes/{id}/interacoes</c>. Só texto por enquanto (JSON); com anexos, vira multipart no
/// marco de anexos. Visibilidade padrão: INTERNA.
/// </summary>
/// <summary>
/// Corpo do <c>POST /solicitacoes/{id}/interacoes</c>. <see cref="AguardarCliente"/> (F11a): resposta ao cliente que já
/// põe a solicitação em AGUARDANDO_CLIENTE; exige também <c>solicitacao.editar</c>.
/// </summary>
public sealed record InteracaoRequest(string? Texto, Visibilidade? Visibilidade, bool? AguardarCliente = null);

/// <summary>Corpo do <c>PUT /solicitacoes/{id}/contrato</c>; nulo remove o contrato (e o SLA).</summary>
public sealed record TrocaContratoRequest(Guid? ContratoId);

/// <summary>Novo contato da solicitação (RF-SOL-16), ativo e do mesmo cliente. Obrigatório: não dá para deixar sem contato.</summary>
public sealed record TrocaContatoRequest(Guid? ContatoId);

/// <summary>
/// Filtros do <c>GET /solicitacoes</c> (contrato §7). <see cref="EntregaNaoLida"/> (F17-40; design do F17, D8): só as
/// solicitações com ao menos uma entrega formal sem nenhuma leitura; <c>false</c> não filtra.
/// </summary>
public sealed record FiltroSolicitacoes(
    IReadOnlyList<StatusSolicitacao>? Status = null,
    Guid? ClienteId = null,
    Guid? ResponsavelId = null,
    Prioridade? Prioridade = null,
    Guid? CategoriaId = null,
    SituacaoSla? SituacaoSla = null,
    string? Busca = null,
    DateOnly? AbertaDe = null,
    DateOnly? AbertaAte = null,
    string? Ordem = null,
    bool SemResponsavel = false,
    bool EntregaNaoLida = false);
