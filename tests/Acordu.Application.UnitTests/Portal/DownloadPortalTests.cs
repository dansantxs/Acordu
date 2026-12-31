using Acordu.Application.Abstractions;
using Acordu.Application.Anexos;
using Acordu.Application.Common;
using Acordu.Application.Entregas;
using Acordu.Application.Portal;
using Acordu.Application.UnitTests.Entregas;
using Acordu.Application.UnitTests.Exemplos;
using Acordu.Domain.Acesso;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.UnitTests.Portal;

/// <summary>
/// Spec do F17, F17d (design D3 e §1.2 "Leitura no portal"): o download do portal confere a visibilidade, registra a
/// leitura da entrega em nome do contato da sessão, com a via da sessão, e só então devolve a URL.
/// </summary>
public sealed class DownloadPortalTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid Cliente = Guid.NewGuid();
    private static readonly Guid Contato = Guid.NewGuid();

    private readonly EntregasEmMemoria _entregas = new();
    private readonly ConsultasFalsas _consultas = new();
    private readonly List<string> _ordem = [];

    private DownloadPortal Download(Guid? solicitacaoDoLink = null, IUnitOfWork? unidade = null, string[]? permissoes = null) => new(
        new ContextoDoContato(permissoes ?? [Permissoes.PortalSolicitacaoVer]),
        new PortalFixo(new ContatoDoPortal(Contato, Cliente, EscopoPortal.TodasDoCliente, solicitacaoDoLink)),
        _consultas,
        new RegistroDeLeitura(_entregas, unidade ?? new UnidadeQueAnota(_ordem), new RelogioFixo(Falsos.Agora)),
        new RecebimentoAnexos(new ArmazenamentoQueAnota(_ordem)));

    /// <summary>Uma resposta EXTERNA da equipe com dois anexos, visíveis ao contato; o primeiro é entrega.</summary>
    private Interacao Mensagem()
    {
        var interacao = Interacao.Registrar(
            Guid.NewGuid(), Empresa, Cliente, Guid.NewGuid(), Guid.NewGuid(), false, "Segue", Visibilidade.Externa, CanalMensagem.Acordu,
            [new NovoAnexo("proposta.pdf", "application/pdf", 2048, "k/1"), new NovoAnexo("arte.png", "image/png", 1024, "k/2")],
            new PoliticaAnexos(20L * 1024 * 1024, ["image/png", "application/pdf"], 5), Falsos.Agora.AddDays(-1));
        _entregas.Itens.Add(EntregaFormal.Marcar(Guid.NewGuid(), interacao, interacao.Anexos[0].Id, Guid.NewGuid(), Falsos.Agora.AddDays(-1)));
        foreach (var anexo in interacao.Anexos)
            _consultas.Visiveis[anexo.Id] = new AnexoArmazenado(anexo.ChaveArmazenamento, anexo.NomeArquivo, anexo.TipoConteudo);
        return interacao;
    }

    [Fact] // F17-16: a leitura é gravada antes de a URL sair
    public async Task UrlAsync_EntregaPelaConta_LeituraPeloPortalGravadaAntesDaUrl()
    {
        var mensagem = Mensagem();

        var url = await Download().UrlAsync(mensagem.Anexos[0].Id);

        url.Should().NotBeNull();
        var leitura = _entregas.Leituras.Should().ContainSingle().Subject;
        leitura.ContatoId.Should().Be(Contato);
        leitura.Via.Should().Be(ViaLeitura.Portal);
        _ordem.Should().Equal("gravou", "url");
    }

    [Fact] // F17-18
    public async Task UrlAsync_SessaoDeLink_LeituraPeloLinkEmNomeDoContatoDoLink()
    {
        var mensagem = Mensagem();

        await Download(solicitacaoDoLink: mensagem.SolicitacaoId).UrlAsync(mensagem.Anexos[0].Id);

        var leitura = _entregas.Leituras.Should().ContainSingle().Subject;
        leitura.ContatoId.Should().Be(Contato);
        leitura.Via.Should().Be(ViaLeitura.Link);
    }

    [Fact] // F17-20
    public async Task UrlAsync_AnexoSemMarca_UrlSemTravaNemGravacao()
    {
        var mensagem = Mensagem();

        await Download().UrlAsync(mensagem.Anexos[1].Id);

        _entregas.Leituras.Should().BeEmpty();
        _entregas.Travadas.Should().BeEmpty();
        _ordem.Should().Equal("url");
    }

    [Fact] // F17-22 a F17-25: anexo que o contato não vê é 404 antes de qualquer trava ou gravação
    public async Task UrlAsync_AnexoNaoVisivel_NaoEncontradoSemTravaNemGravacao()
    {
        var mensagem = Mensagem();
        _consultas.Visiveis.Clear();

        var acao = () => Download().UrlAsync(mensagem.Anexos[0].Id);

        await acao.Should().ThrowAsync<NaoEncontradoException>();
        _entregas.Travadas.Should().BeEmpty();
        _entregas.Leituras.Should().BeEmpty();
        _ordem.Should().BeEmpty();
    }

    [Fact] // permissão antes de tudo
    public async Task UrlAsync_SemPermissaoDeVer_AcessoNegadoSemGravar()
    {
        var mensagem = Mensagem();

        var acao = () => Download(permissoes: []).UrlAsync(mensagem.Anexos[0].Id);

        await acao.Should().ThrowAsync<AcessoNegadoException>();
        _entregas.Travadas.Should().BeEmpty();
        _ordem.Should().BeEmpty();
    }

    [Fact] // design D3: falha na gravação → 500 sem URL
    public async Task UrlAsync_FalhaAoGravarALeitura_RelancaSemUrl()
    {
        var mensagem = Mensagem();

        var acao = () => Download(unidade: new UnidadeQueFalha()).UrlAsync(mensagem.Anexos[0].Id);

        await acao.Should().ThrowAsync<InvalidOperationException>();
        _ordem.Should().NotContain("url");
    }

    private sealed class ContextoDoContato(string[] permissoes) : ITenantContext
    {
        public Guid? TenantId => Empresa;

        public bool EhCliente => true;

        public Guid? ClienteId => Cliente;

        public Guid? UsuarioId => Guid.NewGuid();

        public string? Papel => "Cliente";

        public IReadOnlySet<string> Permissoes { get; } = permissoes.ToHashSet(StringComparer.Ordinal);

        public EscopoPortal? EscopoPortal => Domain.Enums.EscopoPortal.TodasDoCliente;

        public Guid? AcessoPortalId => null;

        public Guid? SolicitacaoPermitida => null;
    }

    private sealed class PortalFixo(ContatoDoPortal contato) : IPortalAtual
    {
        public Task<ContatoDoPortal?> ObterAsync(CancellationToken cancellationToken = default) => Task.FromResult<ContatoDoPortal?>(contato);

        public Task<ContatoDoPortal?> RelerAsync(CancellationToken cancellationToken = default) => ObterAsync(cancellationToken);
    }

    private sealed class UnidadeQueAnota(List<string> ordem) : IUnitOfWork
    {
        public Task SalvarAsync(CancellationToken cancellationToken = default)
        {
            ordem.Add("gravou");
            return Task.CompletedTask;
        }
    }

    private sealed class UnidadeQueFalha : IUnitOfWork
    {
        public Task SalvarAsync(CancellationToken cancellationToken = default) =>
            Task.FromException(new InvalidOperationException("banco fora do ar"));
    }

    private sealed class ArmazenamentoQueAnota(List<string> ordem) : IArmazenamentoArquivos
    {
        public Task EnviarAsync(string chave, Stream conteudo, long tamanhoBytes, string tipoConteudo, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task CopiarAsync(string origem, string destino, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task RemoverAsync(string chave, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Uri UrlDeDownload(string chave, string nomeArquivo, string tipoConteudo, TimeSpan validade)
        {
            ordem.Add("url");
            return new Uri("https://exemplo.invalid/");
        }
    }

    /// <summary>Só o anexo visível ao contato; as demais leituras do portal não entram aqui.</summary>
    private sealed class ConsultasFalsas : IConsultasPortal
    {
        public Dictionary<Guid, AnexoArmazenado> Visiveis { get; } = [];

        public Task<AnexoArmazenado?> AnexoAsync(ContatoDoPortal contato, Guid anexoId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Visiveis.GetValueOrDefault(anexoId));

        public Task<PortalEuDto?> EuAsync(ContatoDoPortal contato, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<ResultadoPaginado<SolicitacaoPortalResumoDto>> ListarSolicitacoesAsync(
            ContatoDoPortal contato, IReadOnlyCollection<StatusExterno>? status, bool podeAprovar, Paginacao paginacao,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<SolicitacaoPortalDto?> DetalharSolicitacaoAsync(
            ContatoDoPortal contato, Guid id, bool podeAprovar, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<InteracaoPortalDto>?> InteracoesAsync(
            ContatoDoPortal contato, Guid solicitacaoId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<ContratoPortalDto>> ContratosAsync(DateOnly hoje, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<SaldoContratoPortal?> SaldoAsync(
            Guid contratoId, MesReferencia periodo, DateOnly hoje, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
