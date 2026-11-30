namespace Acordu.Application.AreaOperacao;

/// <summary>
/// O operador da área de operação da requisição (ADR 0014, item 6): a conta da sessão de operação, conferida pela barreira da área
/// a cada requisição. As ações da área o gravam em <c>usuario</c> na trilha sem tenant. O <c>ITenantContext</c> continua
/// vazio: a sessão de operação não tem tenant.
/// </summary>
public interface IOperadorAtual
{
    /// <summary>A conta do operador. Fora de uma rota da área (sem a conferência), lança.</summary>
    Guid Id { get; }

    /// <summary>
    /// A ação é do próprio sistema, sem operador (o convite aos operadores sem conta, chamado pelo job; ADR 0017): a trilha
    /// fica com <c>usuario</c> vazio. Só quem a marca explicitamente; fora disso, sem operador, <see cref="Id"/> falha.
    /// </summary>
    bool Sistema { get; }
}
