using Acordu.Application.Abstractions;
using Acordu.Application.Auditoria;
using Acordu.Application.Autenticacao;
using Acordu.Application.Cadastro;
using Acordu.Application.Common;
using Acordu.Application.Empresas;
using Acordu.Domain.Common;
using Acordu.Domain.Entities;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Persistence.Auditoria;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Acordu.Infrastructure.Seguranca;

/// <summary>
/// A conta da pessoa em Minha conta (design do F20, D4, D11 e §1.2): o resumo, a troca de senha e a troca de e-mail. Global,
/// como o usuário do Identity: tudo pelo <c>UsuarioId</c> de quem pede (ou que o token do link provou). A trilha vai ao
/// tenant da sessão de onde a pessoa agiu (o do contexto, ADR 0008) ou, nos links da troca de e-mail, sem sessão, ao tenant
/// em que o login da conta abre (F20-72); o fuso do e-mail da senha é o do calendário do tenant da sessão, lido pelo filtro
/// global.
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
    private readonly IDominiosDescartaveis _descartaveis;
    private readonly IOrigemRequisicao _origem;
    private readonly CifraSegundoFator _cifra;
    private readonly ILogger<ServicoConta> _logger;

    public ServicoConta(
        AcorduDbContext db,
        UserManager<Usuario> usuarios,
        IAuditoria auditoria,
        TimeProvider relogio,
        IEnviadorEmail email,
        EnderecosPublicos enderecos,
        OpcoesFornecedor fornecedor,
        IDominiosDescartaveis descartaveis,
        IOrigemRequisicao origem,
        CifraSegundoFator cifra,
        ILogger<ServicoConta> logger)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(usuarios);
        ArgumentNullException.ThrowIfNull(auditoria);
        ArgumentNullException.ThrowIfNull(relogio);
        ArgumentNullException.ThrowIfNull(email);
        ArgumentNullException.ThrowIfNull(enderecos);
        ArgumentNullException.ThrowIfNull(fornecedor);
        ArgumentNullException.ThrowIfNull(descartaveis);
        ArgumentNullException.ThrowIfNull(origem);
        ArgumentNullException.ThrowIfNull(cifra);
        ArgumentNullException.ThrowIfNull(logger);
        _db = db;
        _usuarios = usuarios;
        _auditoria = auditoria;
        _relogio = relogio;
        _email = email;
        _enderecos = enderecos;
        _fornecedor = fornecedor;
        _descartaveis = descartaveis;
        _origem = origem;
        _cifra = cifra;
        _logger = logger;
    }

    public async Task<ContaDto> ConsultarAsync(Guid usuarioId, CancellationToken cancellationToken = default)
    {
        var usuario = await _usuarios.FindByIdAsync(usuarioId.ToString())
            ?? throw new NaoEncontradoException("Conta não encontrada.");
        var agora = _relogio.GetUtcNow();
        var troca = await _db.Set<TrocaEmail>().AsNoTracking()
            .Where(t => t.UsuarioId == usuarioId && t.TerminadaEm == null && t.ExpiraEm > agora)
            .Select(t => new TrocaEmailPendenteDto(t.EmailNovo, t.ExpiraEm))
            .SingleOrDefaultAsync(cancellationToken);
        // O segundo fator (F20e): ligado e quantos códigos de recuperação ainda valem, sem mostrá-los (F20-53).
        var ligado = await _db.Set<SegundoFator>().AsNoTracking()
            .AnyAsync(f => f.UsuarioId == usuarioId && f.LigadoEm != null && f.Segredo != null, cancellationToken);
        var restantes = ligado ? await ConferenciaDoSegundoFator.RestantesAsync(_db, usuarioId, cancellationToken) : 0;
        return new ContaDto(usuario.Email ?? string.Empty, usuario.EmailConfirmed, troca, new SegundoFatorDto(ligado, restantes));
    }

    public async Task TrocarSenhaAsync(
        Guid usuarioId, Guid sessaoAtualId, string? senhaAtual, string? senhaNova, string? codigo = null,
        CancellationToken cancellationToken = default)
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

        // O código fora do formato (F20-59), antes de consultar o fator: 400 sem contar para o bloqueio.
        ConferenciaDoSegundoFator.RecusarForaDoFormato(codigo);

        // 2. Bloqueio: recusa sem conferir a senha (F20-04); a sessão continua aberta.
        if (await _usuarios.IsLockedOutAsync(usuario))
            throw ErroDeCampo.Criar(MensagensDaTrocaDeSenha.CampoSenhaAtual, MensagensDaTrocaDeSenha.Bloqueada);
        // 3. Senha atual, como no login: errada conta para o bloqueio (gravado já, fora da transação; F20-03).
        if (!await _usuarios.CheckPasswordAsync(usuario, senhaAtual))
        {
            await FalhasDaConta.ContarAsync(_db, _usuarios, usuario);
            throw ErroDeCampo.Criar(MensagensDaTrocaDeSenha.CampoSenhaAtual, MensagensDaTrocaDeSenha.SenhaAtualIncorreta);
        }

        // 4. Com o segundo fator ligado (F20e; ADR 0021, itens 4 e 6), o código: errado conta para o bloqueio, e só o certo
        // zera a contagem. Sem ele, a senha certa zera, como o login de hoje.
        var agora = _relogio.GetUtcNow();
        var conferido = await ConferenciaDoSegundoFator.ConferirDepoisDaSenhaAsync(
            _db, _usuarios, _cifra, _logger, usuario, codigo, agora, cancellationToken);
        // 5. A regra da ação (F20-06): a senha atual já foi conferida, então basta comparar.
        if (string.Equals(senhaAtual, senhaNova, StringComparison.Ordinal))
            throw ErroDeCampo.Criar(MensagensDaTrocaDeSenha.CampoSenhaNova, MensagensDaTrocaDeSenha.IgualAAtual);

        // O carimbo de segurança que valia quando a senha e o código conferiram (depois da eventual regravação do hash).
        var carimbo = usuario.SecurityStamp;
        UsoDoCodigo uso;
        await using (var transacao = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            // A conta travada antes de tudo, na ordem única de travas (TravaDaConta), e relida: a confirmação da troca de
            // e-mail que fez commit antes da trava deixa o e-mail e o carimbo novos, e o aviso vai ao e-mail da conta.
            await TravaDaConta.TravarAsync(_db, usuarioId, cancellationToken);
            await _db.Entry(usuario).ReloadAsync(cancellationToken);
            if (_db.Entry(usuario).State == EntityState.Detached)
                throw new NaoEncontradoException("Conta não encontrada.");
            // A senha atual conferida de novo, agora no hash relido (rodada 4 da revisão): a redefinição pelo link ou outra
            // troca que fez commit entre a conferência acima e a trava já mudou a senha, e esta troca não a sobrescreve. O
            // reload trouxe o carimbo novo, então a versão otimista do Identity não protegeria. Quem perde a corrida recebe a
            // recusa da senha atual incorreta, que é o que ela é agora, sem contar para o bloqueio (não foi tentativa errada)
            // e sem dizer que outra alteração aconteceu (contrato §2).
            if (usuario.PasswordHash is null
                || _usuarios.PasswordHasher.VerifyHashedPassword(usuario, usuario.PasswordHash, senhaAtual)
                    == PasswordVerificationResult.Failed)
            {
                throw ErroDeCampo.Criar(MensagensDaTrocaDeSenha.CampoSenhaAtual, MensagensDaTrocaDeSenha.SenhaAtualIncorreta);
            }

            // O código usado sob a trava (F20e): o mesmo código do aplicativo ou de recuperação em outra requisição que fez
            // commit antes não vale de novo, e esta troca recebe a recusa do código incorreto, sem gravar nada.
            uso = await ConferenciaDoSegundoFator.UsarSobATravaAsync(_db, usuarioId, conferido, agora, cancellationToken);
            // O carimbo relido (rodada 1 da revisão do F20e): a redefinição com a mesma senha também perde para a trava.
            if (ConferenciaDoSegundoFator.CarimboMudouPorOutraAcao(carimbo, usuario, conferido, uso))
                throw ErroDeCampo.Criar(MensagensDaTrocaDeSenha.CampoSenhaAtual, MensagensDaTrocaDeSenha.SenhaAtualIncorreta);
            RegistrarRecuperacao(usuarioId, uso);

            // Hash novo e carimbo novo: UserManager.ChangePasswordAsync não serve, porque confere a senha de novo e zeraria
            // a contagem de falhas por conta própria (design §1.2, "Troca de senha").
            usuario.PasswordHash = _usuarios.PasswordHasher.HashPassword(usuario, senhaNova);
            await _usuarios.UpdateSecurityStampAsync(usuario);
            // A troca de e-mail pendente acaba com a senha nova (F20-75), sem e-mail nem trilha próprios. Com a conta
            // travada, a confirmação que chega agora espera o commit e encontra o pedido cancelado.
            await TrocasEmailDaConta.CancelarPendenteAsync(_db, usuarioId, agora, cancellationToken);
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
        await AvisarRecuperacaoAsync(usuario, uso);
    }

    public async Task PedirTrocaEmailAsync(
        Guid usuarioId, string? email, string? senha, string? codigo = null, CancellationToken cancellationToken = default)
    {
        // 1. O que não consulta o banco nem conta para o bloqueio (design §1.2, "Ordem das conferências"; F20-18, F20-19).
        if (string.IsNullOrWhiteSpace(email))
            throw ErroDeCampo.Criar(MensagensDaTrocaDeEmail.CampoEmail, MensagensDaTrocaDeEmail.InformeOEmail);
        // O mesmo formato e a mesma lista de descartáveis do cadastro (RF-AUT-10). Domain.Common.Email por extenso: aqui,
        // Email sozinho é o namespace Acordu.Infrastructure.Email.
        var novo = Domain.Common.Email.Normalizar(email.Trim(), MensagensDaTrocaDeEmail.CampoEmail);
        // O e-mail vira o nome de usuário do Identity: o caractere que ele recusaria impediria a confirmação.
        var permitidos = _usuarios.Options.User.AllowedUserNameCharacters;
        if (!string.IsNullOrEmpty(permitidos) && novo.Any(c => !permitidos.Contains(c, StringComparison.Ordinal)))
            throw ErroDeCampo.Criar(MensagensDaTrocaDeEmail.CampoEmail, "E-mail inválido.");
        MensagensDeCadastro.RecusarDescartavel(_descartaveis, novo, MensagensDaTrocaDeEmail.CampoEmail);
        if (string.IsNullOrEmpty(senha))
            throw ErroDeCampo.Criar(MensagensDaTrocaDeEmail.CampoSenha, MensagensDaTrocaDeEmail.InformeASenha);
        // O código fora do formato (F20-59): 400 sem contar para o bloqueio.
        ConferenciaDoSegundoFator.RecusarForaDoFormato(codigo);
        var usuario = await _usuarios.FindByIdAsync(usuarioId.ToString())
            ?? throw new NaoEncontradoException("Conta não encontrada.");

        // 2. Bloqueio, sem conferir a senha; 3. a senha, que conta para o bloqueio (F20-17, como F20-03 e F20-04).
        if (await _usuarios.IsLockedOutAsync(usuario))
            throw ErroDeCampo.Criar(MensagensDaTrocaDeEmail.CampoSenha, MensagensDaTrocaDeEmail.Bloqueada);
        if (!await _usuarios.CheckPasswordAsync(usuario, senha))
        {
            await FalhasDaConta.ContarAsync(_db, _usuarios, usuario);
            throw ErroDeCampo.Criar(MensagensDaTrocaDeEmail.CampoSenha, MensagensDaTrocaDeEmail.SenhaIncorreta);
        }

        // Com o segundo fator ligado (F20e), o código, como na troca de senha: errado conta; só o certo zera a contagem.
        var conferido = await ConferenciaDoSegundoFator.ConferirDepoisDaSenhaAsync(
            _db, _usuarios, _cifra, _logger, usuario, codigo, _relogio.GetUtcNow(), cancellationToken);
        // 4. A regra da ação (F20-18): o próprio e-mail, sem diferença de maiúsculas e espaços.
        if (string.Equals(novo, usuario.Email?.Trim(), StringComparison.OrdinalIgnoreCase))
            throw ErroDeCampo.Criar(MensagensDaTrocaDeEmail.CampoEmail, MensagensDaTrocaDeEmail.IgualAoAtual);

        // E-mail de outra conta (F20-20): o pedido é criado do mesmo jeito, sem link de confirmação, e a resposta não muda.
        var dono = await _usuarios.FindByEmailAsync(novo);
        var agora = _relogio.GetUtcNow();
        // O pedido anterior deixa de valer (F20-15). Lido antes da trava, de propósito: a decisão sobre ele fica protegida
        // pela versão do pedido e pelo índice da pendente, e outro pedido da mesma conta que fez commit no meio faz este
        // perder com o 409 (rodada 1), em vez de substituí-lo sem que a pessoa saiba qual dos dois ficou.
        var anteriores = await _db.Set<TrocaEmail>()
            .Where(t => t.UsuarioId == usuarioId && t.TerminadaEm == null)
            .ToListAsync(cancellationToken);
        // O carimbo de segurança que valia quando a senha e o código conferiram, como na troca de senha.
        var carimbo = usuario.SecurityStamp;
        string? tokenConfirmacao;
        string? tokenNaoFuiEu;
        UsoDoCodigo uso;
        try
        {
            await using var transacao = await _db.Database.BeginTransactionAsync(cancellationToken);
            // A conta travada antes de trocas_email, na ordem única de travas (TravaDaConta), e relida: a redefinição pelo
            // link ou a troca de senha que fez commit entre a conferência acima e a trava já mudou a senha e cancelou a troca
            // pendente (F20-75), e um pedido feito com a senha antiga não pode sobreviver a ela (rodada 5 da revisão). Como na
            // troca de senha, a senha é conferida de novo no hash relido, sem contar para o bloqueio, e quem perde recebe a
            // recusa da senha incorreta, sem gravar nem enviar nada.
            await TravaDaConta.TravarAsync(_db, usuarioId, cancellationToken);
            await _db.Entry(usuario).ReloadAsync(cancellationToken);
            if (_db.Entry(usuario).State == EntityState.Detached)
                throw new NaoEncontradoException("Conta não encontrada.");
            if (usuario.PasswordHash is null
                || _usuarios.PasswordHasher.VerifyHashedPassword(usuario, usuario.PasswordHash, senha)
                    == PasswordVerificationResult.Failed)
            {
                throw ErroDeCampo.Criar(MensagensDaTrocaDeEmail.CampoSenha, MensagensDaTrocaDeEmail.SenhaIncorreta);
            }

            // O código usado sob a trava (F20e) e o carimbo relido, como na troca de senha.
            uso = await ConferenciaDoSegundoFator.UsarSobATravaAsync(_db, usuarioId, conferido, agora, cancellationToken);
            if (ConferenciaDoSegundoFator.CarimboMudouPorOutraAcao(carimbo, usuario, conferido, uso))
                throw ErroDeCampo.Criar(MensagensDaTrocaDeEmail.CampoSenha, MensagensDaTrocaDeEmail.SenhaIncorreta);
            RegistrarRecuperacao(usuarioId, uso);

            // O aviso com o "não fui eu" vai só ao e-mail atual confirmado (F20-11, F20-22), o relido.
            var comAviso = usuario.EmailConfirmed && !string.IsNullOrWhiteSpace(usuario.Email) && !Domain.Common.Email.NuncaEntregue(usuario.Email);
            // Gravado antes do novo: o índice da pendente é único por conta.
            foreach (var anterior in anteriores)
                anterior.Terminar(agora, FinsTrocaEmail.Substituida);
            await _db.SaveChangesAsync(cancellationToken);

            var (pedido, confirmacao, naoFuiEu) = TrocaEmail.Pedir(usuarioId, novo, dono is null, comAviso, agora);
            _db.Add(pedido);
            _auditoria.Registrar(AcoesAuditoria.ContaEmailPedido, "usuario", usuarioId);
            await _db.SaveChangesAsync(cancellationToken);
            await transacao.CommitAsync(cancellationToken);
            tokenConfirmacao = confirmacao;
            tokenNaoFuiEu = naoFuiEu;
        }
        catch (DbUpdateException excecao) when (OutroPedidoAoMesmoTempo(excecao))
        {
            // Outro pedido, confirmação ou cancelamento da mesma conta gravou antes: este não gravou nem envia nada
            // (rollback no descarte da transação) e recebe o 409 da versão divergente (contrato §2).
            throw new DbUpdateConcurrencyException(
                "Outra alteração da troca de e-mail foi gravada ao mesmo tempo. Recarregue e tente de novo.", excecao);
        }

        // Depois do commit o pedido existe: os avisos não usam o token da requisição e nenhuma falha deles muda a resposta.
        if (Domain.Common.Email.NuncaEntregue(novo))
        {
            // Endereço fictício (.invalid): nada sai para ele.
        }
        else if (tokenConfirmacao is not null)
        {
            await EnviarDepoisDoCommitAsync(MensagensDeConta.ConfirmacaoTrocaEmail(
                novo, usuario.Nome, _enderecos.ConfirmacaoTrocaEmail(tokenConfirmacao), TrocaEmail.Validade));
        }
        else if (dono is not null)
        {
            await EnviarDepoisDoCommitAsync(MensagensDeConta.TrocaEmailEmUso(dono.Email ?? novo, dono.Nome));
        }

        if (tokenNaoFuiEu is not null)
        {
            await EnviarDepoisDoCommitAsync(MensagensDeConta.TrocaEmailPedida(
                usuario.Email!, usuario.Nome, novo, _enderecos.NaoFuiEuTrocaEmail(tokenNaoFuiEu), TrocaEmail.Validade,
                _fornecedor));
        }

        await AvisarRecuperacaoAsync(usuario, uso);
    }

    public async Task CancelarTrocaEmailAsync(Guid usuarioId, CancellationToken cancellationToken = default)
    {
        var agora = _relogio.GetUtcNow();
        var pendente = await _db.Set<TrocaEmail>()
            .Where(t => t.UsuarioId == usuarioId && t.TerminadaEm == null && t.ExpiraEm > agora)
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new NaoEncontradoException(MensagensDaTrocaDeEmail.SemTrocaPendente);
        pendente.Terminar(agora, FinsTrocaEmail.Cancelada);
        _auditoria.Registrar(AcoesAuditoria.ContaEmailCancelamento, "usuario", usuarioId);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // A confirmação, o "não fui eu" ou um pedido novo terminou o pedido entre a leitura e a gravação: já não há o
            // que cancelar, e o fim gravado antes fica.
            throw new NaoEncontradoException(MensagensDaTrocaDeEmail.SemTrocaPendente);
        }
    }

    public async Task<bool> ConfirmarTrocaEmailAsync(string? token, CancellationToken cancellationToken = default)
    {
        var agora = _relogio.GetUtcNow();
        if (string.IsNullOrWhiteSpace(token))
            return false;
        var hash = TokenSeguro.Hash(token);
        var troca = await _db.Set<TrocaEmail>().SingleOrDefaultAsync(t => t.HashConfirmacao == hash, cancellationToken);
        // Vencido, já usado, cancelado ou substituído: a mesma recusa, sem dizer o motivo (F20-16).
        if (troca is null || !troca.Pendente(agora) || !TokenSeguro.Confere(token, troca.HashConfirmacao))
            return false;
        var usuario = await _usuarios.FindByIdAsync(troca.UsuarioId.ToString());
        if (usuario is null)
            return false;
        // O endereço passou a ser de outra conta depois do pedido (F20-21): recusa, sem tocar nela. A corrida com um
        // cadastro ao mesmo tempo é resolvida pelo índice único do nome de usuário do Identity (o e-mail).
        var dono = await _usuarios.FindByEmailAsync(troca.EmailNovo);
        if (dono is not null && dono.Id != usuario.Id)
            return false;

        string? antigo;
        bool antigoConfirmado;
        try
        {
            await using var transacao = await _db.Database.BeginTransactionAsync(cancellationToken);
            // Confirmar o novo vale como confirmar o e-mail (RF-AUT-06, RF-AUT-07; F20-22): a liberação das empresas criadas
            // vem primeiro, na ordem única de travas (TravaDaConta: tenants, a conta, o resto).
            await EmpresasDaConta.LiberarCriadasAsync(_db, usuario.Id, agora, cancellationToken);
            // A conta travada antes de gravar o pedido, os tokens e o usuário. Sem a trava, o SaveChanges (que ordena os
            // comandos pelo nome da tabela) travava trocas_email antes de usuarios, o inverso da troca de senha, e as duas
            // ao mesmo tempo davam 40P01. Relidos depois dela: a troca ou a redefinição da senha que fez commit antes
            // cancelou o pedido (F20-75), e a recusa é a do link inválido.
            await TravaDaConta.TravarAsync(_db, usuario.Id, cancellationToken);
            await _db.Entry(troca).ReloadAsync(cancellationToken);
            await _db.Entry(usuario).ReloadAsync(cancellationToken);
            if (_db.Entry(troca).State == EntityState.Detached || _db.Entry(usuario).State == EntityState.Detached
                || !troca.Pendente(agora))
            {
                return false;
            }

            antigo = usuario.Email;
            antigoConfirmado = usuario.EmailConfirmed;
            troca.Terminar(agora, FinsTrocaEmail.Confirmada);
            usuario.Email = troca.EmailNovo;
            usuario.UserName = troca.EmailNovo;
            usuario.NormalizedEmail = _usuarios.NormalizeEmail(troca.EmailNovo);
            usuario.NormalizedUserName = _usuarios.NormalizeName(troca.EmailNovo);
            usuario.EmailConfirmed = true;
            // Os links que foram ao e-mail antigo deixam de valer: o "Esqueci a senha" (como na troca de senha, #374) e a
            // confirmação do e-mail antigo.
            await TokensDaConta.RevogarPendentesAsync(_db, usuario.Id, FinalidadeTokenConta.RedefinicaoSenha, agora, cancellationToken);
            await TokensDaConta.RevogarPendentesAsync(_db, usuario.Id, FinalidadeTokenConta.ConfirmacaoEmail, agora, cancellationToken);
            // Sem sessão: a trilha do tenant em que o login da conta abre (F20-72), sem os endereços.
            var tenant = await EmpresasDaConta.TenantDoLoginAsync(_db, usuario.Id, usuario.UltimoTenantId, cancellationToken);
            _db.Add(RegistroAuditoria.Criar(
                tenant, usuario.Id, AcoesAuditoria.ContaEmailConfirmacao, "usuario", usuario.Id, null, _origem.Ip, agora));
            // O UpdateAsync confere o usuário (e-mail e nome únicos) e grava tudo o que está rastreado.
            // A versão do pedido também: o "não fui eu" ou o cancelamento (que não travam a conta) gravado depois da releitura faz o UpdateAsync falhar (o UserStore devolve a falha de concorrência em vez da exceção) e
            // nada desta transação fica.
            var resultado = await _usuarios.UpdateAsync(usuario);
            if (!resultado.Succeeded)
                return false;
            await transacao.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Outro cadastro ou outra troca levou o endereço entre a conferência e a gravação (F20-21), ou o pedido foi
            // cancelado ou substituído entre a leitura e a gravação (a versão dele mudou): a mesma recusa.
            return false;
        }
        catch (Exception excecao) when (TravaDaConta.Impasse(excecao))
        {
            // 40P01 que a ordem de travas não previu (um caminho novo fora dela): a confirmação que perde recebe a recusa
            // do link inválido, nunca o 500, e nada desta transação fica.
            ImpasseNaConfirmacao(_logger, excecao);
            return false;
        }

        // As sessões continuam (F20-13). O e-mail antigo, se era confirmado, recebe o aviso; o que nunca foi confirmado,
        // não (F20-22: quem errou o e-mail no cadastro troca sem mandar nada ao endereço errado).
        if (antigoConfirmado && !string.IsNullOrWhiteSpace(antigo) && !Domain.Common.Email.NuncaEntregue(antigo))
        {
            await EnviarDepoisDoCommitAsync(
                MensagensDeConta.TrocaEmailConfirmada(antigo!, usuario.Nome, troca.EmailNovo, _fornecedor));
        }

        return true;
    }

    public async Task<bool> CancelarPeloAvisoAsync(string? token, CancellationToken cancellationToken = default)
    {
        var agora = _relogio.GetUtcNow();
        if (string.IsNullOrWhiteSpace(token))
            return false;
        var hash = TokenSeguro.Hash(token);
        var troca = await _db.Set<TrocaEmail>().SingleOrDefaultAsync(t => t.HashNaoFuiEu == hash, cancellationToken);
        if (troca is null || !troca.Pendente(agora) || !TokenSeguro.Confere(token, troca.HashNaoFuiEu))
            return false;
        var ultimoTenant = await _db.Set<Usuario>().AsNoTracking()
            .Where(u => u.Id == troca.UsuarioId)
            .Select(u => u.UltimoTenantId)
            .SingleOrDefaultAsync(cancellationToken);

        troca.Terminar(agora, FinsTrocaEmail.Cancelada);
        var tenant = await EmpresasDaConta.TenantDoLoginAsync(_db, troca.UsuarioId, ultimoTenant, cancellationToken);
        _db.Add(RegistroAuditoria.Criar(
            tenant,
            troca.UsuarioId,
            AcoesAuditoria.ContaEmailCancelamento,
            "usuario",
            troca.UsuarioId,
            TrilhaDeAuditoria.Serializar(new { origem = "nao-fui-eu" }),
            _origem.Ip,
            agora));
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Confirmado, cancelado ou substituído entre a leitura e a gravação: a recusa do link que não vale mais.
            return false;
        }

        return true;
    }

    /// <summary>
    /// A corrida de dois pedidos da mesma conta (o segundo cai no índice único da pendente) ou do pedido com a confirmação
    /// ou o cancelamento do anterior (a versão do anterior mudou entre a leitura e a gravação).
    /// </summary>
    private static bool OutroPedidoAoMesmoTempo(DbUpdateException excecao) =>
        excecao is DbUpdateConcurrencyException
        || excecao.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: TrocaEmailConfiguration.IndicePendente,
        };

    /// <summary>
    /// E-mail da troca de e-mail, depois do commit, na própria requisição, fora da outbox e da guarda de só leitura (design
    /// §1.2, "E-mails da conta"), como o da senha trocada: sem o token da requisição e sem mudar a resposta se falhar.
    /// </summary>
    private async Task EnviarDepoisDoCommitAsync(MensagemEmail mensagem)
    {
        try
        {
            await _email.EnviarAsync(mensagem, CancellationToken.None);
        }
#pragma warning disable CA1031 // Falha no aviso depois do commit não pode virar erro da ação já feita.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FalhaNoEmail(_logger, mensagem.Categoria, ex);
        }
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

    /// <summary>
    /// O código de recuperação usado no lugar do código do aplicativo (F20e): a trilha recebe
    /// <c>conta.segundo-fator.recuperacao</c> com quantos ainda valem, na mesma transação da ação.
    /// </summary>
    private void RegistrarRecuperacao(Guid usuarioId, UsoDoCodigo uso)
    {
        if (uso.Recuperacao)
        {
            _auditoria.Registrar(
                AcoesAuditoria.ContaSegundoFatorRecuperacao, "usuario", usuarioId, new { restantes = uso.Restantes });
        }
    }

    /// <summary>Depois do commit, o e-mail da conta do código de recuperação usado, com quantos restam (design §1.2).</summary>
    private async Task AvisarRecuperacaoAsync(Usuario usuario, UsoDoCodigo uso)
    {
        if (!uso.Recuperacao || string.IsNullOrWhiteSpace(usuario.Email) || Domain.Common.Email.NuncaEntregue(usuario.Email))
            return;
        await EnviarDepoisDoCommitAsync(
            MensagensDeConta.CodigoRecuperacaoUsado(usuario.Email, usuario.Nome, uso.Restantes, _fornecedor));
    }

    [LoggerMessage(EventId = 303, Level = LogLevel.Warning, Message = "Falha ao enviar o e-mail '{Categoria}' da conta.")]
    private static partial void FalhaNoEmail(ILogger logger, string categoria, Exception excecao);

    [LoggerMessage(EventId = 304, Level = LogLevel.Warning, Message = "Impasse (40P01) na confirmação da troca de e-mail; recusada como link inválido.")]
    private static partial void ImpasseNaConfirmacao(ILogger logger, Exception excecao);
}
