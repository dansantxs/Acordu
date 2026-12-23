namespace Acordu.Application.Autenticacao;

/// <summary>
/// A conta da pessoa em Minha conta (contrato §2, "Conta"; design do F20, D4 e §1.2): o resumo e a troca de senha (F20c). A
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
    /// e-mail da conta (F20-07).
    /// </summary>
    Task TrocarSenhaAsync(
        Guid usuarioId, Guid sessaoAtualId, string? senhaAtual, string? senhaNova, CancellationToken cancellationToken = default);
}

/// <summary>
/// Resposta do <c>GET /auth/conta</c> (contrato §2): o e-mail da conta e se ele está confirmado. A troca de e-mail pendente
/// (F20d) e o segundo fator (F20e) entram nos PRs deles.
/// </summary>
public sealed record ContaDto(string Email, bool EmailConfirmado);

/// <summary>Corpo do <c>POST /auth/conta/senha</c>.</summary>
public sealed record TrocaSenhaRequest(string SenhaAtual, string SenhaNova);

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
