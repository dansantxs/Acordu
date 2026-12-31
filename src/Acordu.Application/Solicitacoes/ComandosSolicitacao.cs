using Acordu.Application.Abstractions;
using Acordu.Application.AcessosPortal;
using Acordu.Application.Anexos;
using Acordu.Application.Auditoria;
using Acordu.Application.Colaboracao;
using Acordu.Application.Common;
using Acordu.Application.Contratos;
using Acordu.Application.Entregas;
using Acordu.Application.Tarefas;
using Acordu.Domain.Acesso;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.Exceptions;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.Solicitacoes;

/// <summary>
/// Casos de uso de escrita de solicitações e interações da equipe (contrato §7). As regras entre agregados da
/// interação (primeira resposta, retomada) ficam no <see cref="PrimeiraRespostaERetomada"/>, na mesma transação.
/// </summary>
public sealed class ComandosSolicitacao
{
    /// <summary>Política padrão do contrato da API (5 anexos de até 20 MB, tipos pelo conteúdo).</summary>
    internal static PoliticaAnexos PoliticaPadrao => RecebimentoAnexos.Politica;

    private readonly ITenantContext _contexto;
    private readonly IRepositorio<Solicitacao> _solicitacoes;
    private readonly IRepositorio<Cliente> _clientes;
    private readonly IRepositorio<Contrato> _contratos;
    private readonly IRepositorio<Categoria> _categorias;
    private readonly IRepositorio<Interacao> _interacoes;
    private readonly IConsultasContrato _consultasContrato;
    private readonly IMembrosDaEquipe _equipe;
    private readonly IGeradorProtocolo _protocolo;
    private readonly ICalendarios _calendarios;
    private readonly RelogioDoTenant _relogio;
    private readonly IUnitOfWork _unidade;
    private readonly IControleVersao _versoes;
    private readonly RecebimentoAnexos _anexos;
    private readonly ValidacaoMencoes _mencoes;
    private readonly TarefasAbertas _tarefasAbertas;
    private readonly IEntregasFormais _entregas;
    private readonly IAuditoria _auditoria;
    private readonly ITravaDaSolicitacao _trava;
    private readonly IAcessosDoPortal _acessosDoPortal;

    public ComandosSolicitacao(
        ITenantContext contexto,
        IRepositorio<Solicitacao> solicitacoes,
        IRepositorio<Cliente> clientes,
        IRepositorio<Contrato> contratos,
        IRepositorio<Categoria> categorias,
        IRepositorio<Interacao> interacoes,
        IConsultasContrato consultasContrato,
        IMembrosDaEquipe equipe,
        IGeradorProtocolo protocolo,
        ICalendarios calendarios,
        RelogioDoTenant relogio,
        IUnitOfWork unidade,
        IControleVersao versoes,
        RecebimentoAnexos anexos,
        ValidacaoMencoes mencoes,
        TarefasAbertas tarefasAbertas,
        IEntregasFormais entregas,
        IAuditoria auditoria,
        ITravaDaSolicitacao trava,
        IAcessosDoPortal acessosDoPortal)
    {
        ArgumentNullException.ThrowIfNull(trava);
        ArgumentNullException.ThrowIfNull(acessosDoPortal);
        _trava = trava;
        _acessosDoPortal = acessosDoPortal;
        ArgumentNullException.ThrowIfNull(entregas);
        ArgumentNullException.ThrowIfNull(auditoria);
        _entregas = entregas;
        _auditoria = auditoria;
        ArgumentNullException.ThrowIfNull(anexos);
        ArgumentNullException.ThrowIfNull(mencoes);
        _anexos = anexos;
        _mencoes = mencoes;
        ArgumentNullException.ThrowIfNull(tarefasAbertas);
        _tarefasAbertas = tarefasAbertas;
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(solicitacoes);
        ArgumentNullException.ThrowIfNull(clientes);
        ArgumentNullException.ThrowIfNull(contratos);
        ArgumentNullException.ThrowIfNull(categorias);
        ArgumentNullException.ThrowIfNull(interacoes);
        ArgumentNullException.ThrowIfNull(consultasContrato);
        ArgumentNullException.ThrowIfNull(equipe);
        ArgumentNullException.ThrowIfNull(protocolo);
        ArgumentNullException.ThrowIfNull(calendarios);
        ArgumentNullException.ThrowIfNull(relogio);
        ArgumentNullException.ThrowIfNull(unidade);
        ArgumentNullException.ThrowIfNull(versoes);
        _contexto = contexto;
        _solicitacoes = solicitacoes;
        _clientes = clientes;
        _contratos = contratos;
        _categorias = categorias;
        _interacoes = interacoes;
        _consultasContrato = consultasContrato;
        _equipe = equipe;
        _protocolo = protocolo;
        _calendarios = calendarios;
        _relogio = relogio;
        _unidade = unidade;
        _versoes = versoes;
    }

