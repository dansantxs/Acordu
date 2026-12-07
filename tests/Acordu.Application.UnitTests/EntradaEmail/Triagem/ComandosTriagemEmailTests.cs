using Acordu.Application.Abstractions;
using Acordu.Application.Anexos;
using Acordu.Application.Auditoria;
using Acordu.Application.Common;
using Acordu.Application.EntradaEmail.Triagem;
using Acordu.Application.UnitTests.Exemplos;
using Acordu.Domain.Acesso;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.UnitTests.EntradaEmail.Triagem;

/// <summary>
/// Spec do F15, F15k (F15-72, F15-76; design D10; contrato §18): o descarte de um item da triagem, a ordem das recusas
/// (permissão → item), a trilha sem o endereço nem o texto, a corrida (<c>409 triagem-ja-tratada</c>) e os arquivos que
/// saem do storage só depois da gravação.
/// </summary>
public sealed class ComandosTriagemEmailTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private readonly TriagemFalsa _triagem = new();
    private readonly ArmazenamentoFalso _armazenamento = new();
    private readonly AuditoriaFalsa _auditoria = new();
    private readonly UnidadeFalsa _unidade = new();

    private ComandosTriagemEmail Comandos(IUnitOfWork? unidade = null, params string[] permissoes) => new(
        new ContextoDoDono(Tenant, Guid.NewGuid(), permissoes.Length == 0 ? [Permissoes.SolicitacaoCriar] : permissoes),
        _triagem,
        new RecebimentoAnexos(_armazenamento),
        _auditoria,
        unidade ?? _unidade);

    internal static ItemTriagemEmail Item(int anexos = 1, MotivoTriagem motivo = MotivoTriagem.Desconhecido)
    {
        var id = Guid.NewGuid();
        return ItemTriagemEmail.Receber(
            id, Tenant, "pedro@outro.com.br", "Pedro", "Orçamento", "Quanto custa?", motivo, [],
            [.. Enumerable.Range(0, anexos).Select(n => new NovoAnexo(
                $"foto-{n}.png", "image/png", 1024, RecebimentoAnexos.ChaveDaTriagem(Tenant, id, Guid.NewGuid())))],
            null, RecebimentoAnexos.Politica, Falsos.Agora);
    }

    [Fact] // F15-76
    public async Task DescartarAsync_ItemNaTriagem_RemoveGravaEApagaOsArquivosDepois()
    {
        var item = Item(anexos: 2);
        _triagem.Itens.Add(item);
        var chaves = item.Anexos.Select(a => a.ChaveArmazenamento).ToList();

        await Comandos().DescartarAsync(item.Id);

        _triagem.Itens.Should().BeEmpty();
        _unidade.Gravacoes.Should().Be(1);
        _armazenamento.Removidas.Should().BeEquivalentTo(chaves, "os anexos saem do storage com o item");
    }

    [Fact] // F15-76, F15-104 (trilha do descarte)
    public async Task DescartarAsync_ItemNaTriagem_TrilhaComOMotivoSemEnderecoNemTexto()
    {
        var item = Item(motivo: MotivoTriagem.ContatoInativo);
        _triagem.Itens.Add(item);

        await Comandos().DescartarAsync(item.Id);

        var registro = _auditoria.Registros.Should().ContainSingle().Subject;
        registro.Acao.Should().Be(AcoesAuditoria.TriagemDescarte);
        registro.AlvoTipo.Should().Be("triagem-email");
        registro.AlvoId.Should().Be(item.Id);
        registro.Dados.Should().BeEquivalentTo(new { motivo = MotivoTriagem.ContatoInativo });
    }

    [Fact] // F15-72
    public async Task DescartarAsync_SemSolicitacaoCriar_AcessoNegadoSemMudarNada()
    {
        var item = Item();
        _triagem.Itens.Add(item);

        var acao = () => Comandos(null, Permissoes.SolicitacaoVer, Permissoes.SolicitacaoComentar).DescartarAsync(item.Id);

        await acao.Should().ThrowAsync<AcessoNegadoException>();
        _triagem.Itens.Should().ContainSingle();
        _unidade.Gravacoes.Should().Be(0);
        _armazenamento.Removidas.Should().BeEmpty();
    }

    [Fact] // permissão antes do item (contrato §2): sem a permissão, nem o 404 revela o que existe
    public async Task DescartarAsync_SemPermissaoEItemInexistente_AcessoNegado()
    {
        var acao = () => Comandos(null, Permissoes.SolicitacaoVer).DescartarAsync(Guid.NewGuid());

        await acao.Should().ThrowAsync<AcessoNegadoException>();
    }

    [Fact] // F15-83 no descarte: o item que já saiu (ou de outra empresa) não existe
    public async Task DescartarAsync_ItemInexistente_NaoEncontrado()
    {
        var acao = () => Comandos().DescartarAsync(Guid.NewGuid());

        await acao.Should().ThrowAsync<NaoEncontradoException>();
        _unidade.Gravacoes.Should().Be(0);
        _auditoria.Registros.Should().BeEmpty();
    }

    [Fact] // F15-81 no descarte (design D10): a corrida vira 409 e nenhum arquivo sai
    public async Task DescartarAsync_OutraPessoaTratouNoMeio_TriagemJaTratadaSemApagarArquivos()
    {
        var item = Item();
        _triagem.Itens.Add(item);
        var corrida = new InvalidOperationException("versão");
        _triagem.Disputa = corrida;

        var acao = () => Comandos(new UnidadeQueFalha(corrida)).DescartarAsync(item.Id);

        (await acao.Should().ThrowAsync<TriagemJaTratadaException>()).Which.InnerException.Should().BeSameAs(corrida);
        _armazenamento.Removidas.Should().BeEmpty("a gravação não aconteceu");
    }

    [Fact] // só leitura e outras falhas: passam como vieram, sem virar 409 e sem apagar arquivo
    public async Task DescartarAsync_GravacaoFalhaPorOutroMotivo_RelancaSemApagarArquivos()
    {
        var item = Item();
        _triagem.Itens.Add(item);
        var falha = new EmpresaSomenteLeituraException();

        var acao = () => Comandos(new UnidadeQueFalha(falha)).DescartarAsync(item.Id);

        await acao.Should().ThrowAsync<EmpresaSomenteLeituraException>();
        _armazenamento.Removidas.Should().BeEmpty();
    }

    [Fact] // melhor esforço: o storage fora do ar não desfaz o descarte
    public async Task DescartarAsync_StorageFalhaAoApagar_DescarteValeMesmoAssim()
    {
        var item = Item();
        _triagem.Itens.Add(item);
        var comandos = new ComandosTriagemEmail(
            new ContextoDoDono(Tenant, Guid.NewGuid(), Permissoes.SolicitacaoCriar), _triagem,
            new RecebimentoAnexos(new ArmazenamentoFalso(falhar: true)), _auditoria, _unidade);

        await comandos.DescartarAsync(item.Id);

        _triagem.Itens.Should().BeEmpty();
        _unidade.Gravacoes.Should().Be(1);
    }

    private sealed class UnidadeQueFalha(Exception falha) : IUnitOfWork
    {
        public Task SalvarAsync(CancellationToken cancellationToken = default) => Task.FromException(falha);
    }
}

/// <summary>A triagem em memória; <see cref="Disputa"/> é a exceção que conta como "o item saiu no meio".</summary>
internal sealed class TriagemFalsa : ITriagemEmail
{
    public List<ItemTriagemEmail> Itens { get; } = [];

    public Exception? Disputa { get; set; }

    public Task<ItemTriagemEmail?> ObterAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Itens.Find(i => i.Id == id));

    /// <summary>Nulo: o item existe se está em <see cref="Itens"/>; senão, a resposta fixa (outra pessoa o tratou no meio).</summary>
    public bool? Existe { get; set; }

    public Task<bool> ExisteAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Existe ?? Itens.Exists(i => i.Id == id));

    public void Remover(ItemTriagemEmail item) => Itens.Remove(item);

    public bool SaiuNoMeio(Exception excecao) => ReferenceEquals(excecao, Disputa);
}
