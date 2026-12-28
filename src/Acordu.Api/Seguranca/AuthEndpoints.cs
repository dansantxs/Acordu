using Acordu.Api.Erros;
using Acordu.Application.Abstractions;
using Acordu.Application.Autenticacao;
using Acordu.Application.Cadastro;
using Acordu.Application.Empresas;

namespace Acordu.Api.Seguranca;

/// <summary>
/// Rotas de identidade e sessão (contrato §2). Abrir sessão devolve o access token no corpo e o refresh token em cookie
/// (<see cref="CookieRefresh"/>). Falhas de credencial respondem 401 sem dizer o motivo.
/// </summary>
internal static class AuthEndpoints
{
    public static void MapAuth(this RouteGroupBuilder api)
    {
        var auth = api.MapGroup("/auth").WithTags("Autenticação");
        // Públicas: não usam um eventual Bearer da requisição (ContextoDaRequisicao).
        var publicas = auth.MapGroup(string.Empty).AllowAnonymous();

        publicas.MapPost("/registro", async (
            RegistroRequest corpo, IVerificacaoHumana humana, IOrigemRequisicao origem, IServicoAutenticacao servico,
            ConfiguracaoJwt jwt, TimeProvider relogio, HttpResponse resposta, CancellationToken cancellationToken) =>
        {
            // RNF-SEG-10: o desafio vem antes de qualquer validação ou gravação (spec do F9, F9-01 a F9-05).
            await DesafioHumano.ExigirAsync(humana, origem, corpo.TokenTurnstile, AcoesVerificacaoHumana.Registro, cancellationToken);

            var sessao = await servico.RegistrarAsync(
                corpo.Nome, corpo.Email, corpo.Senha, corpo.NomeEmpresa, corpo.Documento, corpo.VersaoTermos,
                corpo.VersaoPrivacidade, corpo.Convite, cancellationToken);
            return Results.Created("/api/v1/auth/eu", Responder(sessao, jwt, relogio, resposta));
        })
            .RequireRateLimiting(ComposicaoSeguranca.LimiteRegistro)
            .Produces<TokenDeAcesso>(StatusCodes.Status201Created);

        // Como o cadastro abre (design do F14, D11): a tela mostra o formulário ou o pedido de convite. Sem consultar o banco.
        publicas.MapGet("/cadastro", (OpcoesCadastro cadastro) => Results.Ok(new CadastroInfo(cadastro.Modo)))
            .Produces<CadastroInfo>();

        // O convite de empresa do link (F14-46): o e-mail que a tela fixa. Token que não vale → 401, sem distinguir, como os
        // outros convites.
        publicas.MapPost("/registro/convite/consulta", async (
            ConsultaConviteRequest corpo, IServicoAutenticacao servico, OpcoesFornecedor fornecedor,
            CancellationToken cancellationToken) =>
        {
            var convite = await servico.ConsultarConviteEmpresaAsync(corpo.Token, cancellationToken);
            return convite is null
                ? NaoAutenticado(fornecedor.Texto("Convite inválido, vencido ou já usado. Peça um novo convite {{à fornecedor}}."))
                : Results.Ok(convite);
        })
            .RequireRateLimiting(ComposicaoSeguranca.LimiteAuth)
            .Produces<ConviteEmpresaInfo>();

        publicas.MapPost("/login", async (
            LoginRequest corpo, IServicoAutenticacao servico, ConfiguracaoJwt jwt, TimeProvider relogio, HttpResponse resposta,
            CancellationToken cancellationToken) =>
        {
            var resultado = await servico.EntrarAsync(corpo.Email, corpo.Senha, cancellationToken);
            return resultado switch
            {
                { Sessao: { } sessao } => Results.Ok(Responder(sessao, jwt, relogio, resposta)),
                // Segundo fator ligado (F20-46; ADR 0021, item 5): o desafio, sem cookie nem sessão.
                { Desafio: { } desafio } => Results.Json(
                    new EtapaDoCodigo(
                        EmissorDesafio.Emitir(desafio, EmissorDesafio.AudienciaDoLogin, jwt, relogio.GetUtcNow()), desafio.ExpiraEm),
                    statusCode: StatusCodes.Status202Accepted),
                _ => NaoAutenticado("E-mail ou senha inválidos, ou acesso bloqueado temporariamente."),
            };
        })
            .RequireRateLimiting(ComposicaoSeguranca.LimiteAuth)
            .Produces<TokenDeAcesso>()
            .Produces<EtapaDoCodigo>(StatusCodes.Status202Accepted);

        // A etapa do código (F20-47, F20-49 a F20-52): código errado → 400 em codigo; desafio que não vale ou conta bloqueada
        // → 401, sem distinguir.
        publicas.MapPost("/login/codigo", async (
            LoginCodigoRequest corpo, IServicoAutenticacao servico, ConfiguracaoJwt jwt, TimeProvider relogio, HttpResponse resposta,
            CancellationToken cancellationToken) =>
        {
            var desafio = await EmissorDesafio.LerAsync(corpo.Desafio, EmissorDesafio.AudienciaDoLogin, jwt);
            var sessao = await servico.EntrarComCodigoAsync(desafio, corpo.Codigo, cancellationToken);
            return sessao is null
                ? NaoAutenticado(MensagensDoSegundoFator.EtapaVencida)
                : Results.Ok(Responder(sessao, jwt, relogio, resposta));
        })
            .RequireRateLimiting(ComposicaoSeguranca.LimiteAuth)
            .Produces<TokenDeAcesso>();

        publicas.MapPost("/refresh", async (
            IServicoAutenticacao servico, ConfiguracaoJwt jwt, TimeProvider relogio, HttpRequest requisicao, HttpResponse resposta,
            CancellationToken cancellationToken) =>
        {
            var token = CookieRefresh.Ler(requisicao);
            var sessao = token is null ? null : await servico.RenovarAsync(token, cancellationToken);
            if (sessao is null)
            {
                CookieRefresh.Limpar(resposta);
                return NaoAutenticado("Sessão expirada. Entre novamente.");
            }

            return Results.Ok(Responder(sessao, jwt, relogio, resposta));
        })
            .RequireRateLimiting(ComposicaoSeguranca.LimiteRenovacao)
            .Produces<TokenDeAcesso>();

        publicas.MapPost("/logout", async (
            IServicoAutenticacao servico, HttpRequest requisicao, HttpResponse resposta, CancellationToken cancellationToken) =>
        {
            await servico.SairAsync(CookieRefresh.Ler(requisicao), cancellationToken);
            CookieRefresh.Limpar(resposta);
            return Results.NoContent();
        });

        publicas.MapPost("/portal/convite/consulta", async (
            ConsultaConviteRequest corpo, IServicoAutenticacao servico, CancellationToken cancellationToken) =>
        {
            var convite = await servico.ConsultarConviteAsync(corpo.Token, cancellationToken);
            return convite is null ? ConviteInvalido() : Results.Ok(convite);
        })
            .RequireRateLimiting(ComposicaoSeguranca.LimiteAuth)
            .Produces<ConvitePortalInfo>();

        publicas.MapPost("/portal/convite", async (
            AceiteConviteRequest corpo, IServicoAutenticacao servico, ConfiguracaoJwt jwt, TimeProvider relogio,
            HttpResponse resposta, CancellationToken cancellationToken) =>
        {
            var sessao = await servico.AceitarConviteAsync(
                corpo.Token, corpo.Nome, corpo.Senha, corpo.Codigo, cancellationToken);
            return sessao is null
                ? ConviteInvalido()
                : Results.Created("/api/v1/auth/eu", Responder(sessao, jwt, relogio, resposta));
        })
            .RequireRateLimiting(ComposicaoSeguranca.LimiteAuth)
            .Produces<TokenDeAcesso>(StatusCodes.Status201Created);

        publicas.MapPost("/confirmacao-email", async (
            ConfirmacaoEmailRequest corpo, IServicoAutenticacao servico, CancellationToken cancellationToken) =>
            await servico.ConfirmarEmailAsync(corpo.Token, cancellationToken)
                ? Results.NoContent()
                : NaoAutenticado("Link de confirmação inválido, expirado ou já usado. Peça um novo."))
            .RequireRateLimiting(ComposicaoSeguranca.LimiteAuth);

        // Links da troca de e-mail (F20-12, F20-14, F20-16; D11): públicos, com o limite de /auth. A página pede um clique
        // antes do POST. Link que não vale → 401, sem dizer o motivo.
        publicas.MapPost("/conta/email/confirmacao", async (
            TokenTrocaEmailRequest corpo, IContaDoUsuario servico, CancellationToken cancellationToken) =>
            await servico.ConfirmarTrocaEmailAsync(corpo.Token, cancellationToken)
                ? Results.NoContent()
                : NaoAutenticado(MensagensDaTrocaDeEmail.LinkDeConfirmacaoInvalido))
            .RequireRateLimiting(ComposicaoSeguranca.LimiteAuth)
            .Produces(StatusCodes.Status204NoContent);

        publicas.MapPost("/conta/email/nao-fui-eu", async (
            TokenTrocaEmailRequest corpo, IContaDoUsuario servico, CancellationToken cancellationToken) =>
            await servico.CancelarPeloAvisoAsync(corpo.Token, cancellationToken)
                ? Results.NoContent()
                : NaoAutenticado(MensagensDaTrocaDeEmail.LinkDoAvisoInvalido))
            .RequireRateLimiting(ComposicaoSeguranca.LimiteAuth)
            .Produces(StatusCodes.Status204NoContent);

        // Sempre 202: não revela se o e-mail tem conta.
        publicas.MapPost("/senha/esqueci", async (
            EsqueciSenhaRequest corpo, IServicoAutenticacao servico, CancellationToken cancellationToken) =>
        {
            await servico.SolicitarRedefinicaoSenhaAsync(corpo.Email, cancellationToken);
            return Results.Accepted();
        })
            .RequireRateLimiting(ComposicaoSeguranca.LimiteAuth);

        publicas.MapPost("/senha/redefinir", async (
            RedefinicaoSenhaRequest corpo, IServicoAutenticacao servico, HttpResponse resposta, CancellationToken cancellationToken) =>
        {
            if (!await servico.RedefinirSenhaAsync(corpo.Token, corpo.NovaSenha, cancellationToken))
                return NaoAutenticado("Link de redefinição inválido, expirado ou já usado. Peça um novo.");
            CookieRefresh.Limpar(resposta);
            return Results.NoContent();
        })
            .RequireRateLimiting(ComposicaoSeguranca.LimiteAuth);

        publicas.MapPost("/convite/consulta", async (
            ConsultaConviteRequest corpo, IServicoAutenticacao servico, CancellationToken cancellationToken) =>
        {
            var convite = await servico.ConsultarConviteEquipeAsync(corpo.Token, cancellationToken);
            return convite is null ? ConviteInvalido() : Results.Ok(convite);
        })
            .RequireRateLimiting(ComposicaoSeguranca.LimiteAuth)
            .Produces<ConviteEquipeInfo>();

        publicas.MapPost("/convite", async (
            AceiteConviteEquipeRequest corpo, IServicoAutenticacao servico, ConfiguracaoJwt jwt, TimeProvider relogio,
            HttpResponse resposta, CancellationToken cancellationToken) =>
        {
            var sessao = await servico.AceitarConviteEquipeAsync(
                corpo.Token, corpo.Nome, corpo.Senha, corpo.VersaoTermos, corpo.VersaoPrivacidade, corpo.Codigo, cancellationToken);
            return sessao is null
                ? ConviteInvalido()
                : Results.Created("/api/v1/auth/eu", Responder(sessao, jwt, relogio, resposta));
        })
            .RequireRateLimiting(ComposicaoSeguranca.LimiteAuth)
            .Produces<TokenDeAcesso>(StatusCodes.Status201Created);

        publicas.MapPost("/portal/link", async (
            LinkPortalRequest corpo, IServicoAutenticacao servico, ConfiguracaoJwt jwt, TimeProvider relogio,
            CancellationToken cancellationToken) =>
        {
            var sessao = await servico.TrocarLinkAsync(corpo.Token, cancellationToken);
            if (sessao is null)
                return NaoAutenticado("Link inválido, expirado ou revogado. Peça um novo link a quem atende você.");

            var acesso = EmissorJwt.EmitirLink(sessao, jwt, relogio.GetUtcNow());
            return Results.Ok(new TokenDeLink(acesso.AccessToken, acesso.ExpiraEm, sessao.SolicitacaoId, ClaimsAcordu.TipoLink));
        })
            .RequireRateLimiting(ComposicaoSeguranca.LimiteAuth)
            .Produces<TokenDeLink>();

        auth.MapPost("/tenant-ativo", async (
            TrocaTenantRequest corpo, ITenantContext contexto, IServicoAutenticacao servico, ConfiguracaoJwt jwt,
            TimeProvider relogio, HttpContext http, CancellationToken cancellationToken) =>
        {
            var resposta = http.Response;
            var sessao = await servico.TrocarTenantAsync(
                contexto.UsuarioId!.Value, corpo.TenantId, SessaoAtual(http), CookieRefresh.Ler(http.Request), cancellationToken);
            return sessao is null
                ? SemPermissao("Você não tem acesso a esse tenant.")
                : Results.Ok(Responder(sessao, jwt, relogio, resposta));
        })
            .RequireAuthorization(Politicas.Usuario)
            .Produces<TokenDeAcesso>();

        auth.MapPost("/confirmacao-email/reenvio", async (
            ITenantContext contexto, IServicoAutenticacao servico, CancellationToken cancellationToken) =>
        {
            await servico.ReenviarConfirmacaoAsync(contexto.UsuarioId!.Value, cancellationToken);
            return Results.Accepted();
        })
            .RequireAuthorization(Politicas.Usuario)
            .RequireRateLimiting(ComposicaoSeguranca.LimiteAuth);

        auth.MapGet("/eu", async (ITenantContext contexto, IServicoAutenticacao servico, CancellationToken cancellationToken) =>
        {
            var perfil = await servico.PerfilAsync(contexto.UsuarioId!.Value, contexto.TenantId!.Value, cancellationToken);
            return perfil is null ? NaoAutenticado("Seu acesso a este tenant foi removido.") : Results.Ok(perfil);
        })
            .RequireAuthorization(Politicas.Usuario)
            .Produces<PerfilUsuario>();

        // "Ciente" dos textos legais (F14-83, F14-119): da conta, só para a equipe (o contato do portal nunca registra
        // aceite, F14-120). Sem corpo: grava a versão vigente de cada texto pendente. Não publicados → 404 (F14-118, D16);
        // a rota fica mapeada, quem recusa é o caso de uso.
        auth.MapPost("/textos/ciente", async (ITenantContext contexto, IServicoAutenticacao servico, CancellationToken cancellationToken) =>
        {
            await servico.RegistrarCienteAsync(contexto.UsuarioId!.Value, cancellationToken);
            return Results.NoContent();
        })
            .RequireAuthorization(Politicas.Usuario, Politicas.Equipe)
            .Produces(StatusCodes.Status204NoContent);

        MapConta(auth);
    }

