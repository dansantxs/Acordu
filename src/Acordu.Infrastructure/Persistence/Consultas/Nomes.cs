using Acordu.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Infrastructure.Persistence.Consultas;

/// <summary>
/// Nomes de pessoas, só para Ids que já aparecem num registro visível. É o único lugar que decide que nome e que Id saem de
/// quem agiu (convenções §1, "Nome de autor"; design do F22, D1): o que a conta fez enquanto era de um contato hoje
/// anonimizado sai com o Id do contato e o rótulo dele, nunca com os da conta.
/// </summary>
internal static class Nomes
{
    /// <summary>
    /// Nomes das contas, sem olhar o período de contato: só para papel que só a equipe ocupa (responsável, quem apontou, quem
    /// comentou na tarefa). Para quem pode ser contato, <see cref="DeAutoresAsync"/>.
    /// </summary>
    public static async Task<Dictionary<Guid, string>> DeUsuariosAsync(
        AcorduDbContext db, IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var lista = ids.Distinct().ToList();
        if (lista.Count == 0)
            return [];
        return await db.Users.AsNoTracking()
            .Where(u => lista.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.Nome, cancellationToken);
    }

    /// <summary>Nomes do cadastro, para Id que já é o do contato (o anonimizado tem o rótulo no nome).</summary>
    public static async Task<Dictionary<Guid, string>> DeContatosAsync(
        AcorduDbContext db, IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var lista = ids.Distinct().ToList();
        if (lista.Count == 0)
            return [];
        return await db.Clientes.AsNoTracking()
            .SelectMany(c => c.Contatos)
            .Where(c => lista.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Nome, cancellationToken);
    }

    /// <summary>
    /// Quem agiu em cada registro, pelo papel e pelo instante. O autor é a conta ou, em quem agiu sem ela (sessão de link,
    /// e-mail), o próprio contato. No máximo quatro consultas para a página inteira: os convites do portal aceitos pelas
    /// contas, os da equipe (só se algum contato delas foi anonimizado), as contas e os contatos.
    /// </summary>
    public static async Task<Autores> DeAutoresAsync(
        AcorduDbContext db, IEnumerable<Autoria> autorias, CancellationToken cancellationToken)
    {
        var lista = autorias.Distinct().ToList();
        var periodos = await PeriodosAsync(
            db, [.. lista.Where(a => a.Papel != PapelDoAutor.Equipe).Select(a => a.Id).Distinct()], cancellationToken);
        var restantes = lista.Where(a => periodos.Contato(a) is null).Select(a => a.Id).Distinct().ToList();
        var nomes = await DeUsuariosAsync(db, restantes, cancellationToken);
        foreach (var (id, nome) in await DeContatosAsync(db, restantes.Where(id => !nomes.ContainsKey(id)), cancellationToken))
            nomes[id] = nome;
        return new Autores(periodos, nomes);
    }

    /// <summary>
    /// Os períodos anonimizados que tocam um filtro por Id, para o filtro comparar com o Id que a tela mostra, e não com o
    /// gravado (F22-82): os da conta, se o Id é de uma conta, e os do contato, se é de um contato anonimizado.
    /// </summary>
    public static async Task<IReadOnlyList<PeriodoAnonimizado>> PeriodosDoFiltroAsync(
        AcorduDbContext db, Guid id, CancellationToken cancellationToken)
    {
        var contas = await db.ConvitesPortal.AsNoTracking()
            .Where(c => c.AceitoEm != null && c.UsuarioId != null && (c.UsuarioId == id || c.ContatoId == id))
            .Select(c => c.UsuarioId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);
        return [.. (await PeriodosAsync(db, contas, cancellationToken)).Anonimizados().Where(p => p.ContaId == id || p.ContatoId == id)];
    }

    public static Referencia? Pessoa(Guid? id, IReadOnlyDictionary<Guid, string> nomes) =>
        id is { } valor ? new Referencia(valor, nomes.GetValueOrDefault(valor, string.Empty)) : null;

    private static async Task<PeriodosDasContas> PeriodosAsync(
        AcorduDbContext db, List<Guid> contas, CancellationToken cancellationToken)
    {
        if (contas.Count == 0)
            return PeriodosDasContas.Nenhum;

        var doPortal = await (from c in db.ConvitesPortal.AsNoTracking()
                              where c.AceitoEm != null && c.UsuarioId != null && contas.Contains(c.UsuarioId.Value)
                              from contato in db.Clientes.Where(x => x.Id == c.ClienteId).SelectMany(x => x.Contatos)
                                  .Where(x => x.Id == c.ContatoId).DefaultIfEmpty()
                              select new Aceite(
                                  c.Id, c.UsuarioId!.Value, c.AceitoEm!.Value, true,
                                  contato != null && contato.AnonimizadoEm != null ? contato.Id : null,
                                  contato != null && contato.AnonimizadoEm != null ? contato.Nome : null))
            .ToListAsync(cancellationToken);
        if (!doPortal.Exists(a => a.AnonimizadoId is not null))
            return PeriodosDasContas.Nenhum;

        var daEquipe = await db.ConvitesEquipe.AsNoTracking()
            .Where(c => c.AceitoEm != null && c.UsuarioId != null && contas.Contains(c.UsuarioId.Value))
            .Select(c => new Aceite(c.Id, c.UsuarioId!.Value, c.AceitoEm!.Value, false, null, null))
            .ToListAsync(cancellationToken);
        return new PeriodosDasContas([.. doPortal, .. daEquipe]);
    }
}

