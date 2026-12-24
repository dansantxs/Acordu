using Acordu.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Infrastructure.Seguranca;

/// <summary>
/// A contagem de falhas do bloqueio (5 falhas, 15 min; segurança §4; ADR 0021, item 4), sempre sob a
/// <see cref="TravaDaConta"/> e na conta relida. O <c>AccessFailedAsync</c> do Identity soma na conta que está em memória e
/// grava com a versão dela: de duas falhas ao mesmo tempo, a segunda só devolve um resultado de erro, e a falha não conta.
/// Com a trava, a falha seguinte espera, relê e soma.
/// </summary>
internal static class FalhasDaConta
{
    /// <summary>
    /// Conta uma falha numa transação própria (quem chama não tem transação aberta) e deixa a conta relida. Sem o token da
    /// requisição, de propósito: quem fecha a conexão antes da resposta não pode deixar de contar a falha já conhecida.
    /// </summary>
    public static async Task ContarAsync(AcorduDbContext db, UserManager<Usuario> usuarios, Usuario usuario)
    {
        var cancellationToken = CancellationToken.None;
        await using var transacao = await db.Database.BeginTransactionAsync(cancellationToken);
        await TravaDaConta.TravarAsync(db, usuario.Id, cancellationToken);
        await db.Entry(usuario).ReloadAsync(cancellationToken);
        if (db.Entry(usuario).State == EntityState.Detached)
            return;
        await ContarSobATravaAsync(usuarios, usuario);
        await transacao.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// Conta uma falha com a conta já travada e relida por quem chama. Conta que outra falha acabou de bloquear não soma de
    /// novo (a contagem recomeça depois do bloqueio). Gravação recusada é erro, nunca uma falha que deixou de contar.
    /// </summary>
    public static async Task ContarSobATravaAsync(UserManager<Usuario> usuarios, Usuario usuario)
    {
        if (await usuarios.IsLockedOutAsync(usuario))
            return;
        var resultado = await usuarios.AccessFailedAsync(usuario);
        if (!resultado.Succeeded)
        {
            throw new InvalidOperationException(
                "A falha da conta não foi contada: " + string.Join(", ", resultado.Errors.Select(e => e.Code)));
        }
    }
}
