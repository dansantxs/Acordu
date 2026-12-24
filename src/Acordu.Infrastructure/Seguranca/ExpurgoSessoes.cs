using Acordu.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Acordu.Infrastructure.Seguranca;

/// <summary>
/// Passo <c>expurgo-sessoes</c> do diário (ADR 0020, item 4; design do F20, D10): apaga as sessões da conta terminadas
/// (encerradas ou vencidas) há mais de <see cref="RetencaoDias"/> dias, com os refresh tokens delas (pela chave estrangeira),
/// e os refresh tokens consumidos, revogados ou vencidos há mais desse prazo, inclusive os antigos sem sessão, e (F20d) os
/// pedidos de troca de e-mail terminados ou vencidos há mais desse prazo, e (F20e) as ativações do segundo fator vencidas sem
/// confirmação. Tabelas globais: <c>ExecuteDelete</c> sem filtro,
/// em todas as contas.
/// </summary>
public sealed class ExpurgoSessoes
{
    public const int RetencaoDias = 30;

    private readonly IServiceScopeFactory _escopos;
    private readonly TimeProvider _relogio;

    public ExpurgoSessoes(IServiceScopeFactory escopos, TimeProvider relogio)
    {
        ArgumentNullException.ThrowIfNull(escopos);
        ArgumentNullException.ThrowIfNull(relogio);
        _escopos = escopos;
        _relogio = relogio;
    }

    /// <summary>Quantas sessões e quantos refresh tokens (fora os que saíram com a sessão) foram apagados.</summary>
    public async Task<(int Sessoes, int RefreshTokens)> ExecutarAsync(CancellationToken cancellationToken = default)
    {
        var limite = _relogio.GetUtcNow().AddDays(-RetencaoDias);
        await using var escopo = _escopos.CreateAsyncScope();
        var db = escopo.ServiceProvider.GetRequiredService<AcorduDbContext>();
        var sessoes = await db.Set<SessaoConta>()
            .Where(s => s.EncerradaEm < limite || (s.EncerradaEm == null && s.ExpiraEm < limite))
            .ExecuteDeleteAsync(cancellationToken);
        // O consumido precisa existir enquanto puder ser reapresentado (reuso, ADR 0007, item 3): passado o prazo, já venceu.
        var tokens = await db.Set<RefreshToken>()
            .Where(r => r.ConsumidoEm < limite || r.RevogadoEm < limite || r.ExpiraEm < limite)
            .ExecuteDeleteAsync(cancellationToken);
        // Pedidos de troca de e-mail terminados (confirmados, cancelados, substituídos) ou vencidos há mais do prazo (D10, F20d):
        // o endereço novo não fica além dele (política de privacidade, versão 2). Fora da contagem da resposta.
        await db.Set<TrocaEmail>()
            .Where(t => t.TerminadaEm < limite || (t.TerminadaEm == null && t.ExpiraEm < limite))
            .ExecuteDeleteAsync(cancellationToken);
        // Ativações do segundo fator que nunca foram confirmadas e venceram (D10, F20e): a linha só com o segredo pendente
        // sai; a do fator ligado nunca tem pendente (a ativação recusa quando ele está ligado). Fora da contagem da resposta.
        var ativacaoVencida = _relogio.GetUtcNow() - SegundoFator.ValidadeAtivacao;
        await db.Set<SegundoFator>()
            .Where(f => f.LigadoEm == null && (f.PendenteEm == null || f.PendenteEm < ativacaoVencida))
            .ExecuteDeleteAsync(cancellationToken);
        return (sessoes, tokens);
    }
}
