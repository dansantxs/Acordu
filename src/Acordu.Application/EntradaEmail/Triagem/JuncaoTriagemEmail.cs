using Acordu.Application.Abstractions;
using Acordu.Application.Anexos;
using Acordu.Application.Auditoria;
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
/// Juntar um item da triagem a uma solicitação aberta à conversa (RF-SOL-15; design do F15, D10; contrato §18; F15-75): o
/// texto e os anexos do item entram como mensagem EXTERNA do contato escolhido, no canal E-mail, pelo mesmo núcleo da
/// resposta por e-mail (<see cref="RespostaPeloContato"/>), com os mesmos efeitos (F15-30, F15-31: a retomada de
/// AGUARDANDO_CLIENTE e os avisos ao responsável e aos seguidores; nada ao contato, F15-56, F15-106). Os anexos são
/// copiados para a chave da solicitação; os recusados na chegada viram a nota do sistema (D15). O item sai da triagem na
/// mesma transação, e os arquivos dele saem do storage depois do commit.
/// <para>
/// O contato é um contato ativo do cliente da solicitação (o dela ou um colega, como na resposta por e-mail, F15-38).
/// Juntar exige <c>solicitacao.criar</c> e <c>solicitacao.comentar</c>, a de quem escreve na conversa (D10).
/// </para>
/// <para>
/// Ordem das conferências (contrato §2, D10): permissão (<c>403</c>) → item (<c>404</c>, F15-83) → corpo (<c>400</c>: sem
/// solicitação ou sem contato) → solicitação (<c>404</c> se não existe na empresa, F15-101) → contato (<c>400</c> no
/// <c>contatoId</c> inativo, de outro cliente ou que não existe, F15-102) → regras (<c>422 transicao-invalida</c> com o
/// cliente da solicitação inativo ou o item sem texto nem anexo; <c>409 solicitacao-encerrada</c> com ela FECHADA ou
/// CANCELADA, F15-100) → só leitura na gravação (<c>422 empresa-somente-leitura</c>, F15-80) → versão no SQL (<c>409
/// triagem-ja-tratada</c>, F15-81). Sem <c>If-Match</c>: o item não muda, só existe ou já saiu (D10).
/// </para>
/// </summary>
public sealed class JuncaoTriagemEmail
{
    private readonly ITenantContext _contexto;
    private readonly ITriagemEmail _triagem;
    private readonly IRepositorio<Solicitacao> _solicitacoes;
    private readonly IRepositorio<Cliente> _clientes;
    private readonly IRepositorio<Interacao> _interacoes;
    private readonly RespostaPeloContato _resposta;
    private readonly RecebimentoAnexos _anexos;
    private readonly IAuditoria _auditoria;
    private readonly IUnitOfWork _unidade;
    private readonly RelogioDoTenant _relogio;

