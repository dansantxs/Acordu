using NetArchTest.Rules;

namespace Acordu.ArchitectureTests;

/// <summary>
/// ADR 0015, item 2 (emenda do F22) e design do F22, D2: gravar numa empresa só leitura para repor anonimizações é só do
/// comando de manutenção. A ação da equipe nunca marca o escopo (F22-43), e nada da API chama a reposição (F22-72).
/// </summary>
public sealed class ReposicaoDeAnonimizacoesTests
{
    private const string Reposicao = "Acordu.Infrastructure.Persistence.Clientes.RefazerAnonimizacoes";
    private const string Comando = "Acordu.Api.Manutencao.ComandoRefazerAnonimizacoes";

    [Fact] // F22-73
    public void PermitirReposicaoDeAnonimizacoes_SoAReposicaoChama()
    {
        var chamadas = new[] { Camadas.Api, Camadas.Application, Camadas.Infrastructure }
            .SelectMany(c => Il.Chamadas(c, alvo => alvo.Name == "PermitirReposicaoDeAnonimizacoes")).ToList();

        chamadas.Should().NotBeEmpty("o teste perde o sentido se o método mudar de nome")
            .And.OnlyContain(c => c.StartsWith(Reposicao, StringComparison.Ordinal));
    }

    [Fact] // F22-72
    public void RefazerAnonimizacoes_SoOComandoUsa()
    {
        var fora = Types.InAssemblies([Camadas.Api, Camadas.Application, Camadas.Infrastructure])
            .That().DoNotHaveNameMatching("^(RefazerAnonimizacoes|ComandoRefazerAnonimizacoes)")
            .ShouldNot().HaveDependencyOn(Reposicao)
            .GetResult();
        fora.IsSuccessful.Should().BeTrue("violações: {0}", string.Join(", ", fora.FailingTypeNames ?? []));

        Il.Chamadas(Camadas.Api, alvo => alvo.DeclaringType.FullName == Comando && alvo.Name == "ExecutarAsync")
            .Where(c => !c.StartsWith(Comando, StringComparison.Ordinal))
            .Should().OnlyContain(c => c.StartsWith("Program", StringComparison.Ordinal), "só a linha de comando chega a ele");
    }
}
