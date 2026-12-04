using Acordu.Domain.Entities;

namespace Acordu.Application.EntradaEmail.Triagem;

/// <summary>
/// Os itens da triagem para as ações da equipe (descartar no F15k; converter e juntar no F15l e no F15m), no tenant do
/// contexto e sob os filtros globais. A remoção entra na unidade de trabalho corrente, com a versão lida (<c>xmin</c>).
/// </summary>
public interface ITriagemEmail
{
    /// <summary>O item com os anexos, ou nulo se não existe na empresa (F15-78, F15-83).</summary>
    Task<ItemTriagemEmail?> ObterAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Tira o item da triagem na próxima gravação (os anexos saem do banco junto; os arquivos, depois do commit).</summary>
    void Remover(ItemTriagemEmail item);

    /// <summary>
    /// A gravação falhou porque o item saiu da triagem entre a leitura e a gravação: outra pessoa o tratou ao mesmo tempo
    /// (design do F15, D10; F15-81). Quem chama transforma em <see cref="TriagemJaTratadaException"/>.
    /// </summary>
    bool SaiuNoMeio(Exception excecao);
}
