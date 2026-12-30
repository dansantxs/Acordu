namespace Acordu.Application.Clientes;

/// <summary>
/// O registro de cada anonimização fora do banco (F22-67; design do F22, D2): é dele que se refazem as anonimizações
/// posteriores à cópia quando um backup é restaurado, porque a trilha volta no tempo com o banco.
/// </summary>
public interface IRegistroDeAnonimizacao
{
    /// <summary>Só depois do commit, e só quando algo mudou.</summary>
    void Registrar(AnonimizacaoFeita anonimizacao);
}

/// <summary>Só identificadores, o número do rótulo e o instante: nenhum dado pessoal.</summary>
/// <param name="AutorId">Quem anonimizou.</param>
public sealed record AnonimizacaoFeita(
    Guid TenantId, Guid ClienteId, Guid ContatoId, Guid AutorId, int Numero, DateTimeOffset Em);
