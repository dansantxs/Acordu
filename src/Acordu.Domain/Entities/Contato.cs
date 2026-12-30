using System.Globalization;

namespace Acordu.Domain.Entities;

/// <summary>Pessoa do cliente (RF-CLI-02). Entidade dentro de <see cref="Cliente"/>; referenciada de fora por Id.</summary>
public sealed class Contato
{
    internal Contato(Guid id, string nome, string email, string? telefone, string? cargo)
    {
        Id = id;
        Nome = nome;
        Email = email;
        Telefone = telefone;
        Cargo = cargo;
        Ativo = true;
    }

    /// <summary>Usado só pela materialização do EF Core.</summary>
    private Contato()
    {
        Nome = null!;
        Email = null!;
    }

    public Guid Id { get; private set; }

    public string Nome { get; private set; }

    /// <summary>Normalizado em minúsculas; único entre os contatos ativos do cliente. Vazio no anonimizado.</summary>
    public string Email { get; private set; }

    public string? Telefone { get; private set; }

    public string? Cargo { get; private set; }

    /// <summary>Usuário do portal, preenchido quando o contato aceita o convite (RF-CLI-03) e limpo ao revogar o acesso.</summary>
    public Guid? UsuarioId { get; private set; }

    public bool Ativo { get; private set; }

    /// <summary>
    /// Quando os dados de identificação foram apagados a pedido do titular (RF-CLI-12, F22); nulo em quem não foi
    /// anonimizado. Não tem volta.
    /// </summary>
    public DateTimeOffset? AnonimizadoEm { get; private set; }

    /// <summary>O número do rótulo ("Contato removido N"), na ordem das anonimizações do cliente; nunca reaproveitado.</summary>
    public int? NumeroAnonimizacao { get; private set; }

    /// <summary>O nome neutro que fica no lugar do nome, igual para a equipe e o portal (F22; design do F22, D3).</summary>
    public static string Rotulo(int numero) => string.Create(CultureInfo.InvariantCulture, $"Contato removido {numero}");

    internal void Atualizar(string nome, string email, string? telefone, string? cargo)
    {
        Nome = nome;
        Email = email;
        Telefone = telefone;
        Cargo = cargo;
    }

    internal void Inativar() => Ativo = false;

    internal void Reativar() => Ativo = true;

    internal void VincularUsuario(Guid usuarioId) => UsuarioId = usuarioId;

    internal void DesvincularUsuario() => UsuarioId = null;

    /// <summary>
    /// O rótulo ocupa o nome, então toda leitura que parte do cadastro já o mostra. O e-mail fica vazio (e não nulo) para a
    /// versão anterior da API continuar lendo a linha; vazio, nunca casa com um remetente (design do F22, D3).
    /// </summary>
    internal void Anonimizar(int numero, DateTimeOffset em)
    {
        Nome = Rotulo(numero);
        Email = string.Empty;
        Telefone = null;
        Cargo = null;
        UsuarioId = null;
        Ativo = false;
        AnonimizadoEm = em.ToUniversalTime();
        NumeroAnonimizacao = numero;
    }
}
