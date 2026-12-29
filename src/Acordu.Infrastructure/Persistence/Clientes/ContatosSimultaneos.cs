using Acordu.Application.Clientes;
using Acordu.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Acordu.Infrastructure.Persistence.Clientes;

/// <summary>Reconhece a violação do índice dos contatos ativos pelo nome dele (convenções §1).</summary>
internal sealed class ContatosSimultaneos : IContatosSimultaneos
{
    public bool EmailGravadoNoMeio(Exception excecao) => Reconhecer(excecao);

    public static bool Reconhecer(Exception excecao) =>
        excecao is DbUpdateException
        {
            InnerException: PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: ClienteConfiguration.IndiceContatoAtivo,
            },
        };
}
