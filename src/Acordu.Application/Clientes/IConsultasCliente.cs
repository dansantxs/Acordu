using Acordu.Application.Common;

namespace Acordu.Application.Clientes;

/// <summary>Leituras de clientes sob os filtros do contexto.</summary>
public interface IConsultasCliente
{
    /// <param name="busca">Trecho do nome, da razão social ou do documento (sem diferenciar maiúsculas).</param>
    /// <param name="etiqueta">Etiqueta exata (como aparece em <see cref="EtiquetasAsync"/>).</param>
    /// <param name="ordem"><c>nome</c> ou <c>-nome</c> (<see cref="OrdensDasListagens.Clientes"/>); nula, a padrão (nome, Id).</param>
    Task<ResultadoPaginado<ClienteResumoDto>> ListarAsync(
        string? busca,
        bool? ativo,
        string? etiqueta,
        Guid? responsavelId,
        string? ordem,
        Paginacao paginacao,
        CancellationToken cancellationToken = default);

    /// <summary>Etiquetas em uso nos clientes do tenant, em ordem alfabética (para sugerir e filtrar).</summary>
    Task<IReadOnlyList<string>> EtiquetasAsync(CancellationToken cancellationToken = default);

    /// <summary>Nulo se não existe ou não é visível.</summary>
    Task<ClienteDto?> DetalharAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// As contagens e os outros cadastros da empresa com o mesmo e-mail, para a confirmação (F22d). Com <paramref name="email"/>
    /// vazio, só as solicitações: o vazio não identifica ninguém.
    /// </summary>
    Task<PreviaAnonimizacaoDto> PreverAnonimizacaoAsync(
        Guid clienteId, Guid contatoId, string email, CancellationToken cancellationToken = default);
}