/// <summary>Em que papel o registro diz que a pessoa agiu; decide que convites valem para achar o período dela.</summary>
internal enum PapelDoAutor
{
    /// <summary>Só a equipe grava: vale a conta, sem consultar convites.</summary>
    Equipe = 1,

    /// <summary>Quem falou como cliente: só os convites do portal.</summary>
    Cliente = 2,

    /// <summary>O registro não diz (trilha e feed): o último convite aceito, do portal ou da equipe.</summary>
    Desconhecido = 3,
}

/// <summary>O autor gravado num registro (conta ou contato), o instante e o papel.</summary>
internal readonly record struct Autoria(Guid Id, DateTimeOffset Em, PapelDoAutor Papel);

/// <summary>De <see cref="De"/> (inclusive) a <see cref="Ate"/> (exclusive), a conta agiu como o contato anonimizado.</summary>
internal sealed record PeriodoAnonimizado(Guid ContaId, Guid ContatoId, DateTimeOffset De, DateTimeOffset Ate);

/// <summary>Um convite aceito; os dois últimos campos, só quando o contato dele está anonimizado.</summary>
internal sealed record Aceite(Guid Id, Guid ContaId, DateTimeOffset Em, bool DoPortal, Guid? AnonimizadoId, string? Rotulo);

/// <summary>
/// A regra da D1 do F22: no instante t, a conta age como quem o último convite aceito até t diz (inclusive o aceito no mesmo
/// instante). Um vínculo por conta e empresa, então os períodos não se sobrepõem.
/// </summary>
internal sealed class PeriodosDasContas(IEnumerable<Aceite> aceites)
{
    public static readonly PeriodosDasContas Nenhum = new([]);

    // Id (UUIDv7) no desempate, para dois aceites no mesmo instante terem sempre a mesma ordem.
    private readonly Dictionary<Guid, List<Aceite>> _porConta = aceites
        .GroupBy(a => a.ContaId)
        .ToDictionary(g => g.Key, g => g.OrderBy(a => a.Em).ThenBy(a => a.Id).ToList());

    /// <summary>O contato anonimizado que agiu, com o rótulo; nulo se vale a conta.</summary>
    public Referencia? Contato(Autoria autoria) =>
        autoria.Papel != PapelDoAutor.Equipe
        && _porConta.TryGetValue(autoria.Id, out var aceites)
        && aceites.FindLast(a => a.Em <= autoria.Em && (a.DoPortal || autoria.Papel == PapelDoAutor.Desconhecido))
            is { AnonimizadoId: { } id, Rotulo: { } rotulo }
            ? new Referencia(id, rotulo)
            : null;

    /// <summary>Os períodos anonimizados de todas as contas, para o papel desconhecido.</summary>
    public IEnumerable<PeriodoAnonimizado> Anonimizados() =>
        from aceites in _porConta.Values
        from i in Enumerable.Range(0, aceites.Count)
        let aceite = aceites[i]
        where aceite.AnonimizadoId is not null
        select new PeriodoAnonimizado(
            aceite.ContaId, aceite.AnonimizadoId!.Value, aceite.Em,
            i + 1 < aceites.Count ? aceites[i + 1].Em : DateTimeOffset.MaxValue);
}

/// <summary>Quem agiu nos registros de uma leitura (<see cref="Nomes.DeAutoresAsync"/>).</summary>
internal sealed class Autores(PeriodosDasContas periodos, IReadOnlyDictionary<Guid, string> nomes)
{
    /// <summary>O contato anonimizado que agiu; nulo se vale a conta (ou o contato) gravada.</summary>
    public Referencia? Anonimizado(Autoria autoria) => periodos.Contato(autoria);

    /// <summary>Quem agiu; nulo se ninguém tem mais o Id gravado.</summary>
    public Referencia? Achar(Autoria autoria) =>
        periodos.Contato(autoria) ?? (nomes.TryGetValue(autoria.Id, out var nome) ? new Referencia(autoria.Id, nome) : null);

    /// <summary>Quem agiu; sem ninguém com o Id gravado, ele com o nome vazio.</summary>
    public Referencia De(Autoria autoria) => Achar(autoria) ?? new Referencia(autoria.Id, string.Empty);
}
