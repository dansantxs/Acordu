using Acordu.Application.Abstractions;
using Acordu.Application.Anexos;
using Acordu.Application.Auditoria;
using Acordu.Application.Clientes;
using Acordu.Application.Common;
using Acordu.Application.Contratos;
using Acordu.Application.EntradaEmail.Triagem;
using Acordu.Application.Solicitacoes;
using Acordu.Application.UnitTests.Exemplos;
using Acordu.Domain.Acesso;
using Acordu.Domain.Common;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.Exceptions;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.UnitTests.EntradaEmail.Triagem;

/// <summary>
/// Spec do F15, F15l (F15-73, F15-74, F15-78, F15-82, F15-84, F15-99; design D10; contrato §18): a conversão de um item da
/// triagem em solicitação pelo núcleo da abertura pelo contato, com o contato escolhido ou o remetente cadastrado; a ordem
/// das recusas (permissão → item → corpo → cliente → contato → regras); a trilha sem o endereço nem o texto; os anexos
/// copiados antes e os da triagem apagados só depois da gravação; a corrida (<c>409 triagem-ja-tratada</c>).
/// </summary>
public sealed class ConversaoTriagemEmailTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private readonly TriagemFalsa _triagem = new();
    private readonly Repositorio<Cliente> _clientes = new();
    private readonly Repositorio<Solicitacao> _solicitacoes = new();
    private readonly Repositorio<Interacao> _interacoes = new();
    private readonly ArmazenamentoFalso _armazenamento = new();
    private readonly AuditoriaFalsa _auditoria = new();
    private readonly UnidadeFalsa _unidade = new();

    private ConversaoTriagemEmail Conversao(IUnitOfWork? unidade = null, params string[] permissoes)
    {
        var calendarios = new CalendariosFixos(Tenant);
        var relogio = new RelogioDoTenant(calendarios, new RelogioFixo(Falsos.Agora));
        return new ConversaoTriagemEmail(
            new ContextoDoDono(
                Tenant, Guid.NewGuid(),
                permissoes.Length == 0 ? [Permissoes.SolicitacaoCriar, Permissoes.ClienteGerenciar] : permissoes),
            _triagem,
            _clientes,
            _interacoes,
            new AberturaPeloContato(
                _solicitacoes, new Repositorio<Contrato>(), _interacoes, new SemContratos(), new Protocolo(42), calendarios, relogio),
            new RecebimentoAnexos(_armazenamento),
            _auditoria,
            unidade ?? _unidade,
            relogio,
            new SemDisputa());
    }

    private sealed class SemDisputa : IContatosSimultaneos
    {
        public bool EmailGravadoNoMeio(Exception excecao) => false;

        public bool NumeroGravadoNoMeio(Exception excecao) => false;
    }

    private ItemTriagemEmail Item(
        int anexos = 1, string? remetente = "pedro@outro.com.br", string? nome = "Pedro Araújo", AnexosRecusados? recusados = null)
    {
        var id = Guid.NewGuid();
        var item = ItemTriagemEmail.Receber(
            id, Tenant, remetente, nome, "RE: Orçamento do forno", "Quanto custa?", MotivoTriagem.Desconhecido, [],
            [.. Enumerable.Range(0, anexos).Select(n => new NovoAnexo(
                $"foto-{n}.png", "image/png", 1024, RecebimentoAnexos.ChaveDaTriagem(Tenant, id, Guid.NewGuid())))],
            recusados, RecebimentoAnexos.Politica, Falsos.Agora);
        _triagem.Itens.Add(item);
        return item;
    }

    private (Cliente Cliente, Contato Contato) Cliente(bool ativo = true)
    {
        var cliente = Domain.Entities.Cliente.Criar(Guid.NewGuid(), Tenant, "Padaria Bom Grão", null, null);
        var contato = cliente.AdicionarContato("Carlos Prado", "carlos@bomgrao.com.br", null, null);
        if (!ativo)
            cliente.Inativar();
        _clientes.Adicionar(cliente);
        return (cliente, contato);
    }

    /// <summary>Nada da conversão recusada ficou: o item na triagem, sem solicitação, gravação, trilha nem cópia.</summary>
    private void NadaMudou(ItemTriagemEmail item)
    {
        _triagem.Itens.Should().Contain(item);
        _solicitacoes.Itens.Should().BeEmpty();
        _interacoes.Itens.Should().BeEmpty();
        _unidade.Gravacoes.Should().Be(0);
        _auditoria.Registros.Should().BeEmpty();
        _armazenamento.Copiadas.Should().BeEmpty();
        _armazenamento.Removidas.Should().BeEmpty();
    }

    [Fact] // F15-73
    public async Task ConverterAsync_ContatoEscolhido_SolicitacaoDeOrigemEmailComOContatoEOItemSai()
    {
        var (cliente, contato) = Cliente();
        var item = Item(anexos: 2);

        var id = await Conversao().ConverterAsync(item.Id, new ConversaoTriagemRequest(cliente.Id, contato.Id, null));

        var solicitacao = _solicitacoes.Itens.Should().ContainSingle().Subject;
        solicitacao.Id.Should().Be(id);
        solicitacao.Origem.Should().Be(OrigemSolicitacao.Email);
        solicitacao.ClienteId.Should().Be(cliente.Id);
        solicitacao.ContatoId.Should().Be(contato.Id);
        solicitacao.Titulo.Should().Be("Orçamento do forno");
        solicitacao.Descricao.Should().Be("Quanto custa?");
        solicitacao.Prioridade.Should().Be(Prioridade.Media);
        solicitacao.ResponsavelId.Should().BeNull();
        _triagem.Itens.Should().BeEmpty("o item sai da triagem");
        _unidade.Gravacoes.Should().Be(1);
    }

    [Fact] // F15-73: os anexos vão à chave da solicitação, como a primeira mensagem do contato
    public async Task ConverterAsync_ItemComAnexos_CopiadosParaAChaveDaSolicitacaoEOsDaTriagemSaemDepois()
    {
        var (cliente, contato) = Cliente();
        var item = Item(anexos: 2);
        var originais = item.Anexos.Select(a => a.ChaveArmazenamento).ToList();

        var id = await Conversao().ConverterAsync(item.Id, new ConversaoTriagemRequest(cliente.Id, contato.Id, null));

        var mensagem = _interacoes.Itens.Should().ContainSingle().Subject;
        mensagem.AutorId.Should().Be(contato.Id, "sem conta do portal, o autor é o próprio contato");
        mensagem.AutorEhCliente.Should().BeTrue();
        mensagem.Visibilidade.Should().Be(Visibilidade.Externa);
        mensagem.Canal.Should().Be(CanalMensagem.Email);
        mensagem.Texto.Should().BeNull();
        mensagem.Anexos.Select(a => a.NomeArquivo).Should().Equal("foto-0.png", "foto-1.png");
        mensagem.Anexos.Should().OnlyContain(a => a.ChaveArmazenamento.StartsWith($"{Tenant}/{id}/", StringComparison.Ordinal));
        _armazenamento.Copiadas.Select(c => c.Origem).Should().Equal(originais);
        _armazenamento.Copiadas.Select(c => c.Destino).Should().Equal(mensagem.Anexos.Select(a => a.ChaveArmazenamento));
        _armazenamento.Removidas.Should().BeEquivalentTo(originais, "os arquivos da triagem saem depois do commit");
    }

    [Fact] // F15-73: sem anexos, nenhuma mensagem do contato (como na abertura)
    public async Task ConverterAsync_ItemSemAnexos_SemMensagemNemCopia()
    {
        var (cliente, contato) = Cliente();
        var item = Item(anexos: 0);

        await Conversao().ConverterAsync(item.Id, new ConversaoTriagemRequest(cliente.Id, contato.Id, null));

        _interacoes.Itens.Should().BeEmpty();
        _armazenamento.Copiadas.Should().BeEmpty();
    }

    [Fact] // F15-73 (D15): os recusados na chegada viram a nota do sistema, como na abertura por e-mail
    public async Task ConverterAsync_ItemComRecusados_NotaDoSistemaInterna()
    {
        var (cliente, contato) = Cliente();
        var item = Item(anexos: 0, recusados: new AnexosRecusados([new AnexoRecusado("programa.exe", MotivoRecusaAnexo.TipoNaoPermitido)]));

        await Conversao().ConverterAsync(item.Id, new ConversaoTriagemRequest(cliente.Id, contato.Id, null));

        var nota = _interacoes.Itens.Should().ContainSingle().Subject;
        nota.AutorId.Should().Be(AutoresDoSistema.EntradaEmail);
        nota.Visibilidade.Should().Be(Visibilidade.Interna);
        nota.Texto.Should().Contain("programa.exe");
    }

    [Fact] // F15-73: contato com conta no portal escreve com a conta, como na abertura por e-mail
    public async Task ConverterAsync_ContatoComConta_AutorDaMensagemEAConta()
    {
        var (cliente, contato) = Cliente();
        var usuario = Guid.NewGuid();
        cliente.VincularUsuarioAoContato(contato.Id, usuario);
        var item = Item();

        await Conversao().ConverterAsync(item.Id, new ConversaoTriagemRequest(cliente.Id, contato.Id, null));

        _interacoes.Itens.Should().ContainSingle().Which.AutorId.Should().Be(usuario);
    }

    [Fact] // F15-74
    public async Task ConverterAsync_CadastrarRemetente_ContatoNovoComNomeEEmailESolicitacaoComEle()
    {
        var (cliente, _) = Cliente();
        var item = Item();

        await Conversao().ConverterAsync(item.Id, new ConversaoTriagemRequest(cliente.Id, null, true));

        var novo = cliente.Contatos.Should().ContainSingle(c => c.Email == "pedro@outro.com.br").Subject;
        novo.Nome.Should().Be("Pedro Araújo");
        novo.Ativo.Should().BeTrue();
        _solicitacoes.Itens.Should().ContainSingle().Which.ContatoId.Should().Be(novo.Id);
    }

    [Fact] // F15-74: o From sem nome
    public async Task ConverterAsync_CadastrarRemetenteSemNome_NomeEAParteAntesDaArroba()
    {
        var (cliente, _) = Cliente();
        var item = Item(nome: null);

        await Conversao().ConverterAsync(item.Id, new ConversaoTriagemRequest(cliente.Id, null, true));

        cliente.Contatos.Should().ContainSingle(c => c.Email == "pedro@outro.com.br").Which.Nome.Should().Be("pedro");
    }

    [Fact] // F15-74: sem remetente (From inválido ou com vários endereços), não há quem cadastrar
    public async Task ConverterAsync_CadastrarSemRemetente_TransicaoInvalidaSemMudarNada()
    {
        var (cliente, _) = Cliente();
        var item = Item(remetente: null);

        var acao = () => Conversao().ConverterAsync(item.Id, new ConversaoTriagemRequest(cliente.Id, null, true));

        await acao.Should().ThrowAsync<TransicaoInvalidaException>();
        cliente.Contatos.Should().ContainSingle();
        NadaMudou(item);
    }

    [Fact] // F15-82
    public async Task ConverterAsync_CadastrarSemClienteGerenciar_AcessoNegadoSemMudarNada()
    {
        var (cliente, _) = Cliente();
        var item = Item();

        var acao = () => Conversao(null, Permissoes.SolicitacaoCriar).ConverterAsync(item.Id, new ConversaoTriagemRequest(cliente.Id, null, true));

        await acao.Should().ThrowAsync<AcessoNegadoException>();
        cliente.Contatos.Should().ContainSingle("nenhum contato nasce");
        NadaMudou(item);
    }

    [Fact] // F15-82: com um contato que já existe, só solicitacao.criar basta
    public async Task ConverterAsync_ContatoExistenteSemClienteGerenciar_Converte()
    {
        var (cliente, contato) = Cliente();
        var item = Item();

        await Conversao(null, Permissoes.SolicitacaoCriar).ConverterAsync(item.Id, new ConversaoTriagemRequest(cliente.Id, contato.Id, false));

        _solicitacoes.Itens.Should().ContainSingle();
    }

    [Fact] // F15-72 na conversão; e a permissão antes do item (contrato §2)
    public async Task ConverterAsync_SemSolicitacaoCriar_AcessoNegadoAntesDoItem()
    {
        var (cliente, contato) = Cliente();

        var acao = () => Conversao(null, Permissoes.SolicitacaoVer, Permissoes.ClienteGerenciar)
            .ConverterAsync(Guid.NewGuid(), new ConversaoTriagemRequest(cliente.Id, contato.Id, null));

        await acao.Should().ThrowAsync<AcessoNegadoException>();
    }

    [Fact] // F15-84
    public async Task ConverterAsync_ClienteInativo_TransicaoInvalidaSemMudarNada()
    {
        var (cliente, contato) = Cliente(ativo: false);
        var item = Item();

        var comContato = () => Conversao().ConverterAsync(item.Id, new ConversaoTriagemRequest(cliente.Id, contato.Id, null));
        var cadastrando = () => Conversao().ConverterAsync(item.Id, new ConversaoTriagemRequest(cliente.Id, null, true));

        await comContato.Should().ThrowAsync<TransicaoInvalidaException>();
        await cadastrando.Should().ThrowAsync<TransicaoInvalidaException>();
        cliente.Contatos.Should().ContainSingle();
        NadaMudou(item);
    }

    [Fact] // F15-99
    public async Task ConverterAsync_RemetenteJaEContatoAtivoDoCliente_EmailDuplicadoSemMudarNada()
    {
        var (cliente, _) = Cliente();
        var item = Item(remetente: "carlos@bomgrao.com.br");

        var acao = () => Conversao().ConverterAsync(item.Id, new ConversaoTriagemRequest(cliente.Id, null, true));

        await acao.Should().ThrowAsync<EmailDuplicadoException>();
        cliente.Contatos.Should().ContainSingle();
        NadaMudou(item);
    }

    [Fact] // F15-78, F15-83: o item que não existe na empresa (de outra, já tratado)
    public async Task ConverterAsync_ItemInexistente_NaoEncontrado()
    {
        var (cliente, contato) = Cliente();

        var acao = () => Conversao().ConverterAsync(Guid.NewGuid(), new ConversaoTriagemRequest(cliente.Id, contato.Id, null));

        await acao.Should().ThrowAsync<NaoEncontradoException>();
        _unidade.Gravacoes.Should().Be(0);
    }

    [Fact] // o cliente de outra empresa não existe para esta (a regra do F15-101 no caminho da conversão)
    public async Task ConverterAsync_ClienteInexistente_NaoEncontradoSemMudarNada()
    {
        var item = Item();

        var acao = () => Conversao().ConverterAsync(item.Id, new ConversaoTriagemRequest(Guid.NewGuid(), Guid.NewGuid(), null));

        await acao.Should().ThrowAsync<NaoEncontradoException>();
        NadaMudou(item);
    }

    [Theory] // plano-2, ressalva 6: o corpo inválido é erro no campo (400), depois do item e antes do cliente
    [InlineData(false, true, null, "clienteId")]
    [InlineData(true, false, null, "contatoId")]
    [InlineData(true, false, false, "contatoId")]
    [InlineData(true, true, true, "cadastrarRemetente")]
    public async Task ConverterAsync_CorpoInvalido_ErroNoCampo(bool comCliente, bool comContato, bool? cadastrar, string campo)
    {
        var (cliente, contato) = Cliente();
        var item = Item();
        var dados = new ConversaoTriagemRequest(comCliente ? cliente.Id : null, comContato ? contato.Id : null, cadastrar);

        var acao = () => Conversao().ConverterAsync(item.Id, dados);

        (await acao.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be(campo);
        NadaMudou(item);
    }

    [Fact] // a regra do F15-102 no caminho da conversão: contato inativo, de outro cliente ou que não existe
    public async Task ConverterAsync_ContatoQueNaoServe_ErroNoCampoContatoId()
    {
        var (cliente, contato) = Cliente();
        var (_, deOutro) = Cliente();
        var inativo = cliente.AdicionarContato("Ana", "ana@bomgrao.com.br", null, null);
        cliente.InativarContato(inativo.Id);
        var item = Item();

        foreach (var contatoId in new[] { deOutro.Id, inativo.Id, Guid.NewGuid() })
        {
            var acao = () => Conversao().ConverterAsync(item.Id, new ConversaoTriagemRequest(cliente.Id, contatoId, null));
            (await acao.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("contatoId");
        }

        NadaMudou(item);
        contato.Ativo.Should().BeTrue();
    }

    [Fact] // F15-104 no caminho da conversão (design D10)
    public async Task ConverterAsync_CadastrarRemetente_TrilhaComMotivoEResultadoSemEnderecoNemTexto()
    {
        var (cliente, _) = Cliente();
        var item = Item();

        var id = await Conversao().ConverterAsync(item.Id, new ConversaoTriagemRequest(cliente.Id, null, true));

        var novo = cliente.Contatos.Single(c => c.Email == "pedro@outro.com.br");
        var registro = _auditoria.Registros.Should().ContainSingle().Subject;
        registro.Acao.Should().Be(AcoesAuditoria.TriagemConversao);
        registro.AlvoTipo.Should().Be("triagem-email");
        registro.AlvoId.Should().Be(item.Id);
        registro.Dados.Should().BeEquivalentTo(new
        {
            motivo = MotivoTriagem.Desconhecido,
            solicitacaoId = id,
            contatoId = novo.Id,
            contatoCadastrado = true,
        });
    }

    [Fact] // F15-81 na conversão (D10): a corrida vira 409, as cópias saem e os originais ficam
    public async Task ConverterAsync_OutraPessoaTratouNoMeio_TriagemJaTratadaSemOsArquivosNovos()
    {
        var (cliente, contato) = Cliente();
        var item = Item(anexos: 2);
        var corrida = new InvalidOperationException("versão");
        _triagem.Disputa = corrida;

        var acao = () => Conversao(new UnidadeQueFalha(corrida)).ConverterAsync(item.Id, new ConversaoTriagemRequest(cliente.Id, contato.Id, null));

        (await acao.Should().ThrowAsync<TriagemJaTratadaException>()).Which.InnerException.Should().BeSameAs(corrida);
        _armazenamento.Removidas.Should().BeEquivalentTo(_armazenamento.Copiadas.Select(c => c.Destino), "só as cópias saem");
    }

    [Fact] // só leitura e outras falhas passam como vieram; as cópias saem e os originais ficam
    public async Task ConverterAsync_GravacaoFalhaPorOutroMotivo_RelancaETiraSoAsCopias()
    {
        var (cliente, contato) = Cliente();
        var item = Item(anexos: 1);

        var acao = () => Conversao(new UnidadeQueFalha(new EmpresaSomenteLeituraException()))
            .ConverterAsync(item.Id, new ConversaoTriagemRequest(cliente.Id, contato.Id, null));

        await acao.Should().ThrowAsync<EmpresaSomenteLeituraException>();
        _armazenamento.Removidas.Should().Equal(_armazenamento.Copiadas.Select(c => c.Destino));
        _armazenamento.Removidas.Should().NotContain(item.Anexos[0].ChaveArmazenamento);
    }

    [Fact] // a cópia que falha no meio: as feitas saem e nada é gravado
    public async Task ConverterAsync_CopiaFalha_NadaGravadoEAsCopiasFeitasSaem()
    {
        var (cliente, contato) = Cliente();
        var item = Item(anexos: 2);
        _armazenamento.FalharNaCopia = 2;

        var acao = () => Conversao().ConverterAsync(item.Id, new ConversaoTriagemRequest(cliente.Id, contato.Id, null));

        await acao.Should().ThrowAsync<IOException>();
        _unidade.Gravacoes.Should().Be(0);
        _triagem.Itens.Should().Contain(item);
        _armazenamento.Removidas.Should().Equal(_armazenamento.Copiadas.Select(c => c.Destino));
    }

    [Fact] // F15-81 (F15m): a outra pessoa tratou o item entre a leitura e a cópia (os arquivos já saíram): 409, sem gravar
    public async Task ConverterAsync_ItemSaiuAntesDaCopia_TriagemJaTratadaSemGravar()
    {
        var (cliente, contato) = Cliente();
        var item = Item(anexos: 2);
        _armazenamento.FalharNaCopia = 1;
        _triagem.Existe = false;

        var acao = () => Conversao().ConverterAsync(item.Id, new ConversaoTriagemRequest(cliente.Id, contato.Id, null));

        (await acao.Should().ThrowAsync<TriagemJaTratadaException>()).Which.InnerException.Should().BeOfType<IOException>();
        _solicitacoes.Itens.Should().BeEmpty();
        _unidade.Gravacoes.Should().Be(0);
        _auditoria.Registros.Should().BeEmpty();
    }

    private sealed class UnidadeQueFalha(Exception falha) : IUnitOfWork
    {
        public Task SalvarAsync(CancellationToken cancellationToken = default) => Task.FromException(falha);
    }

    private sealed class Protocolo(int numero) : IGeradorProtocolo
    {
        public Task<int> ProximoNumeroSolicitacaoAsync(CancellationToken cancellationToken = default) => Task.FromResult(numero);
    }

    /// <summary>Nenhum contrato vigente: a solicitação sai sem SLA, como no portal.</summary>
    private sealed class SemContratos : IConsultasContrato
    {
        public Task<IReadOnlyList<Guid>> VigentesDoClienteAsync(Guid clienteId, DateOnly hoje, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Guid>>([]);

        public Task<ConsumoContratoDto?> ConsumoAsync(
            Guid contratoId, MesReferencia periodo, DateOnly hoje, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<SomasEvolucaoConsumo?> SomasEvolucaoAsync(
            Guid contratoId, MesReferencia ultimoMes, DateOnly hoje, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ResultadoPaginado<ContratoResumoDto>> ListarAsync(
            Guid? clienteId, StatusContrato? status, string? ordem, Paginacao paginacao, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ContratoDto?> DetalharAsync(Guid id, DateOnly hoje, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> ExisteAtivoSobrepostoAsync(
            Guid clienteId, TipoContrato tipo, Periodo vigencia, Guid? ignorar, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<ContratoDoTipo>> DoTipoNaDataAsync(
            Guid clienteId, TipoContrato tipo, DateOnly data, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
