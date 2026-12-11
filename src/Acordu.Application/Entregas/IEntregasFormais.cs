using Acordu.Domain.Entities;
using Acordu.Domain.Enums;

namespace Acordu.Application.Entregas;

/// <summary>
/// As entregas formais e a mensagem de cada anexo, sob os filtros de tenant e cliente do contexto (F17, design D1, D2 e
/// D6). A trava (<see cref="TravarAsync"/>) é o ponto revisado da Infrastructure da convenção "Regra entre uma raiz da
/// empresa e uma de rastro" (convenções §1): todo caminho que grava a entrega ou uma leitura dela trava antes a linha.
/// A inclusão da entrega (marcar) fica fora da trava, porque ainda não há linha a travar: a corrida de duas marcações
/// é resolvida pelo índice único <c>ix_entregas_formais_tenant_id_anexo_id</c>, reconhecido por
/// <see cref="MarcacaoSimultanea"/> e tratado como o mesmo estado.
/// </summary>
public interface IEntregasFormais
{
    /// <summary>
    /// A interação (só para ler) que tem o anexo, ou nula: anexo de outra empresa, de comentário de tarefa, da triagem ou que
    /// não existe (F17-12).
    /// </summary>
    Task<Interacao?> InteracaoDoAnexoAsync(Guid anexoId, CancellationToken cancellationToken = default);

    /// <summary>O anexo já é entrega (sem travar: só para o "mesmo estado" da marcação, F17-05).</summary>
    Task<bool> MarcadoAsync(Guid anexoId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Abre a transação da unidade de trabalho (se ainda não houver), trava a linha da entrega do anexo
    /// (<c>SELECT … FOR UPDATE</c>) e a devolve rastreada, ou nula se o anexo não é entrega (nunca foi ou outra transação a
    /// desmarcou e fez commit enquanto esta esperava). A trava dura até o commit ou o rollback da unidade (design D2).
    /// </summary>
    Task<EntregaFormal?> TravarAsync(Guid anexoId, CancellationToken cancellationToken = default);

    /// <summary>
    /// A entrega tem ao menos uma leitura. Chamado <b>depois</b> de <see cref="TravarAsync"/>, numa consulta própria: vê as
    /// leituras gravadas por quem tinha a trava antes (design D2).
    /// </summary>
    Task<bool> LidaAsync(Guid entregaId, CancellationToken cancellationToken = default);

    /// <summary>
    /// A leitura da entrega pelo contato pela via (chave do design D4), rastreada, ou nula se ele ainda não leu por ela.
    /// Chamado <b>depois</b> de <see cref="TravarAsync"/>, numa consulta própria, como <see cref="LidaAsync"/>: vê a leitura
    /// gravada por um pedido do mesmo contato que tinha a trava antes (F17d).
    /// </summary>
    Task<LeituraEntrega?> LeituraAsync(Guid entregaId, Guid contatoId, ViaLeitura via, CancellationToken cancellationToken = default);

    void Adicionar(EntregaFormal entrega);

    void AdicionarLeitura(LeituraEntrega leitura);

    void Remover(EntregaFormal entrega);

    /// <summary>
    /// A gravação esbarrou no índice único (tenant, anexo): outra marcação do mesmo anexo gravou primeiro (design §1.2,
    /// "Marcar duas vezes ao mesmo tempo"). Quem chama trata como "já marcada" (F17-05).
    /// </summary>
    bool MarcacaoSimultanea(Exception excecao);
}