    /// <summary>
    /// Abre com origem INTERNA. Contrato informado precisa ser do cliente e vigente hoje (422); sem contrato, usa o
    /// único ATIVO vigente do cliente, se houver exatamente um; senão fica sem SLA.
    /// </summary>
    public async Task<Guid> CriarAsync(NovaSolicitacaoRequest dados, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        _contexto.Exigir(Permissoes.SolicitacaoCriar);
        var cliente = await _clientes.ObterPorIdAsync(dados.ClienteId, cancellationToken)
            ?? throw ErroDeCampo.Criar("clienteId", "Cliente não encontrado.");
        if (!cliente.Ativo)
            throw ErroDeCampo.Criar("clienteId", "Cliente inativo não recebe novas solicitações.");
        if (dados.ContatoId is { } contatoId && !cliente.Contatos.Any(c => c.Id == contatoId && c.Ativo))
            throw ErroDeCampo.Criar("contatoId", "Contato não encontrado entre os ativos do cliente.");
        await ValidarCategoriaAsync(dados.CategoriaId, cancellationToken);
        await ValidarResponsavelAsync(dados.ResponsavelId, cancellationToken);

        var hoje = await _relogio.HojeAsync(cancellationToken);
        var contrato = await ContratoDaSolicitacaoAsync(cliente.Id, dados.ContratoId, hoje, cancellationToken);
        var calendario = await _calendarios.DoTenantAsync(cancellationToken);
        var numero = await _protocolo.ProximoNumeroSolicitacaoAsync(cancellationToken);

        var solicitacao = Solicitacao.Abrir(
            Guid.CreateVersion7(),
            _contexto.TenantId!.Value,
            cliente.Id,
            numero,
            dados.Titulo,
            dados.Descricao,
            dados.Prioridade,
            OrigemSolicitacao.Interna,
            dados.ContatoId,
            dados.CategoriaId,
            dados.ResponsavelId,
            contrato?.Id,
            contrato?.Sla,
            _relogio.Agora,
            calendario,
            _contexto.UsuarioId);
        _solicitacoes.Adicionar(solicitacao);
        await _unidade.SalvarAsync(cancellationToken);
        return solicitacao.Id;
    }

    /// <summary>
    /// Troca ou remove o contrato (contrato §7, modelo §4.3): o novo precisa ser do mesmo cliente e vigente hoje; o SLA é
    /// recalculado pelo domínio. Rota própria, fora do PATCH: o formulário inteiro sem o campo removeria o contrato.
    /// </summary>
    public async Task TrocarContratoAsync(Guid id, TrocaContratoRequest dados, string? versao, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var solicitacao = await CarregarAsync(id, Permissoes.SolicitacaoEditar, versao, cancellationToken);
        Contrato? contrato = null;
        if (dados.ContratoId is { } contratoId)
        {
            contrato = await ContratoDaSolicitacaoAsync(
                solicitacao.ClienteId, contratoId, await _relogio.HojeAsync(cancellationToken), cancellationToken);
        }

        solicitacao.TrocarContrato(contrato?.Id, contrato?.Sla, _relogio.Agora, await _calendarios.DoTenantAsync(cancellationToken));
        await _unidade.SalvarAsync(cancellationToken);
    }

