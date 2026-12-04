using Acordu.Application.Anexos;
using Acordu.Application.Common;
using Acordu.Application.EntradaEmail.Triagem;
using Acordu.Application.UnitTests.Exemplos;
using Acordu.Domain.Acesso;
using Acordu.Domain.Enums;

namespace Acordu.Application.UnitTests.EntradaEmail.Triagem;

/// <summary>
/// Spec do F15, F15k (F15-71, F15-72; design D10; contrato §18): a leitura da triagem exige <c>solicitacao.criar</c> antes
/// de consultar qualquer coisa; o item ou o anexo que não existe na empresa é <c>404</c>.
/// </summary>
public sealed class LeituraTriagemEmailTests
{
    private readonly ConsultasFalsas _consultas = new();

    private LeituraTriagemEmail Leitura(params string[] permissoes) => new(
        new ContextoDoDono(Guid.NewGuid(), Guid.NewGuid(), permissoes.Length == 0 ? [Permissoes.SolicitacaoCriar] : permissoes),
        _consultas,
        new RecebimentoAnexos(new ArmazenamentoFalso()));

    public static TheoryData<string> Leituras => ["lista", "resumo", "detalhe", "anexo"];

    private static Task Ler(LeituraTriagemEmail leitura, string qual) => qual switch
    {
        "lista" => leitura.ListarAsync(new Paginacao(1, 50)),
        "resumo" => leitura.ResumoAsync(),
        "detalhe" => leitura.DetalharAsync(Guid.NewGuid()),
        _ => leitura.UrlDoAnexoAsync(Guid.NewGuid(), Guid.NewGuid()),
    };

    [Theory] // F15-72
    [MemberData(nameof(Leituras))]
    public async Task Ler_SemSolicitacaoCriar_AcessoNegadoSemConsultar(string qual)
    {
        var acao = () => Ler(Leitura(Permissoes.SolicitacaoVer, Permissoes.SolicitacaoComentar, Permissoes.SolicitacaoEditar), qual);

        await acao.Should().ThrowAsync<AcessoNegadoException>();
        _consultas.Chamadas.Should().Be(0, "a permissão vem antes de qualquer leitura");
    }

    [Fact] // F15-71
    public async Task ResumoAsync_ComPermissao_QuantosAguardam()
    {
        _consultas.Pendentes = 3;

        var resumo = await Leitura().ResumoAsync();

        resumo.Should().Be(new ResumoTriagemDto(3));
    }

    [Fact] // F15-71
    public async Task ListarAsync_ComPermissao_APaginaDaConsulta()
    {
        var item = new ItemTriagemResumoDto(Guid.NewGuid(), "pedro@outro.com.br", "Pedro", "Orçamento", Falsos.Agora, MotivoTriagem.Desconhecido, 0);
        _consultas.Pagina = new ResultadoPaginado<ItemTriagemResumoDto>([item], 1, 50, 1);

        var pagina = await Leitura().ListarAsync(new Paginacao(1, 50));

        pagina.Itens.Should().ContainSingle().Which.Should().Be(item);
    }

    [Fact] // F15-78, F15-83: o item de outra empresa, tratado ou apagado não existe
    public async Task DetalharAsync_ItemInexistente_NaoEncontrado()
    {
        var acao = () => Leitura().DetalharAsync(Guid.NewGuid());

        await acao.Should().ThrowAsync<NaoEncontradoException>();
    }

    [Fact] // plano-2, ressalva 6: anexo de outro item, de outra empresa ou de item já tratado
    public async Task UrlDoAnexoAsync_AnexoInexistente_NaoEncontrado()
    {
        var acao = () => Leitura().UrlDoAnexoAsync(Guid.NewGuid(), Guid.NewGuid());

        await acao.Should().ThrowAsync<NaoEncontradoException>();
    }

    [Fact]
    public async Task UrlDoAnexoAsync_AnexoDoItem_UrlAssinada()
    {
        _consultas.Anexo = new AnexoArmazenado("t/triagem/i/a", "foto.png", "image/png");

        var url = await Leitura().UrlDoAnexoAsync(Guid.NewGuid(), Guid.NewGuid());

        url.Should().NotBeNull();
    }

    private sealed class ConsultasFalsas : IConsultasTriagemEmail
    {
        public int Chamadas { get; private set; }

        public int Pendentes { get; set; }

        public ResultadoPaginado<ItemTriagemResumoDto> Pagina { get; set; } = new([], 1, 50, 0);

        public AnexoArmazenado? Anexo { get; set; }

        public Task<ResultadoPaginado<ItemTriagemResumoDto>> ListarAsync(Paginacao paginacao, CancellationToken cancellationToken = default)
        {
            Chamadas++;
            return Task.FromResult(Pagina);
        }

        public Task<int> PendentesAsync(CancellationToken cancellationToken = default)
        {
            Chamadas++;
            return Task.FromResult(Pendentes);
        }

        public Task<ItemTriagemDto?> DetalharAsync(Guid id, CancellationToken cancellationToken = default)
        {
            Chamadas++;
            return Task.FromResult<ItemTriagemDto?>(null);
        }

        public Task<AnexoArmazenado?> AnexoAsync(Guid itemId, Guid anexoId, CancellationToken cancellationToken = default)
        {
            Chamadas++;
            return Task.FromResult(Anexo);
        }
    }
}
