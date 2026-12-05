using Acordu.Application.Abstractions;
using Acordu.Application.Anexos;
using Acordu.Application.Auditoria;
using Acordu.Application.Common;
using Acordu.Application.EntradaEmail.Triagem;
using Acordu.Application.Solicitacoes;
using Acordu.Application.UnitTests.Exemplos;
using Acordu.Domain.Acesso;
using Acordu.Domain.Common;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.Events;
using Acordu.Domain.Exceptions;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.UnitTests.EntradaEmail.Triagem;

/// <summary>
/// Spec do F15, F15m (F15-75, F15-80, F15-81, F15-83, F15-100 a F15-102, F15-104; design D10; contrato §18): a junção de
/// um item da triagem a uma solicitação aberta à conversa, pelo núcleo da resposta do contato; a ordem das recusas
/// (permissão → item → corpo → solicitação → contato → regras); a trilha sem o endereço nem o texto; os anexos copiados
/// antes e os da triagem apagados só depois da gravação; a corrida (<c>409 triagem-ja-tratada</c>).
/// </summary>
public sealed class JuncaoTriagemEmailTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private readonly TriagemFalsa _triagem = new();
    private readonly Repositorio<Cliente> _clientes = new();
    private readonly Repositorio<Solicitacao> _solicitacoes = new();
    private readonly Repositorio<Interacao> _interacoes = new();
    private readonly ArmazenamentoFalso _armazenamento = new();
    private readonly AuditoriaFalsa _auditoria = new();
    private readonly UnidadeFalsa _unidade = new();

    private JuncaoTriagemEmail Juncao(IUnitOfWork? unidade = null, params string[] permissoes)
    {
        var relogio = new RelogioDoTenant(new CalendariosFixos(Tenant), new RelogioFixo(Falsos.Agora));
        return new JuncaoTriagemEmail(
            new ContextoDoDono(
                Tenant, Guid.NewGuid(),
                permissoes.Length == 0 ? [Permissoes.SolicitacaoCriar, Permissoes.SolicitacaoComentar] : permissoes),
            _triagem,
            _solicitacoes,
            _clientes,
            _interacoes,
            new RespostaPeloContato(_interacoes, relogio),
            new RecebimentoAnexos(_armazenamento),
            _auditoria,
            unidade ?? _unidade,
            relogio);
    }

    private ItemTriagemEmail Item(int anexos = 1, string? texto = "Segue a foto do forno.", AnexosRecusados? recusados = null)
    {
        var id = Guid.NewGuid();
        var item = ItemTriagemEmail.Receber(
            id, Tenant, "pedro@outro.com.br", "Pedro Araújo", "RE: Forno parou", texto, MotivoTriagem.Desconhecido, [],
            [.. Enumerable.Range(0, anexos).Select(n => new NovoAnexo(
                $"foto-{n}.png", "image/png", 1024, RecebimentoAnexos.ChaveDaTriagem(Tenant, id, Guid.NewGuid())))],
            recusados, RecebimentoAnexos.Politica, Falsos.Agora);
        _triagem.Itens.Add(item);
        return item;
    }

    private (Cliente Cliente, Contato Contato, Solicitacao Solicitacao) Solicitacao(bool clienteAtivo = true)
    {
        var cliente = Domain.Entities.Cliente.Criar(Guid.NewGuid(), Tenant, "Padaria Bom Grão", null, null);
        var contato = cliente.AdicionarContato("Carlos Prado", "carlos@bomgrao.com.br", null, null);
        var solicitacao = Domain.Entities.Solicitacao.Abrir(
            Guid.NewGuid(), Tenant, cliente.Id, 7, "Forno parou", null, Prioridade.Media, OrigemSolicitacao.Portal, contato.Id,
            null, null, null, null, Falsos.Agora.AddDays(-1), CalendarioUtil.Padrao(Tenant));
        if (!clienteAtivo)
            cliente.Inativar();
        _clientes.Adicionar(cliente);
        _solicitacoes.Adicionar(solicitacao);
        return (cliente, contato, solicitacao);
    }

    /// <summary>Nada da junção recusada ficou: o item na triagem, sem mensagem, gravação, trilha nem cópia.</summary>
    private void NadaMudou(ItemTriagemEmail item)
    {
        _triagem.Itens.Should().Contain(item);
        _interacoes.Itens.Should().BeEmpty();
        _unidade.Gravacoes.Should().Be(0);
        _auditoria.Registros.Should().BeEmpty();
        _armazenamento.Copiadas.Should().BeEmpty();
        _armazenamento.Removidas.Should().BeEmpty();
    }

    [Fact] // F15-75
    public async Task JuntarAsync_ContatoDoCliente_MensagemExternaDoContatoNoCanalEmailComTextoEAnexosEItemSai()
    {
        var (_, contato, solicitacao) = Solicitacao();
        var item = Item(anexos: 2);
        var originais = item.Anexos.Select(a => a.ChaveArmazenamento).ToList();

        var id = await Juncao().JuntarAsync(item.Id, new JuncaoTriagemRequest(solicitacao.Id, contato.Id));

        var mensagem = _interacoes.Itens.Should().ContainSingle().Subject;
        mensagem.Id.Should().Be(id);
        mensagem.SolicitacaoId.Should().Be(solicitacao.Id);
        mensagem.ClienteId.Should().Be(solicitacao.ClienteId);
        mensagem.AutorId.Should().Be(contato.Id, "sem conta do portal, o autor é o próprio contato");
        mensagem.AutorEhCliente.Should().BeTrue();
        mensagem.Visibilidade.Should().Be(Visibilidade.Externa);
        mensagem.Canal.Should().Be(CanalMensagem.Email);
        mensagem.Texto.Should().Be("Segue a foto do forno.");
        mensagem.Anexos.Select(a => a.NomeArquivo).Should().Equal("foto-0.png", "foto-1.png");
        mensagem.Anexos.Should().OnlyContain(a => a.ChaveArmazenamento.StartsWith($"{Tenant}/{solicitacao.Id}/", StringComparison.Ordinal));
        _armazenamento.Copiadas.Select(c => c.Origem).Should().Equal(originais);
        _armazenamento.Removidas.Should().BeEquivalentTo(originais, "os arquivos da triagem saem depois do commit");
        _triagem.Itens.Should().BeEmpty("o item sai da triagem");
        _unidade.Gravacoes.Should().Be(1);
    }

    [Fact] // F15-75 e F15-106: os efeitos do F15-30 e do F15-31 vêm do mesmo evento da resposta do contato
    public async Task JuntarAsync_ContatoDoCliente_EventoDaMensagemDoClienteComoNaRespostaPorEmail()
    {
        var (_, contato, solicitacao) = Solicitacao();
        var item = Item();

        await Juncao().JuntarAsync(item.Id, new JuncaoTriagemRequest(solicitacao.Id, contato.Id));

        var evento = _interacoes.Itens.Single().Eventos.OfType<InteracaoRegistrada>().Should().ContainSingle().Subject;
        evento.AutorEhCliente.Should().BeTrue("a retomada e os avisos à equipe saem dele; ao contato, nenhum (F15-56)");
        evento.SolicitacaoId.Should().Be(solicitacao.Id);
    }

    [Fact] // F15-75: o contato com conta no portal escreve com a conta, como na resposta por e-mail
    public async Task JuntarAsync_ContatoComConta_AutorDaMensagemEAConta()
    {
        var (cliente, contato, solicitacao) = Solicitacao();
        var usuario = Guid.NewGuid();
        cliente.VincularUsuarioAoContato(contato.Id, usuario);
        var item = Item();

        await Juncao().JuntarAsync(item.Id, new JuncaoTriagemRequest(solicitacao.Id, contato.Id));

        _interacoes.Itens.Should().ContainSingle().Which.AutorId.Should().Be(usuario);
    }

    [Fact] // F15-75: qualquer contato ativo do cliente da solicitação (o colega, como no F15-38); a solicitação não muda de contato
    public async Task JuntarAsync_ColegaDoCliente_MensagemDoColegaSemTrocarOContatoDaSolicitacao()
    {
        var (cliente, contato, solicitacao) = Solicitacao();
        var colega = cliente.AdicionarContato("Ana Prado", "ana@bomgrao.com.br", null, null);
        var item = Item();

        await Juncao().JuntarAsync(item.Id, new JuncaoTriagemRequest(solicitacao.Id, colega.Id));

        _interacoes.Itens.Should().ContainSingle().Which.AutorId.Should().Be(colega.Id);
        solicitacao.ContatoId.Should().Be(contato.Id);
    }

    [Fact] // F15-75: só texto, sem anexos
    public async Task JuntarAsync_ItemSoComTexto_MensagemSemAnexosNemCopia()
    {
        var (_, contato, solicitacao) = Solicitacao();
        var item = Item(anexos: 0);

        await Juncao().JuntarAsync(item.Id, new JuncaoTriagemRequest(solicitacao.Id, contato.Id));

        var mensagem = _interacoes.Itens.Should().ContainSingle().Subject;
        mensagem.Texto.Should().Be("Segue a foto do forno.");
        mensagem.Anexos.Should().BeEmpty();
        _armazenamento.Copiadas.Should().BeEmpty();
    }

    [Fact] // F15-75: só anexos, sem texto
    public async Task JuntarAsync_ItemSoComAnexos_MensagemSemTexto()
    {
        var (_, contato, solicitacao) = Solicitacao();
        var item = Item(anexos: 1, texto: null);

        await Juncao().JuntarAsync(item.Id, new JuncaoTriagemRequest(solicitacao.Id, contato.Id));

        var mensagem = _interacoes.Itens.Should().ContainSingle().Subject;
        mensagem.Texto.Should().BeNull();
        mensagem.Anexos.Should().ContainSingle();
    }

    [Fact] // D15: os recusados na chegada viram a nota do sistema, como na resposta por e-mail (F15-34)
    public async Task JuntarAsync_ItemComRecusados_NotaDoSistemaInterna()
    {
        var (_, contato, solicitacao) = Solicitacao();
        var item = Item(recusados: new AnexosRecusados([new AnexoRecusado("programa.exe", MotivoRecusaAnexo.TipoNaoPermitido)]));

        await Juncao().JuntarAsync(item.Id, new JuncaoTriagemRequest(solicitacao.Id, contato.Id));

        var nota = _interacoes.Itens.Should().ContainSingle(i => i.AutorId == AutoresDoSistema.EntradaEmail).Subject;
        nota.Visibilidade.Should().Be(Visibilidade.Interna);
        nota.Canal.Should().Be(CanalMensagem.Email);
        nota.Texto.Should().Contain("programa.exe");
    }

    [Fact] // F15-75: juntar exige também solicitacao.comentar (D10)
    public async Task JuntarAsync_SemSolicitacaoComentar_AcessoNegadoSemMudarNada()
    {
        var (_, contato, solicitacao) = Solicitacao();
        var item = Item();

        var acao = () => Juncao(null, Permissoes.SolicitacaoCriar).JuntarAsync(item.Id, new JuncaoTriagemRequest(solicitacao.Id, contato.Id));

        await acao.Should().ThrowAsync<AcessoNegadoException>();
        NadaMudou(item);
    }

    [Fact] // F15-72 na junção; e a permissão antes do item (contrato §2)
    public async Task JuntarAsync_SemSolicitacaoCriar_AcessoNegadoAntesDoItem()
    {
        var (_, contato, solicitacao) = Solicitacao();

        var acao = () => Juncao(null, Permissoes.SolicitacaoVer, Permissoes.SolicitacaoComentar)
            .JuntarAsync(Guid.NewGuid(), new JuncaoTriagemRequest(solicitacao.Id, contato.Id));

        await acao.Should().ThrowAsync<AcessoNegadoException>();
    }

    [Fact] // F15-83: o item que não existe na empresa (já tratado, apagado, de outra)
    public async Task JuntarAsync_ItemInexistente_NaoEncontrado()
    {
        var (_, contato, solicitacao) = Solicitacao();

        var acao = () => Juncao().JuntarAsync(Guid.NewGuid(), new JuncaoTriagemRequest(solicitacao.Id, contato.Id));

        await acao.Should().ThrowAsync<NaoEncontradoException>();
        _unidade.Gravacoes.Should().Be(0);
    }

    [Fact] // F15-101: a solicitação de outra empresa não existe para esta
    public async Task JuntarAsync_SolicitacaoInexistente_NaoEncontradoSemMudarNada()
    {
        var item = Item();

        var acao = () => Juncao().JuntarAsync(item.Id, new JuncaoTriagemRequest(Guid.NewGuid(), Guid.NewGuid()));

        await acao.Should().ThrowAsync<NaoEncontradoException>();
        NadaMudou(item);
    }

    [Theory] // dado inválido: o corpo sem a solicitação ou sem o contato é erro no campo (400), depois do item
    [InlineData(false, true, "solicitacaoId")]
    [InlineData(true, false, "contatoId")]
    [InlineData(false, false, "solicitacaoId")]
    public async Task JuntarAsync_CorpoInvalido_ErroNoCampo(bool comSolicitacao, bool comContato, string campo)
    {
        var (_, contato, solicitacao) = Solicitacao();
        var item = Item();
        var dados = new JuncaoTriagemRequest(comSolicitacao ? solicitacao.Id : null, comContato ? contato.Id : null);

        var acao = () => Juncao().JuntarAsync(item.Id, dados);

        (await acao.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be(campo);
        NadaMudou(item);
    }

    [Fact] // F15-102: contato inativo, de outro cliente ou que não existe
    public async Task JuntarAsync_ContatoQueNaoServe_ErroNoCampoContatoId()
    {
        var (cliente, _, solicitacao) = Solicitacao();
        var (_, deOutro, _) = Solicitacao();
        var inativo = cliente.AdicionarContato("Ana", "ana@bomgrao.com.br", null, null);
        cliente.InativarContato(inativo.Id);
        var item = Item();

        foreach (var contatoId in new[] { deOutro.Id, inativo.Id, Guid.NewGuid() })
        {
            var acao = () => Juncao().JuntarAsync(item.Id, new JuncaoTriagemRequest(solicitacao.Id, contatoId));
            (await acao.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("contatoId");
        }

        NadaMudou(item);
    }

    [Fact] // plano-2, ressalva 6: a solicitação de cliente inativo não recebe a junção (como a conversão, F15-84)
    public async Task JuntarAsync_ClienteInativo_TransicaoInvalidaSemMudarNada()
    {
        var (_, contato, solicitacao) = Solicitacao(clienteAtivo: false);
        var item = Item();

        var acao = () => Juncao().JuntarAsync(item.Id, new JuncaoTriagemRequest(solicitacao.Id, contato.Id));

        await acao.Should().ThrowAsync<TransicaoInvalidaException>();
        NadaMudou(item);
    }

    [Fact] // sem texto nem anexo não há mensagem a juntar
    public async Task JuntarAsync_ItemSemTextoNemAnexo_TransicaoInvalidaSemMudarNada()
    {
        var (_, contato, solicitacao) = Solicitacao();
        var item = Item(anexos: 0, texto: null, recusados: new AnexosRecusados([new AnexoRecusado("programa.exe", MotivoRecusaAnexo.TipoNaoPermitido)]));

        var acao = () => Juncao().JuntarAsync(item.Id, new JuncaoTriagemRequest(solicitacao.Id, contato.Id));

        await acao.Should().ThrowAsync<TransicaoInvalidaException>();
        NadaMudou(item);
    }

    [Theory] // F15-100
    [InlineData(StatusSolicitacao.Fechada)]
    [InlineData(StatusSolicitacao.Cancelada)]
    public async Task JuntarAsync_SolicitacaoEncerrada_SolicitacaoEncerradaSemMudarNada(StatusSolicitacao status)
    {
        var (_, contato, solicitacao) = Solicitacao();
        if (status == StatusSolicitacao.Cancelada)
        {
            solicitacao.Cancelar("Cliente desistiu", Falsos.Agora);
        }
        else
        {
            solicitacao.Resolver(new Solucao("Troca da resistência", null, null), Falsos.Agora, CalendarioUtil.Padrao(Tenant));
            solicitacao.Fechar(Falsos.Agora);
        }

        solicitacao.Status.Should().Be(status);
        var item = Item(anexos: 1);

        var acao = () => Juncao().JuntarAsync(item.Id, new JuncaoTriagemRequest(solicitacao.Id, contato.Id));

        await acao.Should().ThrowAsync<SolicitacaoEncerradaException>();
        NadaMudou(item);
    }

    [Fact] // F15-104 na junção (design D10)
    public async Task JuntarAsync_ContatoDoCliente_TrilhaComMotivoEResultadoSemEnderecoNemTexto()
    {
        var (_, contato, solicitacao) = Solicitacao();
        var item = Item();

        var id = await Juncao().JuntarAsync(item.Id, new JuncaoTriagemRequest(solicitacao.Id, contato.Id));

        var registro = _auditoria.Registros.Should().ContainSingle().Subject;
        registro.Acao.Should().Be(AcoesAuditoria.TriagemJuncao);
        registro.AlvoTipo.Should().Be("triagem-email");
        registro.AlvoId.Should().Be(item.Id);
        registro.Dados.Should().BeEquivalentTo(new
        {
            motivo = MotivoTriagem.Desconhecido,
            solicitacaoId = solicitacao.Id,
            interacaoId = id,
            contatoId = contato.Id,
        });
    }

    [Fact] // F15-81 na junção (D10): a corrida vira 409, as cópias saem e os originais ficam
    public async Task JuntarAsync_OutraPessoaTratouNoMeio_TriagemJaTratadaSemOsArquivosNovos()
    {
        var (_, contato, solicitacao) = Solicitacao();
        var item = Item(anexos: 2);
        var corrida = new InvalidOperationException("versão");
        _triagem.Disputa = corrida;

        var acao = () => Juncao(new UnidadeQueFalha(corrida)).JuntarAsync(item.Id, new JuncaoTriagemRequest(solicitacao.Id, contato.Id));

        (await acao.Should().ThrowAsync<TriagemJaTratadaException>()).Which.InnerException.Should().BeSameAs(corrida);
        _armazenamento.Copiadas.Should().HaveCount(2);
        _armazenamento.Removidas.Should().BeEquivalentTo(_armazenamento.Copiadas.Select(c => c.Destino), "só as cópias saem");
    }

    [Fact] // F15-80 na junção: o só leitura (e outras falhas) passa como veio; as cópias saem e os originais ficam
    public async Task JuntarAsync_GravacaoFalhaPorOutroMotivo_RelancaETiraSoAsCopias()
    {
        var (_, contato, solicitacao) = Solicitacao();
        var item = Item(anexos: 1);

        var acao = () => Juncao(new UnidadeQueFalha(new EmpresaSomenteLeituraException()))
            .JuntarAsync(item.Id, new JuncaoTriagemRequest(solicitacao.Id, contato.Id));

        await acao.Should().ThrowAsync<EmpresaSomenteLeituraException>();
        _armazenamento.Removidas.Should().Equal(_armazenamento.Copiadas.Select(c => c.Destino));
        _armazenamento.Removidas.Should().NotContain(item.Anexos[0].ChaveArmazenamento);
    }

    [Fact] // F15-81: a outra pessoa tratou o item entre a leitura e a cópia (os arquivos já saíram): 409, sem gravar
    public async Task JuntarAsync_ItemSaiuAntesDaCopia_TriagemJaTratadaSemGravar()
    {
        var (_, contato, solicitacao) = Solicitacao();
        var item = Item(anexos: 2);
        _armazenamento.FalharNaCopia = 1;
        _triagem.Existe = false;

        var acao = () => Juncao().JuntarAsync(item.Id, new JuncaoTriagemRequest(solicitacao.Id, contato.Id));

        (await acao.Should().ThrowAsync<TriagemJaTratadaException>()).Which.InnerException.Should().BeOfType<IOException>();
        _interacoes.Itens.Should().BeEmpty();
        _unidade.Gravacoes.Should().Be(0);
        _auditoria.Registros.Should().BeEmpty();
    }

    [Fact] // a cópia que falha com o item ainda na triagem passa como veio
    public async Task JuntarAsync_CopiaFalhaComOItemNaTriagem_RelancaSemGravar()
    {
        var (_, contato, solicitacao) = Solicitacao();
        var item = Item(anexos: 2);
        _armazenamento.FalharNaCopia = 2;

        var acao = () => Juncao().JuntarAsync(item.Id, new JuncaoTriagemRequest(solicitacao.Id, contato.Id));

        await acao.Should().ThrowAsync<IOException>();
        _unidade.Gravacoes.Should().Be(0);
        _triagem.Itens.Should().Contain(item);
        _armazenamento.Removidas.Should().Equal(_armazenamento.Copiadas.Select(c => c.Destino));
    }

    private sealed class UnidadeQueFalha(Exception falha) : IUnitOfWork
    {
        public Task SalvarAsync(CancellationToken cancellationToken = default) => Task.FromException(falha);
    }
}
