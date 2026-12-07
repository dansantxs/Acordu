using Acordu.Application.Anexos;
using Acordu.Domain.Enums;

namespace Acordu.Application.EntradaEmail.Triagem;

/// <summary>
/// Um item na lista da triagem (contrato §18; read side, "Triagem e entrada por e-mail"; F15-71): quem mandou, o assunto, a
/// chegada, o motivo e quantos anexos vieram. Sem o texto, que fica no detalhe.
/// </summary>
public sealed record ItemTriagemResumoDto(
    Guid Id,
    string? RemetenteEmail,
    string? RemetenteNome,
    string? Assunto,
    DateTimeOffset RecebidoEm,
    MotivoTriagem Motivo,
    int QuantidadeAnexos);

/// <summary>Quantos itens aguardam na triagem da empresa (a contagem da casca, F15-71).</summary>
public sealed record ResumoTriagemDto(int Pendentes);

/// <summary>Um cliente possível do remetente (motivo <c>MAIS_DE_UM_CLIENTE</c>, F15-24).</summary>
public sealed record ClientePossivelDto(Guid Id, string Nome);

/// <summary>A solicitação a cuja conversa o e-mail respondeu (F15-39); nula se ela não existe mais.</summary>
public sealed record SolicitacaoRespondidaDto(Guid Id, int Numero, string Titulo);

/// <summary>Um anexo que ficou de fora, com o motivo (D14).</summary>
public sealed record AnexoRecusadoDto(string NomeArquivo, MotivoRecusaAnexo Motivo);

/// <summary>
/// O item da triagem inteiro (contrato §18): o detalhe que a tela do F15o mostra antes de converter, juntar ou descartar. Os
/// anexos baixam por <c>/triagem-email/{id}/anexos/{anexoId}</c>.
/// </summary>
public sealed record ItemTriagemDto(
    Guid Id,
    string? RemetenteEmail,
    string? RemetenteNome,
    string? Assunto,
    string? Texto,
    DateTimeOffset RecebidoEm,
    MotivoTriagem Motivo,
    IReadOnlyList<ClientePossivelDto> ClientesPossiveis,
    SolicitacaoRespondidaDto? SolicitacaoRespondida,
    IReadOnlyList<AnexoDto> Anexos,
    IReadOnlyList<AnexoRecusadoDto> Recusados);

/// <summary>
/// Converter um item da triagem em solicitação (contrato §18; F15-73, F15-74): o cliente ativo e, dele, um contato ativo
/// (<see cref="ContatoId"/>) <b>ou</b> o pedido de cadastrar o remetente como contato novo (<see cref="CadastrarRemetente"/>,
/// que exige também <c>cliente.gerenciar</c>); nem um nem outro, ou os dois, é <c>400</c>.
/// </summary>
public sealed record ConversaoTriagemRequest(Guid? ClienteId, Guid? ContatoId, bool? CadastrarRemetente);

/// <summary>A solicitação que nasceu da conversão (<c>201</c>, com o <c>Location</c> dela).</summary>
public sealed record ConversaoTriagemDto(Guid SolicitacaoId);

/// <summary>
/// Juntar um item da triagem a uma solicitação aberta à conversa (contrato §18; F15-75): a solicitação da empresa e um
/// contato ativo do cliente dela, que passa a ser o autor da mensagem. Sem um dos dois, <c>400</c>.
/// </summary>
public sealed record JuncaoTriagemRequest(Guid? SolicitacaoId, Guid? ContatoId);

/// <summary>A mensagem que nasceu da junção (<c>201</c>, com o <c>Location</c> da conversa da solicitação).</summary>
public sealed record JuncaoTriagemDto(Guid InteracaoId);
