using NetArchTest.Rules;

namespace Acordu.ArchitectureTests;

/// <summary>
/// ADR 0014, item 4, e F14-62 (RNF-PRIV-01): a área de operação (casos de uso, DTOs e as consultas dela na Infrastructure)
/// não referencia tipos de negócio do prestador nem os DTOs deles, nem o portal. O que ela vê está declarado nos DTOs
/// próprios; com o contexto de tenant vazio, os filtros não devolveriam nada de qualquer jeito.
/// </summary>
public sealed class AreaOperacaoTests
{
    private const string AreaNaApplication = "Acordu.Application.AreaOperacao";
    private const string ConsultasDaArea = "Acordu.Infrastructure.Persistence.AreaOperacao";

    /// <summary>Clientes, contatos, solicitações, tarefas, horas, contratos, anexos e o que pende deles.</summary>
    private static readonly string[] TiposDeNegocio =
    [
        "Acordu.Domain.Entities.Cliente",
        "Acordu.Domain.Entities.Contato",
        "Acordu.Domain.Entities.Solicitacao",
        "Acordu.Domain.Entities.Interacao",
        "Acordu.Domain.Entities.Tarefa",
        "Acordu.Domain.Entities.ComentarioTarefa",
        "Acordu.Domain.Entities.ItemChecklist",
        "Acordu.Domain.Entities.RecorrenciaTarefa",
        "Acordu.Domain.Entities.Projeto",
        "Acordu.Domain.Entities.Apontamento",
        "Acordu.Domain.Entities.Cronometro",
        "Acordu.Domain.Entities.Contrato",
        "Acordu.Domain.Entities.AjusteSaldo",
        "Acordu.Domain.Entities.Anexo",
        "Acordu.Domain.Entities.AcessoPortal",
        "Acordu.Domain.Entities.ConvitePortal",
        "Acordu.Domain.Entities.Categoria",
        "Acordu.Application.Clientes",
        "Acordu.Application.Solicitacoes",
        "Acordu.Application.Tarefas",
        "Acordu.Application.Projetos",
        "Acordu.Application.Recorrencias",
        "Acordu.Application.Apontamentos",
        "Acordu.Application.Contratos",
        "Acordu.Application.Anexos",
        "Acordu.Application.Categorias",
        "Acordu.Application.Dashboard",
        "Acordu.Application.Agenda",
        "Acordu.Application.Atividades",
        "Acordu.Application.Colaboracao",
        "Acordu.Application.Capacidade",
        "Acordu.Application.AcessosPortal",
        "Acordu.Application.Portal",
    ];

    [Fact]
    public void AreaDaOperacao_ExisteNasDuasCamadas()
    {
        Camadas.Application.GetType(AreaNaApplication + ".IConsultasOperacao").Should().NotBeNull("o teste perde o sentido se o tipo mudar de nome");
        Camadas.Infrastructure.GetType(ConsultasDaArea + ".ConsultasOperacao").Should().NotBeNull("o teste perde o sentido se o tipo mudar de nome");
    }

    [Fact]
    public void ApplicationOperacao_NaoReferenciaTiposDeNegocioNemOPortal()
    {
        var resultado = Types.InAssembly(Camadas.Application)
            .That().ResideInNamespace(AreaNaApplication)
            .ShouldNot().HaveDependencyOnAny(TiposDeNegocio)
            .GetResult();

        resultado.IsSuccessful.Should().BeTrue(
            "a área de operação só vê a relação com a empresa (RNF-PRIV-01); violações: {0}",
            string.Join(", ", resultado.FailingTypeNames ?? []));
    }

    [Fact]
    public void ConsultasDaArea_NaoReferenciamTiposDeNegocio()
    {
        var resultado = Types.InAssembly(Camadas.Infrastructure)
            .That().ResideInNamespace(ConsultasDaArea)
            .ShouldNot().HaveDependencyOnAny(TiposDeNegocio)
            .GetResult();

        resultado.IsSuccessful.Should().BeTrue(
            "as consultas da área leem só o Tenant, a conta de quem criou e os vínculos; violações: {0}",
            string.Join(", ", resultado.FailingTypeNames ?? []));
    }

    [Fact] // ADR 0021, itens 7 e 8 (F20h): da conta, a área usa só o desafio da etapa do código
    public void ApplicationOperacao_DaAutenticacaoSoODesafio()
    {
        const string autenticacao = "Acordu.Application.Autenticacao";
        var usados = Il.TiposReferenciados(Camadas.Application, AreaNaApplication)
            .Where(par => par.Referenciado.Namespace == autenticacao)
            .Select(par => par.Referenciado.Name)
            .Distinct();

        usados.Should().BeSubsetOf(["DesafioDeLogin"], "a área não lê nem devolve outro dado da conta");
    }

    [Fact]
    public void DtosDaArea_SoComCamposDaRelacao()
    {
        var violacoes = Il.TiposReferenciados(Camadas.Application, AreaNaApplication)
            .Where(par => par.Referenciado.Namespace.StartsWith("Acordu.", StringComparison.Ordinal)
                && !par.Referenciado.Namespace.StartsWith(AreaNaApplication, StringComparison.Ordinal)
                && par.Referenciado.Name.EndsWith("Dto", StringComparison.Ordinal))
            .Select(par => $"{par.Origem} → {par.Referenciado.FullName}")
            .Distinct()
            .ToList();

        violacoes.Should().BeEmpty("a área de operação tem DTOs próprios e nunca reaproveita DTO de outra área (ADR 0014, item 4)");
    }
}
