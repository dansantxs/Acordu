using Acordu.Application.Abstractions;
using Acordu.Application.Abstractions.Eventos;
using Acordu.Application.Common;
using Acordu.Application.Notificacoes;
using Acordu.Application.UnitTests.Exemplos;
using Acordu.Domain.Acesso;
using Acordu.Domain.Common;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.Events;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.UnitTests.Notificacoes;

/// <summary>
/// Spec do F17, F17e (design D7): o aviso da primeira leitura de uma entrega, na categoria ENTREGAS, a quem marcou e ao
/// responsável de agora, uma vez só cada um, só a quem ainda é da equipe e vê solicitações; o e-mail segue as preferências
/// e a liberação da empresa; os textos não escrevem o fornecedor.
/// </summary>
public sealed class AvisosDeEntregaTests
{
    private static readonly DateTimeOffset Agora = Falsos.Agora; // 10h em São Paulo

    private static readonly PessoaDaEquipe Marcou = new(Guid.NewGuid(), "Ana Lima", "ana@estudiotraco.com.br");
    private static readonly PessoaDaEquipe Responsavel = new(Guid.NewGuid(), "Bruno Reis", "bruno@estudiotraco.com.br");

    private readonly Tenant _tenant = Falsos.EmTeste(Guid.NewGuid());
    private readonly Repositorio<EntregaFormal> _entregas = new();
    private readonly Repositorio<Solicitacao> _solicitacoes = new();
    private readonly Repositorio<Interacao> _interacoes = new();
    private readonly Repositorio<Cliente> _clientes = new();
    private readonly PessoasFalsas _pessoas = new(Marcou, Responsavel);
    private readonly SinoFalso _sino = new();
    private readonly PreferenciasFalsas _preferencias = new();
    private readonly EmailFalso _email = new();
    private readonly Solicitacao _solicitacao;
    private readonly EntregaFormal _entrega;
    private readonly Contato _contato;

    public AvisosDeEntregaTests()
    {
        typeof(Tenant).GetProperty(nameof(Tenant.EnvioLiberadoEm))!.SetValue(_tenant, (DateTimeOffset?)Agora.AddDays(-1));
        var cliente = Cliente.Criar(Guid.NewGuid(), _tenant.Id, "Bom Grão", null, null);
        _contato = cliente.AdicionarContato("Carlos Prado", "carlos@bomgrao.com.br", null, null);
        _solicitacao = Solicitacao.Abrir(
            Guid.NewGuid(), _tenant.Id, cliente.Id, 7, "Logo nova", null, Prioridade.Media, OrigemSolicitacao.Interna,
            _contato.Id, null, null, null, null, Agora.AddDays(-2), CalendarioUtil.Padrao(_tenant.Id));
        _solicitacao.Atribuir(Responsavel.UsuarioId);
        var mensagem = Interacao.Registrar(
            Guid.NewGuid(), _tenant.Id, cliente.Id, _solicitacao.Id, Marcou.UsuarioId, false, "Segue a proposta", Visibilidade.Externa,
            CanalMensagem.Acordu,
            [new NovoAnexo("proposta.pdf", "application/pdf", 2048, "k/1"), new NovoAnexo("arte.png", "image/png", 1024, "k/2")],
            new PoliticaAnexos(20L * 1024 * 1024, ["image/png", "application/pdf"], 5), Agora.AddDays(-1));
        _entrega = EntregaFormal.Marcar(Guid.NewGuid(), mensagem, mensagem.Anexos[0].Id, Marcou.UsuarioId, Agora.AddDays(-1));
        _entregas.Itens.Add(_entrega);
        _solicitacoes.Itens.Add(_solicitacao);
        _interacoes.Itens.Add(mensagem);
        _clientes.Itens.Add(cliente);
    }

    private AvisosDeEntrega Montar(Tenant? tenant = null)
    {
        var envio = new EnvioATerceiros(new TenantFixo(tenant ?? _tenant), new BloqueadosFalsos(), new OrigemFalsa(Agora));
        return new AvisosDeEntrega(
            _entregas, _solicitacoes, _interacoes, _clientes, _pessoas, new CalendariosFixos(_tenant.Id),
            new AvisoInterno(_sino, _preferencias, _email, envio), new EnderecosPublicos(new Uri("https://app.exemplo.test")));
    }

