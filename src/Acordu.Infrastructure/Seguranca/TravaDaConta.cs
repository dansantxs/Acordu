using Acordu.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Acordu.Infrastructure.Seguranca;

/// <summary>
/// A trava da conta (F20d, rodada 3 da revisão): <c>SELECT … FOR UPDATE</c> na linha de <c>usuarios</c>, dentro da
/// transação de quem chama, antes de gravar qualquer outra coisa da conta.
/// <para>
/// Ordem única de travas das transações que mudam a conta: <c>tenants</c> (a liberação do envio das empresas criadas,
/// <see cref="EmpresasDaConta.LiberarCriadasAsync"/>, quando houver), depois a linha de <c>usuarios</c> (este método),
/// e só então o resto (<c>tokens_conta</c>, <c>trocas_email</c>, <c>sessoes_conta</c>, <c>refresh_tokens</c>,
/// <c>segundos_fatores</c>, <c>codigos_recuperacao</c>, a trilha).
/// Quem segura a conta segura todo o resto dela; quem chega depois espera inteiro na conta, sem segurar nada que a primeira
/// ainda vá pedir, e não há ciclo (o <c>40P01</c> que a revisão reproduziu entre a troca de senha e a confirmação da troca
/// de e-mail: o <c>SaveChanges</c> ordena os comandos pelo nome da tabela, e <c>trocas_email</c> vinha antes de
/// <c>usuarios</c>). Seguem a ordem: a troca de senha em Minha conta, a redefinição pelo link, a confirmação do e-mail, a
/// confirmação da troca de e-mail, a renovação da sessão e a troca de empresa (estas duas atualizam o refresh e a sessão,
/// que a senha nova também encerra, e o último tenant do usuário), o pedido de troca de e-mail (rodada 5) e, desde o F20e,
/// as quatro ações do segundo fator (ativação, confirmação, desligamento e códigos novos, <see cref="ServicoSegundoFator"/>)
/// e as trocas de senha e de e-mail com o código (<c>segundos_fatores</c> e <c>codigos_recuperacao</c> depois da conta,
/// <see cref="ConferenciaDoSegundoFator.UsarSobATravaAsync"/>). Desde o F20f, também a etapa do código do login e o aceite
/// de convite com conta existente (o código e a contagem de falhas depois da conta) e toda falha contada para o bloqueio
/// (<see cref="FalhasDaConta"/>). Desde o F20h, a etapa do código da área de operação (<see cref="ServicoOperacao"/>) e o
/// desligamento do segundo fator de uma conta pela área (<see cref="SegundoFatorDasContas"/>). Desde o F22b, a
/// anonimização de contato com acesso ao portal (<see cref="TravaDaContaNaUnidade"/>), que desde o F22c trava todas as
/// contas que o contato usou, em ordem de Id, e apaga a que não tem outro uso (<see cref="ContasDoContato"/>). Caminho novo
/// que atualize a conta e outra linha que já existe dela na mesma transação chama este método logo depois da liberação das
/// empresas (ou no início, sem ela). O cadastro e o aceite de convite com conta nova não travam: a conta é da própria
/// transação, e ninguém mais a vê. O logout grava só o refresh e a sessão, na mesma ordem de tabelas da troca de senha.
/// </para>
/// <para>
/// A conta pode sumir (F22c), e as tabelas dela não têm chave estrangeira para <c>usuarios</c>: caminho que <b>inclui</b> linha
/// da conta, ou que a liga a algo (sessão do login, token, vínculo, indicação para a demonstração), também trava e a relê, e
/// recusa se ela não existe mais. Por isso o login sem segundo fator e a emissão de token travam.
/// </para>
/// <para>
/// A trava não basta para quem decidiu algo pela conta antes dela: a troca de senha (rodada 4 da revisão) e o pedido de
/// troca de e-mail (rodada 5) conferem a senha de novo no hash relido, e perdem para a redefinição ou a troca de senha que
/// fez commit antes. Desde o F20e, elas e as ações do segundo fator comparam também o carimbo de segurança relido com o
/// lido antes da transação (a redefinição com a mesma senha; a confirmação, que não tem senha).
/// </para>
/// <para>
/// Depois da trava, quem chama relê o que decidiu antes dela (o usuário, o token, o pedido): em READ COMMITTED só um comando
/// posterior à trava vê o que a transação que a segurava gravou.
/// </para>
/// </summary>
internal static class TravaDaConta
{
    public static async Task TravarAsync(AcorduDbContext db, Guid usuarioId, CancellationToken cancellationToken) =>
        await db.Database.ExecuteSqlAsync($"SELECT id FROM usuarios WHERE id = {usuarioId} FOR UPDATE", cancellationToken);

    /// <summary>
    /// O <c>40P01</c> do Postgres em qualquer ponto da cadeia (o EF o embrulha em <see cref="DbUpdateException"/> e, pela
    /// estratégia de execução, em <see cref="InvalidOperationException"/> de falha transitória).
    /// </summary>
    public static bool Impasse(Exception excecao)
    {
        for (var atual = excecao; atual is not null; atual = atual.InnerException)
        {
            if (atual is PostgresException { SqlState: PostgresErrorCodes.DeadlockDetected })
                return true;
        }

        return false;
    }
}
