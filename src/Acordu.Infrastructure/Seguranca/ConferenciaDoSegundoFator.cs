using System.Security.Cryptography;
using System.Text;
using Acordu.Application.Autenticacao;
using Acordu.Application.Common;
using Acordu.Domain.Common;
using Acordu.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Acordu.Infrastructure.Seguranca;

/// <summary>O código que conferiu antes da transação: o passo do TOTP ou a linha do código de recuperação.</summary>
internal sealed record CodigoConferido(long? Passo, Guid? CodigoRecuperacaoId, byte[] SegredoLido, byte[]? Regravar);

/// <summary>
/// O que o código usado sob a trava deixou: se foi um código de recuperação, quantos ainda valem e se o fator estava ligado
/// sob a trava (<see cref="ConferenciaDoSegundoFator.CarimboMudouPorOutraAcao"/>).
/// </summary>
internal sealed record UsoDoCodigo(bool Recuperacao, int Restantes, bool Ligado)
{
    public static readonly UsoDoCodigo Desligado = new(false, 0, false);

    public static readonly UsoDoCodigo DoAplicativo = new(false, 0, true);
}

/// <summary>
/// A conferência do código do segundo fator nas ações de Minha conta (ADR 0021, itens 3, 4 e 6; design do F20, D7, D9 e
/// §1.2, "Ordem das conferências" e "Bloqueio com o segundo fator"), em duas partes:
/// <list type="number">
/// <item>Antes da transação, depois da senha certa (<see cref="ConferirDepoisDaSenhaAsync"/>): com o fator ligado, o código
/// é pedido; errado (inclusive o código do aplicativo já usado, F20-51) conta para o bloqueio, como a senha errada; só o
/// código certo zera a contagem. Sem o fator ligado, a senha certa zera, como antes do F20e.</item>
/// <item>Sob a trava da conta (<see cref="UsarSobATravaAsync"/>; <see cref="TravaDaConta"/>): o código conferido é gravado
/// como usado por <c>UPDATE</c> condicional, o último passo do TOTP (só um passo maior) ou o código de recuperação
/// (<c>usado_em IS NULL</c>). Quem perde a corrida (o mesmo código usado por outra requisição que fez commit antes, ou o
/// fator desligado e ligado de novo no meio) recebe a recusa do código incorreto, sem contar para o bloqueio (não foi
/// tentativa errada). Dois usos simultâneos do mesmo código de recuperação: um passa.</item>
/// </list>
/// Tudo pelo <c>UsuarioId</c> (tabelas globais, sem filtro).
/// </summary>
internal static partial class ConferenciaDoSegundoFator
{
    /// <summary>Quanto tempo a etapa do código vale depois da senha certa (F20-50; pergunta 10 da spec).</summary>
    public static readonly TimeSpan ValidadeDesafio = TimeSpan.FromMinutes(5);

    /// <summary>
    /// O desafio da etapa do código, do login ou da área de operação: amarrado ao carimbo de segurança de agora e com a
    /// validade em segundos inteiros, como a do token que o leva.
    /// </summary>
    public static DesafioDeLogin NovoDesafio(Usuario usuario, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        return new DesafioDeLogin(
            usuario.Id, HashDoCarimbo(usuario), DateTimeOffset.FromUnixTimeSeconds((agora + ValidadeDesafio).ToUnixTimeSeconds()));
    }

