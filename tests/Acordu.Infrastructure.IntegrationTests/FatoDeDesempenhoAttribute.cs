using Xunit.Abstractions;
using Xunit.Sdk;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// Teste que mede tempo real (p95 de um RNF-DES; convenções §6, "Teste de desempenho"; design do F16, D7). Fica fora do
/// <c>dotnet test</c> da CI porque depende da máquina: sem <c>ACORDU_DESEMPENHO=1</c> o teste é pulado (o xUnit 2.9 não
/// tem <i>skip</i> dinâmico, então o atributo põe o <see cref="FactAttribute.Skip"/>). O próprio atributo leva o
/// <c>Trait("Categoria", "Desempenho")</c>, para rodar só eles:
/// <c>ACORDU_DESEMPENHO=1 dotnet test --filter Categoria=Desempenho</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
[TraitDiscoverer("Acordu.Infrastructure.IntegrationTests.DescobridorDeDesempenho", "Acordu.Infrastructure.IntegrationTests")]
public sealed class FatoDeDesempenhoAttribute : FactAttribute, ITraitAttribute
{
    public const string Variavel = "ACORDU_DESEMPENHO";

    public const string Categoria = "Desempenho";

    public FatoDeDesempenhoAttribute()
    {
        if (!Ligado)
            Skip = $"Teste de desempenho: rode à mão com {Variavel}=1 dotnet test --filter Categoria={Categoria} (convenções §6).";
    }

    public static bool Ligado => Environment.GetEnvironmentVariable(Variavel) == "1";
}

/// <summary>Põe o <c>Categoria=Desempenho</c> em todo teste com <see cref="FatoDeDesempenhoAttribute"/>.</summary>
public sealed class DescobridorDeDesempenho : ITraitDiscoverer
{
    public IEnumerable<KeyValuePair<string, string>> GetTraits(IAttributeInfo traitAttribute)
    {
        yield return new KeyValuePair<string, string>("Categoria", FatoDeDesempenhoAttribute.Categoria);
    }
}
