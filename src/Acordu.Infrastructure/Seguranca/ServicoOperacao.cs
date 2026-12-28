using Acordu.Application.Abstractions;
using Acordu.Application.Auditoria;
using Acordu.Application.AreaOperacao;
using Acordu.Application.Autenticacao;
using Acordu.Application.Empresas;
using Acordu.Domain.Common;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Persistence.Auditoria;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Acordu.Infrastructure.Seguranca;

/// <summary>
/// Sessão de operação sobre o Identity (ADR 0014, itens 1, 2 e 6), em duas etapas (ADR 0021, item 7; F20-62 a F20-64).
/// Acontece sem tenant no contexto e não o define: só lê a conta e o segundo fator dela e grava a trilha sem tenant, como o
/// login com falha (ADR 0008, item 4). Toda recusa devolve nulo; o motivo só vai para a trilha.
/// </summary>
public sealed class ServicoOperacao : IServicoOperacao
{
    private const string MotivoBloqueado = "bloqueado";
    private const string MotivoNaoOperador = "nao-operador";
    private const string MotivoEmailNaoConfirmado = "email-nao-confirmado";

    private readonly AcorduDbContext _db;
    private readonly UserManager<Usuario> _usuarios;
    private readonly OperadoresDaOperacao _operadores;
    private readonly IOrigemRequisicao _origem;
    private readonly TimeProvider _relogio;
    private readonly CifraSegundoFator _cifra;
    private readonly IEnviadorEmail _email;
    private readonly OpcoesFornecedor _fornecedor;
    private readonly ILogger<ServicoOperacao> _logger;