    /// <summary>
    /// Troca o contato (RF-SOL-16; design do F23, D7 e D8), da trava até o commit: um link que um aviso estivesse emitindo
    /// para o anterior já existe quando os dele são revogados, ou nem chega a existir. A ordem das recusas está no contrato §7.
    /// </summary>
    public async Task TrocarContatoAsync(Guid id, TrocaContatoRequest dados, string? versao, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        _contexto.Exigir(Permissoes.SolicitacaoEditar);
        var solicitacao = await _trava.TravarAsync(id, cancellationToken)
            ?? throw new NaoEncontradoException("Solicitação não encontrada.");
        if (dados.ContatoId is not { } contatoId)
            throw ErroDeCampo.Criar("contatoId", "Escolha o contato da solicitação.");
        if (contatoId == solicitacao.ContatoId)
        {
            // Antes do If-Match, que regravaria a linha (F23-71). O save, sem nada a gravar, só solta a trava.
            await _unidade.SalvarAsync(cancellationToken);
            return;
        }

        if (solicitacao.EstaFinalizada)
            throw new TransicaoInvalidaException("O contato de uma solicitação fechada ou cancelada não pode ser trocado.");
        var cliente = await _clientes.ObterPorIdAsync(solicitacao.ClienteId, cancellationToken);
        if (cliente is null || !cliente.Ativo)
            throw new TransicaoInvalidaException("O contato de uma solicitação de cliente inativo não pode ser trocado.");
        if (!cliente.Contatos.Any(c => c.Id == contatoId && c.Ativo))
            throw ErroDeCampo.Criar("contatoId", "Contato não encontrado entre os ativos do cliente.");

        _versoes.Esperar(solicitacao, versao);
        var agora = _relogio.Agora;
        if (solicitacao.ContatoId is { } anterior)
        {
            foreach (var link in await _acessosDoPortal.LinksNaoRevogadosAsync(solicitacao.Id, anterior, cancellationToken))
                link.Revogar(agora);
        }

        solicitacao.TrocarContato(contatoId, agora);
        await _unidade.SalvarAsync(cancellationToken);
    }

    public async Task EditarAsync(Guid id, EdicaoSolicitacaoRequest dados, string? versao, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var solicitacao = await CarregarAsync(id, Permissoes.SolicitacaoEditar, versao, cancellationToken);
        if (dados.CategoriaId != solicitacao.CategoriaId)
            await ValidarCategoriaAsync(dados.CategoriaId, cancellationToken);
        if (dados.ResponsavelId != solicitacao.ResponsavelId)
            await ValidarResponsavelAsync(dados.ResponsavelId, cancellationToken);

        solicitacao.Editar(dados.Titulo, dados.Descricao);
        solicitacao.DefinirCategoria(dados.CategoriaId);
        solicitacao.Atribuir(dados.ResponsavelId, _contexto.UsuarioId);
        if (dados.Prioridade != solicitacao.Prioridade)
        {
            var politica = solicitacao.ContratoId is { } contratoId
                ? (await _contratos.ObterPorIdAsync(contratoId, cancellationToken))?.Sla
                : null;
            solicitacao.Repriorizar(dados.Prioridade, politica, await _calendarios.DoTenantAsync(cancellationToken));
        }

        await _unidade.SalvarAsync(cancellationToken);
    }

    public Task IniciarAsync(Guid id, string? versao, CancellationToken cancellationToken = default) =>
        TransicaoAsync(id, versao, (s, agora, _) => s.Iniciar(agora), cancellationToken);

    public Task AguardarClienteAsync(Guid id, string? versao, CancellationToken cancellationToken = default) =>
        TransicaoAsync(id, versao, (s, agora, _) => s.AguardarCliente(agora), cancellationToken);

    public Task AguardarTerceiroAsync(Guid id, string? versao, CancellationToken cancellationToken = default) =>
        TransicaoAsync(id, versao, (s, agora, _) => s.AguardarTerceiro(agora), cancellationToken);

    public Task RetomarAsync(Guid id, string? versao, CancellationToken cancellationToken = default) =>
        TransicaoAsync(id, versao, (s, agora, calendario) => s.Retomar(agora, calendario), cancellationToken);

