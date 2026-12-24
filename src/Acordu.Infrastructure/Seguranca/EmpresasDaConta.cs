using Acordu.Infrastructure.MultiTenancy;
using Acordu.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Infrastructure.Seguranca;

/// <summary>
/// O que a conta (global) precisa saber das empresas dela fora do contexto de uma empresa: rotas públicas da conta (os links
/// de confirmação) ou a confirmação feita de dentro de outra empresa. Sempre restrito ao <c>UsuarioId</c> que o token da
/// conta provou (convenções §1, exceção do F9a).
/// </summary>
internal static class EmpresasDaConta
{
    private static readonly string[] Filtros = [FiltrosGlobais.Tenant, FiltrosGlobais.Cliente];

    /// <summary>
    /// O e-mail do criador ficou confirmado: a empresa dele passa a enviar a terceiros (RF-AUT-06; spec do F9, decisão 2) e
    /// sai do expurgo do cadastro abandonado (RF-AUT-07). Atualização direta, fora do rastreamento: a rota é pública (ou o
    /// contexto é de outra empresa do usuário), e a condição já restringe às empresas que ele criou e que ainda não foram
    /// liberadas, o que a torna idempotente.
    /// </summary>
    public static async Task LiberarCriadasAsync(
        AcorduDbContext db, Guid usuarioId, DateTimeOffset agora, CancellationToken cancellationToken) =>
        await db.Tenants.IgnoreQueryFilters(Filtros)
            .Where(t => t.CriadoPorUsuarioId == usuarioId && t.EnvioLiberadoEm == null)
            .ExecuteUpdateAsync(t => t.SetProperty(x => x.EnvioLiberadoEm, (DateTimeOffset?)agora), cancellationToken);

    /// <summary>
    /// O tenant em que o login da conta abre (o último usado, se a conta ainda tem vínculo nele; senão o primeiro vínculo),
    /// para a trilha das ações da conta feitas por um link, sem sessão (F20-72). Sem vínculo nenhum, nulo (trilha sem tenant).
    /// </summary>
    public static async Task<Guid?> TenantDoLoginAsync(
        AcorduDbContext db, Guid usuarioId, Guid? ultimoTenantId, CancellationToken cancellationToken)
    {
        var tenants = await db.Vinculos.IgnoreQueryFilters(Filtros)
            .Where(v => v.UsuarioId == usuarioId)
            .OrderBy(v => v.Id) // Ids v7: ordem de criação, como no login
            .Select(v => v.TenantId)
            .ToListAsync(cancellationToken);
        return tenants.Contains(ultimoTenantId ?? Guid.Empty) ? ultimoTenantId : tenants.Count > 0 ? tenants[0] : null;
    }
}