    public ServicoOperacao(
        AcorduDbContext db,
        UserManager<Usuario> usuarios,
        OperadoresDaOperacao operadores,
        IOrigemRequisicao origem,
        TimeProvider relogio,
        CifraSegundoFator cifra,
        IEnviadorEmail email,
        OpcoesFornecedor fornecedor,
        ILogger<ServicoOperacao> logger)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(usuarios);
        ArgumentNullException.ThrowIfNull(operadores);
        ArgumentNullException.ThrowIfNull(origem);
        ArgumentNullException.ThrowIfNull(relogio);
        ArgumentNullException.ThrowIfNull(cifra);
        ArgumentNullException.ThrowIfNull(email);
        ArgumentNullException.ThrowIfNull(fornecedor);
        ArgumentNullException.ThrowIfNull(logger);
        _db = db;
        _usuarios = usuarios;
        _operadores = operadores;
        _origem = origem;
        _relogio = relogio;
        _cifra = cifra;
        _email = email;
        _fornecedor = fornecedor;
        _logger = logger;
    }

    public async Task<IReadOnlyList<string>> OperadoresSemContaAsync(CancellationToken cancellationToken = default)
    {
        var sem = new List<string>();
        foreach (var email in _operadores.Emails.Order(StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await _usuarios.FindByEmailAsync(email) is null)
                sem.Add(email);
        }

        return sem;
    }

    public async Task<DesafioDeLogin?> ConferirSenhaAsync(
        string? email, string? senha, CancellationToken cancellationToken = default)
    {
        // Sem operador configurado, a área não existe: nada é lido nem gravado (nem a trilha, que viraria ruído).
        if (_operadores.Vazia)
            return null;

        // Todo caminho de recusa calcula um hash de senha (o real ou o descartável), para o tempo de resposta não separar
        // e-mail sem conta, senha vazia e conta bloqueada da senha errada (segurança §5.5).
        var usuario = string.IsNullOrWhiteSpace(email) ? null : await _usuarios.FindByEmailAsync(email.Trim());
        if (usuario is null)
        {
            HashDescartavel(senha);
            return await RecusarAsync(null, "email-desconhecido");
        }

        if (string.IsNullOrEmpty(senha))
        {
            HashDescartavel(senha);
            return await RecusarAsync(usuario, "senha");
        }

        // Bloqueio e contagem de falhas do Identity valem como no login (5 falhas, 15 min; segurança §4).
        if (await _usuarios.IsLockedOutAsync(usuario))
        {
            HashDescartavel(senha);
            return await RecusarAsync(usuario, MotivoBloqueado);
        }
        if (!await _usuarios.CheckPasswordAsync(usuario, senha))
        {
            await FalhasDaConta.ContarAsync(_db, _usuarios, usuario);
            return await RecusarAsync(usuario, "senha");
        }

        if (!_operadores.Contem(usuario.Email))
            return await RecusarAsync(usuario, MotivoNaoOperador);
        if (!usuario.EmailConfirmed)
            return await RecusarAsync(usuario, MotivoEmailNaoConfirmado);
        if (await ConferenciaDoSegundoFator.LerAsync(_db, usuario.Id, cancellationToken) is not { Ligado: true })
            return await RecusarAsync(usuario, "sem-segundo-fator");

        // A senha certa não grava nada nem zera a contagem de falhas: só o código certo zera (ADR 0021, item 4). Senão, a área
        // seria um atalho para testar códigos sem bloquear.
        return ConferenciaDoSegundoFator.NovoDesafio(usuario, _relogio.GetUtcNow());

        async Task<DesafioDeLogin?> RecusarAsync(Usuario? conta, string motivo)
        {
            await FalhaAsync(conta, email, motivo);
            return null;
        }
    }

    public async Task<Guid?> AbrirSessaoAsync(
        DesafioDeLogin? desafio, string? codigo, CancellationToken cancellationToken = default)
    {
        if (_operadores.Vazia)
            return null;

        var agora = _relogio.GetUtcNow();
        var noFormato = CodigosDeRecuperacao.Classificar(codigo) is TipoDoCodigo.Aplicativo or TipoDoCodigo.Recuperacao;
        var contaId = desafio?.UsuarioId ?? Guid.Empty;
        Usuario? usuario;
        UsoDoCodigo uso;
        await using (var transacao = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            // A conta e o fator lidos já sob a trava: tentativas ao mesmo tempo passam uma de cada vez, e o bloqueio vale antes
            // de cada código conferido.
            await TravaDaConta.TravarAsync(_db, contaId, cancellationToken);
            usuario = await _usuarios.FindByIdAsync(contaId.ToString());
            var fator = await ConferenciaDoSegundoFator.LerAsync(_db, contaId, cancellationToken);
            var motivo = await MotivoAntesDoCodigoAsync(desafio, usuario, fator, agora);

            // Todo caminho confere um código, contra o fator da conta ou contra um descartável, e grava a trilha: o tempo de
            // resposta não separa as recusas (segurança §5.5). Daqui à gravação da falha, sem o token da requisição: quem
            // fecha a conexão no meio não evita a contagem.
            var vale = motivo is null && noFormato;
            var conferido = await ConferenciaDoSegundoFator.ConferirCodigoAsync(
                _db, _cifra, _logger, vale ? fator! : FatorDescartavel(agora), noFormato ? codigo : "000000", agora,
                CancellationToken.None);
            if (usuario is null || !vale || conferido is null)
            {
                // Vazio ou fora do formato não conta (F20-59; ADR 0021, item 4), mas a resposta e a trilha são as do errado.
                if (vale && usuario is not null)
                    await FalhasDaConta.ContarSobATravaAsync(_usuarios, usuario);
                await FalhaAsync(usuario, usuario?.Email, motivo ?? "codigo");
                await transacao.CommitAsync(CancellationToken.None);
                return null;
            }

            uso = await ConferenciaDoSegundoFator.UsarSobATravaAsync(_db, usuario.Id, conferido, agora, cancellationToken);
            await _usuarios.ResetAccessFailedCountAsync(usuario);
            _db.Add(RegistroAuditoria.Criar(
                null, usuario.Id, AcoesAuditoria.OperacaoSessao, null, null, null, _origem.Ip, agora));
            if (uso.Recuperacao)
            {
                _db.Add(RegistroAuditoria.Criar(
                    null,
                    usuario.Id,
                    AcoesAuditoria.ContaSegundoFatorRecuperacao,
                    "usuario",
                    usuario.Id,
                    TrilhaDeAuditoria.Serializar(new { restantes = uso.Restantes }),
                    _origem.Ip,
                    agora));
            }

            await _db.SaveChangesAsync(cancellationToken);
            await transacao.CommitAsync(cancellationToken);
        }

        if (uso.Recuperacao)
        {
            await AvisoDaConta.EnviarAsync(
                _email, _logger, usuario,
                (para, nome) => MensagensDeConta.CodigoRecuperacaoUsado(para, nome, uso.Restantes, _fornecedor));
        }

        return usuario.Id;
    }

    /// <summary>
    /// Por que a etapa do código recusa antes de olhar o código, com a conta e o fator relidos; nulo se nada a impede. O
    /// carimbo muda com a senha e com o fator (ADR 0021, item 5), então o desafio de antes não vale. A conta pode ter saído da
    /// lista ou perdido a confirmação do e-mail entre as duas etapas.
    /// </summary>
    private async Task<string?> MotivoAntesDoCodigoAsync(
        DesafioDeLogin? desafio, Usuario? usuario, SegundoFator? fator, DateTimeOffset agora)
    {
        if (desafio is null || usuario is null || agora >= desafio.ExpiraEm || fator is not { Ligado: true }
            || !ConferenciaDoSegundoFator.MesmoCarimbo(desafio.HashDoCarimbo, usuario))
        {
            return "desafio-vencido";
        }

        if (!_operadores.Contem(usuario.Email))
            return MotivoNaoOperador;
        if (!usuario.EmailConfirmed)
            return MotivoEmailNaoConfirmado;
        return await _usuarios.IsLockedOutAsync(usuario) ? MotivoBloqueado : null;
    }

    /// <summary>Um fator de conta nenhuma, para a recusa custar a mesma conferência (e as mesmas consultas) do código errado.</summary>
    private SegundoFator FatorDescartavel(DateTimeOffset agora)
    {
        var fator = SegundoFator.Novo(Guid.Empty);
        fator.PedirAtivacao(_cifra.Cifrar(Totp.NovoSegredo(), Guid.Empty), agora);
        fator.Ligar(agora, passo: 0);
        return fator;
    }

    public async Task<bool> EhOperadorAsync(Guid usuarioId, CancellationToken cancellationToken = default)
    {
        if (_operadores.Vazia || usuarioId == Guid.Empty)
            return false;
        var conta = await _db.Users.AsNoTracking()
            .Where(u => u.Id == usuarioId)
            .Select(u => new { u.Email, u.EmailConfirmed })
            .SingleOrDefaultAsync(cancellationToken);
        return conta is { EmailConfirmed: true } && _operadores.Contem(conta.Email);
    }

    /// <summary>
    /// Confere a senha digitada contra um hash fixo, gerado uma vez pelo mesmo hasher do Identity (mesmo custo do
    /// <c>CheckPasswordAsync</c>). O resultado é descartado.
    /// </summary>
    private void HashDescartavel(string? senha)
    {
        var hasher = _usuarios.PasswordHasher;
        var hash = LazyInitializer.EnsureInitialized(
            ref _hashDescartavel, () => hasher.HashPassword(ContaDescartavel, Guid.NewGuid().ToString("N")));
        _ = hasher.VerifyHashedPassword(ContaDescartavel, hash, senha ?? string.Empty);
    }

    private static readonly Usuario ContaDescartavel = new("descartavel@acordu.invalid", "Descartável");

    private static string? _hashDescartavel;

    /// <summary>Recusa: na trilha sem tenant, com o e-mail (o digitado ou, na etapa do código, o da conta) e o motivo.</summary>
    private async Task FalhaAsync(Usuario? usuario, string? email, string motivo)
    {
        var digitado = email?.Trim() ?? string.Empty;
        if (digitado.Length > LimitesTexto.Email)
            digitado = digitado[..LimitesTexto.Email];
        _db.Add(RegistroAuditoria.Criar(
            null,
            usuario?.Id,
            AcoesAuditoria.OperacaoSessaoFalha,
            null,
            null,
            TrilhaDeAuditoria.Serializar(new { email = digitado, motivo }),
            _origem.Ip,
            _relogio.GetUtcNow()));
        // Sem o token da requisição: abortar a conexão não tira a recusa da trilha.
        await _db.SaveChangesAsync(CancellationToken.None);
    }
}
