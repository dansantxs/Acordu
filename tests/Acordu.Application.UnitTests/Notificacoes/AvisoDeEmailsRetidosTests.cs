using Acordu.Application.Abstractions;
using Acordu.Application.Notificacoes;
using Acordu.Domain.Acesso;
using Acordu.Domain.Events;

namespace Acordu.Application.UnitTests.Notificacoes;

/// <summary>
/// Design do F15, D12 (F15-90 a F15-92): o primeiro retido da hora avisa no sino quem tem <c>solicitacao.criar</c>, só no
/// sino, com a chave da hora cheia e sem nada do e-mail.
/// </summary>
public sealed class AvisoDeEmailsRetidosTests
{
    private static readonly DateTimeOffset Em = new(2026, 10, 6, 10, 42, 0, TimeSpan.FromHours(-3));

    [Fact]
    public async Task TratarAsync_PrimeiroRetidoDaHora_SinoAQuemTemSolicitacaoCriarComAChaveDaHora()
    {
        var pessoas = new PessoasFalsas(
            new PessoaDaEquipe(Guid.NewGuid(), "Dona", "dona@estudio.com.br"),
            new PessoaDaEquipe(Guid.NewGuid(), "Membro", "membro@estudio.com.br"));
        var sino = new SinoFalso();

        await new AvisoDeEmailsRetidos(pessoas, sino).TratarAsync(
            new EmailsRetidosPeloLimite(Guid.NewGuid(), Guid.NewGuid(), Em), CancellationToken.None);

        pessoas.Permissao.Should().Be(Permissoes.SolicitacaoCriar);
        sino.Registradas.Should().HaveCount(2);
        sino.Registradas.Select(n => n.UsuarioId).Should().Equal(pessoas.Todas.Select(p => p.UsuarioId));
        sino.Registradas.Should().OnlyContain(n =>
            n.Categoria == CategoriaAviso.NovaSolicitacao
            && n.Chave == "emails-retidos:2026100613"
            && n.Titulo == AvisoDeEmailsRetidos.Titulo
            && n.Link == null);
    }

    [Fact]
    public void Chave_MesmaHoraCheiaEmFusosDiferentes_MesmaChave()
    {
        AvisoDeEmailsRetidos.Chave(new DateTimeOffset(2026, 10, 6, 13, 59, 59, TimeSpan.Zero))
            .Should().Be(AvisoDeEmailsRetidos.Chave(new DateTimeOffset(2026, 10, 6, 10, 0, 0, TimeSpan.FromHours(-3))));
        AvisoDeEmailsRetidos.Chave(new DateTimeOffset(2026, 10, 6, 14, 0, 0, TimeSpan.Zero))
            .Should().Be("emails-retidos:2026100614", "a hora seguinte avisa de novo");
    }

    [Fact] // ADR 0017 e convenções §5: o texto não traz o fornecedor nem nada do e-mail
    public void Titulo_SemFornecedorNemDadoDoEmail()
    {
        AvisoDeEmailsRetidos.Titulo.Should().NotContainAny("Acordu", "@", "{{");
        AvisoDeEmailsRetidos.Titulo.Length.Should().BeLessThanOrEqualTo(300);
    }

    [Fact]
    public async Task TratarAsync_NinguemComAPermissao_NadaRegistrado()
    {
        var sino = new SinoFalso();

        await new AvisoDeEmailsRetidos(new PessoasFalsas(), sino).TratarAsync(
            new EmailsRetidosPeloLimite(Guid.NewGuid(), Guid.NewGuid(), Em), CancellationToken.None);

        sino.Registradas.Should().BeEmpty();
    }

    private sealed class PessoasFalsas(params PessoaDaEquipe[] pessoas) : IPessoasDaEquipe
    {
        public IReadOnlyList<PessoaDaEquipe> Todas { get; } = pessoas;

        public string? Permissao { get; private set; }

        public Task<IReadOnlyList<PessoaDaEquipe>> ComPermissaoAsync(string permissao, CancellationToken cancellationToken = default)
        {
            Permissao = permissao;
            return Task.FromResult(Todas);
        }

        public Task<PessoaDaEquipe?> ObterAsync(Guid usuarioId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class SinoFalso : INotificacoes
    {
        public List<(Guid UsuarioId, CategoriaAviso Categoria, string Chave, string Titulo, Uri? Link)> Registradas { get; } = [];

        public Task RegistrarAsync(
            Guid usuarioId, CategoriaAviso categoria, string chave, string titulo, Uri? link, CancellationToken cancellationToken = default)
        {
            Registradas.Add((usuarioId, categoria, chave, titulo, link));
            return Task.CompletedTask;
        }
    }
}
