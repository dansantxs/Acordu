using System.Security.Cryptography;
using System.Text;
using Acordu.Application.Auditoria;
using Acordu.Application.Autenticacao;
using Acordu.Application.Common;
using Acordu.Domain.Common;
using Acordu.Domain.Entities;
using Acordu.Infrastructure.Persistence.Auditoria;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Acordu.Infrastructure.Seguranca;

/// <summary>
/// O segundo fator ao entrar (F20f; ADR 0021, itens 3 a 5; design do F20, D5 e §1.2): a etapa do código do login e o código
/// no aceite de convite com conta existente. Nos dois, o código é conferido e usado sob a <see cref="TravaDaConta"/>, com a
/// conta relida: tentativas ao mesmo tempo passam uma de cada vez, então o bloqueio vale antes de cada código conferido, e
/// não só depois de todos.
/// </summary>
public sealed partial class ServicoAutenticacao
{
    /// <summary>Quanto tempo a etapa do código vale depois da senha certa (F20-50; pergunta 10 da spec).</summary>
    public static readonly TimeSpan ValidadeDesafio = TimeSpan.FromMinutes(5);

    private const string MotivoCodigo = "codigo";
    private const string MotivoDesafioVencido = "desafio-vencido";
    private const string MotivoBloqueado = "bloqueado";
    private const string MotivoSemVinculo = "sem-vinculo";
    private const string SenhaDoConviteIncorreta = "Senha incorreta. Este e-mail já tem conta no Acordu: use a senha dela.";

    public async Task<Sessao?> EntrarComCodigoAsync(
        DesafioDeLogin? desafio, string? codigo, CancellationToken cancellationToken = default)
    {
        // O que não consulta o banco nem conta para o bloqueio: o campo vazio ou fora do formato (F20-59).
        if (CodigosDeRecuperacao.Classificar(codigo) == TipoDoCodigo.Vazio)
            throw ErroDeCampo.Criar(MensagensDoSegundoFator.CampoCodigo, MensagensDoSegundoFator.InformeOCodigo);
        ConferenciaDoSegundoFator.RecusarForaDoFormato(codigo);
        // Sem a assinatura do Acordu não há conta a quem atribuir a tentativa: recusa sem trilha.
        if (desafio is null)
            return null;
        var usuario = await _usuarios.FindByIdAsync(desafio.UsuarioId.ToString());
        if (usuario is null)
            return null;
        var agora = _relogio.GetUtcNow();
        if (agora >= desafio.ExpiraEm)
            return await FalhaNoLoginAsync(usuario, usuario.Email, MotivoDesafioVencido);

        Sessao sessao;
        UsoDoCodigo uso;
        await using (var transacao = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            await TravaDaConta.TravarAsync(_db, usuario.Id, cancellationToken);
            await _db.Entry(usuario).ReloadAsync(cancellationToken);
            if (_db.Entry(usuario).State == EntityState.Detached)
                return null;

            // O carimbo muda ao trocar ou redefinir a senha e ao ligar ou desligar o fator: o desafio de antes não vale.
            var fator = await ConferenciaDoSegundoFator.LerAsync(_db, usuario.Id, cancellationToken);
            if (fator is not { Ligado: true } || !MesmoCarimbo(desafio.HashDoCarimbo, usuario))
                return await RecusarAsync(MotivoDesafioVencido);
            if (await _usuarios.IsLockedOutAsync(usuario))
                return await RecusarAsync(MotivoBloqueado);

            // Da conferência do código à gravação da falha, sem o token da requisição: quem fecha a conexão no meio não evita
            // a contagem. Antes daqui nada foi conferido, e o código certo de quem desistiu não é gasto nem abre sessão.
            var conferido = await ConferenciaDoSegundoFator.ConferirCodigoAsync(
                _db, _cifra, _logger, fator, codigo, agora, CancellationToken.None);
            if (conferido is null)
            {
                await FalhasDaConta.ContarSobATravaAsync(_usuarios, usuario);
                await RecusarAsync(MotivoCodigo);
                throw ErroDeCampo.Criar(MensagensDoSegundoFator.CampoCodigo, MensagensDoSegundoFator.CodigoIncorreto);
            }

            var vinculo = await VinculoDoLoginAsync(usuario, cancellationToken);
            if (vinculo is null)
                return await RecusarAsync(MotivoSemVinculo);

            uso = await ConferenciaDoSegundoFator.UsarSobATravaAsync(_db, usuario.Id, conferido, agora, cancellationToken);
            await _usuarios.ResetAccessFailedCountAsync(usuario);
            sessao = await AbrirNoLoginAsync(usuario, vinculo, agora, cancellationToken);
            RegistrarRecuperacao(usuario.Id, vinculo.TenantId, uso, agora);
            await _db.SaveChangesAsync(cancellationToken);
            await transacao.CommitAsync(cancellationToken);

            // A recusa vai à trilha (e a falha, à contagem) mesmo sem sessão: grava e encerra a transação.
            async Task<Sessao?> RecusarAsync(string motivo)
            {
                await FalhaNoLoginAsync(usuario, usuario.Email, motivo);
                await transacao.CommitAsync(CancellationToken.None);
                return null;
            }
        }

        await AvisarRecuperacaoAsync(usuario, uso);
        return sessao;
    }

