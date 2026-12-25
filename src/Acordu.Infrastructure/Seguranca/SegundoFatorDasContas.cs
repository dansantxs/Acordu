using Acordu.Application.Abstractions;
using Acordu.Application.AreaOperacao;
using Acordu.Application.Auditoria;
using Acordu.Application.Autenticacao;
using Acordu.Application.Common;
using Acordu.Application.Empresas;
using Acordu.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Acordu.Infrastructure.Seguranca;

/// <summary>
/// O desligamento do segundo fator pela área de operação (F20-65, F20-66; ADR 0021, item 8). Lê só a conta e o fator dela, que
/// são globais, e faz o mesmo que o desligamento em Minha conta (<see cref="ServicoSegundoFator"/>), sem a senha e o código:
/// sob a <see cref="TravaDaConta"/>, com a conta e o fator relidos depois dela.
/// </summary>
public sealed class SegundoFatorDasContas : ISegundoFatorDasContas
{
    private readonly AcorduDbContext _db;
    private readonly UserManager<Usuario> _usuarios;
    private readonly ITrilhaDaOperacao _trilha;
    private readonly IEnviadorEmail _email;
    private readonly OpcoesFornecedor _fornecedor;
    private readonly ILogger<SegundoFatorDasContas> _logger;

    public SegundoFatorDasContas(
        AcorduDbContext db,
        UserManager<Usuario> usuarios,
        ITrilhaDaOperacao trilha,
        IEnviadorEmail email,
        OpcoesFornecedor fornecedor,
        ILogger<SegundoFatorDasContas> logger)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(usuarios);
        ArgumentNullException.ThrowIfNull(trilha);
        ArgumentNullException.ThrowIfNull(email);
        ArgumentNullException.ThrowIfNull(fornecedor);
        ArgumentNullException.ThrowIfNull(logger);
        _db = db;
        _usuarios = usuarios;
        _trilha = trilha;
        _email = email;
        _fornecedor = fornecedor;
        _logger = logger;
    }

    public async Task DesligarAsync(string? email, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email))
            throw Recusa(MensagensDoDesligamento.InformeOEmail);
        var procurado = Domain.Common.Email.Normalizar(email, MensagensDoDesligamento.CampoEmail);
        var usuario = await _usuarios.FindByEmailAsync(procurado) ?? throw Recusa(MensagensDoDesligamento.SemConta);

        await using (var transacao = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            await TravaDaConta.TravarAsync(_db, usuario.Id, cancellationToken);
            await _db.Entry(usuario).ReloadAsync(cancellationToken);
            // A conta apagada ou que trocou de e-mail no meio já não é a deste e-mail.
            if (_db.Entry(usuario).State == EntityState.Detached
                || usuario.NormalizedEmail != _usuarios.NormalizeEmail(procurado))
            {
                throw Recusa(MensagensDoDesligamento.SemConta);
            }

            if (await ConferenciaDoSegundoFator.LerAsync(_db, usuario.Id, cancellationToken) is not { Ligado: true })
                throw Recusa(MensagensDoDesligamento.SemSegundoFator);
            await _db.Set<CodigoRecuperacao>().Where(c => c.UsuarioId == usuario.Id).ExecuteDeleteAsync(cancellationToken);
            await _db.Set<SegundoFator>().Where(f => f.UsuarioId == usuario.Id).ExecuteDeleteAsync(cancellationToken);
            // O carimbo novo invalida os desafios abertos, do login e da área (ADR 0021, item 5).
            await _usuarios.UpdateSecurityStampAsync(usuario);
            _trilha.Registrar(AcoesAuditoria.OperacaoContaSegundoFatorDesligamento, "usuario", usuario.Id);
            await _db.SaveChangesAsync(cancellationToken);
            await transacao.CommitAsync(cancellationToken);
        }

        await AvisoDaConta.EnviarAsync(
            _email, _logger, usuario, (para, nome) => MensagensDeConta.SegundoFatorDesligado(para, nome, _fornecedor));
    }

    private static ArgumentException Recusa(string mensagem) => ErroDeCampo.Criar(MensagensDoDesligamento.CampoEmail, mensagem);
}
