using Acordu.Application.Abstractions;
using Acordu.Application.AcessosPortal;
using Acordu.Application.Common;
using Acordu.Application.Solicitacoes;
using Acordu.Domain.Common;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;

namespace Acordu.Application.UnitTests.AcessosPortal;

/// <summary>
/// Spec do F23, F23b (F23-117, F23-118; design D6 e §1.4): o acerto dos links depois do envio nunca devolve o aviso à outbox,
/// que mandaria o e-mail outra vez. O resto, com o banco, está no <c>LinkSubstituidoTests</c>.
/// </summary>
public sealed class LinksDoContatoTests
{
    private static readonly DateTimeOffset Agora = new(2026, 10, 6, 13, 0, 0, TimeSpan.Zero);
    private static readonly Guid Tenant = Guid.NewGuid();

    private readonly Banco _banco = new();
    private readonly LinksDoContato _links;

    public LinksDoContatoTests() =>
        _links = new LinksDoContato(_banco, _banco, _banco, new RelogioDoTenant(new Calendarios(), new Relogio()), _banco, _banco);

    private async Task<(AcessoPortal Anterior, AcessoPortal DoMeio, AcessoPortal Ultimo)> TresAsync()
    {
        var contato = Guid.NewGuid();
        async Task<AcessoPortal> UmAsync() =>
            (await _links.EmitirAsync(_banco.Solicitacao, contato, TimeSpan.FromDays(30))).Acesso;
        return (await UmAsync(), await UmAsync(), await UmAsync());
    }

    [Fact]
    public async Task Substituir_SoOsEmitidosAntes()
    {
        var (anterior, doMeio, ultimo) = await TresAsync();

        await _links.SubstituirAnterioresAsync(doMeio);

        anterior.Substituido.Should().BeTrue();
        doMeio.Substituido.Should().BeFalse();
        ultimo.Substituido.Should().BeFalse("é de um aviso mais novo, que ainda não terminou");
        _banco.Salvamentos.Should().Be(1);
    }

    [Fact]
    public async Task Descartar_SoORecusado()
    {
        var (anterior, doMeio, ultimo) = await TresAsync();

        await _links.DescartarAsync(doMeio);

        doMeio.Revogado.Should().BeTrue();
        new[] { anterior, ultimo }.Should().OnlyContain(l => !l.Revogado && !l.Substituido);
    }

    [Theory]
    [InlineData(1, 2, 0)]
    [InlineData(2, 2, 1)]
    public async Task Substituir_GravacaoFalha_TentaMaisUmaVezEDepoisSoRegistra(int falhas, int salvamentos, int registradas)
    {
        var (_, _, ultimo) = await TresAsync();
        _banco.Falhar = falhas;

        await _links.SubstituirAnterioresAsync(ultimo);

        _banco.Salvamentos.Should().Be(salvamentos);
        _banco.Travas.Should().Be(salvamentos, "a segunda tentativa trava e relê de novo");
        _banco.Desfeitas.Should().Be(falhas, "cada falha é desfeita, também a última");
        _banco.Registradas.Should().Be(registradas);
    }

    [Fact]
    public async Task Substituir_SolicitacaoSumiu_SoSoltaATrava()
    {
        var (anterior, _, ultimo) = await TresAsync();
        _banco.SemSolicitacao = true;

        await _links.SubstituirAnterioresAsync(ultimo);

        anterior.Substituido.Should().BeFalse();
        _banco.Salvamentos.Should().Be(1);
    }

    private sealed class Banco : IRepositorio<AcessoPortal>, IAcessosDoPortal, ITravaDaSolicitacao, IUnitOfWork, IFalhasNosLinks
    {
        private readonly List<AcessoPortal> _acessos = [];

        public Solicitacao Solicitacao { get; } = Solicitacao.Abrir(
            Guid.NewGuid(), Tenant, Guid.NewGuid(), 7, "Trocar a logo", null, Prioridade.Media, OrigemSolicitacao.Interna,
            null, null, null, null, null, Agora, CalendarioUtil.Padrao(Tenant));

        public int Falhar { get; set; }

        public bool SemSolicitacao { get; set; }

        public int Salvamentos { get; private set; }

        public int Travas { get; private set; }

        public int Registradas { get; private set; }

        public int Desfeitas { get; private set; }

        public Task<AcessoPortal?> ObterPorIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(_acessos.FirstOrDefault(a => a.Id == id));

        public void Adicionar(AcessoPortal entidade) => _acessos.Add(entidade);

        public void Remover(AcessoPortal entidade) => _acessos.Remove(entidade);

        public Task<IReadOnlyList<ConvitePortal>> ConvitesPendentesAsync(Guid contatoId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ConvitePortal>>([]);

        public Task<IReadOnlyList<AcessoPortal>> LinksNaoRevogadosAsync(Guid contatoId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AcessoPortal>>([.. _acessos.Where(a => a.ContatoId == contatoId && !a.Revogado)]);

        public Task<IReadOnlyList<AcessoPortal>> LinksNaoRevogadosAsync(
            Guid solicitacaoId, Guid contatoId, CancellationToken cancellationToken = default) => LinksNaoRevogadosAsync(contatoId, cancellationToken);

        public Task<DateTimeOffset?> UltimaEmissaoAsync(
            Guid solicitacaoId, Guid contatoId, CancellationToken cancellationToken = default) =>
            Task.FromResult(_acessos.Max(a => (DateTimeOffset?)a.EmitidoEm));

        public Task DesfazerAsync(Guid solicitacaoId, Guid contatoId)
        {
            Desfeitas++;
            return Task.CompletedTask;
        }

        public Task<Solicitacao?> TravarAsync(Guid solicitacaoId, CancellationToken cancellationToken = default)
        {
            Travas++;
            return Task.FromResult(SemSolicitacao ? null : Solicitacao);
        }

        public Task SalvarAsync(CancellationToken cancellationToken = default) =>
            ++Salvamentos <= Falhar ? throw new InvalidOperationException("versão divergente") : Task.CompletedTask;

        public void Registrar(Guid solicitacaoId, Exception erro) => Registradas++;
    }

    private sealed class Calendarios : ICalendarios
    {
        public Task<CalendarioUtil> DoTenantAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CalendarioUtil.Padrao(Tenant));

        public Task<CalendarioUtil> ParaEdicaoAsync(CancellationToken cancellationToken = default) => DoTenantAsync(cancellationToken);
    }

    private sealed class Relogio : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Agora;
    }
}