    private EntregaLida Evento() => new(_tenant.Id, _entrega.Id, _solicitacao.Id, _contato.Id, Agora);

    [Fact] // F17-34
    public async Task TratarAsync_QuemMarcouEResponsavelDiferentes_SinoEEmailAosDoisComNumeroArquivoEContato()
    {
        await Montar().TratarAsync(Evento(), CancellationToken.None);

        _sino.Registradas.Select(n => n.UsuarioId).Should().Equal(Marcou.UsuarioId, Responsavel.UsuarioId);
        _sino.Registradas.Should().OnlyContain(n =>
            n.Categoria == CategoriaAviso.Entregas
            && n.Chave == $"entrega-lida:{_entrega.Id}"
            && n.Titulo == "Entrega lida em #7: proposta.pdf" // F22-17: o nome de quem leu entra na leitura do sino
            && n.Link == new Uri($"https://app.exemplo.test/solicitacoes/{_solicitacao.Id}"));
        _email.Enviados.Select(m => m.Para).Should().Equal(Marcou.Email, Responsavel.Email);
        var email = _email.Enviados[0];
        email.Categoria.Should().Be("aviso-entrega-lida");
        email.Assunto.Should().Be("Entrega lida em #7: proposta.pdf, por Carlos Prado");
        email.Texto.Should().Contain("Olá, Ana Lima!")
            .And.Contain("Carlos Prado abriu a entrega proposta.pdf da solicitação #7 — Logo nova, em 06/10/2026 às 10:00.")
            .And.Contain($"https://app.exemplo.test/solicitacoes/{_solicitacao.Id}");
        _pessoas.Permissao.Should().Be(Permissoes.SolicitacaoVer);
    }

    [Fact] // F17-34: quem marcou é o responsável: um aviso só
    public async Task TratarAsync_QuemMarcouEOResponsavel_UmAvisoSo()
    {
        _solicitacao.Atribuir(Marcou.UsuarioId);

        await Montar().TratarAsync(Evento(), CancellationToken.None);

        _sino.Registradas.Should().ContainSingle().Which.UsuarioId.Should().Be(Marcou.UsuarioId);
        _email.Enviados.Should().ContainSingle().Which.Para.Should().Be(Marcou.Email);
    }

    [Fact] // F17-34: o responsável é o de agora, e sem responsável vai só a quem marcou
    public async Task TratarAsync_SemResponsavel_SoQuemMarcou()
    {
        _solicitacao.Atribuir(null);

        await Montar().TratarAsync(Evento(), CancellationToken.None);

        _sino.Registradas.Should().ContainSingle().Which.UsuarioId.Should().Be(Marcou.UsuarioId);
    }

    [Fact] // F17-37: quem marcou saiu da equipe ou perdeu solicitacao.ver (fora da lista de quem vê): só o responsável
    public async Task TratarAsync_QuemMarcouSaiuOuPerdeuAPermissao_NadaParaEleEOResponsavelNormal()
    {
        _pessoas.Todas.Remove(Marcou);

        await Montar().TratarAsync(Evento(), CancellationToken.None);

        _sino.Registradas.Should().ContainSingle().Which.UsuarioId.Should().Be(Responsavel.UsuarioId);
        _email.Enviados.Should().ContainSingle().Which.Para.Should().Be(Responsavel.Email);
    }

    [Fact] // F17-37: quem desligou o e-mail da ENTREGAS recebe só no sino; o outro, normalmente
    public async Task TratarAsync_EmailDaCategoriaDesligado_SoNoSinoEODemaisNormal()
    {
        _preferencias.Desligadas[Marcou.UsuarioId] = [CategoriaAviso.Entregas];

        await Montar().TratarAsync(Evento(), CancellationToken.None);

        _sino.Registradas.Select(n => n.UsuarioId).Should().Equal(Marcou.UsuarioId, Responsavel.UsuarioId);
        _email.Enviados.Should().ContainSingle().Which.Para.Should().Be(Responsavel.Email);
    }

