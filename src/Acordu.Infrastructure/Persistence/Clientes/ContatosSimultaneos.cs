using Acordu.Application.Clientes;
using Acordu.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Acordu.Infrastructure.Persistence.Clientes;

/// <summary>Reconhece a violação de cada índice único dos contatos pelo nome dele (convenções §1).</summary>
internal sealed class ContatosSimultaneos : IContatosSimultaneos
{
    public bool EmailGravadoNoMeio(Exception excecao) => Reconhecer(excecao);

    public bool NumeroGravadoNoMeio(Exception excecao) => Viola(excecao, ClienteConfiguration.IndiceNumeroAnonimizacao);

    public static bool Reconhecer(Exception excecao) => Viola(excecao, ClienteConfiguration.IndiceContatoAtivo);

    private static bool Viola(Exception excecao, string indice) =>
        excecao is DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } banco }
        && banco.ConstraintName == indice;
}
