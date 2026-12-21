using System.Text.Json;
using System.Text.Json.Serialization;
using Acordu.Application.Common.Csv;
using Acordu.Domain.Enums;

namespace Acordu.Application.UnitTests.Common.Csv;

/// <summary>
/// Os rótulos dos CSV das listagens (design do F19, §1.2; F19-31) contra a <i>fixture</i> <c>tests/fixtures/rotulos-listas.json</c>,
/// que guarda os textos da tela: cada valor de cada enum tem caso, e o texto é o mesmo.
/// </summary>
public sealed class RotulosTests
{
    private static readonly JsonSerializerOptions Enums = new()
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper) },
    };

    [Fact] // F19-31
    public void Status_CadaValor_TextoDaFixture() =>
        Conferir<StatusSolicitacao>("status", v => Rotulos.Status(v));

    [Fact] // F19-31
    public void Prioridade_CadaValor_TextoDaFixture() =>
        Conferir<Prioridade>("prioridade", v => Rotulos.Prioridade(v));

    [Fact] // F19-31
    public void SituacaoSla_CadaValor_TextoDaFixtureESemSlaVazio() =>
        Conferir<SituacaoSla>("situacaoSla", v => Rotulos.SituacaoSla(v));

    [Fact] // F19-31
    public void Origem_CadaValor_TextoDaFixture() =>
        Conferir<OrigemSolicitacao>("origem", v => Rotulos.Origem(v));

    [Fact] // F19-31
    public void TipoContrato_CadaValor_TextoDaFixture() =>
        Conferir<TipoContrato>("tipoContrato", v => Rotulos.TipoContrato(v));

    [Fact] // F19-31
    public void StatusContrato_CadaValor_TextoDaFixture() =>
        Conferir<StatusContrato>("statusContrato", v => Rotulos.StatusContrato(v));

    [Fact] // F19-31 (projetos, F19f)
    public void StatusProjeto_CadaValor_TextoDaFixture() =>
        Conferir<StatusProjeto>("statusProjeto", v => Rotulos.StatusProjeto(v));

    [Fact] // F19-31 (recorrências, F19f)
    public void Periodicidade_CadaValor_TextoDaFixture() =>
        Conferir<Periodicidade>("periodicidade", v => Rotulos.Periodicidade(v));

    [Fact] // F19-31 (recorrências, F19f)
    public void StatusRecorrencia_CadaValor_TextoDaFixture() =>
        Conferir<StatusRecorrencia>("statusRecorrencia", v => Rotulos.StatusRecorrencia(v));

    [Fact] // F19-32 (F19f): o responsável da recorrência e o autor da trilha como a tela os diz
    public void Constantes_ResponsavelDaRecorrenciaESistema_TextoDaFixture()
    {
        using var fixture = Ler();
        Rotulos.ResponsavelDeCadaCliente.Should().Be(fixture.RootElement.GetProperty("responsavelDeCadaCliente").GetString());
        Rotulos.PessoaQueSaiu.Should().Be(fixture.RootElement.GetProperty("pessoaQueSaiu").GetString());
        Rotulos.Sistema.Should().Be(fixture.RootElement.GetProperty("sistema").GetString());
    }

    [Fact]
    public void Constantes_PausadoESemResponsavel_TextoDaFixture()
    {
        using var fixture = Ler();
        Rotulos.Pausado.Should().Be(fixture.RootElement.GetProperty("pausado").GetString());
        Rotulos.SemResponsavel.Should().Be(fixture.RootElement.GetProperty("semResponsavel").GetString());
    }

    private static void Conferir<TEnum>(string grupo, Func<TEnum, string?> rotulo)
        where TEnum : struct, Enum
    {
        using var fixture = Ler();
        var casos = fixture.RootElement.GetProperty(grupo).EnumerateObject()
            .ToDictionary(p => JsonSerializer.Deserialize<TEnum>($"\"{p.Name}\"", Enums), p => p.Value.GetString());

        casos.Keys.Should().BeEquivalentTo(Enum.GetValues<TEnum>(), "cada valor do enum tem o seu rótulo na fixture");
        foreach (var (valor, texto) in casos)
            rotulo(valor).Should().Be(texto, "rótulo de {0}", valor);
    }

    private static JsonDocument Ler() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(RaizDoRepositorio(), "tests", "fixtures", "rotulos-listas.json")));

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
