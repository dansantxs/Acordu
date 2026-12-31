using Acordu.Application.Common;
using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.Clientes;

/// <summary>Item da listagem de clientes. <see cref="Exemplo"/>: cliente dos dados de exemplo (F14r).</summary>
public sealed record ClienteResumoDto(
    Guid Id,
    string Nome,
    string? Documento,
    bool Ativo,
    string? RazaoSocial,
    Referencia? Responsavel,
    IReadOnlyList<string> Etiquetas,
    bool Exemplo);

/// <summary>
/// Detalhe do cliente, com contatos (contrato §4.1; cadastro ampliado em 16/10). <see cref="Exemplo"/>: cliente dos dados
/// de exemplo (F14r).
/// </summary>
public sealed record ClienteDto(
    Guid Id,
    string Nome,
    string? Documento,
    string? Observacoes,
    bool Ativo,
    string Versao,
    IReadOnlyList<ContatoDto> Contatos,
    string? RazaoSocial,
    string? InscricaoEstadual,
    string? Email,
    string? Telefone,
    EnderecoDto? Endereco,
    Referencia? Responsavel,
    IReadOnlyList<string> Etiquetas,
    bool Exemplo);

/// <summary>Endereço no corpo e na resposta; CEP, logradouro, cidade e UF obrigatórios quando há endereço.</summary>
public sealed record EnderecoDto(string Cep, string Logradouro, string? Numero, string? Complemento, string? Bairro, string Cidade, string Uf)
{
    public static EnderecoDto? De(Endereco? endereco) => endereco is null
        ? null
        : new(endereco.Cep, endereco.Logradouro, endereco.Numero, endereco.Complemento, endereco.Bairro, endereco.Cidade, endereco.Uf);
}

/// <summary>
/// Contato do cliente; <see cref="TemConta"/> indica login no portal. <see cref="AcessoPortal"/> é nulo sem acesso nem
/// convite pendente. <see cref="AnonimizadoEm"/> (F22): preenchido, o contato só tem o rótulo no nome, com o e-mail vazio.
/// </summary>
public sealed record ContatoDto(
    Guid Id, string Nome, string Email, string? Telefone, string? Cargo, bool Ativo, bool TemConta, AcessoPortalContatoDto? AcessoPortal,
    DateTimeOffset? AnonimizadoEm);

/// <summary>
/// O que a pessoa precisa saber antes de anonimizar um contato (contrato §4.2; F22-56 a F22-58): as solicitações em aberto em
/// que ele é o contato, os itens da triagem mandados pelo e-mail dele e os outros cadastros da empresa com o mesmo e-mail.
/// </summary>
public sealed record PreviaAnonimizacaoDto(
    int SolicitacoesEmAberto, int ItensNaTriagem, IReadOnlyList<OutroCadastroDto> OutrosCadastros);

/// <summary>Outro contato com o mesmo e-mail, no mesmo cliente ou em outro; <see cref="Ativo"/> é o do contato.</summary>
public sealed record OutroCadastroDto(Referencia Cliente, bool Ativo);

/// <summary>
/// Acesso do contato ao portal: <see cref="SituacaoAcessoPortal.Convidado"/> (convite pendente, com a expiração do link
/// enviado; nula enquanto o e-mail não saiu) ou <see cref="SituacaoAcessoPortal.Ativo"/>.
/// </summary>
public sealed record AcessoPortalContatoDto(SituacaoAcessoPortal Situacao, EscopoPortal EscopoPortal, DateTimeOffset? ConviteExpiraEm);

public enum SituacaoAcessoPortal
{
    Convidado = 1,
    Ativo = 2,
}

/// <summary>
/// Corpo do <c>POST</c> e do <c>PATCH /clientes</c>. O PATCH recebe todos os campos editáveis (o formulário inteiro):
/// ausente ou nulo apaga o campo opcional.
/// </summary>
public sealed record ClienteRequest(
    string Nome,
    string? Documento,
    string? Observacoes,
    string? RazaoSocial = null,
    string? InscricaoEstadual = null,
    string? Email = null,
    string? Telefone = null,
    EnderecoDto? Endereco = null,
    Guid? ResponsavelId = null,
    IReadOnlyList<string>? Etiquetas = null);

/// <summary>Corpo do <c>POST</c> e do <c>PATCH</c> de contato, com a mesma regra do <see cref="ClienteRequest"/>.</summary>
public sealed record ContatoRequest(string Nome, string Email, string? Telefone, string? Cargo);
