using System.Text.Json;
using Acordu.Api.Seguranca;
using Acordu.Application.Common;
using Acordu.Application.AreaOperacao;
using Acordu.Domain.Enums;

namespace Acordu.Api.Endpoints;

/// <summary>
/// Área de operação (contrato §17, ADR 0014): sessão de operação sem tenant, lista e detalhe das empresas, só com os campos
/// da relação com o fornecedor (RNF-PRIV-01), ações sobre a situação delas e liberação de documento (F14l), e convites de
/// empresa (F14n), a lista de espera (F14o), a empresa de demonstração (F14s) e o desligamento do segundo fator de uma conta
/// (F20h). Quem não tem a sessão de operação recebe
/// <c>404</c> antes de chegar aqui
/// (<see cref="BarreiraDaOperacao"/>).
/// Documento OpenAPI próprio (<c>openapi/operacao.json</c>).
/// </summary>
internal static class OperacaoEndpoints
{
    public static void MapOperacao(this RouteGroupBuilder api)
    {
        var grupo = api.MapGroup("/operacao").WithTags("Área de operação");

        // Abre a sessão de operação em duas etapas (ADR 0014, item 2; ADR 0021, item 7): a senha devolve o desafio, e o código do
        // segundo fator abre a sessão. 404 para qualquer recusa das duas (credencial, bloqueio, fora da lista, e-mail não
        // confirmado, sem segundo fator, código, desafio vencido e até corpo malformado), igual à rota inexistente; o limite das
        // rotas de /auth vale.
        grupo.MapPost("/sessao", async (
            HttpRequest requisicao, IServicoOperacao servico, ConfiguracaoJwt jwt, TimeProvider relogio,
            CancellationToken cancellationToken) =>
        {
            var corpo = await LerCorpoAsync<SessaoOperacaoRequest>(requisicao, cancellationToken);
            var desafio = corpo is null ? null : await servico.ConferirSenhaAsync(corpo.Email, corpo.Senha, cancellationToken);
            return desafio is null
                ? Results.NotFound()
                : Results.Ok(new EtapaDoCodigoDaOperacao(
                    EmissorDesafio.Emitir(desafio, EmissorDesafio.AudienciaDaOperacao, jwt, relogio.GetUtcNow()), desafio.ExpiraEm));
        })
            .AllowAnonymous()
            .WithMetadata(new AberturaDaSessaoOperacao())
            .RequireRateLimiting(ComposicaoSeguranca.LimiteAuth)
            .Accepts<SessaoOperacaoRequest>("application/json")
            .Produces<EtapaDoCodigoDaOperacao>();

        grupo.MapPost("/sessao/codigo", async (
            HttpRequest requisicao, IServicoOperacao servico, ConfiguracaoJwt jwt, TimeProvider relogio,
            CancellationToken cancellationToken) =>
        {
            // Sem corpo legível, o serviço recusa do mesmo jeito: toda recusa daqui faz o mesmo trabalho (segurança §5.5).
            var corpo = await LerCorpoAsync<SessaoOperacaoCodigoRequest>(requisicao, cancellationToken);
            var desafio = await EmissorDesafio.LerAsync(corpo?.Desafio, EmissorDesafio.AudienciaDaOperacao, jwt);
            if (await servico.AbrirSessaoAsync(desafio, corpo?.Codigo, cancellationToken) is not { } id)
                return Results.NotFound();
            var acesso = EmissorJwt.EmitirOperacao(id, jwt, relogio.GetUtcNow());
            return Results.Ok(new TokenDeOperacao(acesso.AccessToken, acesso.ExpiraEm, ClaimsAcordu.TipoOperacao));
        })
            .AllowAnonymous()
            .WithMetadata(new AberturaDaSessaoOperacao())
            .RequireRateLimiting(ComposicaoSeguranca.LimiteAuth)
            .Accepts<SessaoOperacaoCodigoRequest>("application/json")
            .Produces<TokenDeOperacao>();

        var area = grupo.MapGroup(string.Empty)
            .RequireAuthorization(Politicas.Operacao)
            .AddEndpointFilter(BarreiraDaOperacao.ConferirOperadorAsync);

        area.MapGet("/empresas", async (
            string? situacao, int? pagina, int? tamanhoPagina, IConsultasOperacao consultas, CancellationToken cancellationToken) =>
            Results.Ok(await consultas.ListarEmpresasAsync(
                EnumsDaApi.Ler<SituacaoEmpresa>(situacao, nameof(situacao)), new Paginacao(pagina, tamanhoPagina), cancellationToken)))
            .Produces<ResultadoPaginado<EmpresaResumoOperacaoDto>>();

        area.MapGet("/empresas/{id:guid}", async (Guid id, IConsultasOperacao consultas, CancellationToken cancellationToken) =>
            Results.Ok(await DetalheAsync(consultas, id, cancellationToken)))
            .Produces<EmpresaOperacaoDto>();

        // Ações sobre a situação (F14l, design D5): If-Match com a versão do detalhe; devolvem o detalhe com a versão nova.
        MapAcao(area, "/ativacao", (acoes, id, versao, ct) => acoes.AtivarAsync(id, versao, ct));
        area.MapPost("/empresas/{id:guid}/prorrogacao", async (
            Guid id, ProrrogacaoTesteRequest corpo, HttpRequest requisicao, AcoesEmpresasOperacao acoes, IConsultasOperacao consultas,
            CancellationToken cancellationToken) =>
        {
            await acoes.ProrrogarAsync(id, corpo, Versoes.IfMatch(requisicao), cancellationToken);
            return Results.Ok(await DetalheAsync(consultas, id, cancellationToken));
        })
            .Produces<EmpresaOperacaoDto>();
        MapAcao(area, "/cancelamento", (acoes, id, versao, ct) => acoes.CancelarAsync(id, versao, ct));
        MapAcao(area, "/reativacao", (acoes, id, versao, ct) => acoes.ReativarAsync(id, versao, ct));

        // Liberação de documento (F14-71, F14-108): o documento digitado não é guardado nem vai para a trilha.
        area.MapPost("/documentos/liberacao", async (
            LiberacaoDocumentoRequest corpo, LiberacaoDocumentos liberacao, CancellationToken cancellationToken) =>
        {
            await liberacao.LiberarAsync(corpo, cancellationToken);
            return Results.NoContent();
        })
            .Produces(StatusCodes.Status204NoContent);

        // Segundo fator de quem perdeu o aplicativo e os códigos (F20-65, F20-66; ADR 0021, item 8): ação sobre a conta, pelo
        // e-mail; a recusa é no campo, porque quem pede já tem a sessão de operação.
        area.MapPost("/contas/segundo-fator/desligamento", async (
            DesligamentoSegundoFatorRequest corpo, ISegundoFatorDasContas contas, CancellationToken cancellationToken) =>
        {
            await contas.DesligarAsync(corpo.Email, cancellationToken);
            return Results.NoContent();
        })
            .Produces(StatusCodes.Status204NoContent);

        // Convites de empresa (F14-72 a F14-74, design D12): o e-mail sai na requisição, depois do commit; a falha volta em
        // emailEnviado. Nunca o token na resposta.
        area.MapGet("/convites", async (
            int? pagina, int? tamanhoPagina, IConsultasOperacao consultas, CancellationToken cancellationToken) =>
            Results.Ok(await consultas.ListarConvitesAsync(new Paginacao(pagina, tamanhoPagina), cancellationToken)))
            .Produces<ResultadoPaginado<ConviteEmpresaOperacaoDto>>();

        area.MapGet("/convites/{id:guid}", async (Guid id, IConsultasOperacao consultas, CancellationToken cancellationToken) =>
            Results.Ok(await ConviteAsync(consultas, id, cancellationToken)))
            .Produces<ConviteEmpresaOperacaoDto>();

        area.MapPost("/convites", async (
            ConviteEmpresaRequest corpo, ConvitesEmpresaOperacao convites, IConsultasOperacao consultas, CancellationToken cancellationToken) =>
        {
            var enviado = await convites.EmitirAsync(corpo, cancellationToken);
            return Results.Created(
                $"/api/v1/operacao/convites/{enviado.Id}",
                new EnvioConviteEmpresaDto(await ConviteAsync(consultas, enviado.Id, cancellationToken), enviado.EmailEnviado));
        })
            .Produces<EnvioConviteEmpresaDto>(StatusCodes.Status201Created);

        area.MapPost("/convites/{id:guid}/reenvio", async (
            Guid id, ConvitesEmpresaOperacao convites, IConsultasOperacao consultas, CancellationToken cancellationToken) =>
        {
            var enviado = await convites.ReenviarAsync(id, cancellationToken);
            return Results.Ok(new EnvioConviteEmpresaDto(await ConviteAsync(consultas, id, cancellationToken), enviado.EmailEnviado));
        })
            .Produces<EnvioConviteEmpresaDto>();

        area.MapPost("/convites/{id:guid}/revogacao", async (
            Guid id, ConvitesEmpresaOperacao convites, IConsultasOperacao consultas, CancellationToken cancellationToken) =>
        {
            await convites.RevogarAsync(id, cancellationToken);
            return Results.Ok(await ConviteAsync(consultas, id, cancellationToken));
        })
            .Produces<ConviteEmpresaOperacaoDto>();

        // Lista de espera (F14-75 a F14-77, design D12): por ordem de chegada; convidar emite um convite de empresa para o
        // e-mail da entrada (a mesma resposta da emissão), e descartar apaga a entrada.
        area.MapGet("/lista-espera", async (
            int? pagina, int? tamanhoPagina, IConsultasOperacao consultas, CancellationToken cancellationToken) =>
            Results.Ok(await consultas.ListarListaEsperaAsync(new Paginacao(pagina, tamanhoPagina), cancellationToken)))
            .Produces<ResultadoPaginado<EntradaListaEsperaOperacaoDto>>();

        area.MapPost("/lista-espera/{id:guid}/convite", async (
            Guid id, ListaEsperaOperacao lista, IConsultasOperacao consultas, CancellationToken cancellationToken) =>
        {
            var enviado = await lista.ConvidarAsync(id, cancellationToken);
            return Results.Created(
                $"/api/v1/operacao/convites/{enviado.Id}",
                new EnvioConviteEmpresaDto(await ConviteAsync(consultas, enviado.Id, cancellationToken), enviado.EmailEnviado));
        })
            .Produces<EnvioConviteEmpresaDto>(StatusCodes.Status201Created);

        area.MapDelete("/lista-espera/{id:guid}", async (Guid id, ListaEsperaOperacao lista, CancellationToken cancellationToken) =>
        {
            await lista.DescartarAsync(id, cancellationToken);
            return Results.NoContent();
        })
            .Produces(StatusCodes.Status204NoContent);

        // Empresa de demonstração (F14-87 a F14-90, F14-110; design D13): há uma só. O GET responde 200 também sem ela (os
        // campos da empresa nulos), para o 404 continuar sendo só a barreira (a área encerra a sessão com ele).
        area.MapGet("/demonstracao", async (DemonstracaoOperacao demonstracao, CancellationToken cancellationToken) =>
            Results.Ok(await demonstracao.ObterAsync(cancellationToken)))
            .Produces<DemonstracaoOperacaoDto>();

        area.MapPost("/demonstracao", async (DemonstracaoOperacao demonstracao, CancellationToken cancellationToken) =>
            Results.Created("/api/v1/operacao/demonstracao", await demonstracao.CriarAsync(cancellationToken)))
            .Produces<DemonstracaoOperacaoDto>(StatusCodes.Status201Created);

        area.MapPost("/demonstracao/restauracao", async (DemonstracaoOperacao demonstracao, CancellationToken cancellationToken) =>
            Results.Ok(await demonstracao.RestaurarAsync(cancellationToken)))
            .Produces<DemonstracaoOperacaoDto>();

        area.MapPost("/demonstracao/indicacoes", async (
            IndicacaoDemonstracaoRequest corpo, DemonstracaoOperacao demonstracao, CancellationToken cancellationToken) =>
            Results.Ok(await demonstracao.IndicarAsync(corpo, cancellationToken)))
            .Produces<DemonstracaoOperacaoDto>();

        area.MapDelete("/demonstracao/indicacoes/{usuarioId:guid}", async (
            Guid usuarioId, DemonstracaoOperacao demonstracao, CancellationToken cancellationToken) =>
        {
            await demonstracao.RetirarAsync(usuarioId, cancellationToken);
            return Results.NoContent();
        })
            .Produces(StatusCodes.Status204NoContent);
    }

