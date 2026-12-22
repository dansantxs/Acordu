using System.Text.Json;
using Acordu.Application.Auditoria;

namespace Acordu.Application.UnitTests.Auditoria;

/// <summary>
/// Frase da trilha (F19, design D5; convenções §3, "Frase da trilha"): a <see cref="FraseAuditoria"/> dá, para cada caso da
/// fixture <c>tests/fixtures/frases-auditoria.json</c>, a mesma frase que o SPA montava antes de passar a mostrar a da API
/// (a fixture foi conferida contra a função do SPA antes da troca). Exceção depois da troca: o texto de quem saiu da equipe
/// (issue #302), que não repete "da equipe".
/// </summary>
public sealed class FraseAuditoriaTests
{
    private static readonly Lazy<Fixture> Dados = new(Ler);

    public static TheoryData<int, string> Casos()
    {
        var casos = new TheoryData<int, string>();
        var lista = Dados.Value.Casos;
        for (var i = 0; i < lista.Count; i++)
            casos.Add(i, $"{lista[i].Acao} → {lista[i].Frase}");
        return casos;
    }

    [Theory]
    [MemberData(nameof(Casos))]
    public void Montar_CasoDaFixture_FraseIgual(int indice, string descricao)
    {
        _ = descricao;
        var caso = Dados.Value.Casos[indice];

        FraseAuditoria.Montar(caso.Acao, caso.AlvoId, caso.Dados, Dados.Value.Nomes).Should().Be(caso.Frase);
    }

    [Fact]
    public void Fixture_AcoesDaTrilhaDoTenant_TodasTemCaso()
    {
        // Ação auditada nova que a tela mostra (fora as `operacao.*` e o login com falha, sem tenant) ganha caso na fixture.
        var semTenant = new[] { AcoesAuditoria.LoginFalha };
        var acoes = typeof(AcoesAuditoria).GetFields()
            .Where(f => f.IsLiteral)
            .Select(f => (string)f.GetRawConstantValue()!)
            .Where(a => !a.StartsWith("operacao.", StringComparison.Ordinal) && !semTenant.Contains(a));

        acoes.Should().BeSubsetOf(Dados.Value.Casos.Select(c => c.Acao));
    }

    [Fact] // issue #302: quem saiu da equipe não faz a frase repetir "da equipe"
    public void Montar_AlvoQueSaiuDaEquipe_FraseSemRepetirDaEquipe()
    {
        var saiu = Guid.NewGuid();
        var semNomes = new Dictionary<Guid, string>();
        var papel = JsonDocument.Parse("""{ "papel": "Membro" }""").RootElement;
        var capacidade = JsonDocument.Parse("""{ "de": 45, "para": 0 }""").RootElement;

        FraseAuditoria.Montar(AcoesAuditoria.EquipeRemocao, saiu, papel, semNomes)
            .Should().Be("removeu da equipe uma pessoa que já saiu (era Membro)");
        FraseAuditoria.Montar(AcoesAuditoria.EquipeCapacidade, saiu, capacidade, semNomes)
            .Should().Be("mudou a capacidade de uma pessoa que já saiu da equipe de 45min para 0min por semana");
        FraseAuditoria.Montar(AcoesAuditoria.EquipeRemocao, saiu, papel, new Dictionary<Guid, string> { [saiu] = "Ana" })
            .Should().Be("removeu Ana da equipe (era Membro)");
        FraseAuditoria.Montar(AcoesAuditoria.EquipeRemocao, saiu, null, semNomes)
            .Should().Be("removeu da equipe uma pessoa que já saiu");
    }

    [Fact]
    public void PessoasCitadas_AlvoDaEquipeEResponsavel_IdsParaBuscarOsNomes()
    {
        var alvo = Guid.NewGuid();
        var responsavel = Guid.NewGuid();
        var dados = JsonDocument.Parse($$"""{ "de": null, "para": "{{responsavel}}" }""").RootElement;

        FraseAuditoria.PessoasCitadas(AcoesAuditoria.EquipeRemocao, alvo, null).Should().Equal(alvo);
        FraseAuditoria.PessoasCitadas(AcoesAuditoria.SolicitacaoResponsavel, Guid.NewGuid(), dados).Should().Equal(responsavel);
        FraseAuditoria.PessoasCitadas(AcoesAuditoria.ContratoEdicao, alvo, null).Should().BeEmpty();
    }

    private sealed record Caso(string Acao, Guid? AlvoId, JsonElement? Dados, string Frase);

    private sealed record Fixture(IReadOnlyDictionary<Guid, string> Nomes, IReadOnlyList<Caso> Casos);

    private static Fixture Ler()
    {
        using var documento = JsonDocument.Parse(File.ReadAllText(Path.Combine(RaizDoRepositorio(), "tests", "fixtures", "frases-auditoria.json")));
        var raiz = documento.RootElement;
        var nomes = raiz.GetProperty("nomes").EnumerateObject().ToDictionary(p => Guid.Parse(p.Name), p => p.Value.GetString()!);
        var casos = raiz.GetProperty("casos").EnumerateArray().Select(c => new Caso(
            c.GetProperty("acao").GetString()!,
            c.GetProperty("alvoId").ValueKind == JsonValueKind.Null ? null : c.GetProperty("alvoId").GetGuid(),
            c.GetProperty("dados").ValueKind == JsonValueKind.Null ? null : c.GetProperty("dados").Clone(),
            c.GetProperty("frase").GetString()!)).ToList();
        return new Fixture(nomes, casos);
    }

    private static string RaizDoRepositorio()
    {
        for (var pasta = new DirectoryInfo(AppContext.BaseDirectory); pasta is not null; pasta = pasta.Parent)
        {
            if (File.Exists(Path.Combine(pasta.FullName, "Acordu.sln")))
                return pasta.FullName;
        }

        throw new InvalidOperationException("Raiz do repositório (Acordu.sln) não encontrada.");
    }
}
