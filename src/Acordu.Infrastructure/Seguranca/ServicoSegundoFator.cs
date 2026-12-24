using System.Security.Cryptography;
using Acordu.Application.Abstractions;
using Acordu.Application.Auditoria;
using Acordu.Application.Autenticacao;
using Acordu.Application.Common;
using Acordu.Application.Empresas;
using Acordu.Domain.Exceptions;
using Acordu.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Acordu.Infrastructure.Seguranca;

/// <summary>
/// O segundo fator da conta em Minha conta (ADR 0021; design do F20, D6, D7, D9 e §1.2; F20e): ligar, confirmar, desligar e
/// gerar códigos novos. Global como a conta: tudo pelo <c>UsuarioId</c> de quem pede, nas tabelas <c>segundos_fatores</c> e
/// <c>codigos_recuperacao</c> (sem filtro). Toda transação trava a conta primeiro (<see cref="TravaDaConta"/>, a ordem única
/// de travas) e relê depois da trava o que decidiu antes: o usuário (a senha conferida de novo no hash relido, como na
/// troca de senha), o fator e o código (<see cref="ConferenciaDoSegundoFator.UsarSobATravaAsync"/>). A trilha vai ao tenant
/// da sessão (<see cref="IAuditoria"/>); os e-mails da conta saem depois do commit, sem o token da requisição.
/// </summary>
public sealed partial class ServicoSegundoFator : ISegundoFatorDaConta
{
    private readonly AcorduDbContext _db;
    private readonly UserManager<Usuario> _usuarios;
    private readonly CifraSegundoFator _cifra;
    private readonly IAuditoria _auditoria;
    private readonly TimeProvider _relogio;
    private readonly IEnviadorEmail _email;
    private readonly OpcoesFornecedor _fornecedor;
    private readonly ILogger<ServicoSegundoFator> _logger;

