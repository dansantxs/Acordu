using Acordu.Domain.Enums;

namespace Acordu.Application.Common.Csv;

/// <summary>
/// Rótulos dos enums nos arquivos CSV (convenções §3, "Exportação CSV"; design do F19, §1.2), os mesmos textos que a tela
/// mostra. Um lugar só para todos os arquivos; a <i>fixture</i> <c>tests/fixtures/rotulos-listas.json</c> guarda os
/// mesmos textos e é conferida contra esta classe (xUnit) e contra os rótulos do SPA (Vitest).
/// </summary>
public static class Rotulos
{
    public static string Status(StatusSolicitacao status) => status switch
    {
        StatusSolicitacao.Aberta => "Aberta",
        StatusSolicitacao.EmAndamento => "Em andamento",
        StatusSolicitacao.AguardandoCliente => "Aguardando cliente",
        StatusSolicitacao.AguardandoTerceiro => "Aguardando terceiro",
        StatusSolicitacao.Resolvida => "Resolvida",
        StatusSolicitacao.Fechada => "Fechada",
        StatusSolicitacao.Cancelada => "Cancelada",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    public static string Prioridade(Prioridade prioridade) => prioridade switch
    {
        Domain.Enums.Prioridade.Baixa => "Baixa",
        Domain.Enums.Prioridade.Media => "Média",
        Domain.Enums.Prioridade.Alta => "Alta",
        Domain.Enums.Prioridade.Urgente => "Urgente",
        _ => throw new ArgumentOutOfRangeException(nameof(prioridade), prioridade, null),
    };

    /// <summary>Situação do prazo de solução como a tela da fila a diz; sem SLA, nula (a tela mostra "—").</summary>
    public static string? SituacaoSla(SituacaoSla situacao) => situacao switch
    {
        Domain.Enums.SituacaoSla.SemSla => null,
        Domain.Enums.SituacaoSla.NoPrazo => "No prazo",
        Domain.Enums.SituacaoSla.EmRisco => "Em risco",
        Domain.Enums.SituacaoSla.Violado => "Violado",
        Domain.Enums.SituacaoSla.Cumprido => "Cumprido",
        _ => throw new ArgumentOutOfRangeException(nameof(situacao), situacao, null),
    };

    /// <summary>A solicitação aguardando o cliente tem o prazo parado: a tela diz "Pausado" no lugar da situação.</summary>
    public const string Pausado = "Pausado";

    /// <summary>Origem da solicitação por extenso (a tela da fila marca só a aberta por e-mail, com o mesmo "E-mail").</summary>
    public static string Origem(OrigemSolicitacao origem) => origem switch
    {
        OrigemSolicitacao.Interna => "Equipe",
        OrigemSolicitacao.Portal => "Portal",
        OrigemSolicitacao.Email => "E-mail",
        OrigemSolicitacao.Whatsapp => "WhatsApp",
        _ => throw new ArgumentOutOfRangeException(nameof(origem), origem, null),
    };

    public static string TipoContrato(TipoContrato tipo) => tipo switch
    {
        Domain.Enums.TipoContrato.MensalFixo => "Mensal fixo",
        Domain.Enums.TipoContrato.BancoHoras => "Banco de horas",
        Domain.Enums.TipoContrato.Avulso => "Avulso",
        _ => throw new ArgumentOutOfRangeException(nameof(tipo), tipo, null),
    };

    public static string StatusContrato(StatusContrato status) => status switch
    {
        Domain.Enums.StatusContrato.Ativo => "Ativo",
        Domain.Enums.StatusContrato.Suspenso => "Suspenso",
        Domain.Enums.StatusContrato.Encerrado => "Encerrado",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    public static string StatusProjeto(StatusProjeto status) => status switch
    {
        Domain.Enums.StatusProjeto.EmAndamento => "Em andamento",
        Domain.Enums.StatusProjeto.Concluido => "Concluído",
        Domain.Enums.StatusProjeto.Cancelado => "Cancelado",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    public static string Periodicidade(Periodicidade periodicidade) => periodicidade switch
    {
        Domain.Enums.Periodicidade.Semanal => "Toda semana",
        Domain.Enums.Periodicidade.Mensal => "Todo mês",
        Domain.Enums.Periodicidade.Trimestral => "A cada 3 meses",
        Domain.Enums.Periodicidade.Anual => "Todo ano",
        _ => throw new ArgumentOutOfRangeException(nameof(periodicidade), periodicidade, null),
    };

    public static string StatusRecorrencia(StatusRecorrencia status) => status switch
    {
        Domain.Enums.StatusRecorrencia.Ativa => "Ativa",
        Domain.Enums.StatusRecorrencia.Pausada => "Pausada",
        Domain.Enums.StatusRecorrencia.Encerrada => "Encerrada",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    /// <summary>Responsável da recorrência por etiqueta: a tarefa de cada cliente vai para o responsável dele (F18).</summary>
    public const string ResponsavelDeCadaCliente = "O de cada cliente";

    /// <summary>Responsável que não está mais na equipe, na lista de recorrências.</summary>
    public const string PessoaQueSaiu = "Pessoa que saiu";

    /// <summary>Autor de um registro da trilha sem pessoa (um job ou um link do portal), como a tela da auditoria.</summary>
    public const string Sistema = "Sistema";

    /// <summary>Responsável vazio na fila, como a tela.</summary>
    public const string SemResponsavel = "Sem responsável";

    public const string Sim = "Sim";

    public const string Nao = "Não";

    public static string SimNao(bool valor) => valor ? Sim : Nao;
}
