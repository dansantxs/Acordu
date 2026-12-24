namespace Acordu.Infrastructure.Seguranca;

/// <summary>
/// Código de recuperação (ADR 0021, item 3; design do F20, D9): uma linha por código numa tabela global
/// (<c>codigos_recuperacao</c>), só o SHA-256 do código normalizado (<see cref="CodigosDeRecuperacao.Normalizar"/>). O uso é
/// gravação condicional (<c>usado_em IS NULL</c>): dois usos ao mesmo tempo, um passa.
/// </summary>
public sealed class CodigoRecuperacao
{
    private CodigoRecuperacao(Guid usuarioId, string hash, DateTimeOffset agora)
    {
        Id = Guid.CreateVersion7();
        UsuarioId = usuarioId;
        Hash = hash;
        GeradoEm = agora;
    }

    /// <summary>Usado só pela materialização do EF Core.</summary>
    private CodigoRecuperacao()
    {
        Hash = null!;
    }

    public Guid Id { get; private set; }

    public Guid UsuarioId { get; private set; }

    /// <summary>SHA-256 do código normalizado, em hexadecimal minúsculo.</summary>
    public string Hash { get; private set; }

    public DateTimeOffset GeradoEm { get; private set; }

    public DateTimeOffset? UsadoEm { get; private set; }

    /// <summary>
    /// Os <see cref="CodigosDeRecuperacao.Quantidade"/> códigos novos da conta: as linhas a gravar e os códigos em claro,
    /// mostrados uma vez (F20-43, F20-53).
    /// </summary>
    public static (IReadOnlyList<CodigoRecuperacao> Registros, IReadOnlyList<string> Codigos) Gerar(
        Guid usuarioId, DateTimeOffset agora)
    {
        var registros = new List<CodigoRecuperacao>(CodigosDeRecuperacao.Quantidade);
        var codigos = new List<string>(CodigosDeRecuperacao.Quantidade);
        var hashes = new HashSet<string>(StringComparer.Ordinal);
        while (codigos.Count < CodigosDeRecuperacao.Quantidade)
        {
            var codigo = CodigosDeRecuperacao.Novo();
            var hash = CodigosDeRecuperacao.Hash(codigo);
            if (!hashes.Add(hash))
                continue;
            registros.Add(new CodigoRecuperacao(usuarioId, hash, agora.ToUniversalTime()));
            codigos.Add(CodigosDeRecuperacao.Mostrar(codigo));
        }

        return (registros, codigos);
    }
}