    [Fact] // F17-37: desligar outra categoria não muda este aviso
    public async Task TratarAsync_EmailDeOutraCategoriaDesligado_EmailSai()
    {
        _preferencias.Desligadas[Marcou.UsuarioId] = [CategoriaAviso.Seguidas, CategoriaAviso.Mencao];

        await Montar().TratarAsync(Evento(), CancellationToken.None);

        _email.Enviados.Select(m => m.Para).Should().Contain(Marcou.Email);
    }

    [Fact] // F17-38: empresa de demonstração: o sino recebe, nenhum e-mail sai
    public async Task TratarAsync_EmpresaDeDemonstracao_SinoSemEmail()
    {
        var demonstracao = Tenant.CriarDemonstracao(_tenant.Id, "Estúdio Aurora", Agora.AddDays(-3), Guid.NewGuid());

        await Montar(demonstracao).TratarAsync(Evento(), CancellationToken.None);

        _sino.Registradas.Should().HaveCount(2);
        _email.Enviados.Should().BeEmpty();
    }

    [Fact] // F17-39: nenhum texto do aviso escreve o fornecedor nem sobra marcador
    public async Task TratarAsync_Textos_SemONomeDoFornecedor()
    {
        await Montar().TratarAsync(Evento(), CancellationToken.None);

        var textos = _sino.Registradas.Select(n => n.Titulo)
            .Concat(_email.Enviados.SelectMany(m => new[] { m.Assunto, m.Texto }));
        textos.Should().OnlyContain(t => !t.Contains("Acordu", StringComparison.OrdinalIgnoreCase) && !t.Contains("{{", StringComparison.Ordinal));
    }

    [Fact] // a entrega não existe mais (expurgo da empresa): nada sai
    public async Task TratarAsync_EntregaSumiu_NadaSai()
    {
        _entregas.Itens.Clear();

        await Montar().TratarAsync(Evento(), CancellationToken.None);

        _sino.Registradas.Should().BeEmpty();
        _email.Enviados.Should().BeEmpty();
    }

    private sealed class PessoasFalsas(params PessoaDaEquipe[] pessoas) : IPessoasDaEquipe
    {
        public List<PessoaDaEquipe> Todas { get; } = [.. pessoas];

        public string? Permissao { get; private set; }

        public Task<IReadOnlyList<PessoaDaEquipe>> ComPermissaoAsync(string permissao, CancellationToken cancellationToken = default)
        {
            Permissao = permissao;
            return Task.FromResult<IReadOnlyList<PessoaDaEquipe>>(Todas);
        }

        public Task<PessoaDaEquipe?> ObterAsync(Guid usuarioId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Todas.Find(p => p.UsuarioId == usuarioId));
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

    private sealed class PreferenciasFalsas : IPreferenciasNotificacao
    {
        public Dictionary<Guid, HashSet<CategoriaAviso>> Desligadas { get; } = [];

        public Task<IReadOnlySet<CategoriaAviso>> EmailDesligadoAsync(Guid usuarioId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlySet<CategoriaAviso>>(Desligadas.GetValueOrDefault(usuarioId) ?? []);

        public Task SalvarAsync(Guid usuarioId, IReadOnlySet<CategoriaAviso> emailDesligado, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class EmailFalso : IEnviadorEmail
    {
        public List<MensagemEmail> Enviados { get; } = [];

        public Task EnviarAsync(MensagemEmail mensagem, CancellationToken cancellationToken = default)
        {
            Enviados.Add(mensagem);
            return Task.CompletedTask;
        }
    }

    private sealed class BloqueadosFalsos : IEnviosBloqueados
    {
        public void Registrar(string categoria)
        {
        }
    }

    private sealed class OrigemFalsa(DateTimeOffset ocorridoEm) : IOrigemDoEvento
    {
        public Guid? AutorId => null;

        public Guid? MensagemId => null;

        public DateTimeOffset? OcorridoEm => ocorridoEm;
    }
}
