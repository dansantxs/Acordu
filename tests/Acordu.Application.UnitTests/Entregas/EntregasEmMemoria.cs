using Acordu.Application.Entregas;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;

namespace Acordu.Application.UnitTests.Entregas;

/// <summary>
/// As entregas, as leituras e as mensagens em memória, com a trava anotada e a leitura marcada à mão (F17b) ou gravada
/// pelo registro de leitura (F17d).
/// </summary>
internal sealed class EntregasEmMemoria : IEntregasFormais
{
    public List<Interacao> Interacoes { get; } = [];

    public List<EntregaFormal> Itens { get; } = [];

    public HashSet<Guid> Lidas { get; } = [];

    public List<LeituraEntrega> Leituras { get; } = [];

    /// <summary>Os anexos travados, na ordem.</summary>
    public List<Guid> Travadas { get; } = [];

    /// <summary>A exceção que conta como marcação simultânea.</summary>
    public Exception? Disputa { get; set; }

    /// <summary>Simula a desmarcação que venceu enquanto a trava esperava: a trava não acha mais a entrega.</summary>
    public bool SomeNaTrava { get; set; }

    public Task<Interacao?> InteracaoDoAnexoAsync(Guid anexoId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Interacoes.Find(i => i.Anexos.Any(a => a.Id == anexoId)));

    public Task<bool> MarcadoAsync(Guid anexoId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Itens.Exists(e => e.AnexoId == anexoId));

    public Task<EntregaFormal?> TravarAsync(Guid anexoId, CancellationToken cancellationToken = default)
    {
        Travadas.Add(anexoId);
        return Task.FromResult(SomeNaTrava ? null : Itens.Find(e => e.AnexoId == anexoId));
    }

    public Task<bool> LidaAsync(Guid entregaId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Lidas.Contains(entregaId) || Leituras.Exists(l => l.EntregaId == entregaId));

    public Task<LeituraEntrega?> LeituraAsync(Guid entregaId, Guid contatoId, ViaLeitura via, CancellationToken cancellationToken = default) =>
        Task.FromResult(Leituras.Find(l => l.EntregaId == entregaId && l.ContatoId == contatoId && l.Via == via));

    public void Adicionar(EntregaFormal entrega) => Itens.Add(entrega);

    public void AdicionarLeitura(LeituraEntrega leitura) => Leituras.Add(leitura);

    public void Remover(EntregaFormal entrega) => Itens.Remove(entrega);

    public bool MarcacaoSimultanea(Exception excecao) => ReferenceEquals(excecao, Disputa);
}
