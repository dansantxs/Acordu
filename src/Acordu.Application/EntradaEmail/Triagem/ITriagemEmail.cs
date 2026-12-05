using Acordu.Domain.Entities;

namespace Acordu.Application.EntradaEmail.Triagem;

/// <summary>
/// Os itens da triagem para as ações da equipe (descartar, converter e juntar), no tenant do
/// contexto e sob os filtros globais. A remoção entra na unidade de trabalho corrente, com a versão lida (<c>xmin</c>).
/// </summary>
public interface ITriagemEmail
{
    /// <summary>O item com os anexos, ou nulo se não existe na empresa (F15-78, F15-83).</summary>
    Task<ItemTriagemEmail?> ObterAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// O item ainda está na triagem, lido de novo do banco (não da unidade de trabalho): quando a cópia dos anexos falha
    /// porque os arquivos já saíram, diz se foi outra pessoa que tratou o item nesse meio tempo (F15-81).
    /// </summary>
    Task<bool> ExisteAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Tira o item da triagem na próxima gravação (os anexos saem do banco junto; os arquivos, depois do commit).</summary>
    void Remover(ItemTriagemEmail item);

    /// <summary>
    /// A gravação falhou porque o item saiu da triagem entre a leitura e a gravação: outra pessoa o tratou ao mesmo tempo
    /// (design do F15, D10; F15-81). Quem chama transforma em <see cref="TriagemJaTratadaException"/>.
    /// </summary>
    bool SaiuNoMeio(Exception excecao);
}