    /// <summary>
    /// Aceite de convite com conta existente, antes da transação: bloqueio, senha (errada conta) e, com o segundo fator
    /// ligado, o código presente (F20-57). A senha certa só zera a contagem sem o fator (ADR 0021, item 4). Devolve o carimbo
    /// de segurança com que a senha conferiu.
    /// </summary>
    private async Task<string?> ConferirContaDoConviteAsync(
        Usuario usuario, string senha, string? codigo, CancellationToken cancellationToken)
    {
        if (await _usuarios.IsLockedOutAsync(usuario))
            throw new ArgumentException(MensagensDoSegundoFator.Bloqueada, nameof(senha));
        if (!await _usuarios.CheckPasswordAsync(usuario, senha))
        {
            await FalhasDaConta.ContarAsync(_db, _usuarios, usuario);
            throw new ArgumentException(SenhaDoConviteIncorreta, nameof(senha));
        }

        var fator = await ConferenciaDoSegundoFator.LerAsync(_db, usuario.Id, cancellationToken);
        if (fator is not { Ligado: true })
            await _usuarios.ResetAccessFailedCountAsync(usuario);
        else if (CodigosDeRecuperacao.Classificar(codigo) == TipoDoCodigo.Vazio)
            throw ErroDeCampo.Criar(MensagensDoSegundoFator.CampoCodigo, MensagensDoSegundoFator.InformeOCodigo);
        return usuario.SecurityStamp;
    }