    public async Task ResolverAsync(
        Guid id, SolucaoDto? solucao, string? versao, TarefasAbertasRequest? tarefas = null,
        CancellationToken cancellationToken = default)
    {
        if (solucao is null)
            throw ErroDeCampo.Criar("solucao", "A solução é obrigatória para resolver.");
        var valor = new Solucao(solucao.Texto, solucao.Problema, solucao.Causa);
        var solicitacao = await CarregarAsync(id, Permissoes.SolicitacaoEditar, versao, cancellationToken);
        var agora = _relogio.Agora;
        // Tudo numa transação (F11-12): se uma tarefa não pode concluir, a solicitação também não resolve.
        await _tarefasAbertas.AplicarAsync(id, tarefas, AcaoTarefasAbertas.Concluir, agora, cancellationToken);
        solicitacao.Resolver(valor, agora, await _calendarios.DoTenantAsync(cancellationToken));
        await _unidade.SalvarAsync(cancellationToken);
    }

    public Task ReabrirAsync(Guid id, string motivo, string? versao, CancellationToken cancellationToken = default) =>
        TransicaoAsync(id, versao, (s, agora, calendario) => s.Reabrir(motivo, agora, calendario), cancellationToken);

    public async Task CancelarAsync(
        Guid id, string motivo, string? versao, TarefasAbertasRequest? tarefas = null,
        CancellationToken cancellationToken = default)
    {
        var solicitacao = await CarregarAsync(id, Permissoes.SolicitacaoEditar, versao, cancellationToken);
        var agora = _relogio.Agora;
        await _tarefasAbertas.AplicarAsync(id, tarefas, AcaoTarefasAbertas.Cancelar, agora, cancellationToken);
        solicitacao.Cancelar(motivo, agora);
        await _unidade.SalvarAsync(cancellationToken);
    }

    /// <summary>
    /// Comentário da equipe, com anexos opcionais (enviados ao storage antes; descartados se a gravação falhar).
    /// Interação EXTERNA registra a primeira resposta (§3.1), na mesma transação.
    /// </summary>
    /// <param name="entregas">
    /// Posições (a partir de 0, na ordem de <paramref name="arquivos"/>) dos arquivos que nascem como entrega formal (F17c;
    /// design D5). Conferidas antes de qualquer arquivo subir (F17-08, F17-09); cada entrega nasce na transação da mensagem,
    /// com "marcada em" igual a "enviada em" e uma linha <c>entrega.marcacao</c> na trilha (F17-01).
    /// </param>
    public async Task<Guid> ComentarAsync(
        Guid solicitacaoId, InteracaoRequest dados, IReadOnlyList<ArquivoRecebido>? arquivos = null,
        IReadOnlyList<int>? entregas = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var solicitacao = await CarregarAsync(solicitacaoId, Permissoes.SolicitacaoComentar, null, cancellationToken);
        if (dados.AguardarCliente == true)
        {
            _contexto.Exigir(Permissoes.SolicitacaoEditar);
            if (dados.Visibilidade != Visibilidade.Externa)
                throw ErroDeCampo.Criar("aguardarCliente", "Só a resposta ao cliente pode pôr a solicitação aguardando o cliente.");
        }
        EntregasNoEnvio.Validar(entregas, dados.Visibilidade ?? Visibilidade.Interna, arquivos?.Count ?? 0);
        solicitacao.GarantirConversaAberta(
            doCliente: false, dados.Visibilidade ?? Visibilidade.Interna, comAnexos: arquivos is { Count: > 0 });
        if ((dados.Visibilidade ?? Visibilidade.Interna) == Visibilidade.Interna)
            await _mencoes.GarantirAsync(dados.Texto, _contexto.Usuario(), Permissoes.SolicitacaoVer, cancellationToken);
        var anexos = await _anexos.EnviarAsync(solicitacao.TenantId, solicitacao.Id, arquivos, cancellationToken);
        try
        {
            return await RegistrarComentarioAsync(solicitacao, dados, anexos, entregas ?? [], cancellationToken);
        }
        catch
        {
            await _anexos.DescartarAsync(anexos);
            throw;
        }
    }

