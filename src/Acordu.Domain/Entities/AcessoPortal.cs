using Acordu.Domain.Common;

namespace Acordu.Domain.Entities;

/// <summary>
/// Link sem senha para um contato acessar uma única solicitação (RF-POR-08, segurança §5.3). O token em claro existe só
/// no retorno de <see cref="Emitir"/> (vai no e-mail); no banco fica o SHA-256. O que o link novo faz com os
/// anteriores (o do aviso os substitui, o emitido à mão os revoga) e a revogação ao remover o contato são orquestrados pela
/// Application.
/// </summary>
public sealed class AcessoPortal : RaizComCliente
{
    /// <summary>
    /// Quanto o acesso substituído ainda vale para a sessão que ele já abriu: os 60 minutos da sessão de link, a tolerância
    /// de relógio dela e uma folga (segurança §5.3).
    /// </summary>
    public static readonly TimeSpan SobrevidaDaSessao = TimeSpan.FromMinutes(61);

    /// <summary>Marca do <see cref="TokenHash"/> de um acesso substituído: tem caracteres que nenhum hash de token tem.</summary>
    private const string MarcaSubstituido = "substituido:";

    private const int TamanhoHash = 64;

    private AcessoPortal(Guid id, Guid tenantId, Guid clienteId)
        : base(id, tenantId, clienteId)
    {
        TokenHash = null!;
    }

    /// <summary>Usado só pela materialização do EF Core.</summary>
    private AcessoPortal()
    {
        TokenHash = null!;
    }

    public Guid SolicitacaoId { get; private set; }

    public Guid ContatoId { get; private set; }

    /// <summary>
    /// SHA-256 do token, em hexadecimal minúsculo (64 caracteres). Chave de busca na troca do link por sessão. No acesso
    /// substituído, um texto do mesmo tamanho que não é hash de token nenhum.
    /// </summary>
    public string TokenHash { get; private set; }

    public DateTimeOffset EmitidoEm { get; private set; }

    public DateTimeOffset ExpiraEm { get; private set; }

    public DateTimeOffset? RevogadoEm { get; private set; }

    public bool Revogado => RevogadoEm is not null;

    /// <summary>Um aviso mais novo levou outro link: este não abre mais, e só a sessão que ele já abriu continua.</summary>
    public bool Substituido => TokenHash.StartsWith(MarcaSubstituido, StringComparison.Ordinal);

    /// <summary>Emite o acesso com um token aleatório de 32 bytes (CSPRNG, base64url) válido por <paramref name="validade"/>.</summary>
    /// <param name="ultimaEmissao">
    /// O <see cref="EmitidoEm"/> do último link da mesma solicitação e contato, em qualquer situação. O novo fica sempre
    /// depois dele, mesmo com o relógio desta instância atrasado: a ordem dos links é a ordem das emissões.
    /// </param>
    public static AcessoPortalEmitido Emitir(
        Guid id,
        Guid tenantId,
        Guid clienteId,
        Guid solicitacaoId,
        Guid contatoId,
        DateTimeOffset agora,
        TimeSpan validade,
        DateTimeOffset? ultimaEmissao = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(validade, TimeSpan.Zero);
        var token = TokenSeguro.Gerar();
        var emitidoEm = EmMicrossegundos(agora);
        if (ultimaEmissao is { } ultima && emitidoEm <= ultima)
            emitidoEm = EmMicrossegundos(ultima).AddMicroseconds(1);
        var acesso = new AcessoPortal(id, tenantId, clienteId)
        {
            SolicitacaoId = Ids.Obrigatorio(solicitacaoId, nameof(solicitacaoId)),
            ContatoId = Ids.Obrigatorio(contatoId, nameof(contatoId)),
            TokenHash = HashDoToken(token),
            EmitidoEm = emitidoEm,
            ExpiraEm = emitidoEm + validade,
        };
        return new AcessoPortalEmitido(acesso, token);
    }

    /// <summary>Hash usado para persistir e para localizar o acesso a partir do token recebido.</summary>
    public static string HashDoToken(string token) => TokenSeguro.Hash(token);

    /// <summary>Hash confere (comparação em tempo constante), não revogado e <paramref name="agora"/> antes da expiração.</summary>
    public bool Validar(string token, DateTimeOffset agora) =>
        EstaValido(agora) && TokenSeguro.Confere(token, TokenHash);

    /// <summary>Não revogado e <paramref name="agora"/> antes da expiração: conferido a cada requisição da sessão de link.</summary>
    public bool EstaValido(DateTimeOffset agora) => !Revogado && agora < ExpiraEm;

    /// <summary>Revoga o acesso; revogar de novo mantém o instante original.</summary>
    public void Revogar(DateTimeOffset agora) => RevogadoEm ??= agora.ToUniversalTime();

    /// <summary>
    /// Fecha o link sem derrubar a sessão que ele já abriu (F23, D1): o token deixa de achar o acesso, e a validade encurta
    /// para <see cref="SobrevidaDaSessao"/>. Não mexe num revogado nem num já substituído.
    /// </summary>
    public void Substituir(DateTimeOffset agora)
    {
        if (Revogado || Substituido)
            return;
        TokenHash = $"{MarcaSubstituido}{Id:N}".PadRight(TamanhoHash, '-');
        var limite = agora.ToUniversalTime() + SobrevidaDaSessao;
        if (limite < ExpiraEm)
            ExpiraEm = limite;
    }

    /// <summary>Emitido antes do outro, da mesma solicitação e contato; no mesmo instante, decide o Id.</summary>
    public bool EmitidoAntesDe(AcessoPortal outro)
    {
        ArgumentNullException.ThrowIfNull(outro);
        return (EmitidoEm, Id).CompareTo((outro.EmitidoEm, outro.Id)) < 0;
    }

    /// <summary>A precisão do banco: abaixo dela, a ordem se perderia na gravação.</summary>
    private static DateTimeOffset EmMicrossegundos(DateTimeOffset instante)
    {
        var utc = instante.ToUniversalTime();
        return utc.AddTicks(-(utc.Ticks % TimeSpan.TicksPerMicrosecond));
    }
}