    public JuncaoTriagemEmail(
        ITenantContext contexto,
        ITriagemEmail triagem,
        IRepositorio<Solicitacao> solicitacoes,
        IRepositorio<Cliente> clientes,
        IRepositorio<Interacao> interacoes,
        RespostaPeloContato resposta,
        RecebimentoAnexos anexos,
        IAuditoria auditoria,
        IUnitOfWork unidade,
        RelogioDoTenant relogio)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(triagem);
        ArgumentNullException.ThrowIfNull(solicitacoes);
        ArgumentNullException.ThrowIfNull(clientes);
        ArgumentNullException.ThrowIfNull(interacoes);
        ArgumentNullException.ThrowIfNull(resposta);
        ArgumentNullException.ThrowIfNull(anexos);
        ArgumentNullException.ThrowIfNull(auditoria);
        ArgumentNullException.ThrowIfNull(unidade);
        ArgumentNullException.ThrowIfNull(relogio);
        _contexto = contexto;
        _triagem = triagem;
        _solicitacoes = solicitacoes;
        _clientes = clientes;
        _interacoes = interacoes;
        _resposta = resposta;
        _anexos = anexos;
        _auditoria = auditoria;
        _unidade = unidade;
        _relogio = relogio;
    }

    /// <summary>A mensagem do contato que nasceu do item <paramref name="id"/> na conversa da solicitação escolhida (F15-75).</summary>
    public async Task<Guid> JuntarAsync(Guid id, JuncaoTriagemRequest dados, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        _contexto.Exigir(Permissoes.SolicitacaoCriar);
        _contexto.Exigir(Permissoes.SolicitacaoComentar);
        var item = await _triagem.ObterAsync(id, cancellationToken) ?? throw LeituraTriagemEmail.ItemNaoEncontrado();

        if (dados.SolicitacaoId is not { } solicitacaoId || solicitacaoId == Guid.Empty)
            throw ErroDeCampo.Criar("solicitacaoId", "Escolha a solicitação a que o e-mail vai ser juntado.");
        if (dados.ContatoId is not { } contatoId || contatoId == Guid.Empty)
            throw ErroDeCampo.Criar("contatoId", "Escolha o contato do cliente que escreveu o e-mail.");

        var solicitacao = await _solicitacoes.ObterPorIdAsync(solicitacaoId, cancellationToken)
            ?? throw new NaoEncontradoException("Solicitação não encontrada.");
        var cliente = await _clientes.ObterPorIdAsync(solicitacao.ClienteId, cancellationToken)
            ?? throw new NaoEncontradoException("Solicitação não encontrada.");
        var contato = cliente.Contatos.FirstOrDefault(c => c.Id == contatoId && c.Ativo)
            ?? throw ErroDeCampo.Criar("contatoId", "Contato não encontrado entre os ativos do cliente da solicitação.");
        if (!cliente.Ativo)
            throw new TransicaoInvalidaException("A solicitação é de um cliente inativo: reative o cliente para juntar o e-mail.");
        if (string.IsNullOrWhiteSpace(item.Texto) && item.Anexos.Count == 0)
            throw new TransicaoInvalidaException("Este e-mail não tem texto nem anexo para juntar à conversa.");
        RespostaPeloContato.GarantirConversaAberta(solicitacao, item.Anexos.Count > 0);

        var copias = await CopiaDosAnexosDaTriagem.CopiarAsync(_anexos, _triagem, item, solicitacao.Id, cancellationToken);
        var originais = RecebimentoAnexos.Arquivos(item.Anexos);
        Interacao mensagem;
        try
        {
            // Como na resposta por e-mail: sem conta do portal, o autor é o próprio contato (design §1.2).
            mensagem = _resposta.Responder(
                solicitacao, contato.UsuarioId ?? contato.Id, string.IsNullOrWhiteSpace(item.Texto) ? null : item.Texto,
                CanalMensagem.Email, copias);
            // Os recusados na chegada, para a equipe não os perder com o item (D15): a nota do sistema, INTERNA; nunca no
            // portal nem em aviso (F15-98).
            if (item.Recusados is { } recusados)
            {
                _interacoes.Adicionar(Interacao.RegistrarNotaDoSistema(
                    Guid.CreateVersion7(), item.TenantId, solicitacao.ClienteId, solicitacao.Id, AutoresDoSistema.EntradaEmail,
                    AnexosDaEntrada.TextoDaNota(recusados, RecebimentoAnexos.Politica), CanalMensagem.Email, _relogio.Agora));
            }

            _triagem.Remover(item);
            _auditoria.Registrar(
                AcoesAuditoria.TriagemJuncao, ComandosTriagemEmail.AlvoTrilha, item.Id,
                new { motivo = item.Motivo, solicitacaoId = solicitacao.Id, interacaoId = mensagem.Id, contatoId = contato.Id });
            await _unidade.SalvarAsync(cancellationToken);
        }
        catch (Exception excecao) when (_triagem.SaiuNoMeio(excecao))
        {
            await _anexos.DescartarAsync(copias);
            throw new TriagemJaTratadaException("Este e-mail já foi tratado por outra pessoa da equipe.", excecao);
        }
        catch
        {
            await _anexos.DescartarAsync(copias);
            throw;
        }

        // Os arquivos da triagem saem depois do commit, em melhor esforço (como no descarte e na conversão).
        await _anexos.DescartarAsync(originais);
        return mensagem.Id;
    }
}
