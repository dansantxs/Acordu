using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.Portal;

// DTOs exclusivos do portal (contrato §12): nada de status interno, Ids de pessoas da equipe, tempo não visível ou
// interação interna. Nunca reaproveitar DTO da equipe aqui (teste de arquitetura).

/// <summary>
/// <c>GET /portal/eu</c>: contato, cliente, prestador e o que o escopo libera. <see cref="SolicitacaoId"/> só na sessão
/// de link (a única solicitação que ela abre). <see cref="EnvioDisponivel"/>: falso com a empresa só leitura (RF-EMP-02,
/// F14c), para a tela desabilitar abrir, responder e aprovar sem dizer o motivo.
/// </summary>
public sealed record PortalEuDto(
    ContatoPortalDto Contato,
    ClientePortalDto Cliente,
    PrestadorPortalDto Prestador,
    EscopoPortal EscopoPortal,
    bool VeContratos,
    Guid? SolicitacaoId,
    bool EnvioDisponivel);

public sealed record ContatoPortalDto(Guid Id, string Nome, string Email);

public sealed record ClientePortalDto(Guid Id, string Nome);

/// <summary>Identidade do prestador (logotipo no marco de anexos).</summary>
/// <summary>Quem presta o serviço; <see cref="LogoUrl"/>: URL assinada (1 h) do logotipo, ou nula.</summary>
public sealed record PrestadorPortalDto(string Nome, Uri? LogoUrl = null);

public sealed record SolicitacaoPortalResumoDto(
    Guid Id, int Numero, string Titulo, StatusExterno StatusExterno, DateTimeOffset AbertaEm, bool PodeAprovar);

/// <summary>
/// Detalhe no portal. <c>Encerrada</c> (F11-08, RF-SOL-13): FECHADA ou CANCELADA. RESOLVIDA aparece como
/// CONCLUIDA para quem não aprova, mas a conversa segue aberta: o status externo sozinho não separa os dois.
/// </summary>
public sealed record SolicitacaoPortalDto(
    Guid Id,
    int Numero,
    string Titulo,
    string? Descricao,
    StatusExterno StatusExterno,
    DateTimeOffset AbertaEm,
    ResponsavelPortalDto? Responsavel,
    SlaPortalDto? Sla,
    IReadOnlyList<TarefaPortalDto> TarefasVisiveis,
    int TempoVisivelMinutos,
    bool PodeAprovar,
    bool Encerrada = false);

/// <summary>Só o nome de quem atende.</summary>
public sealed record ResponsavelPortalDto(string Nome);

public sealed record SlaPortalDto(DateTimeOffset PrazoResolucao, SituacaoSla Situacao, bool Pausado);

public sealed record TarefaPortalDto(string Titulo, StatusTarefa Status);

/// <summary>Interação EXTERNA; <see cref="DaEquipe"/> separa as mensagens do prestador das do cliente.</summary>
public sealed record InteracaoPortalDto(
    Guid Id,
    string? Texto,
    string AutorNome,
    bool DaEquipe,
    CanalMensagem Canal,
    DateTimeOffset RegistradaEm,
    IReadOnlyList<AnexoPortalDto> Anexos);

/// <summary>
/// Anexo visto pelo contato (download em <c>/portal/anexos/{id}/download</c>). <see cref="Entrega"/> diz só se o arquivo é
/// entrega formal (F17-44); nenhuma data, quem marcou nem leitura, nem as do próprio contato (F17-45; ADR 0002).
/// </summary>
public sealed record AnexoPortalDto(Guid Id, string NomeArquivo, string TipoConteudo, long TamanhoBytes, bool Entrega);

public sealed record ContratoPortalDto(Guid Id, TipoContrato Tipo, DateOnly Inicio, DateOnly? Fim, int? FranquiaMinutos);

/// <summary>Tipo, franquia e saldo do contrato no período, para o cabeçalho do extrato.</summary>
public sealed record SaldoContratoPortal(TipoContrato Tipo, int? FranquiaMinutos, int? SaldoMinutos, int? Percentual);

/// <summary>
/// <c>GET /portal/contratos/{id}/extrato</c> (read side §4): <see cref="ConsumidoMinutos"/> é a soma dos itens; saldo e
/// percentual seguem o read side §3 (nulos sem franquia; acumulados no banco de horas).
/// </summary>
public sealed record ExtratoPortalDto(
    ContratoExtratoPortalDto Contrato,
    MesReferencia Periodo,
    int ConsumidoMinutos,
    int? SaldoMinutos,
    int? Percentual,
    IReadOnlyList<ItemExtratoPortalDto> Itens);

public sealed record ContratoExtratoPortalDto(TipoContrato Tipo, int? FranquiaMinutos);

public sealed record ItemExtratoPortalDto(
    DateOnly Data, int? SolicitacaoNumero, string? SolicitacaoTitulo, string Descricao, int DuracaoMinutos);

/// <summary>Corpo do <c>POST /portal/solicitacoes</c>; a prioridade é sugestão do cliente (padrão MEDIA).</summary>
public sealed record NovaSolicitacaoPortalRequest(string Titulo, string? Descricao, Prioridade? Prioridade);

/// <summary>Corpo do <c>POST /portal/solicitacoes/{id}/interacoes</c> (sempre EXTERNA).</summary>
public sealed record RespostaPortalRequest(string? Texto);

/// <summary>Corpo do <c>POST /portal/solicitacoes/{id}/reprovacao</c>.</summary>
public sealed record ReprovacaoPortalRequest(string? Motivo);
