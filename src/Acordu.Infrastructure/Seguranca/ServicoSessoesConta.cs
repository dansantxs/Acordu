using Acordu.Application.Abstractions;
using Acordu.Application.Auditoria;
using Acordu.Application.Autenticacao;
using Acordu.Application.Common;
using Acordu.Domain.Exceptions;
using Acordu.Infrastructure.MultiTenancy;
using Acordu.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Infrastructure.Seguranca;

/// <summary>
/// Sessões da conta (ADR 0020; contrato §2, "Sessões da conta"; read side, "Sessões da conta"). A tabela é global: toda
/// consulta é pelo <c>UsuarioId</c> de quem pede. Os nomes das empresas e o vínculo são lidos ignorando os filtros, sempre
/// restritos às empresas das sessões da própria conta.
/// </summary>
public sealed class ServicoSessoesConta : ISessoesDaConta
{
    private static readonly string[] Filtros = [FiltrosGlobais.Tenant, FiltrosGlobais.Cliente];

    private readonly AcorduDbContext _db;
    private readonly IAuditoria _auditoria;
    private readonly TimeProvider _relogio;

    public ServicoSessoesConta(AcorduDbContext db, IAuditoria auditoria, TimeProvider relogio)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(auditoria);
        ArgumentNullException.ThrowIfNull(relogio);
        _db = db;
        _auditoria = auditoria;
        _relogio = relogio;
    }

    public Task<bool> ConferirAsync(Guid sessaoId, Guid usuarioId, Guid tenantId, CancellationToken cancellationToken = default)
    {
        var agora = _relogio.GetUtcNow();
        return _db.Set<SessaoConta>().AsNoTracking().AnyAsync(
            s => s.Id == sessaoId && s.UsuarioId == usuarioId && s.TenantAtualId == tenantId
                && s.EncerradaEm == null && s.ExpiraEm > agora,
            cancellationToken);
    }

    public async Task<IReadOnlyList<SessaoDaContaDto>> ListarAsync(
        Guid usuarioId, Guid sessaoAtualId, CancellationToken cancellationToken = default)
    {
        var agora = _relogio.GetUtcNow();
        // Só as abertas, numa empresa em que a conta tem vínculo (por construção: a junção com o vínculo da própria conta).
        var linhas = await (
            from s in _db.Set<SessaoConta>().AsNoTracking()
            where s.UsuarioId == usuarioId && s.EncerradaEm == null && s.ExpiraEm > agora
            join v in _db.Vinculos.IgnoreQueryFilters(Filtros) on new { s.UsuarioId, TenantId = s.TenantAtualId }
                equals new { v.UsuarioId, v.TenantId }
            join t in _db.Tenants.IgnoreQueryFilters(Filtros) on s.TenantAtualId equals t.Id
            orderby s.UltimoUsoEm descending, s.Id descending
            select new { s.Id, s.Navegador, s.Sistema, v.ClienteId, t.Nome, t.NomePortal, s.AbertaEm, s.UltimoUsoEm })
            .ToListAsync(cancellationToken);

        return [.. linhas.Select(l => new SessaoDaContaDto(
            l.Id,
            l.Navegador,
            l.Sistema,
            l.ClienteId is null ? SuperficieSessao.Equipe : SuperficieSessao.Portal,
            l.ClienteId is null ? l.Nome : l.NomePortal ?? l.Nome,
            l.AbertaEm,
            l.UltimoUsoEm,
            l.Id == sessaoAtualId))];
    }

    public async Task EncerrarAsync(Guid usuarioId, Guid sessaoAtualId, Guid sessaoId, CancellationToken cancellationToken = default)
    {
        var agora = _relogio.GetUtcNow();
        // De outra conta, inexistente ou já terminada: a mesma resposta (F20-30, D14).
        var existe = await _db.Set<SessaoConta>().AsNoTracking().AnyAsync(
            s => s.Id == sessaoId && s.UsuarioId == usuarioId && s.EncerradaEm == null && s.ExpiraEm > agora,
            cancellationToken);
        if (!existe)
            throw new NaoEncontradoException("Sessão não encontrada.");
        if (sessaoId == sessaoAtualId)
            throw new TransicaoInvalidaException("Para sair desta sessão, use Sair no menu.");

        await FimDeSessoes.EncerrarAsync(
            _db, s => s.Id == sessaoId && s.UsuarioId == usuarioId, agora, MotivosFimSessao.Encerramento, cancellationToken);
        _auditoria.Registrar(AcoesAuditoria.ContaSessaoEncerramento, "sessao", sessaoId);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<int> EncerrarOutrasAsync(Guid usuarioId, Guid sessaoAtualId, CancellationToken cancellationToken = default)
    {
        var agora = _relogio.GetUtcNow();
        var quantas = await FimDeSessoes.EncerrarAsync(
            _db,
            s => s.UsuarioId == usuarioId && s.Id != sessaoAtualId,
            agora,
            MotivosFimSessao.EncerramentoOutras,
            cancellationToken);
        // Refresh sem sessão (emitido pela API anterior na janela do deploy): também é outra sessão da conta, sem linha
        // na lista; revogado, ele não abre sessão na renovação.
        var semSessao = await _db.Set<RefreshToken>()
            .Where(r => r.UsuarioId == usuarioId && r.SessaoId == null && r.ConsumidoEm == null && r.RevogadoEm == null)
            .ToListAsync(cancellationToken);
        foreach (var token in semSessao)
            token.Revogar(agora);
        _auditoria.Registrar(AcoesAuditoria.ContaSessaoEncerramentoOutras, "sessao", null, new { quantas });
        await _db.SaveChangesAsync(cancellationToken);
        return quantas;
    }
}
