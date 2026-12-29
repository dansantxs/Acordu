using Acordu.Application.Abstractions;
using Acordu.Application.Anexos;
using Acordu.Application.Auditoria;
using Acordu.Application.Clientes;
using Acordu.Application.Common;
using Acordu.Application.Solicitacoes;
using Acordu.Domain.Acesso;
using Acordu.Domain.Common;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.Exceptions;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.EntradaEmail.Triagem;

/// <summary>
/// Converter um item da triagem em solicitação (RF-SOL-15; design do F15, D10; contrato §18; F15-73, F15-74): nasce como a
/// aberta por e-mail (F15-10), pelo mesmo núcleo (<see cref="AberturaPeloContato"/>): origem EMAIL, o assunto como título
/// (sem os prefixos, F15-11), o texto como descrição, o contato escolhido como contato da solicitação, prioridade MÉDIA, sem
/// responsável e com o contrato como no portal; os anexos do item, copiados para a chave da solicitação, viram a primeira
/// mensagem EXTERNA do contato no canal E-mail, e os recusados na chegada, a nota do sistema (D15). O item sai da triagem
/// na mesma transação, e os arquivos dele saem do storage depois do commit. Os avisos saem pelos manipuladores de sempre
/// (o de recebida ao contato escolhido, com as regras da liberação, F15-105; o da equipe como no F15-17).
/// <para>
/// O contato é um ativo do cliente escolhido (<see cref="ConversaoTriagemRequest.ContatoId"/>) ou o remetente, cadastrado
/// como contato novo do cliente pelas regras do RF-CLI-02 (<see cref="ConversaoTriagemRequest.CadastrarRemetente"/>,
/// F15-74), o que exige também <c>cliente.gerenciar</c> (F15-82).
/// </para>
/// <para>
/// Ordem das conferências (contrato §2, D10): permissão (<c>403</c>, inclusive o <c>cliente.gerenciar</c> que o corpo pede)
/// → item (<c>404</c> se não existe na empresa, F15-78, F15-83) → corpo (<c>400</c>: sem cliente, ou nem contato nem
/// cadastro, ou os dois) → cliente (<c>404</c> se não existe na empresa, F15-101) → contato (<c>400</c> no
/// <c>contatoId</c> inativo ou de outro cliente, F15-102) → regras (<c>422 transicao-invalida</c> com o cliente inativo,
/// F15-84, ou sem remetente para cadastrar; o <c>422</c> do e-mail já de contato ativo do cliente, F15-99,
/// também se outra pessoa o gravar no meio, #401) → só leitura na
/// gravação (<c>422 empresa-somente-leitura</c>, F15-80) → versão no SQL (<c>409 triagem-ja-tratada</c>, F15-81). Sem
/// <c>If-Match</c>: o item não muda, só existe ou já saiu (D10).
/// </para>
/// </summary>
public sealed class ConversaoTriagemEmail
{
    private readonly ITenantContext _contexto;
    private readonly ITriagemEmail _triagem;
    private readonly IRepositorio<Cliente> _clientes;
    private readonly IRepositorio<Interacao> _interacoes;
    private readonly AberturaPeloContato _abertura;
    private readonly RecebimentoAnexos _anexos;
    private readonly IAuditoria _auditoria;
    private readonly IUnitOfWork _unidade;
    private readonly RelogioDoTenant _relogio;
    private readonly IContatosSimultaneos _simultaneos;

    public ConversaoTriagemEmail(
        ITenantContext contexto,
        ITriagemEmail triagem,
        IRepositorio<Cliente> clientes,
        IRepositorio<Interacao> interacoes,
        AberturaPeloContato abertura,
        RecebimentoAnexos anexos,
        IAuditoria auditoria,
        IUnitOfWork unidade,
        RelogioDoTenant relogio,
        IContatosSimultaneos simultaneos)
    {
        ArgumentNullException.ThrowIfNull(simultaneos);
        _simultaneos = simultaneos;
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(triagem);
        ArgumentNullException.ThrowIfNull(clientes);
        ArgumentNullException.ThrowIfNull(interacoes);
        ArgumentNullException.ThrowIfNull(abertura);
        ArgumentNullException.ThrowIfNull(anexos);
        ArgumentNullException.ThrowIfNull(auditoria);
        ArgumentNullException.ThrowIfNull(unidade);
        ArgumentNullException.ThrowIfNull(relogio);
        _contexto = contexto;
        _triagem = triagem;
        _clientes = clientes;
        _interacoes = interacoes;
        _abertura = abertura;
        _anexos = anexos;
        _auditoria = auditoria;
        _unidade = unidade;
        _relogio = relogio;
    }

