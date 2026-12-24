namespace Acordu.Application.Autenticacao;

/// <summary>
/// A conta da pessoa em Minha conta (contrato §2, "Conta"; design do F20, D4, D11 e §1.2): o resumo, a troca de senha (F20c) e
/// a troca de e-mail (F20d); o segundo fator fica em <see cref="ISegundoFatorDaConta"/> (F20e). Com o segundo fator ligado,
/// as duas trocas pedem também o código (ADR 0021, item 6). A
/// conta é global, a mesma em todas as empresas e no portal: tudo é pelo <c>UsuarioId</c> de quem pede, e nada aqui é dado
/// da empresa (funciona com a empresa só leitura, F20-09).
/// </summary>
public interface IContaDoUsuario
{
    /// <summary>O resumo da conta para Minha conta (<c>GET /auth/conta</c>). Leitura: nada vai à trilha.</summary>
    Task<ContaDto> ConsultarAsync(Guid usuarioId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Troca a senha confirmando com a atual (F20-01 a F20-07; design §1.2, "Ordem das conferências"): primeiro o que não
    /// confere a senha (campos vazios e a regra da senha nova, a mesma do cadastro: <c>400</c> sem contar para o bloqueio,
    /// F20-05), depois o bloqueio (recusa sem conferir a senha, F20-04), a senha atual (errada: <c>400</c> em
    /// <c>senhaAtual</c>, conta para o bloqueio, F20-03) e por fim a senha nova igual à atual (<c>400</c> em
    /// <c>senhaNova</c>, F20-06). Deu certo: grava o hash novo, muda o carimbo de segurança, encerra as outras sessões da
    /// conta em todas as empresas e no portal (caem na requisição seguinte, F20-02, F20-40), mantém
    /// <paramref name="sessaoAtualId"/>, registra <c>conta.senha.troca</c> no tenant da sessão e, depois do commit, manda o
    /// e-mail da conta (F20-07). Com o segundo fator ligado (F20e), depois da senha atual vem o código (<paramref name="codigo"/>:
    /// do aplicativo ou de recuperação; errado → <c>400</c> em <c>codigo</c>, conta para o bloqueio), e só o código certo zera
    /// a contagem de falhas (ADR 0021, item 4).
    /// </summary>
    Task TrocarSenhaAsync(
        Guid usuarioId, Guid sessaoAtualId, string? senhaAtual, string? senhaNova, string? codigo = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Pede a troca do e-mail da conta, confirmando com a senha (F20-10 a F20-20; design D11 e §1.2, "Ordem das
    /// conferências"): primeiro o que não consulta o banco (e-mail vazio, inválido ou descartável, senha vazia: <c>400</c> sem
    /// contar para o bloqueio, F20-18, F20-19), depois o bloqueio, a senha (errada: <c>400</c> em <c>senha</c>, conta para o
    /// bloqueio, F20-17) e o e-mail igual ao atual (<c>400</c> em <c>email</c>, F20-18). Deu certo: nada muda na conta ainda;
    /// o pedido anterior deixa de valer (F20-15), o novo fica pendente por 48 h, a trilha recebe <c>conta.email.pedido</c> no
    /// tenant da sessão e, depois do commit, saem o link ao endereço novo (ou, se ele já é de outra conta, o aviso sem link,
    /// sem que a resposta mude: F20-20) e o aviso com o "não fui eu" ao e-mail atual, se ele é confirmado (F20-11, F20-22).
    /// Com o segundo fator ligado (F20e), o código vem depois da senha, como na troca de senha.
    /// </summary>
    Task PedirTrocaEmailAsync(
        Guid usuarioId, string? email, string? senha, string? codigo = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cancela a troca pendente em Minha conta (F20-14): o link do endereço novo deixa de valer; trilha
    /// <c>conta.email.cancelamento</c> no tenant da sessão. Sem troca pendente → <see cref="Common.NaoEncontradoException"/>.
    /// </summary>
    Task CancelarTrocaEmailAsync(Guid usuarioId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Confirma a troca pelo link do endereço novo (público; F20-12, F20-13, F20-21, F20-22, F20-72): o e-mail da conta passa
    /// a ser o novo, já confirmado, a empresa que a pessoa criou fica liberada para enviar, os links de "Esqueci a senha"
    /// pendentes deixam de valer, a trilha recebe <c>conta.email.confirmacao</c> no último tenant usado e, depois do commit,
    /// o e-mail antigo, se era confirmado, recebe o aviso. Falso, sem mudar nada, para o link que não vale (vencido, já
    /// usado, cancelado, substituído, de um endereço que já não está livre), sem distinguir o motivo (F20-16).
    /// </summary>
    Task<bool> ConfirmarTrocaEmailAsync(string? token, CancellationToken cancellationToken = default);

    /// <summary>
    /// "Não fui eu" do aviso ao e-mail atual (público; F20-14): cancela o pedido enquanto ele está pendente; trilha
    /// <c>conta.email.cancelamento</c> no último tenant usado. Falso para o link que não vale mais.
    /// </summary>
    Task<bool> CancelarPeloAvisoAsync(string? token, CancellationToken cancellationToken = default);
}

/// <summary>
/// Resposta do <c>GET /auth/conta</c> (contrato §2): o e-mail da conta, se ele está confirmado, a troca de e-mail pendente
/// (F20d; nula sem pedido pendente ou com ele vencido) e o segundo fator (F20e).
/// </summary>
public sealed record ContaDto(string Email, bool EmailConfirmado, TrocaEmailPendenteDto? TrocaEmail, SegundoFatorDto SegundoFator);

/// <summary>
/// O segundo fator no resumo da conta (F20-53): se está ligado e quantos códigos de recuperação ainda valem, sem mostrá-los
/// (zero com ele desligado).
/// </summary>
public sealed record SegundoFatorDto(bool Ligado, int CodigosRestantes);

/// <summary>A troca de e-mail pendente (F20-10): o endereço novo e até quando o link dele vale.</summary>
public sealed record TrocaEmailPendenteDto(string Email, DateTimeOffset ExpiraEm);

/// <summary>Corpo do <c>POST /auth/conta/email</c>.</summary>
public sealed record TrocaEmailRequest(string Email, string Senha, string? Codigo = null);

/// <summary>Corpo das rotas públicas dos links da troca de e-mail (confirmação e "não fui eu").</summary>
public sealed record TokenTrocaEmailRequest(string Token);

/// <summary>Corpo do <c>POST /auth/conta/senha</c>.</summary>
public sealed record TrocaSenhaRequest(string SenhaAtual, string SenhaNova, string? Codigo = null);

/// <summary>Textos das recusas da troca de senha (contrato §2), os mesmos na API e nos testes.</summary>
public static class MensagensDaTrocaDeSenha
{
    public const string CampoSenhaAtual = "senhaAtual";
    public const string CampoSenhaNova = "senhaNova";
    public const string InformeASenhaAtual = "Informe a senha atual.";
    public const string InformeASenhaNova = "Informe a senha nova.";
    public const string SenhaAtualIncorreta = "Senha atual incorreta.";
    public const string Bloqueada = "Conta bloqueada por tentativas de senha. Tente de novo em alguns minutos.";
    public const string IgualAAtual = "A senha nova precisa ser diferente da atual.";
}

/// <summary>Textos das recusas da troca de e-mail (contrato §2), os mesmos na API e nos testes.</summary>
public static class MensagensDaTrocaDeEmail
{
    public const string CampoEmail = "email";
    public const string CampoSenha = "senha";
    public const string InformeOEmail = "Informe o e-mail novo.";
    public const string InformeASenha = "Informe a senha.";
    public const string SenhaIncorreta = "Senha incorreta.";
    public const string Bloqueada = MensagensDaTrocaDeSenha.Bloqueada;
    public const string IgualAoAtual = "Este já é o e-mail da sua conta.";
    public const string SemTrocaPendente = "Não há troca de e-mail pendente.";
    public const string LinkDeConfirmacaoInvalido =
        "Link de confirmação inválido, expirado ou já usado. Peça a troca de novo em Minha conta.";
    public const string LinkDoAvisoInvalido =
        "Este link não vale mais: o pedido de troca já foi confirmado, cancelado ou venceu.";
}
