namespace Acordu.Application.AreaOperacao;

/// <summary>
/// Recuperação de quem perdeu o aplicativo autenticador e os códigos (RF-NEB-01; ADR 0021, item 8; F20-65, F20-66): o
/// fornecedor confere fora do sistema que é a pessoa e desliga o segundo fator da conta pela área. Ação sobre a conta, que é
/// global: nenhum dado de empresa é lido nem devolvido.
/// </summary>
public interface ISegundoFatorDasContas
{
    /// <summary>
    /// Desliga o segundo fator da conta do e-mail: apaga o fator e os códigos de recuperação e invalida os desafios abertos. As
    /// sessões abertas continuam. A conta recebe o e-mail de aviso, e a ação vai para a trilha sem tenant, com a conta no alvo.
    /// E-mail vazio, inválido ou sem conta, ou conta sem o segundo fator ligado → <c>400</c> no campo <c>email</c>, sem gravar
    /// nem enviar nada.
    /// </summary>
    Task DesligarAsync(string? email, CancellationToken cancellationToken = default);
}

/// <summary>Corpo do <c>POST /operacao/contas/segundo-fator/desligamento</c>: o e-mail da conta.</summary>
public sealed record DesligamentoSegundoFatorRequest(string? Email);

/// <summary>As recusas do desligamento, no campo do e-mail (F20-66). Só quem tem a sessão de operação as vê.</summary>
public static class MensagensDoDesligamento
{
    public const string CampoEmail = "email";
    public const string InformeOEmail = "Informe o e-mail da conta.";
    public const string SemConta = "Nenhuma conta do Acordu usa este e-mail.";
    public const string SemSegundoFator = "Esta conta não tem o segundo fator ligado.";
}