    /// <summary>
    /// Na transação do aceite, antes de gravar: trava e relê a conta, confere de novo a senha no hash relido e, com o fator
    /// ligado, confere e usa o código. O código errado grava a falha (commit) e recusa; qualquer recusa depois daqui desfaz
    /// a transação inteira, e o código não é gasto. A redefinição ou a troca de senha que gravou no meio vale: recusa da
    /// senha, sem contar.
    /// </summary>
    private async Task<UsoDoCodigo> UsarContaNoConviteAsync(
        Usuario usuario, string senha, string? codigo, string? carimbo, DateTimeOffset agora, IDbContextTransaction transacao,
        CancellationToken cancellationToken)
    {
        await TravaDaConta.TravarAsync(_db, usuario.Id, cancellationToken);
        await _db.Entry(usuario).ReloadAsync(cancellationToken);
        if (_db.Entry(usuario).State == EntityState.Detached
            || usuario.PasswordHash is null
            || _usuarios.PasswordHasher.VerifyHashedPassword(usuario, usuario.PasswordHash, senha) == PasswordVerificationResult.Failed)
        {
            throw new ArgumentException(SenhaDoConviteIncorreta, nameof(senha));
        }

        // Desligado (também no meio): a senha, já conferida no hash relido, basta.
        var fator = await ConferenciaDoSegundoFator.LerAsync(_db, usuario.Id, cancellationToken);
        if (fator is not { Ligado: true })
            return UsoDoCodigo.Desligado;
        if (await _usuarios.IsLockedOutAsync(usuario))
            throw new ArgumentException(MensagensDoSegundoFator.Bloqueada, nameof(senha));
        // Vazio aqui: o fator ligou no meio; pede o código, sem contar.
        if (CodigosDeRecuperacao.Classificar(codigo) == TipoDoCodigo.Vazio)
            throw ErroDeCampo.Criar(MensagensDoSegundoFator.CampoCodigo, MensagensDoSegundoFator.InformeOCodigo);
        if (ConferenciaDoSegundoFator.CarimboMudou(carimbo, usuario))
            throw new ArgumentException(SenhaDoConviteIncorreta, nameof(senha));

        // Sem o token da requisição até a falha gravada, como na etapa do código do login.
        var conferido = await ConferenciaDoSegundoFator.ConferirCodigoAsync(
            _db, _cifra, _logger, fator, codigo, agora, CancellationToken.None);
        if (conferido is null)
        {
            await FalhasDaConta.ContarSobATravaAsync(_usuarios, usuario);
            await transacao.CommitAsync(CancellationToken.None);
            throw ErroDeCampo.Criar(MensagensDoSegundoFator.CampoCodigo, MensagensDoSegundoFator.CodigoIncorreto);
        }

        var uso = await ConferenciaDoSegundoFator.UsarSobATravaAsync(_db, usuario.Id, conferido, agora, cancellationToken);
        await _usuarios.ResetAccessFailedCountAsync(usuario);
        return uso;
    }

    private static string HashDoCarimbo(Usuario usuario) => TokenSeguro.Hash(usuario.SecurityStamp ?? string.Empty);

    private static bool MesmoCarimbo(string hash, Usuario usuario) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(hash), Encoding.UTF8.GetBytes(HashDoCarimbo(usuario)));

    /// <summary>O código de recuperação usado para entrar, na trilha do tenant em que a sessão abre (F20-69).</summary>
    private void RegistrarRecuperacao(Guid usuarioId, Guid tenantId, UsoDoCodigo uso, DateTimeOffset agora)
    {
        if (!uso.Recuperacao)
            return;
        _db.Add(RegistroAuditoria.Criar(
            tenantId,
            usuarioId,
            AcoesAuditoria.ContaSegundoFatorRecuperacao,
            "usuario",
            usuarioId,
            TrilhaDeAuditoria.Serializar(new { restantes = uso.Restantes }),
            _origem.Ip,
            agora));
    }

    /// <summary>
    /// Depois do commit, o e-mail do código de recuperação usado, com quantos restam (F20-52): sem o token da requisição e
    /// sem mudar a resposta se falhar (a sessão já abriu). Conta em <c>.invalid</c> não recebe.
    /// </summary>
    private async Task AvisarRecuperacaoAsync(Usuario usuario, UsoDoCodigo uso)
    {
        if (!uso.Recuperacao || string.IsNullOrWhiteSpace(usuario.Email) || Domain.Common.Email.NuncaEntregue(usuario.Email))
            return;
        try
        {
            await _email.EnviarAsync(
                MensagensDeConta.CodigoRecuperacaoUsado(usuario.Email, usuario.Nome, uso.Restantes, _fornecedor),
                CancellationToken.None);
        }
#pragma warning disable CA1031 // Falha no aviso depois do commit não pode virar erro da entrada já feita.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FalhaNoEmail(_logger, MensagensDeConta.CategoriaCodigoRecuperacaoUsado, ex);
        }
    }
}