    /// <summary>
    /// Rotas da conta (contrato §2, "Conta"; design do F20, D4): da conta, não de uma empresa. Política <c>Usuario</c> (equipe
    /// e contato com conta; sessão de link → 403; sessão de operação → 404 pela barreira; sem sessão → 401), sem permissão de
    /// papel (F20-35 a F20-38) e sem a guarda de só leitura (nada aqui é dado da empresa). Escritas por <c>POST</c>, ações
    /// como sub-recursos, com o limite próprio das ações da conta (D15, <see cref="LimiteDaConta"/>).
    /// </summary>
    private static void MapConta(RouteGroupBuilder auth)
    {
        var conta = auth.MapGroup("/conta").RequireAuthorization(Politicas.Usuario).AddEndpointFilter(LimiteDaConta.FiltrarAsync);

        // Resumo da conta (contrato §2): leitura, nada vai à trilha.
        conta.MapGet(string.Empty, async (ITenantContext contexto, IContaDoUsuario servico, CancellationToken cancellationToken) =>
            Results.Ok(await servico.ConsultarAsync(contexto.UsuarioId!.Value, cancellationToken)))
            .Produces<ContaDto>();

        // Troca de senha (F20-01 a F20-09, F20-40): confirma com a senha atual; as outras sessões caem, esta continua.
        conta.MapPost("/senha", async (
            TrocaSenhaRequest corpo, ITenantContext contexto, IContaDoUsuario servico, HttpContext http,
            CancellationToken cancellationToken) =>
        {
            await servico.TrocarSenhaAsync(
                contexto.UsuarioId!.Value, SessaoAtual(http), corpo.SenhaAtual, corpo.SenhaNova, corpo.Codigo, cancellationToken);
            return Results.NoContent();
        })
            .Produces(StatusCodes.Status204NoContent);

        // Troca de e-mail (F20-10 a F20-24; D11): só a equipe (o contato do portal → 403, pergunta 6 da spec). Sempre 202,
        // tenha o endereço novo outra conta ou não (F20-20). Dois pedidos da mesma conta ao mesmo tempo: o que perde → 409.
        var email = conta.MapGroup("/email").RequireAuthorization(Politicas.Equipe);
        email.MapPost(string.Empty, async (
            TrocaEmailRequest corpo, ITenantContext contexto, IContaDoUsuario servico, CancellationToken cancellationToken) =>
        {
            await servico.PedirTrocaEmailAsync(contexto.UsuarioId!.Value, corpo.Email, corpo.Senha, corpo.Codigo, cancellationToken);
            return Results.Accepted();
        })
            .Produces(StatusCodes.Status202Accepted);

        // Cancelar a troca pendente (F20-14): sem pendente (também a terminada ao mesmo tempo) → 404.
        email.MapPost("/cancelamento", async (ITenantContext contexto, IContaDoUsuario servico, CancellationToken cancellationToken) =>
        {
            await servico.CancelarTrocaEmailAsync(contexto.UsuarioId!.Value, cancellationToken);
            return Results.NoContent();
        })
            .Produces(StatusCodes.Status204NoContent);

        // Segundo fator (F20e; ADR 0021; D6, D7, D9): equipe e contato com conta (pergunta 6 da spec), sem permissão de papel.
        var segundoFator = conta.MapGroup("/segundo-fator");

        // Ligar (F20-42): confirma com a senha; devolve a chave e a URI do QR. Ainda não está ligado.
        segundoFator.MapPost("/ativacao", async (
            AtivacaoSegundoFatorRequest corpo, ITenantContext contexto, ISegundoFatorDaConta servico,
            CancellationToken cancellationToken) =>
            Results.Ok(await servico.AtivarAsync(contexto.UsuarioId!.Value, corpo.Senha, cancellationToken)))
            .Produces<AtivacaoSegundoFatorDto>();

        // Confirmar (F20-43, F20-44): o código certo do aplicativo liga e devolve os códigos de recuperação, uma vez.
        segundoFator.MapPost("/confirmacao", async (
            ConfirmacaoSegundoFatorRequest corpo, ITenantContext contexto, ISegundoFatorDaConta servico,
            CancellationToken cancellationToken) =>
            Results.Ok(await servico.ConfirmarAsync(contexto.UsuarioId!.Value, corpo.Codigo, cancellationToken)))
            .Produces<CodigosRecuperacaoDto>();

        // Desligar (F20-54, F20-55): a senha e o código do aplicativo ou um de recuperação.
        segundoFator.MapPost("/desligamento", async (
            SenhaECodigoRequest corpo, ITenantContext contexto, ISegundoFatorDaConta servico, CancellationToken cancellationToken) =>
        {
            await servico.DesligarAsync(contexto.UsuarioId!.Value, corpo.Senha, corpo.Codigo, cancellationToken);
            return Results.NoContent();
        })
            .Produces(StatusCodes.Status204NoContent);

        // Códigos de recuperação novos (F20-53, F20-55): os anteriores deixam de valer.
        segundoFator.MapPost("/codigos", async (
            SenhaECodigoRequest corpo, ITenantContext contexto, ISegundoFatorDaConta servico, CancellationToken cancellationToken) =>
            Results.Ok(await servico.GerarCodigosAsync(contexto.UsuarioId!.Value, corpo.Senha, corpo.Codigo, cancellationToken)))
            .Produces<CodigosRecuperacaoDto>();

        // Sessões abertas (F20-25, F20-26): leitura, nada vai à trilha (F20-71).
        conta.MapGet("/sessoes", async (
            ITenantContext contexto, ISessoesDaConta sessoes, HttpContext http, CancellationToken cancellationToken) =>
            Results.Ok(await sessoes.ListarAsync(contexto.UsuarioId!.Value, SessaoAtual(http), cancellationToken)))
            .Produces<IReadOnlyList<SessaoDaContaDto>>();

        // Uma sessão (F20-27): de outra conta, inexistente ou já terminada → 404 (F20-30); a atual → 422.
        conta.MapPost("/sessoes/{id:guid}/encerramento", async (
            Guid id, ITenantContext contexto, ISessoesDaConta sessoes, HttpContext http, CancellationToken cancellationToken) =>
        {
            await sessoes.EncerrarAsync(contexto.UsuarioId!.Value, SessaoAtual(http), id, cancellationToken);
            return Results.NoContent();
        })
            .Produces(StatusCodes.Status204NoContent);

        // Todas as outras (F20-28): de todas as empresas e do portal; esta continua.
        conta.MapPost("/sessoes/encerramento", async (
            ITenantContext contexto, ISessoesDaConta sessoes, HttpContext http, CancellationToken cancellationToken) =>
        {
            await sessoes.EncerrarOutrasAsync(contexto.UsuarioId!.Value, SessaoAtual(http), cancellationToken);
            return Results.NoContent();
        })
            .Produces(StatusCodes.Status204NoContent);
    }