    private async Task<Guid> RegistrarComentarioAsync(
        Solicitacao solicitacao, InteracaoRequest dados, IReadOnlyList<NovoAnexo> anexos, IReadOnlyList<int> entregas,
        CancellationToken cancellationToken)
    {
        var interacao = Interacao.Registrar(
            Guid.CreateVersion7(),
            solicitacao.TenantId,
            solicitacao.ClienteId,
            solicitacao.Id,
            _contexto.Usuario(),
            autorEhCliente: false,
            dados.Texto,
            dados.Visibilidade ?? Visibilidade.Interna,
            CanalMensagem.Acordu,
            anexos,
            PoliticaPadrao,
            _relogio.Agora,
            pedeRetorno: dados.AguardarCliente == true);
        _interacoes.Adicionar(interacao);
        foreach (var posicao in entregas)
        {
            // Os anexos da interação ficam na ordem dos arquivos enviados; "marcada em" = "enviada em" (F17-01).
            var entrega = EntregaFormal.Marcar(
                Guid.CreateVersion7(), interacao, interacao.Anexos[posicao].Id, interacao.AutorId, interacao.RegistradaEm);
            _entregas.Adicionar(entrega);
            ComandosEntrega.Trilha(_auditoria, AcoesAuditoria.EntregaMarcacao, entrega);
        }

        if (dados.AguardarCliente == true)
        {
            // "Enviar e aguardar" (F11-04): de AGUARDANDO_TERCEIRO passa por EM_ANDAMENTO; na mesma transação da
            // mensagem, então uma transição inválida (ex.: RESOLVIDA) desfaz tudo.
            if (solicitacao.Status == StatusSolicitacao.AguardandoTerceiro)
                solicitacao.Retomar(_relogio.Agora, await _calendarios.DoTenantAsync(cancellationToken));
            solicitacao.AguardarCliente(_relogio.Agora, avisoNaMensagem: true);
        }
        await _unidade.SalvarAsync(cancellationToken);
        return interacao.Id;
    }

    private async Task TransicaoAsync(
        Guid id, string? versao, Action<Solicitacao, DateTimeOffset, CalendarioUtil> transicao, CancellationToken cancellationToken)
    {
        var solicitacao = await CarregarAsync(id, Permissoes.SolicitacaoEditar, versao, cancellationToken);
        transicao(solicitacao, _relogio.Agora, await _calendarios.DoTenantAsync(cancellationToken));
        await _unidade.SalvarAsync(cancellationToken);
    }

    private async Task<Solicitacao> CarregarAsync(Guid id, string permissao, string? versao, CancellationToken cancellationToken)
    {
        _contexto.Exigir(permissao);
        var solicitacao = await _solicitacoes.ObterPorIdAsync(id, cancellationToken)
            ?? throw new NaoEncontradoException("Solicitação não encontrada.");
        _versoes.Esperar(solicitacao, versao);
        return solicitacao;
    }

    private async Task<Contrato?> ContratoDaSolicitacaoAsync(
        Guid clienteId, Guid? contratoId, DateOnly hoje, CancellationToken cancellationToken)
    {
        if (contratoId is { } informado)
        {
            var contrato = await _contratos.ObterPorIdAsync(informado, cancellationToken)
                ?? throw ErroDeCampo.Criar("contratoId", "Contrato não encontrado.");
            if (contrato.ClienteId != clienteId)
                throw new ContratoIncoerenteException("O contrato é de outro cliente.");
            if (!contrato.EstaVigenteEm(hoje))
                throw new ContratoIncoerenteException("O contrato não está vigente.");
            return contrato;
        }

        var vigentes = await _consultasContrato.VigentesDoClienteAsync(clienteId, hoje, cancellationToken);
        return vigentes.Count == 1 ? await _contratos.ObterPorIdAsync(vigentes[0], cancellationToken) : null;
    }

    private async Task ValidarCategoriaAsync(Guid? categoriaId, CancellationToken cancellationToken)
    {
        if (categoriaId is not { } id)
            return;
        var categoria = await _categorias.ObterPorIdAsync(id, cancellationToken);
        if (categoria is null || !categoria.Ativa)
            throw ErroDeCampo.Criar("categoriaId", "Categoria não encontrada entre as ativas.");
    }

    private async Task ValidarResponsavelAsync(Guid? responsavelId, CancellationToken cancellationToken)
    {
        if (responsavelId is { } id && !await _equipe.EhDaEquipeAsync(id, cancellationToken))
            throw ErroDeCampo.Criar("responsavelId", "O responsável precisa ser da equipe.");
    }
}
