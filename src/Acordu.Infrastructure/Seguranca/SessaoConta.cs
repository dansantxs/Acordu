namespace Acordu.Infrastructure.Seguranca;

/// <summary>
/// Sessão da conta registrada no servidor (ADR 0020, item 1; design do F20, D1): global como a conta, sem <c>TenantId</c> e
/// sem filtro (isolamento pelo <c>UsuarioId</c> em toda consulta). Abre no login, no cadastro e no aceite de convite; a
/// renovação e a troca de empresa continuam nela (o refresh token novo leva o mesmo <c>SessaoId</c>); os fins a encerram e
/// revogam os refresh dela. O texto do <c>User-Agent</c> nunca é guardado: só o navegador e o sistema
/// (<see cref="NavegadorDaSessao"/>).
/// </summary>
public sealed class SessaoConta
{
    /// <summary>Máximo do navegador e do sistema (design do F20, §1.2).</summary>
    public const int TamanhoTexto = 60;

    public const int TamanhoMotivo = 40;

    private SessaoConta(
        Guid id, Guid usuarioId, Guid tenantId, string navegador, string sistema, DateTimeOffset agora, DateTimeOffset expiraEm)
    {
        Id = id;
        UsuarioId = usuarioId;
        TenantAtualId = tenantId;
        Navegador = navegador;
        Sistema = sistema;
        AbertaEm = agora;
        UltimoUsoEm = agora;
        ExpiraEm = expiraEm;
    }

    /// <summary>Usado só pela materialização do EF Core.</summary>
    private SessaoConta()
    {
        Navegador = null!;
        Sistema = null!;
    }

    public Guid Id { get; private set; }

    public Guid UsuarioId { get; private set; }

    /// <summary>A empresa ou o portal (o tenant do vínculo) em que a sessão está agora; muda na troca de empresa.</summary>
    public Guid TenantAtualId { get; private set; }

    /// <summary>Nome e versão principal ("Firefox 121"), ou "Navegador desconhecido".</summary>
    public string Navegador { get; private set; }

    /// <summary>Nome do sistema, com a versão principal só no Android e no iOS ("Android 14"); vazio se desconhecido.</summary>
    public string Sistema { get; private set; }

    public DateTimeOffset AbertaEm { get; private set; }

    /// <summary>Atualizado na abertura, em cada renovação e na troca de empresa (pergunta 3 da spec do F20).</summary>
    public DateTimeOffset UltimoUsoEm { get; private set; }

    /// <summary>A validade do refresh token vigente da sessão.</summary>
    public DateTimeOffset ExpiraEm { get; private set; }

    public DateTimeOffset? EncerradaEm { get; private set; }

    /// <summary>Um dos <see cref="Application.Autenticacao.MotivosFimSessao"/>; só para a operação investigar.</summary>
    public string? Motivo { get; private set; }

    public static SessaoConta Abrir(
        Guid usuarioId, Guid tenantId, (string Navegador, string Sistema) navegador, DateTimeOffset agora, DateTimeOffset expiraEm) =>
        new(Guid.CreateVersion7(), usuarioId, tenantId, navegador.Navegador, navegador.Sistema, agora, expiraEm);

    /// <summary>Aberta e dentro da validade.</summary>
    public bool Ativa(DateTimeOffset agora) => EncerradaEm is null && ExpiraEm > agora;

    /// <summary>Renovação ou troca de empresa: a mesma sessão, com o tenant, o navegador, o último uso e a validade novos.</summary>
    public void Continuar(Guid tenantId, (string Navegador, string Sistema) navegador, DateTimeOffset agora, DateTimeOffset expiraEm)
    {
        TenantAtualId = tenantId;
        Navegador = navegador.Navegador;
        Sistema = navegador.Sistema;
        UltimoUsoEm = agora;
        ExpiraEm = expiraEm;
    }

    /// <summary>Idempotente: a primeira vez fica (o instante e o motivo do fim).</summary>
    public void Encerrar(DateTimeOffset agora, string motivo)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(motivo);
        if (EncerradaEm is not null)
            return;
        EncerradaEm = agora;
        Motivo = motivo;
    }
}