    /// <summary>O <c>sid</c> do token, já conferido pelo <see cref="SessaoDaConta"/> nas rotas com a política <c>Usuario</c>.</summary>
    private static Guid SessaoAtual(HttpContext http) =>
        ClaimsAcordu.IdDe(http.User, ClaimsAcordu.Sessao)
        ?? throw new InvalidOperationException("Rota de quem tem conta sem a sessão no token.");

    private static TokenDeAcesso Responder(Sessao sessao, ConfiguracaoJwt jwt, TimeProvider relogio, HttpResponse resposta)
    {
        CookieRefresh.Definir(resposta, sessao.RefreshToken, sessao.RefreshExpiraEm);
        return EmissorJwt.Emitir(sessao, jwt, relogio.GetUtcNow());
    }

    private static IResult ConviteInvalido() =>
        NaoAutenticado("Convite inválido, expirado ou já utilizado. Peça um novo convite a quem convidou você.");

    private static IResult NaoAutenticado(string detalhe) =>
        Results.Problem(detalhe, statusCode: StatusCodes.Status401Unauthorized, title: "Não autenticado",
            type: ManipuladorExcecoes.BaseTipos + "nao-autenticado");

    private static IResult SemPermissao(string detalhe) =>
        Results.Problem(detalhe, statusCode: StatusCodes.Status403Forbidden, title: "Sem permissão",
            type: ManipuladorExcecoes.BaseTipos + "sem-permissao");
}