    /// <summary>O carimbo do desafio é o de agora: a senha e o segundo fator não mudaram desde a primeira etapa.</summary>
    public static bool MesmoCarimbo(string hash, Usuario usuario) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(hash), Encoding.UTF8.GetBytes(HashDoCarimbo(usuario)));

    private static string HashDoCarimbo(Usuario usuario) => TokenSeguro.Hash(usuario.SecurityStamp ?? string.Empty);

    /// <summary>
    /// O campo do código fora do formato (F20-59): <c>400</c> em <c>codigo</c>, antes de qualquer consulta, sem contar para o
    /// bloqueio. Vazio passa (quem precisa do código recusa depois, conforme o fator).
    /// </summary>
    public static void RecusarForaDoFormato(string? codigo)
    {
        if (CodigosDeRecuperacao.Classificar(codigo) == TipoDoCodigo.ForaDoFormato)
            throw ErroDeCampo.Criar(MensagensDoSegundoFator.CampoCodigo, MensagensDoSegundoFator.ForaDoFormato);
    }

    /// <summary>O fator da conta, sem rastrear; nulo se a conta nunca pediu a ativação.</summary>
    public static Task<SegundoFator?> LerAsync(AcorduDbContext db, Guid usuarioId, CancellationToken cancellationToken) =>
        db.Set<SegundoFator>().AsNoTracking().SingleOrDefaultAsync(f => f.UsuarioId == usuarioId, cancellationToken);

    /// <summary>
    /// Depois da senha certa (antes da transação): sem o fator ligado, zera a contagem de falhas e devolve nulo. Com ele,
    /// pede o código (vazio → <c>400</c> em <c>codigo</c>, sem contar), confere (errado → conta para o bloqueio e
    /// <c>400</c>) e só então zera a contagem.
    /// </summary>
    public static async Task<CodigoConferido?> ConferirDepoisDaSenhaAsync(
        AcorduDbContext db, UserManager<Usuario> usuarios, CifraSegundoFator cifra, ILogger logger, Usuario usuario,
        string? codigo, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var fator = await LerAsync(db, usuario.Id, cancellationToken);
        if (fator is not { Ligado: true })
        {
            await usuarios.ResetAccessFailedCountAsync(usuario);
            return null;
        }

        // Sem o token da requisição até a falha gravada: fechar a conexão no meio não evita a contagem.
        var conferido = await ConferirCodigoAsync(db, cifra, logger, fator, codigo, agora, CancellationToken.None);
        if (conferido is null)
        {
            await FalhasDaConta.ContarAsync(db, usuarios, usuario);
            throw ErroDeCampo.Criar(MensagensDoSegundoFator.CampoCodigo, MensagensDoSegundoFator.CodigoIncorreto);
        }

        await usuarios.ResetAccessFailedCountAsync(usuario);
        return conferido;
    }

    /// <summary>
    /// Confere o código contra o fator ligado, sem gravar nada: o TOTP no passo atual ± 1, só acima do último aceito; o de
    /// recuperação pelo hash entre os não usados da conta. Vazio → <c>400</c> (sem contar); errado → nulo.
    /// </summary>
    public static async Task<CodigoConferido?> ConferirCodigoAsync(
        AcorduDbContext db, CifraSegundoFator cifra, ILogger logger, SegundoFator fator, string? codigo, DateTimeOffset agora,
        CancellationToken cancellationToken)
    {
        var tipo = CodigosDeRecuperacao.Classificar(codigo);
        if (tipo == TipoDoCodigo.Vazio)
            throw ErroDeCampo.Criar(MensagensDoSegundoFator.CampoCodigo, MensagensDoSegundoFator.InformeOCodigo);
        if (tipo == TipoDoCodigo.ForaDoFormato)
            throw ErroDeCampo.Criar(MensagensDoSegundoFator.CampoCodigo, MensagensDoSegundoFator.ForaDoFormato);
        var segredoLido = fator.Segredo!;
        if (tipo == TipoDoCodigo.Recuperacao)
        {
            var hash = CodigosDeRecuperacao.Hash(codigo!);
            var id = await db.Set<CodigoRecuperacao>().AsNoTracking()
                .Where(c => c.UsuarioId == fator.UsuarioId && c.Hash == hash && c.UsadoEm == null)
                .Select(c => (Guid?)c.Id)
                .SingleOrDefaultAsync(cancellationToken);
            return id is null ? null : new CodigoConferido(null, id, segredoLido, null);
        }

        byte[] segredo;
        bool comAnterior;
        try
        {
            (segredo, comAnterior) = cifra.Decifrar(segredoLido, fator.UsuarioId);
        }
        catch (CryptographicException)
        {
            // Nenhuma chave da configuração abre o segredo (chave perdida ou anterior já retirada; D6): o código do
            // aplicativo não confere, e a pessoa ainda tem os códigos de recuperação. O log de erro avisa a operação (a chave
            // errada no deploy aparece logo), só com a conta: nunca o segredo, o código ou o e-mail.
            ChaveNaoAbreOSegredo(logger, fator.UsuarioId);
            return null;
        }

        var passo = Totp.Conferir(segredo, CodigosDeRecuperacao.Normalizar(codigo), agora, fator.UltimoPasso);
        if (passo is null)
            return null;
        // Cifrado com a chave anterior (rotação, D6): o código aceito regrava com a atual.
        return new CodigoConferido(passo, null, segredoLido, comAnterior ? cifra.Cifrar(segredo, fator.UsuarioId) : null);
    }

    /// <summary>
    /// Sob a trava da conta: relê se o fator está ligado e grava o código como usado. Sem o fator ligado agora (desligado
    /// no meio), nada a usar. Ligado e sem código conferido (ligado no meio) → <c>400</c> pedindo o código. O código que já
    /// não vale (usado por outra requisição, ou o segredo trocou) → <c>400</c> de código incorreto, sem contar.
    /// </summary>
    public static async Task<UsoDoCodigo> UsarSobATravaAsync(
        AcorduDbContext db, Guid usuarioId, CodigoConferido? conferido, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var ligado = await db.Set<SegundoFator>().AsNoTracking()
            .AnyAsync(f => f.UsuarioId == usuarioId && f.LigadoEm != null && f.Segredo != null, cancellationToken);
        if (!ligado)
            return UsoDoCodigo.Desligado;
        if (conferido is null)
            throw ErroDeCampo.Criar(MensagensDoSegundoFator.CampoCodigo, MensagensDoSegundoFator.InformeOCodigo);
        if (!await UsarAsync(db, usuarioId, conferido, agora, cancellationToken))
            throw ErroDeCampo.Criar(MensagensDoSegundoFator.CampoCodigo, MensagensDoSegundoFator.CodigoIncorreto);
        if (conferido.CodigoRecuperacaoId is null)
            return UsoDoCodigo.DoAplicativo;
        var restantes = await RestantesAsync(db, usuarioId, cancellationToken);
        return new UsoDoCodigo(true, restantes, true);
    }

    /// <summary>
    /// Sob a trava, nas trocas (rodada 1 da revisão do F20e): o carimbo de segurança relido difere do lido antes da transação
    /// sem que o fator tenha desligado no meio (o desligamento também muda o carimbo, e com ele o código deixa de ser
    /// preciso). O que sobra é a redefinição ou a troca de senha que fez commit antes da trava, inclusive com a mesma senha,
    /// que a conferência no hash relido não pega: a troca perde com a recusa da senha incorreta. O fator ligado no meio já
    /// recusou antes (<see cref="UsarSobATravaAsync"/>).
    /// </summary>
    public static bool CarimboMudouPorOutraAcao(string? carimboLido, Usuario relido, CodigoConferido? conferido, UsoDoCodigo uso)
    {
        ArgumentNullException.ThrowIfNull(relido);
        ArgumentNullException.ThrowIfNull(uso);
        var desligadoNoMeio = conferido is not null && !uso.Ligado;
        return !desligadoNoMeio && CarimboMudou(carimboLido, relido);
    }

    /// <summary>O carimbo de segurança relido sob a trava difere do lido antes da transação.</summary>
    public static bool CarimboMudou(string? carimboLido, Usuario relido)
    {
        ArgumentNullException.ThrowIfNull(relido);
        return !string.Equals(carimboLido, relido.SecurityStamp, StringComparison.Ordinal);
    }

    /// <summary>Quantos códigos de recuperação da conta ainda valem.</summary>
    public static Task<int> RestantesAsync(AcorduDbContext db, Guid usuarioId, CancellationToken cancellationToken) =>
        db.Set<CodigoRecuperacao>().CountAsync(c => c.UsuarioId == usuarioId && c.UsadoEm == null, cancellationToken);

    /// <summary>
    /// A gravação condicional do uso (D7, D9): o passo do TOTP só se for maior que o último aceito e o segredo for o mesmo
    /// conferido; o código de recuperação só se ainda não foi usado. Falso: outra requisição chegou antes.
    /// </summary>
    private static async Task<bool> UsarAsync(
        AcorduDbContext db, Guid usuarioId, CodigoConferido conferido, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        if (conferido.CodigoRecuperacaoId is { } id)
        {
            var quando = agora.ToUniversalTime();
            return await db.Set<CodigoRecuperacao>()
                .Where(c => c.Id == id && c.UsuarioId == usuarioId && c.UsadoEm == null)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.UsadoEm, (DateTimeOffset?)quando), cancellationToken) == 1;
        }

        var passo = conferido.Passo!.Value;
        var segredo = conferido.SegredoLido;
        var novo = conferido.Regravar ?? segredo;
        return await db.Set<SegundoFator>()
            .Where(f => f.UsuarioId == usuarioId && f.LigadoEm != null && f.Segredo == segredo
                && (f.UltimoPasso == null || f.UltimoPasso < passo))
            .ExecuteUpdateAsync(
                s => s.SetProperty(f => f.UltimoPasso, (long?)passo).SetProperty(f => f.Segredo, novo),
                cancellationToken) == 1;
    }

    /// <summary>Nenhuma chave da configuração abre o segredo (ou a ativação pendente) da conta: só o id dela no log.</summary>
    [LoggerMessage(EventId = 305, Level = LogLevel.Error,
        Message = "Segundo fator: nenhuma chave da configuração abre o segredo da conta {UsuarioId}; confira Conta__ChaveSegundoFator e a anterior.")]
    public static partial void ChaveNaoAbreOSegredo(ILogger logger, Guid usuarioId);
}
