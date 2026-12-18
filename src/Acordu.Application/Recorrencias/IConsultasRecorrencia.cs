using Acordu.Application.Common;
using Acordu.Domain.Enums;

namespace Acordu.Application.Recorrencias;

/// <summary>Leituras de recorrências. Nulo quando não existe ou não é visível no contexto.</summary>
public interface IConsultasRecorrencia
{
    /// <summary>
    /// Por cliente e por etiqueta (F18f). <paramref name="clienteId"/>: as do cliente e as por etiqueta que o alcançam hoje
    /// (cliente ativo com a etiqueta, pergunta 7 do F18). <paramref name="ordem"/>: <see cref="OrdensDasListagens.Recorrencias"/>
    /// (<c>-</c> para decrescente); nula, a padrão (situação, próxima data, Id).
    /// </summary>
    Task<ResultadoPaginado<RecorrenciaResumoDto>> ListarAsync(
        Guid? clienteId, StatusRecorrencia? status, string? ordem, Paginacao paginacao, CancellationToken cancellationToken = default);

    Task<RecorrenciaDto?> DetalharAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>ATIVAS do tenant com geração devida em <paramref name="hoje"/> (próxima data − antecedência ≤ hoje).</summary>
    Task<IReadOnlyList<Guid>> DevidasAsync(DateOnly hoje, CancellationToken cancellationToken = default);

    /// <summary>
    /// Clientes no alvo de uma etiqueta agora (F18, D3 passo 3): os ativos do tenant com a etiqueta pela grafia exata, como
    /// o filtro <c>?etiqueta=</c> da lista de clientes, pelo Id.
    /// </summary>
    Task<IReadOnlyList<ClienteNoAlvo>> ClientesNoAlvoAsync(string etiqueta, CancellationToken cancellationToken = default);

    /// <summary>Clientes que já têm a tarefa da ocorrência (recorrência, data) (F18, D3 passo 4; índice do D2).</summary>
    Task<IReadOnlySet<Guid>> ClientesComTarefaAsync(
        Guid recorrenciaId, DateOnly dataReferencia, CancellationToken cancellationToken = default);

    /// <summary>
    /// Clientes ativos no alvo hoje, pelo nome (F18f, design D5): os com a <paramref name="etiqueta"/> pela grafia exata,
    /// ou o <paramref name="clienteId"/> (recorrência por cliente), se ativo. Um dos dois.
    /// </summary>
    Task<IReadOnlyList<ClienteDoAlvo>> ClientesDoAlvoAsync(
        string? etiqueta, Guid? clienteId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Contratos do <paramref name="tipo"/> dos <paramref name="clienteIds"/> cuja vigência contém <paramref name="data"/>
    /// e que não estão SUSPENSOS, numa consulta só (os candidatos da <see cref="ContratoDaOcorrencia"/> de cada cliente).
    /// </summary>
    Task<IReadOnlyList<ContratoDoAlvo>> ContratosDoTipoAsync(
        IReadOnlyCollection<Guid> clienteIds, TipoContrato tipo, DateOnly data, CancellationToken cancellationToken = default);

    /// <summary>O contrato escolhido numa recorrência por cliente, qualquer que seja o status; nulo se não é visível.</summary>
    Task<ContratoDoAlvo?> ContratoAsync(Guid contratoId, CancellationToken cancellationToken = default);

    /// <summary>Equipe do tenant (vínculos sem cliente), para o responsável que a tarefa teria.</summary>
    Task<IReadOnlyList<Referencia>> EquipeAsync(CancellationToken cancellationToken = default);

    /// <summary>A recorrência existe e é visível no contexto?</summary>
    Task<bool> ExisteAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>O cliente existe na empresa (ativo ou não)?</summary>
    Task<bool> ClienteExisteAsync(Guid clienteId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Histórico das ocorrências (F18-52): as tarefas geradas pela recorrência, da data de referência mais recente e pelo
    /// nome do cliente dentro da data, só as de <paramref name="clienteId"/> quando informado.
    /// </summary>
    Task<ResultadoPaginado<TarefaDaRecorrenciaDto>> TarefasAsync(
        Guid recorrenciaId, Guid? clienteId, Paginacao paginacao, CancellationToken cancellationToken = default);
}

/// <summary>Cliente no alvo com o nome, para as leituras (F18f).</summary>
public sealed record ClienteDoAlvo(Guid Id, string Nome, Guid? ResponsavelId);

/// <summary>Contrato de um cliente no alvo, com o que a escolha e a resposta usam.</summary>
public sealed record ContratoDoAlvo(
    Guid Id, Guid ClienteId, TipoContrato Tipo, StatusContrato Status, DateOnly Inicio, DateOnly? Fim);

/// <summary>Cliente no alvo de uma recorrência por etiqueta, com o responsável interno dele (RF-CLI-06).</summary>
public sealed record ClienteNoAlvo(Guid Id, Guid? ResponsavelId);
