using Acordu.Application.Abstractions;
using Acordu.Application.Auditoria;
using Acordu.Application.Autenticacao;
using Acordu.Application.Common;
using Acordu.Application.Empresas;
using Acordu.Domain.Entities;
using Acordu.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Acordu.Infrastructure.Seguranca;

/// <summary>
/// A conta da pessoa em Minha conta (design do F20, D4 e §1.2): o resumo e a troca de senha. Global, como o usuário do
/// Identity: tudo pelo <c>UsuarioId</c> de quem pede. A trilha vai ao tenant da sessão de onde a pessoa agiu (o do contexto,
/// ADR 0008); o fuso do e-mail é o do calendário desse tenant, lido pelo filtro global.
/// </summary>
public sealed partial class ServicoConta : IContaDoUsuario
{
    private readonly AcorduDbContext _db;
    private readonly UserManager<Usuario> _usuarios;
    private readonly IAuditoria _auditoria;
    private readonly TimeProvider _relogio;
    private readonly IEnviadorEmail _email;
    private readonly EnderecosPublicos _enderecos;
    private readonly OpcoesFornecedor _fornecedor;
    private readonly ILogger<ServicoConta> _logger;

    public ServicoConta(
        AcorduDbContext db,
        UserManager<Usuario> usuarios,
        IAuditoria auditoria,
        TimeProvider relogio,
        IEnviadorEmail email,
        EnderecosPublicos enderecos,
        OpcoesFornecedor fornecedor,
        ILogger<ServicoConta> logger)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(usuarios);
        ArgumentNullException.ThrowIfNull(auditoria);
        ArgumentNullException.ThrowIfNull(relogio);
        ArgumentNullException.ThrowIfNull(email);
        ArgumentNullException.ThrowIfNull(enderecos);
        ArgumentNullException.ThrowIfNull(fornecedor);
        ArgumentNullException.ThrowIfNull(logger);
        _db = db;
        _usuarios = usuarios;
        _auditoria = auditoria;
        _relogio = relogio;
        _email = email;
        _enderecos = enderecos;
        _fornecedor = fornecedor;
        _logger = logger;
    }

    public async Task<ContaDto> ConsultarAsync(Guid usuarioId, CancellationToken cancellationToken = default)
    {
        var usuario = await _usuarios.FindByIdAsync(usuarioId.ToString())
            ?? throw new NaoEncontradoException("Conta não encontrada.");
        return new ContaDto(usuario.Email ?? string.Empty, usuario.EmailConfirmed);
    }

    public async Task TrocarSenhaAsync(
        Guid usuarioId, Guid sessaoAtualId, string? senhaAtual, string? senhaNova, CancellationToken cancellationToken = default)
    {
        // 1. O que não confere a senha nem conta para o bloqueio (design §1.2, "Ordem das conferências"; F20-05).
        if (string.IsNullOrEmpty(senhaAtual))
            throw ErroDeCampo.Criar(MensagensDaTrocaDeSenha.CampoSenhaAtual, MensagensDaTrocaDeSenha.InformeASenhaAtual);
        if (string.IsNullOrEmpty(senhaNova))
            throw ErroDeCampo.Criar(MensagensDaTrocaDeSenha.CampoSenhaNova, MensagensDaTrocaDeSenha.InformeASenhaNova);
        var usuario = await _usuarios.FindByIdAsync(usuarioId.ToString())
            ?? throw new NaoEncontradoException("Conta não encontrada.");
        // A mesma regra e o mesmo texto do cadastro (ServicoAutenticacao.RegistrarAsync).
        foreach (var validador in _usuarios.PasswordValidators)
        {
            if (!(await validador.ValidateAsync(_usuarios, usuario, senhaNova)).Succeeded)
            {
                throw ErroDeCampo.Criar(
                    MensagensDaTrocaDeSenha.CampoSenhaNova,
                    $"A senha precisa de ao menos {OpcoesIdentidade.TamanhoMinimoSenha} caracteres.");
            }
        }

        // 2. Bloqueio: recusa sem conferir a senha (F20-04); a sessão continua aberta.
        if (await _usuarios.IsLockedOutAsync(usuario))
            throw ErroDeCampo.Criar(MensagensDaTrocaDeSenha.CampoSenhaAtual, MensagensDaTrocaDeSenha.Bloqueada);
        // 3. Senha atual, como no login: errada conta para o bloqueio (gravado já, fora da transação; F20-03).
        if (!await _usuarios.CheckPasswordAsync(usuario, senhaAtual))
        {
            await _usuarios.AccessFailedAsync(usuario);
            throw ErroDeCampo.Criar(MensagensDaTrocaDeSenha.CampoSenhaAtual, MensagensDaTrocaDeSenha.SenhaAtualIncorreta);
        }

        await _usuarios.ResetAccessFailedCountAsync(usuario);
        // 4. A regra da ação (F20-06): a senha atual já foi conferida, então basta comparar.
        if (string.Equals(senhaAtual, senhaNova, StringComparison.Ordinal))
            throw ErroDeCampo.Criar(MensagensDaTrocaDeSenha.CampoSenhaNova, MensagensDaTrocaDeSenha.IgualAAtual);

        var agora = _relogio.GetUtcNow();
        await using (var transacao = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            // Hash novo e carimbo novo: UserManager.ChangePasswordAsync não serve, porque confere a senha de novo e zeraria
            // a contagem de falhas por conta própria (design §1.2, "Troca de senha").
            usuario.PasswordHash = _usuarios.PasswordHasher.HashPassword(usuario, senhaNova);
            await _usuarios.UpdateSecurityStampAsync(usuario);
            // Link de "esqueci minha senha" ainda pendente deixa de valer, com a resposta do link vencido (#374).
            await TokensDaConta.RevogarPendentesAsync(_db, usuarioId, FinalidadeTokenConta.RedefinicaoSenha, agora, cancellationToken);
            // As outras sessões da conta, de qualquer empresa e do portal, caem na requisição seguinte (F20-02, F20-40).
            await FimDeSessoes.EncerrarAsync(
                _db, s => s.UsuarioId == usuarioId && s.Id != sessaoAtualId, agora, MotivosFimSessao.TrocaSenha, cancellationToken);
            // Refresh sem sessão (emitido pela API anterior ao F20a): também é outra sessão da conta.
            var semSessao = await _db.Set<RefreshToken>()
                .Where(r => r.UsuarioId == usuarioId && r.SessaoId == null && r.ConsumidoEm == null && r.RevogadoEm == null)
                .ToListAsync(cancellationToken);
            foreach (var token in semSessao)
                token.Revogar(agora);
            _auditoria.Registrar(AcoesAuditoria.ContaSenhaTroca, "usuario", usuarioId);
            await _db.SaveChangesAsync(cancellationToken);
            await transacao.CommitAsync(cancellationToken);
        }

        // Depois do commit a senha já foi trocada: o aviso não usa o token da requisição (abortar a conexão agora não pode
        // calar o aviso de segurança) e nenhuma falha dele muda a resposta.
        await AvisarAsync(usuario, sessaoAtualId, agora);
    }

    /// <summary>
    /// E-mail da conta (F20-07), depois do commit, na própria requisição, fora da outbox e da guarda de só leitura (design
    /// §1.2, "E-mails da conta"). Conta em <c>.invalid</c> (fictícia) não recebe. Sem o token da requisição
    /// (<see cref="CancellationToken.None"/>): a conexão abortada depois do commit não impede o aviso. Qualquer falha (as
    /// leituras da sessão e do fuso, a montagem ou o envio, inclusive o tempo esgotado do provedor) fica no log e não muda a
    /// resposta: a senha já foi trocada.
    /// </summary>
    private async Task AvisarAsync(Usuario usuario, Guid sessaoAtualId, DateTimeOffset agora)
    {
        if (string.IsNullOrWhiteSpace(usuario.Email) || Domain.Common.Email.NuncaEntregue(usuario.Email))
            return;

        try
        {
            var sessao = await _db.Set<SessaoConta>().AsNoTracking()
                .Where(s => s.Id == sessaoAtualId)
                .Select(s => new { s.Navegador, s.Sistema })
                .SingleOrDefaultAsync(CancellationToken.None);
            var navegador = sessao is null
                ? NavegadorDaSessao.Desconhecido
                : string.IsNullOrEmpty(sessao.Sistema) ? sessao.Navegador : $"{sessao.Navegador} no {sessao.Sistema}";
            var fuso = await _db.Calendarios.AsNoTracking().Select(c => c.FusoHorario).FirstOrDefaultAsync(CancellationToken.None)
                ?? CalendarioUtil.FusoPadrao;
            var quando = TimeZoneInfo.ConvertTime(agora, TimeZoneInfo.FindSystemTimeZoneById(fuso));
            var mensagem = MensagensDeConta.SenhaTrocada(
                usuario.Email!, usuario.Nome, quando, navegador, _enderecos.EsqueciSenha(), _fornecedor);
            await _email.EnviarAsync(mensagem, CancellationToken.None);
        }
#pragma warning disable CA1031 // Falha no aviso depois do commit não pode virar erro da troca já feita.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FalhaNoEmail(_logger, MensagensDeConta.CategoriaSenhaTrocada, ex);
        }
    }

    [LoggerMessage(EventId = 303, Level = LogLevel.Warning, Message = "Falha ao enviar o e-mail '{Categoria}' da conta.")]
    private static partial void FalhaNoEmail(ILogger logger, string categoria, Exception excecao);
}