    private static async Task<ConviteEmpresaOperacaoDto> ConviteAsync(IConsultasOperacao consultas, Guid id, CancellationToken cancellationToken) =>
        await consultas.ObterConviteAsync(id, cancellationToken) ?? throw new NaoEncontradoException("Convite não encontrado.");

    /// <summary>Ação de situação sem corpo: <c>If-Match</c> opcional (D5), devolve o detalhe atualizado.</summary>
    private static void MapAcao(
        RouteGroupBuilder area,
        string acao,
        Func<AcoesEmpresasOperacao, Guid, string?, CancellationToken, Task> executar) =>
        area.MapPost("/empresas/{id:guid}" + acao, async (
            Guid id, HttpRequest requisicao, AcoesEmpresasOperacao acoes, IConsultasOperacao consultas, CancellationToken cancellationToken) =>
        {
            await executar(acoes, id, Versoes.IfMatch(requisicao), cancellationToken);
            return Results.Ok(await DetalheAsync(consultas, id, cancellationToken));
        })
            .Produces<EmpresaOperacaoDto>();

    private static async Task<EmpresaOperacaoDto> DetalheAsync(IConsultasOperacao consultas, Guid id, CancellationToken cancellationToken) =>
        await consultas.ObterEmpresaAsync(id, cancellationToken) ?? throw new NaoEncontradoException("Empresa não encontrada.");

    /// <summary>Corpo da sessão sem o binding padrão: o 400 do corpo malformado revelaria a rota a quem não é operador.</summary>
    private static async Task<T?> LerCorpoAsync<T>(HttpRequest requisicao, CancellationToken cancellationToken)
        where T : class
    {
        if (!requisicao.HasJsonContentType())
            return null;
        try
        {
            return await requisicao.ReadFromJsonAsync<T>(cancellationToken);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
