using Acordu.Application.Autenticacao;

namespace Acordu.Application.AreaOperacao;

/// <summary>
/// Sessão de operação (ADR 0014, itens 1 e 2; ADR 0021, item 7): sem tenant, sem refresh, em duas etapas, a senha e o código
/// do segundo fator, que o operador precisa ter ligado na conta. A Api assina o desafio da primeira e transforma o operador da
/// segunda em access token de 30 min com <c>tipo = OPERACAO</c>.
/// </summary>
public interface IServicoOperacao
{
    /// <summary>
    /// A primeira etapa (F20-62, F20-64): confere a senha pelo Identity (bloqueio depois de 5 falhas, como o login) e a conta,
    /// que precisa estar na lista de <see cref="OperadoresDaOperacao"/>, com o e-mail confirmado e com o segundo fator ligado.
    /// Devolve o conteúdo do desafio (5 min), ou nulo sem distinguir o motivo (credencial errada, bloqueio, fora da lista,
    /// e-mail não confirmado, sem segundo fator). Não abre sessão. A falha vai para a trilha, sem tenant.
    /// </summary>
    Task<DesafioDeLogin?> ConferirSenhaAsync(string? email, string? senha, CancellationToken cancellationToken = default);

    /// <summary>
    /// A etapa do código (F20-62, F20-63): confere de novo a conta e o código do aplicativo ou de recuperação, sob o mesmo
    /// bloqueio, e devolve o Id do operador. Nulo em toda recusa, sem distinguir o motivo: código errado (conta para o
    /// bloqueio), vazio ou fora do formato (não conta), desafio nulo, vencido ou de antes de a senha ou o fator mudar, conta
    /// bloqueada, que saiu da lista ou perdeu a confirmação do e-mail. Sucesso e falha vão para a trilha, sem tenant.
    /// </summary>
    Task<Guid?> AbrirSessaoAsync(DesafioDeLogin? desafio, string? codigo, CancellationToken cancellationToken = default);

    /// <summary>
    /// A conta continua operadora (existe, com o e-mail confirmado, e o e-mail está na lista). Conferido a cada requisição
    /// da área: tirar alguém da lista vale na revisão seguinte, sem esperar o token expirar.
    /// </summary>
    Task<bool> EhOperadorAsync(Guid usuarioId, CancellationToken cancellationToken = default);

    /// <summary>Os e-mails de <c>Operacao__Operadores</c> que ainda não têm conta no Acordu (ADR 0017).</summary>
    Task<IReadOnlyList<string>> OperadoresSemContaAsync(CancellationToken cancellationToken = default);
}

/// <summary>Corpo do <c>POST /operacao/sessao</c>.</summary>
public sealed record SessaoOperacaoRequest(string Email, string Senha);

/// <summary>
/// Resposta do <c>POST /operacao/sessao</c> (F20-62): o desafio, que volta com o código em <c>POST /operacao/sessao/codigo</c>,
/// e até quando a etapa vale. Ainda não é uma sessão.
/// </summary>
public sealed record EtapaDoCodigoDaOperacao(string Desafio, DateTimeOffset ExpiraEm);

/// <summary>
/// Corpo do <c>POST /operacao/sessao/codigo</c>. <see cref="Codigo"/>: o do aplicativo autenticador ou um de recuperação.
/// </summary>
public sealed record SessaoOperacaoCodigoRequest(string Desafio, string Codigo);

/// <summary>Resposta do <c>POST /operacao/sessao/codigo</c>: access token de 30 min, sem refresh nem cookie.</summary>
public sealed record TokenDeOperacao(string AccessToken, DateTimeOffset ExpiraEm, string Tipo);
