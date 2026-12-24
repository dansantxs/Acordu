using Acordu.Domain.Common;

namespace Acordu.Infrastructure.Seguranca;

/// <summary>Como terminou um pedido de troca de e-mail (só para a operação investigar e para o expurgo).</summary>
public static class FinsTrocaEmail
{
    public const string Confirmada = "confirmada";

    /// <summary>Cancelada em Minha conta ou pelo "não fui eu" do aviso ao e-mail atual (F20-14).</summary>
    public const string Cancelada = "cancelada";

    /// <summary>Um pedido novo tomou o lugar dela (F20-15).</summary>
    public const string Substituida = "substituida";
}

/// <summary>
/// Pedido de troca do e-mail da conta (design do F20, D11; F20-10 a F20-24): global como a conta, sem <c>TenantId</c> e sem
/// filtro (isolamento pelo <c>UsuarioId</c> em toda consulta), no padrão do <see cref="TokenConta"/>. Uma pendente por conta
/// (índice único parcial); um pedido novo substitui a anterior na mesma transação. Dois tokens de 32 bytes, só o SHA-256 no
/// banco: o da confirmação, ao endereço novo (nulo quando o endereço já é de outra conta, F20-20: o pedido existe, mas nada o
/// confirma), e o do "não fui eu", ao e-mail atual (nulo quando ele nunca foi confirmado, F20-22). O e-mail novo fica até o
/// expurgo, cerca de 30 dias depois do fim do pedido (política de privacidade, versão 2).
/// </summary>
public sealed class TrocaEmail
{
    public static readonly TimeSpan Validade = TimeSpan.FromHours(48);

    public const int TamanhoFim = 20;

    private TrocaEmail(
        Guid usuarioId, string emailNovo, string? hashConfirmacao, string? hashNaoFuiEu, DateTimeOffset agora)
    {
        Id = Guid.CreateVersion7();
        UsuarioId = usuarioId;
        EmailNovo = emailNovo;
        HashConfirmacao = hashConfirmacao;
        HashNaoFuiEu = hashNaoFuiEu;
        CriadaEm = agora;
        ExpiraEm = agora + Validade;
    }

    /// <summary>Usado só pela materialização do EF Core.</summary>
    private TrocaEmail()
    {
        EmailNovo = null!;
    }

    public Guid Id { get; private set; }

    public Guid UsuarioId { get; private set; }

    /// <summary>O endereço novo, normalizado (minúsculas, sem espaços), como o cadastro o confere.</summary>
    public string EmailNovo { get; private set; }

    /// <summary>SHA-256 do token do link de confirmação, em hexadecimal minúsculo; nulo no e-mail que já é de outra conta.</summary>
    public string? HashConfirmacao { get; private set; }

    /// <summary>SHA-256 do token do "não fui eu"; nulo quando o e-mail atual nunca foi confirmado (não recebe aviso).</summary>
    public string? HashNaoFuiEu { get; private set; }

    public DateTimeOffset CriadaEm { get; private set; }

    public DateTimeOffset ExpiraEm { get; private set; }

    public DateTimeOffset? TerminadaEm { get; private set; }

    /// <summary>Um dos <see cref="FinsTrocaEmail"/>.</summary>
    public string? Fim { get; private set; }

    /// <summary>
    /// Cria o pedido e os tokens (só aqui em claro): o da confirmação quando <paramref name="confirmavel"/> (o endereço novo
    /// está livre) e o do "não fui eu" quando <paramref name="comNaoFuiEu"/> (o e-mail atual é confirmado).
    /// </summary>
    public static (TrocaEmail Pedido, string? TokenConfirmacao, string? TokenNaoFuiEu) Pedir(
        Guid usuarioId, string emailNovo, bool confirmavel, bool comNaoFuiEu, DateTimeOffset agora)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(emailNovo);
        var confirmacao = confirmavel ? TokenSeguro.Gerar() : null;
        var naoFuiEu = comNaoFuiEu ? TokenSeguro.Gerar() : null;
        var pedido = new TrocaEmail(
            usuarioId,
            emailNovo,
            confirmacao is null ? null : TokenSeguro.Hash(confirmacao),
            naoFuiEu is null ? null : TokenSeguro.Hash(naoFuiEu),
            agora.ToUniversalTime());
        return (pedido, confirmacao, naoFuiEu);
    }

    /// <summary>Ainda vale: não terminou e está dentro das 48 h.</summary>
    public bool Pendente(DateTimeOffset agora) => TerminadaEm is null && agora < ExpiraEm;

    public void Terminar(DateTimeOffset agora, string fim)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fim);
        if (TerminadaEm is not null)
            return;
        TerminadaEm = agora.ToUniversalTime();
        Fim = fim;
    }
}
