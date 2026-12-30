using Acordu.Application.AreaOperacao;
using Acordu.Application.Clientes;
using Acordu.Domain.Entities;
using Acordu.Infrastructure.MultiTenancy;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Persistence.Auditoria;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Infrastructure.Seguranca;

/// <summary>
/// A conta do portal de um contato anonimizado (design do F22, D4). Ponto revisado de <c>IgnoreQueryFilters</c> (convenções
/// §1): a conta é global, e se ela tem uso em outra empresa só se sabe olhando todas. Nada do que é lido lá sai daqui, nem
/// para quem chama.
/// </summary>
internal sealed class ContasDoContato : IContasDoContato
{
    private static readonly string[] Filtros = [FiltrosGlobais.Tenant, FiltrosGlobais.Cliente];

    private readonly AcorduDbContext _db;
    private readonly OperadoresDaOperacao _operadores;

    public ContasDoContato(AcorduDbContext db, OperadoresDaOperacao operadores)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(operadores);
        _db = db;
        _operadores = operadores;
    }

    public async Task<IReadOnlyList<Guid>> CandidatasAsync(
        Cliente cliente, Contato contato, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cliente);
        ArgumentNullException.ThrowIfNull(contato);
        // Os aceites acham também a conta de um acesso já revogado (F22-24); a ligação, a da demonstração, que não tem convite.
        var contas = await _db.ConvitesPortal.AsNoTracking()
            .Where(c => c.ClienteId == cliente.Id && c.ContatoId == contato.Id && c.AceitoEm != null && c.UsuarioId != null)
            .Select(c => c.UsuarioId!.Value)
            .ToListAsync(cancellationToken);
        if (contato.UsuarioId is { } ligada)
            contas.Add(ligada);
        return [.. contas.Distinct().Order()];
    }

    public async Task ApagarSemOutroUsoAsync(
        IReadOnlyList<Guid> candidatas, Cliente cliente, Guid contatoId, Guid? ligada, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(candidatas);
        ArgumentNullException.ThrowIfNull(cliente);
        if (candidatas.Count == 0)
            return;

        var (tenantId, clienteId) = (cliente.TenantId, cliente.Id);
        // Contato já anonimizado não é outro uso (F22-83), nem o que sobrou por causa dele na empresa dele: sessão, refresh e
        // trilha. Outro papel lá aparece nas outras colunas, menos o de indicada para a demonstração: tirada a indicação, só a
        // trilha de lá conta que houve, e por isso a demonstração fica de fora da exceção.
        var deAnonimizados = _db.ConvitesPortal
            .Where(c => _db.Clientes.Any(k => k.Contatos.Any(x => x.Id == c.ContatoId && x.AnonimizadoEm != null)));
        var soDeAnonimizado = deAnonimizados.Where(c => !_db.Tenants.Any(t => t.Id == c.TenantId && t.Demonstracao));
        // Colunas, e não um OU: o banco avalia todas, e o tempo não diz qual delas segurou a conta (F22-28). O vínculo do
        // próprio contato ainda está no banco (a revogação só o marcou). Convite aceito conta mesmo com o papel já encerrado: o
        // que a conta fez nele continua com o nome dela (F22-26).
        var contas = await _db.Users.IgnoreQueryFilters(Filtros).AsNoTracking()
            .Where(u => candidatas.Contains(u.Id))
            .Select(u => new
            {
                u.Id,
                u.Email,
                Vinculo = _db.Vinculos.Any(
                    v => v.UsuarioId == u.Id && (u.Id != ligada || v.TenantId != tenantId || v.ClienteId != clienteId)),
                Equipe = _db.ConvitesEquipe.Any(c => c.UsuarioId == u.Id),
                Portal = _db.ConvitesPortal.Any(c => c.UsuarioId == u.Id && c.ContatoId != contatoId
                    && !deAnonimizados.Any(a => a.Id == c.Id)),
                Contato = _db.Clientes.Any(c => c.Contatos.Any(x => x.UsuarioId == u.Id && x.Id != contatoId)),
                Criadora = _db.Tenants.Any(t => t.CriadoPorUsuarioId == u.Id),
                Sessao = _db.Set<SessaoConta>().Any(s => s.UsuarioId == u.Id && s.TenantAtualId != tenantId
                    && !soDeAnonimizado.Any(a => a.UsuarioId == u.Id && a.TenantId == s.TenantAtualId)),
                Refresh = _db.Set<RefreshToken>().Any(r => r.UsuarioId == u.Id && r.TenantId != tenantId
                    && !soDeAnonimizado.Any(a => a.UsuarioId == u.Id && a.TenantId == r.TenantId)),
                Aceite = _db.Set<AceiteTexto>().Any(a => a.UsuarioId == u.Id),
                // Quem foi indicado para a demonstração e já saiu dela não deixa convite nem vínculo, só a trilha de lá.
                Trilha = _db.Set<RegistroAuditoria>().Any(r => r.UsuarioId == u.Id && r.TenantId != null && r.TenantId != tenantId
                    && !soDeAnonimizado.Any(a => a.UsuarioId == u.Id && a.TenantId == r.TenantId)),
            })
            .ToListAsync(cancellationToken);

        foreach (var conta in contas)
        {
            var outroUso = conta.Vinculo || conta.Equipe || conta.Portal || conta.Contato || conta.Criadora || conta.Sessao
                || conta.Refresh || conta.Aceite || conta.Trilha || _operadores.Contem(conta.Email);
            if (!outroUso)
                await TabelasDaConta.RemoverAsync(_db, conta.Id, cancellationToken);
        }
    }
}
