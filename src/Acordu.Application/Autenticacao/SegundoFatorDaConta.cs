namespace Acordu.Application.Autenticacao;

/// <summary>
/// O segundo fator da conta em Minha conta (contrato §2, "Conta"; ADR 0021; design do F20, D6, D7, D9 e §1.2; F20e): ligar
/// (com a senha), confirmar (com o código do aplicativo), desligar e gerar códigos de recuperação novos (com a senha e o
/// código). Da conta, não de uma empresa: pelo <c>UsuarioId</c> de quem pede, também com a empresa só leitura (F20-60). A
/// trilha vai ao tenant da sessão de onde a pessoa agiu; nunca a senha, o código nem a chave do aplicativo.
/// </summary>
public interface ISegundoFatorDaConta
{
    /// <summary>
    /// Pede a ativação confirmando com a senha (F20-42): senha vazia → <c>400</c> em <c>senha</c>; bloqueio → <c>400</c> sem
    /// conferir; senha errada → <c>400</c>, conta para o bloqueio; já ligado → <see cref="Domain.Exceptions.TransicaoInvalidaException"/>.
    /// Devolve a chave em base32 e a URI do QR; o segundo fator ainda não está ligado (a chave vale 15 min, e um pedido novo a
    /// substitui). Nada vai à trilha nem sai e-mail.
    /// </summary>
    Task<AtivacaoSegundoFatorDto> AtivarAsync(Guid usuarioId, string? senha, CancellationToken cancellationToken = default);

    /// <summary>
    /// Confirma a ativação com um código do aplicativo (F20-43, F20-44): fora do formato → <c>400</c> em <c>codigo</c>;
    /// errado → <c>400</c> em <c>codigo</c>, sem contar para o bloqueio (o segredo ainda não protege nada); sem ativação
    /// pendente (vencida, nunca pedida ou já ligado) → <see cref="Domain.Exceptions.TransicaoInvalidaException"/>. Certo: liga,
    /// gera os códigos de recuperação (mostrados só nesta resposta), muda o carimbo de segurança, registra
    /// <c>conta.segundo-fator.ativacao</c> e, depois do commit, manda o e-mail da conta (F20-45).
    /// </summary>
    Task<CodigosRecuperacaoDto> ConfirmarAsync(Guid usuarioId, string? codigo, CancellationToken cancellationToken = default);

    /// <summary>
    /// Desliga confirmando com a senha e o código do aplicativo ou um de recuperação (F20-54, F20-55): os códigos de
    /// recuperação deixam de valer; muda o carimbo; trilha <c>conta.segundo-fator.desativacao</c>; e-mail da conta depois do
    /// commit. Ordem das conferências da §1.2 do design; código errado → <c>400</c> em <c>codigo</c>, conta para o bloqueio.
    /// </summary>
    Task DesligarAsync(Guid usuarioId, string? senha, string? codigo, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gera códigos de recuperação novos confirmando com a senha e o código (F20-53, F20-55): os anteriores deixam de valer
    /// e os novos aparecem só nesta resposta; trilha <c>conta.segundo-fator.codigos</c>.
    /// </summary>
    Task<CodigosRecuperacaoDto> GerarCodigosAsync(
        Guid usuarioId, string? senha, string? codigo, CancellationToken cancellationToken = default);
}

/// <summary>Resposta da ativação (F20-42): a chave em base32, para digitar, e a URI <c>otpauth://</c> do QR.</summary>
public sealed record AtivacaoSegundoFatorDto(string Chave, string Uri);

/// <summary>Os códigos de recuperação novos, mostrados uma vez (F20-43, F20-53), como <c>XXXX-XXXX-XXXX</c>.</summary>
public sealed record CodigosRecuperacaoDto(IReadOnlyList<string> CodigosRecuperacao);

/// <summary>Corpo do <c>POST /auth/conta/segundo-fator/ativacao</c>.</summary>
public sealed record AtivacaoSegundoFatorRequest(string Senha);

/// <summary>Corpo do <c>POST /auth/conta/segundo-fator/confirmacao</c>.</summary>
public sealed record ConfirmacaoSegundoFatorRequest(string Codigo);

/// <summary>Corpo do <c>POST /auth/conta/segundo-fator/desligamento</c> e do <c>/codigos</c>.</summary>
public sealed record SenhaECodigoRequest(string Senha, string Codigo);

/// <summary>Textos das recusas do segundo fator (contrato §2), os mesmos na API e nos testes.</summary>
public static class MensagensDoSegundoFator
{
    public const string CampoCodigo = "codigo";
    public const string CampoSenha = "senha";
    public const string InformeASenha = MensagensDaTrocaDeEmail.InformeASenha;
    public const string SenhaIncorreta = MensagensDaTrocaDeEmail.SenhaIncorreta;
    public const string Bloqueada = MensagensDaTrocaDeSenha.Bloqueada;

    /// <summary>Campo vazio quando o código é pedido (design D5; o mesmo texto no login e nos aceites de convite).</summary>
    public const string InformeOCodigo = "Informe o código do aplicativo autenticador ou um código de recuperação.";

    /// <summary>Nem 6 dígitos nem um código de recuperação (F20-59).</summary>
    public const string ForaDoFormato =
        "Use os 6 dígitos do aplicativo autenticador ou um código de recuperação (XXXX-XXXX-XXXX).";

    /// <summary>Na confirmação da ativação só vale o código do aplicativo.</summary>
    public const string SoDoAplicativo = "Use os 6 dígitos que o aplicativo autenticador mostra.";

    public const string CodigoIncorreto = "Código incorreto.";

    /// <summary>A etapa do código do login que não vale mais, sem dizer o motivo (F20-50).</summary>
    public const string EtapaVencida = "A etapa do código venceu. Entre de novo.";
    public const string JaLigado = "O segundo fator já está ligado nesta conta.";
    public const string NaoLigado = "O segundo fator não está ligado nesta conta.";
    public const string SemAtivacao = "A ativação do segundo fator venceu ou não foi pedida. Comece de novo.";
}
