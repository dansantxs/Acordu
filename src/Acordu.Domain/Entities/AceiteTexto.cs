using Acordu.Domain.Enums;

namespace Acordu.Domain.Entities;

/// <summary>
/// Registro de que uma conta aceitou (ou marcou "ciente" de) uma versão de um texto legal (RF-AUT-11, design do F14,
/// D10 e D16): global, fora dos tenants, apagado com a conta. Uma linha por conta, texto, versão e fornecedor; a versão
/// vigente sem linha conta como pendente (F14-83, F14-119). O fornecedor é o nome que o texto aceito trazia como parte
/// (ADR 0017): trocar o nome configurado muda a parte contratante, então o aceite com outro nome também fica pendente.
/// </summary>
public sealed class AceiteTexto
{
    /// <summary>Tamanho máximo da versão (as constantes são curtas: "1", "2", "2027-01").</summary>
    public const int TamanhoVersao = 20;

    /// <summary>Tamanho máximo do nome do fornecedor gravado com o aceite (o mesmo limite de <c>Fornecedor__Nome</c>).</summary>
    public const int TamanhoFornecedor = 200;

    // Só o EF materializa.
    private AceiteTexto()
    {
        Versao = null!;
        Fornecedor = null!;
    }

    private AceiteTexto(
        Guid usuarioId, TipoTextoLegal texto, string versao, string fornecedor, FormaAceiteTexto forma, DateTimeOffset registradoEm)
    {
        UsuarioId = usuarioId;
        Texto = texto;
        Versao = versao;
        Fornecedor = fornecedor;
        Forma = forma;
        RegistradoEm = registradoEm;
    }

    /// <summary>A conta (global, não um vínculo de empresa).</summary>
    public Guid UsuarioId { get; private set; }

    public TipoTextoLegal Texto { get; private set; }

    public string Versao { get; private set; }

    /// <summary>
    /// O nome do fornecedor no texto aceito (ADR 0017). Vazio nas linhas gravadas antes de ele ser registrado: não
    /// corresponde a nenhum nome, então essas contas recebem o aviso de novo.
    /// </summary>
    public string Fornecedor { get; private set; }

    public FormaAceiteTexto Forma { get; private set; }

    public DateTimeOffset RegistradoEm { get; private set; }

    /// <summary>
    /// Registra a versão <paramref name="versao"/> do texto, com o nome <paramref name="fornecedor"/> que ele trazia, para a
    /// conta, na data dada (em UTC).
    /// </summary>
    public static AceiteTexto Registrar(
        Guid usuarioId, TipoTextoLegal texto, string versao, string fornecedor, FormaAceiteTexto forma, DateTimeOffset agora)
    {
        if (usuarioId == Guid.Empty)
            throw new ArgumentException("A conta é obrigatória.", nameof(usuarioId));
        if (!Enum.IsDefined(texto))
            throw new ArgumentOutOfRangeException(nameof(texto), texto, "Texto legal desconhecido.");
        if (!Enum.IsDefined(forma))
            throw new ArgumentOutOfRangeException(nameof(forma), forma, "Forma de aceite desconhecida.");
        var valor = versao?.Trim();
        if (string.IsNullOrEmpty(valor) || valor.Length > TamanhoVersao)
            throw new ArgumentException($"A versão precisa ter de 1 a {TamanhoVersao} caracteres.", nameof(versao));
        var nome = fornecedor?.Trim();
        if (string.IsNullOrEmpty(nome) || nome.Length > TamanhoFornecedor)
            throw new ArgumentException($"O fornecedor precisa ter de 1 a {TamanhoFornecedor} caracteres.", nameof(fornecedor));
        return new AceiteTexto(usuarioId, texto, valor, nome, forma, agora.ToUniversalTime());
    }
}
