using System.Net;
using System.Text.Json;
using Acordu.Api.FunctionalTests.Apoio;
using Acordu.Application.Auditoria;
using Acordu.Application.Autenticacao;
using Acordu.Domain.Entities;
using Acordu.Infrastructure.Persistence.Auditoria;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Api.FunctionalTests;

/// <summary>
/// Spec do F20, conferência de todas as ações da conta na trilha (F20-67, F20-68; pergunta 11; ADR 0008): uma pessoa que está
/// na empresa A e na B faz cada ação pela A. Ação <c>conta.*</c> nova em <see cref="AcoesAuditoria"/> ganha o seu passo aqui
/// (o teste falha sem ele).
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class TrilhaDaContaTests(ApiFixture api)
{
    private const string Conta = "/api/v1/auth/conta";
    private const string NovaSenha = "uma-senha-nova-comprida";

    [Fact] // F20-67 e F20-68
    public async Task AcoesDaConta_FeitasPelaEmpresaA_TodasNaTrilhaDaAComFraseSemSegredosENadaNaB()
    {
        var a = await Equipe.CriarAsync(api);
        var b = await Equipe.CriarAsync(api);
        var usuario = await VincularDonoDeEmAsync(a, b);
        var antigo = a.EmailDono;
        var cancelado = $"cancelado-{Guid.NewGuid():N}@exemplo.com";
        var recusado = $"recusado-{Guid.NewGuid():N}@exemplo.com";
        var novo = $"novo-{Guid.NewGuid():N}@exemplo.com";

        // Sessões: uma encerrada pela lista e, com outra aberta, todas as outras.
        var outra = Guid.Parse(Claim(await a.OutraSessaoDoDonoAsync(a.TenantId), "sid"));
        await FazerAsync(a, $"/sessoes/{outra}/encerramento", null, HttpStatusCode.NoContent);
        await a.OutraSessaoDoDonoAsync(a.TenantId);
        await FazerAsync(a, "/sessoes/encerramento", null, HttpStatusCode.NoContent);
        // Troca de e-mail: cancelada em Minha conta, cancelada pelo "não fui eu" e confirmada pelo link.
        await FazerAsync(a, "/email", new { email = cancelado, senha = Equipe.Senha }, HttpStatusCode.Accepted);
        await FazerAsync(a, "/email/cancelamento", null, HttpStatusCode.NoContent);
        await FazerAsync(a, "/email", new { email = recusado, senha = Equipe.Senha }, HttpStatusCode.Accepted);
        await LinkAsync("/email/nao-fui-eu", api.Emails.TokenDe(antigo, MensagensDeConta.CategoriaTrocaEmailPedido));
        await FazerAsync(a, "/email", new { email = novo, senha = Equipe.Senha }, HttpStatusCode.Accepted);
        await LinkAsync("/email/confirmacao", api.Emails.TokenDe(novo, MensagensDeConta.CategoriaTrocaEmailConfirmacao));
        // Segundo fator: ligar, usar um código de recuperação na troca de senha, gerar códigos novos e desligar.
        var (chave, codigos) = await SegundoFatorNosTestes.LigarAsync(api, a.Dono);
        await FazerAsync(
            a, "/senha", new { senhaAtual = Equipe.Senha, senhaNova = NovaSenha, codigo = codigos[0] }, HttpStatusCode.NoContent);
        var doAplicativo = new[] { SegundoFatorNosTestes.CodigoDe(api, chave, 0), SegundoFatorNosTestes.CodigoDe(api, chave, 1) };
        var gerados = await FazerAsync(a, "/segundo-fator/codigos", new { senha = NovaSenha, codigo = doAplicativo[0] }, HttpStatusCode.OK);
        await FazerAsync(a, "/segundo-fator/desligamento", new { senha = NovaSenha, codigo = doAplicativo[1] }, HttpStatusCode.NoContent);

        var naA = (await a.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auditoria?tamanhoPagina=100"))
            .GetProperty("itens").EnumerateArray()
            .Where(r => r.GetProperty("acao").GetString()!.StartsWith("conta.", StringComparison.Ordinal)).ToList();
        naA.Select(r => r.GetProperty("acao").GetString()).Should().BeEquivalentTo(
        [
            AcoesAuditoria.ContaSessaoEncerramento,
            AcoesAuditoria.ContaSessaoEncerramentoOutras,
            AcoesAuditoria.ContaEmailPedido,
            AcoesAuditoria.ContaEmailCancelamento,
            AcoesAuditoria.ContaEmailPedido,
            AcoesAuditoria.ContaEmailCancelamento,
            AcoesAuditoria.ContaEmailPedido,
            AcoesAuditoria.ContaEmailConfirmacao,
            AcoesAuditoria.ContaSegundoFatorAtivacao,
            AcoesAuditoria.ContaSegundoFatorRecuperacao,
            AcoesAuditoria.ContaSenhaTroca,
            AcoesAuditoria.ContaSegundoFatorCodigos,
            AcoesAuditoria.ContaSegundoFatorDesativacao,
        ], "cada ação feita deixa um registro, nem mais nem menos");
        naA.Select(r => r.GetProperty("acao").GetString()).Should().Contain(AcoesDaConta(), "toda ação da conta tem o seu passo neste teste");
        naA.Should().OnlyContain(r => r.GetProperty("usuario").GetProperty("id").GetGuid() == usuario);
        naA.Should().OnlyContain(
            r => r.GetProperty("frase").GetString() != r.GetProperty("acao").GetString(), "toda ação tem a frase da auditoria");

        string[] segredos =
        [
            Equipe.Senha, NovaSenha, chave, antigo, cancelado, recusado, novo, .. codigos, .. doAplicativo,
            .. gerados.GetProperty("codigosRecuperacao").EnumerateArray().Select(c => c.GetString()!),
        ];
        // Os dados e a frase, sem os ids nem a hora (um código de 6 dígitos pode coincidir com um pedaço deles).
        var conteudo = string.Join('\n', naA.Select(r => $"{r.GetProperty("frase")} {SemAlvo(r.GetProperty("dados"))}"));
        conteudo.Should().NotContainAny(segredos);
        conteudo.Should().NotContain("@");

        await using var db = api.DaEquipe(b.TenantId);
        (await db.Set<RegistroAuditoria>().AsNoTracking().Where(r => r.UsuarioId == usuario).ToListAsync())
            .Should().BeEmpty("nada do que foi feito pela A vai à trilha da B");
        (await db.Set<RegistroAuditoria>().IgnoreQueryFilters().AsNoTracking()
                .Where(r => r.UsuarioId == usuario && r.Acao.StartsWith("conta.") && r.TenantId != a.TenantId).CountAsync())
            .Should().Be(0);
    }

    private static List<string> AcoesDaConta() =>
        [.. typeof(AcoesAuditoria).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!)
            .Where(a => a.StartsWith("conta.", StringComparison.Ordinal))];

    private static string SemAlvo(JsonElement dados) => dados.ValueKind == JsonValueKind.Null ? string.Empty : dados.GetRawText();

    private static string Claim(string token, string tipo) =>
        new Microsoft.IdentityModel.JsonWebTokens.JsonWebToken(token).GetClaim(tipo).Value;

    private static Task<JsonElement> FazerAsync(Equipe equipe, string rota, object? corpo, HttpStatusCode esperado) =>
        equipe.EsperarAsync(esperado, HttpMethod.Post, Conta + rota, corpo);

    private async Task LinkAsync(string rota, string token) =>
        (await SegundoFatorNosTestes.PostarAsync(api.NovoHttp(), Conta + rota, new { token })).Status.Should().Be(HttpStatusCode.NoContent);

    private async Task<Guid> VincularDonoDeEmAsync(Equipe a, Equipe b)
    {
        var usuario = (await a.EsperarAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/auth/eu")).GetProperty("usuarioId").GetGuid();
        await using var db = api.DaEquipe(b.TenantId);
        db.Add(Vinculo.Criar(Guid.NewGuid(), usuario, (await db.Papeis.ToListAsync()).Single(p => p.Nome == Papel.NomeMembro)));
        await db.SaveChangesAsync();
        return usuario;
    }
}