    /// <summary>A solicitação que nasceu do item <paramref name="id"/> (F15-73, F15-74).</summary>
    public async Task<Guid> ConverterAsync(Guid id, ConversaoTriagemRequest dados, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        _contexto.Exigir(Permissoes.SolicitacaoCriar);
        var cadastrar = dados.CadastrarRemetente == true;
        // Cadastrar o remetente cria um contato: a permissão de quem cadastra contatos (contrato §4.2; F15-82).
        if (cadastrar)
            _contexto.Exigir(Permissoes.ClienteGerenciar);
        var item = await _triagem.ObterAsync(id, cancellationToken) ?? throw LeituraTriagemEmail.ItemNaoEncontrado();

        if (dados.ClienteId is not { } clienteId || clienteId == Guid.Empty)
            throw ErroDeCampo.Criar("clienteId", "Escolha o cliente da solicitação.");
        if (cadastrar && dados.ContatoId is not null)
            throw ErroDeCampo.Criar("cadastrarRemetente", "Escolha um contato do cliente ou cadastre o remetente, não os dois.");
        if (!cadastrar && dados.ContatoId is null)
            throw ErroDeCampo.Criar("contatoId", "Escolha um contato do cliente ou cadastre o remetente como contato.");

        var cliente = await _clientes.ObterPorIdAsync(clienteId, cancellationToken)
            ?? throw new NaoEncontradoException("Cliente não encontrado.");
        var escolhido = cadastrar
            ? null
            : cliente.Contatos.FirstOrDefault(c => c.Id == dados.ContatoId && c.Ativo)
                ?? throw ErroDeCampo.Criar("contatoId", "Contato não encontrado entre os ativos do cliente escolhido.");
        if (!cliente.Ativo)
            throw new TransicaoInvalidaException("Cliente inativo não recebe solicitação nova.");
        var contato = escolhido ?? CadastrarRemetente(cliente, item);

        var solicitacaoId = Guid.CreateVersion7();
        var copias = await CopiaDosAnexosDaTriagem.CopiarAsync(_anexos, _triagem, item, solicitacaoId, cancellationToken);
        var originais = RecebimentoAnexos.Arquivos(item.Anexos);
        try
        {
            await AbrirAsync(item, cliente, contato, solicitacaoId, copias, cancellationToken);
            _triagem.Remover(item);
            _auditoria.Registrar(
                AcoesAuditoria.TriagemConversao, ComandosTriagemEmail.AlvoTrilha, item.Id,
                new { motivo = item.Motivo, solicitacaoId, contatoId = contato.Id, contatoCadastrado = cadastrar });
            await _unidade.SalvarAsync(cancellationToken);
        }
        catch (Exception excecao) when (_triagem.SaiuNoMeio(excecao))
        {
            await _anexos.DescartarAsync(copias);
            throw new TriagemJaTratadaException("Este e-mail já foi tratado por outra pessoa da equipe.", excecao);
        }
        catch (Exception excecao) when (cadastrar && _simultaneos.EmailGravadoNoMeio(excecao))
        {
            await _anexos.DescartarAsync(copias);
            // Quem cadastrou o remetente pode ter sido outra conversão deste mesmo item: aí ele já saiu da triagem (F15-81).
            if (!await _triagem.ExisteAsync(item.Id, cancellationToken))
                throw new TriagemJaTratadaException("Este e-mail já foi tratado por outra pessoa da equipe.", excecao);
            throw EmailDuplicadoException.DoContato(contato.Email, excecao);
        }
        catch
        {
            await _anexos.DescartarAsync(copias);
            throw;
        }

        // Os arquivos da triagem saem depois do commit, em melhor esforço (como no descarte).
        await _anexos.DescartarAsync(originais);
        return solicitacaoId;
    }

    /// <summary>
    /// O remetente como contato novo do <paramref name="cliente"/> (F15-74), com o nome e o e-mail do <c>From</c>, pelas
    /// regras do RF-CLI-02 (<see cref="EmailDuplicadoException"/> com o e-mail já de um contato ativo dele, F15-99). Sem nome
    /// no <c>From</c>, o nome é a parte do e-mail antes do <c>@</c>.
    /// </summary>
    private static Contato CadastrarRemetente(Cliente cliente, ItemTriagemEmail item)
    {
        if (item.RemetenteEmail is not { } email)
            throw new TransicaoInvalidaException("Este e-mail chegou sem um remetente que possa virar contato.");
        return cliente.AdicionarContato(item.RemetenteNome ?? email[..email.IndexOf('@', StringComparison.Ordinal)], email, null, null);
    }

    private async Task AbrirAsync(
        ItemTriagemEmail item,
        Cliente cliente,
        Contato contato,
        Guid solicitacaoId,
        IReadOnlyList<NovoAnexo> anexos,
        CancellationToken cancellationToken)
    {
        var solicitacao = await _abertura.AbrirAsync(
            new AberturaDoContato(
                solicitacaoId,
                item.TenantId,
                cliente.Id,
                contato.Id,
                // Como na abertura por e-mail: sem conta do portal, o autor é o próprio contato (design §1.2).
                contato.UsuarioId ?? contato.Id,
                ConteudoDaAbertura.Titulo(item.Assunto),
                item.Texto,
                Prioridade.Media,
                OrigemSolicitacao.Email,
                CanalMensagem.Email,
                anexos),
            cancellationToken);

        // Os recusados na chegada, para a equipe não os perder com o item (D15): a mesma nota da abertura por e-mail,
        // INTERNA e do autor do sistema; nunca no portal nem em aviso (F15-98).
        if (item.Recusados is { } recusados)
        {
            _interacoes.Adicionar(Interacao.RegistrarNotaDoSistema(
                Guid.CreateVersion7(), item.TenantId, cliente.Id, solicitacao.Id, AutoresDoSistema.EntradaEmail,
                AnexosDaEntrada.TextoDaNota(recusados, RecebimentoAnexos.Politica), CanalMensagem.Email, _relogio.Agora));
        }
    }
}