    public ServicoSegundoFator(
        AcorduDbContext db,
        UserManager<Usuario> usuarios,
        CifraSegundoFator cifra,
        IAuditoria auditoria,
        TimeProvider relogio,
        IEnviadorEmail email,
        OpcoesFornecedor fornecedor,
        ILogger<ServicoSegundoFator> logger)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(usuarios);
        ArgumentNullException.ThrowIfNull(cifra);
        ArgumentNullException.ThrowIfNull(auditoria);
        ArgumentNullException.ThrowIfNull(relogio);
        ArgumentNullException.ThrowIfNull(email);
        ArgumentNullException.ThrowIfNull(fornecedor);
        ArgumentNullException.ThrowIfNull(logger);
        _db = db;
        _usuarios = usuarios;
        _cifra = cifra;
        _auditoria = auditoria;
        _relogio = relogio;
        _email = email;
        _fornecedor = fornecedor;
        _logger = logger;
    }

    public async Task<AtivacaoSegundoFatorDto> AtivarAsync(
        Guid usuarioId, string? senha, CancellationToken cancellationToken = default)
    {
        // 1. Corpo (sem contar); 2. bloqueio; 3. senha (conta); 4. a regra da ação: já ligado.
        if (string.IsNullOrEmpty(senha))
            throw ErroDeCampo.Criar(MensagensDoSegundoFator.CampoSenha, MensagensDoSegundoFator.InformeASenha);
        var usuario = await ContaAsync(usuarioId);
        await ConferirSenhaAsync(usuario, senha);
        var fator = await ConferenciaDoSegundoFator.LerAsync(_db, usuarioId, cancellationToken);
        if (fator is { Ligado: true })
            throw new TransicaoInvalidaException(MensagensDoSegundoFator.JaLigado);
        // Sem o fator ligado, a senha certa zera a contagem, como o login de hoje (ADR 0021, item 4, só vale com ele ligado).
        await _usuarios.ResetAccessFailedCountAsync(usuario);

        var agora = _relogio.GetUtcNow();
        var segredo = Totp.NovoSegredo();
        var carimbo = usuario.SecurityStamp;
        await using (var transacao = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            await TravarERelerAsync(usuario, senha, cancellationToken);
            // Lido depois da trava: outra ativação da mesma conta que fez commit no meio já criou a linha, e esta a
            // substitui; a confirmação que ligou no meio faz esta recusar.
            var atual = await _db.Set<SegundoFator>().SingleOrDefaultAsync(f => f.UsuarioId == usuarioId, cancellationToken);
            if (atual is { Ligado: true })
                throw new TransicaoInvalidaException(MensagensDoSegundoFator.JaLigado);
            RecusarSeOCarimboMudou(carimbo, usuario);
            if (atual is null)
            {
                atual = SegundoFator.Novo(usuarioId);
                _db.Add(atual);
            }

            atual.PedirAtivacao(_cifra.Cifrar(segredo, usuarioId), agora);
            await _db.SaveChangesAsync(cancellationToken);
            await transacao.CommitAsync(cancellationToken);
        }

        var chave = Totp.Base32(segredo);
        return new AtivacaoSegundoFatorDto(chave, Totp.Uri(chave, usuario.Email ?? string.Empty));
    }

    public async Task<CodigosRecuperacaoDto> ConfirmarAsync(
        Guid usuarioId, string? codigo, CancellationToken cancellationToken = default)
    {
        // Só o código do aplicativo confirma: é ele que prova que o aplicativo leu o QR. Errado não conta para o bloqueio
        // (design §1.2): o segredo ainda não protege nada.
        var tipo = CodigosDeRecuperacao.Classificar(codigo);
        if (tipo == TipoDoCodigo.Vazio)
            throw ErroDeCampo.Criar(MensagensDoSegundoFator.CampoCodigo, MensagensDoSegundoFator.InformeOCodigo);
        if (tipo != TipoDoCodigo.Aplicativo)
            throw ErroDeCampo.Criar(MensagensDoSegundoFator.CampoCodigo, MensagensDoSegundoFator.SoDoAplicativo);
        var usuario = await ContaAsync(usuarioId);
        // O carimbo de quando a confirmação começou: a redefinição ou a troca de senha que faz commit no meio o muda.
        var carimbo = usuario.SecurityStamp;
        var agora = _relogio.GetUtcNow();
        var fator = await ConferenciaDoSegundoFator.LerAsync(_db, usuarioId, cancellationToken);
        if (fator is null || fator.Ligado || !fator.AtivacaoPendente(agora))
            throw new TransicaoInvalidaException(fator is { Ligado: true } ? MensagensDoSegundoFator.JaLigado : MensagensDoSegundoFator.SemAtivacao);
        var pendente = fator.SegredoPendente!;
        byte[] segredo;
        try
        {
            (segredo, _) = _cifra.Decifrar(pendente, usuarioId);
        }
        catch (CryptographicException)
        {
            // A chave girou e a anterior saiu antes da confirmação: a ativação recomeça. O log de erro avisa a operação.
            ConferenciaDoSegundoFator.ChaveNaoAbreOSegredo(_logger, usuarioId);
            throw new TransicaoInvalidaException(MensagensDoSegundoFator.SemAtivacao);
        }

        var passo = Totp.Conferir(segredo, CodigosDeRecuperacao.Normalizar(codigo), agora, null)
            ?? throw ErroDeCampo.Criar(MensagensDoSegundoFator.CampoCodigo, MensagensDoSegundoFator.CodigoIncorreto);

        IReadOnlyList<string> codigos;
        await using (var transacao = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            await TravaDaConta.TravarAsync(_db, usuarioId, cancellationToken);
            await _db.Entry(usuario).ReloadAsync(cancellationToken);
            if (_db.Entry(usuario).State == EntityState.Detached)
                throw new NaoEncontradoException("Conta não encontrada.");
            // Relido depois da trava: outra confirmação que ligou no meio, ou um pedido novo que trocou o QR, faz esta
            // recusar (o código conferiu com um segredo que já não é o pendente).
            var atual = await _db.Set<SegundoFator>().SingleOrDefaultAsync(f => f.UsuarioId == usuarioId, cancellationToken);
            if (atual is null || atual.Ligado || !atual.AtivacaoPendente(agora)
                || !atual.SegredoPendente!.AsSpan().SequenceEqual(pendente))
            {
                throw new TransicaoInvalidaException(atual is { Ligado: true } ? MensagensDoSegundoFator.JaLigado : MensagensDoSegundoFator.SemAtivacao);
            }

            // O carimbo relido (rodada 1 da revisão): a redefinição ou a troca de senha que fez commit entre o começo desta
            // confirmação e a trava faz esta confirmação não ligar, sem gravar nada, com a recusa da ativação que não vale
            // mais. Só a que concorre com a confirmação: a senha mudada antes dela não apaga o SegredoPendente, e a ativação
            // continua valendo até os 15 minutos para quem entrar com a senha nova.
            if (ConferenciaDoSegundoFator.CarimboMudou(carimbo, usuario))
                throw new TransicaoInvalidaException(MensagensDoSegundoFator.SemAtivacao);

            atual.Ligar(agora, passo);
            codigos = await TrocarCodigosAsync(usuarioId, agora, cancellationToken);
            // O carimbo muda ao ligar (design §1.2, "Desafio"; ADR 0021, item 5): os desafios de login abertos deixam de valer.
            await _usuarios.UpdateSecurityStampAsync(usuario);
            _auditoria.Registrar(AcoesAuditoria.ContaSegundoFatorAtivacao, "usuario", usuarioId);
            await _db.SaveChangesAsync(cancellationToken);
            await transacao.CommitAsync(cancellationToken);
        }

        await AvisarAsync(usuario, (email, nome) => MensagensDeConta.SegundoFatorLigado(email, nome, _fornecedor));
        return new CodigosRecuperacaoDto(codigos);
    }

    public async Task DesligarAsync(
        Guid usuarioId, string? senha, string? codigo, CancellationToken cancellationToken = default)
    {
        var usuario = await ConferirSenhaECodigoAsync(usuarioId, senha, codigo, cancellationToken);
        var agora = _relogio.GetUtcNow();
        var carimbo = usuario.Conta.SecurityStamp;
        await using (var transacao = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            var conferido = usuario.Conferido;
            await TravarERelerAsync(usuario.Conta, senha!, cancellationToken);
            await UsarOuRecusarAsync(usuarioId, conferido, agora, cancellationToken);
            RecusarSeOCarimboMudou(carimbo, usuario.Conta);
            // O fator e os códigos saem: a próxima entrada é só com a senha e nenhum código de recuperação vale (F20-54).
            await _db.Set<CodigoRecuperacao>().Where(c => c.UsuarioId == usuarioId).ExecuteDeleteAsync(cancellationToken);
            await _db.Set<SegundoFator>().Where(f => f.UsuarioId == usuarioId).ExecuteDeleteAsync(cancellationToken);
            await _usuarios.UpdateSecurityStampAsync(usuario.Conta);
            _auditoria.Registrar(AcoesAuditoria.ContaSegundoFatorDesativacao, "usuario", usuarioId);
            await _db.SaveChangesAsync(cancellationToken);
            await transacao.CommitAsync(cancellationToken);
        }

        await AvisarAsync(usuario.Conta, (email, nome) => MensagensDeConta.SegundoFatorDesligado(email, nome, _fornecedor));
    }

    public async Task<CodigosRecuperacaoDto> GerarCodigosAsync(
        Guid usuarioId, string? senha, string? codigo, CancellationToken cancellationToken = default)
    {
        var usuario = await ConferirSenhaECodigoAsync(usuarioId, senha, codigo, cancellationToken);
        var agora = _relogio.GetUtcNow();
        var carimbo = usuario.Conta.SecurityStamp;
        IReadOnlyList<string> codigos;
        await using (var transacao = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            await TravarERelerAsync(usuario.Conta, senha!, cancellationToken);
            await UsarOuRecusarAsync(usuarioId, usuario.Conferido, agora, cancellationToken);
            RecusarSeOCarimboMudou(carimbo, usuario.Conta);
            // Os anteriores deixam de valer, inclusive o de recuperação usado para confirmar (F20-53).
            codigos = await TrocarCodigosAsync(usuarioId, agora, cancellationToken);
            _auditoria.Registrar(AcoesAuditoria.ContaSegundoFatorCodigos, "usuario", usuarioId);
            await _db.SaveChangesAsync(cancellationToken);
            await transacao.CommitAsync(cancellationToken);
        }

        return new CodigosRecuperacaoDto(codigos);
    }

    /// <summary>
    /// Desligar e gerar códigos (design §1.2, "Ordem das conferências"): o que não consulta o banco (senha vazia, código
    /// vazio ou fora do formato: <c>400</c> sem contar) → bloqueio → senha (conta) → a regra da ação (sem o fator ligado:
    /// <c>422</c>) → código (errado conta; só o certo zera a contagem).
    /// </summary>
    private async Task<(Usuario Conta, CodigoConferido Conferido)> ConferirSenhaECodigoAsync(
        Guid usuarioId, string? senha, string? codigo, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(senha))
            throw ErroDeCampo.Criar(MensagensDoSegundoFator.CampoSenha, MensagensDoSegundoFator.InformeASenha);
        var tipo = CodigosDeRecuperacao.Classificar(codigo);
        if (tipo == TipoDoCodigo.Vazio)
            throw ErroDeCampo.Criar(MensagensDoSegundoFator.CampoCodigo, MensagensDoSegundoFator.InformeOCodigo);
        ConferenciaDoSegundoFator.RecusarForaDoFormato(codigo);
        var usuario = await ContaAsync(usuarioId);
        await ConferirSenhaAsync(usuario, senha);
        var fator = await ConferenciaDoSegundoFator.LerAsync(_db, usuarioId, cancellationToken);
        if (fator is not { Ligado: true })
        {
            await _usuarios.ResetAccessFailedCountAsync(usuario);
            throw new TransicaoInvalidaException(MensagensDoSegundoFator.NaoLigado);
        }

        var conferido = await ConferenciaDoSegundoFator.ConferirDepoisDaSenhaAsync(
            _db, _usuarios, _cifra, _logger, usuario, codigo, _relogio.GetUtcNow(), cancellationToken);
        // Conferido não é nulo: o fator estava ligado (sem ele, a conferência devolve nulo e esta ação já recusou acima).
        return (usuario, conferido ?? throw new TransicaoInvalidaException(MensagensDoSegundoFator.NaoLigado));
    }

    /// <summary>Bloqueio (recusa sem conferir) e senha (errada conta para o bloqueio), como no login.</summary>
    private async Task ConferirSenhaAsync(Usuario usuario, string senha)
    {
        if (await _usuarios.IsLockedOutAsync(usuario))
            throw ErroDeCampo.Criar(MensagensDoSegundoFator.CampoSenha, MensagensDoSegundoFator.Bloqueada);
        if (!await _usuarios.CheckPasswordAsync(usuario, senha))
        {
            await FalhasDaConta.ContarAsync(_db, _usuarios, usuario);
            throw ErroDeCampo.Criar(MensagensDoSegundoFator.CampoSenha, MensagensDoSegundoFator.SenhaIncorreta);
        }
    }

    /// <summary>
    /// A conta travada (ordem única de travas) e relida, com a senha conferida de novo no hash relido: a redefinição pelo
    /// link ou a troca de senha que fez commit entre a conferência e a trava vale, e esta ação recebe a recusa da senha
    /// incorreta, sem contar para o bloqueio nem gravar nada (como a troca de senha, rodada 4 do F20d).
    /// </summary>
    private async Task TravarERelerAsync(Usuario usuario, string senha, CancellationToken cancellationToken)
    {
        await TravaDaConta.TravarAsync(_db, usuario.Id, cancellationToken);
        await _db.Entry(usuario).ReloadAsync(cancellationToken);
        if (_db.Entry(usuario).State == EntityState.Detached)
            throw new NaoEncontradoException("Conta não encontrada.");
        if (usuario.PasswordHash is null
            || _usuarios.PasswordHasher.VerifyHashedPassword(usuario, usuario.PasswordHash, senha) == PasswordVerificationResult.Failed)
        {
            throw ErroDeCampo.Criar(MensagensDoSegundoFator.CampoSenha, MensagensDoSegundoFator.SenhaIncorreta);
        }
    }

    /// <summary>
    /// Sob a trava, depois das releituras do fator e do código (rodada 1 da revisão): o carimbo de segurança relido difere do
    /// lido antes da transação. Ligar e desligar também o mudam, mas já recusaram antes (já ligado, não ligado, código que
    /// não vale com o segredo novo); o que sobra é a redefinição ou a troca de senha que fez commit antes da trava, inclusive
    /// com a mesma senha (que a conferência no hash relido não pega). A ação perde com a recusa da senha incorreta, como na
    /// troca de senha, sem contar para o bloqueio e sem gravar nada.
    /// </summary>
    private static void RecusarSeOCarimboMudou(string? carimbo, Usuario relido)
    {
        if (ConferenciaDoSegundoFator.CarimboMudou(carimbo, relido))
            throw ErroDeCampo.Criar(MensagensDoSegundoFator.CampoSenha, MensagensDoSegundoFator.SenhaIncorreta);
    }

    /// <summary>Sob a trava: o fator desligado no meio → <c>422</c>; o código usado por outra requisição → <c>400</c>.</summary>
    private async Task UsarOuRecusarAsync(
        Guid usuarioId, CodigoConferido conferido, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var ligado = await _db.Set<SegundoFator>().AsNoTracking()
            .AnyAsync(f => f.UsuarioId == usuarioId && f.LigadoEm != null && f.Segredo != null, cancellationToken);
        if (!ligado)
            throw new TransicaoInvalidaException(MensagensDoSegundoFator.NaoLigado);
        await ConferenciaDoSegundoFator.UsarSobATravaAsync(_db, usuarioId, conferido, agora, cancellationToken);
    }

    /// <summary>Apaga os códigos de recuperação da conta e grava os novos; devolve os novos em claro (mostrados uma vez).</summary>
    private async Task<IReadOnlyList<string>> TrocarCodigosAsync(
        Guid usuarioId, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await _db.Set<CodigoRecuperacao>().Where(c => c.UsuarioId == usuarioId).ExecuteDeleteAsync(cancellationToken);
        var (registros, codigos) = CodigoRecuperacao.Gerar(usuarioId, agora);
        _db.AddRange(registros);
        return codigos;
    }

    private async Task<Usuario> ContaAsync(Guid usuarioId) =>
        await _usuarios.FindByIdAsync(usuarioId.ToString()) ?? throw new NaoEncontradoException("Conta não encontrada.");

    /// <summary>
    /// E-mail da conta depois do commit (design §1.2, "E-mails da conta"): na requisição, fora da outbox e da guarda de só
    /// leitura, sem o token da requisição; conta em <c>.invalid</c> não recebe; falha fica no log (evento 303) e não muda a
    /// resposta.
    /// </summary>
    private async Task AvisarAsync(Usuario usuario, Func<string, string, MensagemEmail> mensagem)
    {
        if (string.IsNullOrWhiteSpace(usuario.Email) || Domain.Common.Email.NuncaEntregue(usuario.Email))
            return;
        var texto = mensagem(usuario.Email, usuario.Nome);
        try
        {
            await _email.EnviarAsync(texto, CancellationToken.None);
        }
#pragma warning disable CA1031 // Falha no aviso depois do commit não pode virar erro da ação já feita.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FalhaNoEmail(_logger, texto.Categoria, ex);
        }
    }

    [LoggerMessage(EventId = 303, Level = LogLevel.Warning, Message = "Falha ao enviar o e-mail '{Categoria}' da conta.")]
    private static partial void FalhaNoEmail(ILogger logger, string categoria, Exception excecao);
}
