namespace Acordu.Infrastructure.Seguranca;

/// <summary>
/// O segundo fator da conta (ADR 0021; design do F20, D6 e D7): uma linha por conta numa tabela global
/// (<c>segundos_fatores</c>, sem <c>TenantId</c> nem filtro, no padrão do <see cref="TokenConta"/>: toda consulta pelo
/// <c>UsuarioId</c>). O segredo do aplicativo só cifrado (<see cref="CifraSegundoFator"/>); o último passo aceito do TOTP,
/// para o código já usado não entrar de novo; e a ativação pendente (o segredo mostrado no QR, ainda não confirmado), que
/// vale <see cref="ValidadeAtivacao"/> e é substituída por um pedido novo.
/// </summary>
public sealed class SegundoFator
{
    /// <summary>Quanto tempo o QR mostrado vale para a confirmação (design §1.2: pendente por 15 min).</summary>
    public static readonly TimeSpan ValidadeAtivacao = TimeSpan.FromMinutes(15);

    private SegundoFator(Guid usuarioId)
    {
        UsuarioId = usuarioId;
    }

    /// <summary>Usado só pela materialização do EF Core.</summary>
    private SegundoFator()
    {
    }

    /// <summary>A conta (chave primária: uma linha por conta).</summary>
    public Guid UsuarioId { get; private set; }

    /// <summary>O segredo do aplicativo, cifrado; nulo enquanto o segundo fator não está ligado.</summary>
    public byte[]? Segredo { get; private set; }

    public DateTimeOffset? LigadoEm { get; private set; }

    /// <summary>O último passo do TOTP aceito (F20-51): só um passo maior entra.</summary>
    public long? UltimoPasso { get; private set; }

    /// <summary>O segredo da ativação pendente, cifrado (o do QR mostrado, F20-42).</summary>
    public byte[]? SegredoPendente { get; private set; }

    public DateTimeOffset? PendenteEm { get; private set; }

    public bool Ligado => LigadoEm is not null && Segredo is not null;

    public static SegundoFator Novo(Guid usuarioId) => new(usuarioId);

    /// <summary>A ativação pendente ainda vale (não confirmada, dentro dos 15 min).</summary>
    public bool AtivacaoPendente(DateTimeOffset agora) =>
        SegredoPendente is not null && PendenteEm is { } desde && agora < desde + ValidadeAtivacao;

    /// <summary>Guarda o segredo novo da ativação; um pedido anterior deixa de valer (F20-42).</summary>
    public void PedirAtivacao(byte[] segredoCifrado, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(segredoCifrado);
        if (Ligado)
            throw new InvalidOperationException("O segundo fator já está ligado.");
        SegredoPendente = segredoCifrado;
        PendenteEm = agora.ToUniversalTime();
    }

    /// <summary>Liga com o segredo pendente, confirmado pelo código do passo <paramref name="passo"/> (F20-43).</summary>
    public void Ligar(DateTimeOffset agora, long passo)
    {
        if (SegredoPendente is null)
            throw new InvalidOperationException("Sem ativação pendente.");
        Segredo = SegredoPendente;
        LigadoEm = agora.ToUniversalTime();
        UltimoPasso = passo;
        SegredoPendente = null;
        PendenteEm = null;
    }
}
