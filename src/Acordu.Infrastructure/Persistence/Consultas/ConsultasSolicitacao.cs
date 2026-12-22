using System.Globalization;
using System.Linq.Expressions;
using Acordu.Application.Abstractions;
using Acordu.Application.Anexos;
using Acordu.Application.Common;
using Acordu.Application.Entregas;
using Acordu.Application.Solicitacoes;
using Acordu.Domain.Common;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Infrastructure.Persistence.Consultas;

/// <summary>
/// Fila, detalhe e linha do tempo de solicitações, pelos filtros globais. A situação de SLA da fila é filtrada no banco
/// pelos instantes persistidos (read side §5) e calculada pela regra do domínio só para as linhas da página.
/// </summary>
public sealed class ConsultasSolicitacao : IConsultasSolicitacao
{
    private static readonly StatusSolicitacao[] EmAberto =
    [
        StatusSolicitacao.Aberta, StatusSolicitacao.EmAndamento, StatusSolicitacao.AguardandoCliente, StatusSolicitacao.AguardandoTerceiro,
    ];

    private readonly AcorduDbContext _db;
    private readonly ConsultaSql _sql;
    private readonly ICalendarios _calendarios;
    private readonly TimeProvider _relogio;

    public ConsultasSolicitacao(AcorduDbContext db, ConsultaSql sql, ICalendarios calendarios, TimeProvider relogio)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(calendarios);
        ArgumentNullException.ThrowIfNull(relogio);
        _db = db;
        _sql = sql;
        _calendarios = calendarios;
        _relogio = relogio;
    }

    public async Task<ResultadoPaginado<SolicitacaoResumoDto>> ListarAsync(
        FiltroSolicitacoes filtro, Paginacao paginacao, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var ordem = OrdemDaLista.Ler(filtro.Ordem, OrdensDasListagens.Solicitacoes);
        var agora = _relogio.GetUtcNow();
        var calendario = await _calendarios.DoTenantAsync(cancellationToken);
        var consulta = Filtrar(_db.Solicitacoes.AsNoTracking(), filtro, agora, calendario);

        // A exportação (F19e) lê sem contar: as linhas vêm de uma leitura só, e o total é a quantidade lida.
        var total = paginacao.SemTotal ? -1 : await consulta.CountAsync(cancellationToken);
        var pagina = await Ordenar(consulta, ordem)
            .Skip(paginacao.Pular).Take(paginacao.TamanhoPagina)
            .ToListAsync(cancellationToken);

        var clientes = await NomesDeClientesAsync(pagina.Select(s => s.ClienteId), cancellationToken);
        var pessoas = await NomesDeUsuariosAsync(pagina.Where(s => s.ResponsavelId is not null).Select(s => s.ResponsavelId!.Value), cancellationToken);
        return new ResultadoPaginado<SolicitacaoResumoDto>(
            [.. pagina.Select(s => new SolicitacaoResumoDto(
                s.Id,
                s.Numero,
                s.Titulo,
                new Referencia(s.ClienteId, clientes.GetValueOrDefault(s.ClienteId, string.Empty)),
                s.Prioridade,
                s.Status,
                s.StatusExterno,
                s.Origem,
                Pessoa(s.ResponsavelId, pessoas),
                s.AbertaEm,
                s.Sla?.PrazoResolucao,
                s.SituacaoSla(agora, calendario)))],
            paginacao.Pagina,
            paginacao.TamanhoPagina,
            paginacao.SemTotal ? pagina.Count : total);
    }

    public async Task<SolicitacaoDto?> DetalharAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var linha = await _db.Solicitacoes.AsNoTracking()
            .Where(s => s.Id == id)
            .Select(s => new { Solicitacao = s, Versao = EF.Property<uint>(s, ConfiguracaoRaiz.Versao) })
            .SingleOrDefaultAsync(cancellationToken);
        if (linha is null)
            return null;

        var s = linha.Solicitacao;
        var agora = _relogio.GetUtcNow();
        var calendario = await _calendarios.DoTenantAsync(cancellationToken);
        var cliente = await _db.Clientes.AsNoTracking().SingleAsync(c => c.Id == s.ClienteId, cancellationToken);
        var contato = s.ContatoId is { } contatoId ? cliente.Contatos.FirstOrDefault(c => c.Id == contatoId) : null;
        var pessoas = await NomesDeUsuariosAsync(s.ResponsavelId is { } r ? [r] : [], cancellationToken);
        var tarefas = await _db.Tarefas.AsNoTracking()
            .Where(t => t.SolicitacaoId == id)
            .OrderBy(t => t.Id)
            .Select(t => new TarefaDaSolicitacaoDto(t.Id, t.Titulo, t.Status, t.ProjetoId))
            .ToListAsync(cancellationToken);
        var apontado = (await _sql.ListarAsync<Soma>(e => $"""
            SELECT coalesce(sum(a.duracao_minutos), 0)::int AS total
            FROM apontamentos a
            JOIN tarefas t ON t.id = a.tarefa_id AND t.tenant_id = a.tenant_id
            WHERE a.tenant_id = {e.TenantId} AND t.solicitacao_id = {id}
              AND (CAST({e.ClienteId} AS uuid) IS NULL OR a.cliente_id = {e.ClienteId})
            """, cancellationToken)).Single().Total;

        return new SolicitacaoDto(
            s.Id,
            s.Numero,
            linha.Versao.ToString(CultureInfo.InvariantCulture),
            s.Titulo,
            s.Descricao,
            new Referencia(cliente.Id, cliente.Nome),
            contato is null ? null : new Referencia(contato.Id, contato.Nome),
            s.ContratoId,
            s.CategoriaId,
            s.Prioridade,
            s.Status,
            s.StatusExterno,
            s.Origem,
            Pessoa(s.ResponsavelId, pessoas),
            s.AbertaEm,
            s.Sla is { } sla
                ? new SlaDto(
                    sla.PrazoPrimeiraResposta,
                    s.PrimeiraRespostaEm,
                    sla.PrazoResolucao,
                    sla.Pausado,
                    s.SituacaoSla(agora, calendario),
                    sla.PercentualResolucao(agora, calendario))
                : null,
            s.SituacaoSla(agora, calendario),
            apontado,
            tarefas,
            s.Solucao is { } solucao ? new SolucaoDto(solucao.Problema, solucao.Causa, solucao.Texto) : null,
            s.ResolvidaEm,
            s.FechadaEm,
            s.CanceladaEm,
            s.MotivoCancelamento);
    }

    /// <summary>
    /// A conversa da equipe (read side §8c): cada anexo com a situação de entrega formal (F17c; read side §8e), lida das
    /// entregas da solicitação e da primeira leitura de cada uma; nomes de quem marcou e de quem leu do cadastro na hora.
    /// </summary>
    public async Task<IReadOnlyList<InteracaoDto>?> InteracoesAsync(Guid solicitacaoId, CancellationToken cancellationToken = default)
    {
        var clienteId = await _db.Solicitacoes
            .Where(s => s.Id == solicitacaoId)
            .Select(s => (Guid?)s.ClienteId)
            .SingleOrDefaultAsync(cancellationToken);
        if (clienteId is null)
            return null;

        var interacoes = await _db.Interacoes.AsNoTracking()
            .Where(i => i.SolicitacaoId == solicitacaoId)
            .OrderBy(i => i.RegistradaEm).ThenBy(i => i.Id)
            .ToListAsync(cancellationToken);
        var entregas = await _db.EntregasFormais.AsNoTracking()
            .Where(e => e.SolicitacaoId == solicitacaoId)
            .ToListAsync(cancellationToken);
        var idsEntregas = entregas.Select(e => e.Id).ToList();
        var primeiras = idsEntregas.Count == 0
            ? new Dictionary<Guid, LeituraEntrega>()
            : (await _db.LeiturasEntrega.AsNoTracking()
                .Where(l => idsEntregas.Contains(l.EntregaId))
                .ToListAsync(cancellationToken))
                .GroupBy(l => l.EntregaId)
                .ToDictionary(g => g.Key, g => g.OrderBy(l => l.PrimeiraEm).ThenBy(l => l.Id).First());
        var pessoas = await Nomes.DeAutoresAsync(
            _db,
            clienteId.Value,
            interacoes.Where(i => !AutoresDoSistema.Eh(i.AutorId)).Select(i => i.AutorId)
                .Concat(entregas.Select(e => e.MarcadaPorId))
                .Concat(primeiras.Values.Select(l => l.ContatoId)),
            cancellationToken);
        var entregaDoAnexo = entregas.ToDictionary(
            e => e.AnexoId,
            e => new EntregaNaConversaDto(
                e.EnviadaEm,
                e.MarcadaEm,
                Nomes.Pessoa(e.MarcadaPorId, pessoas)!,
                primeiras.TryGetValue(e.Id, out var primeira)
                    ? new PrimeiraLeituraDto(primeira.PrimeiraEm, Nomes.Pessoa(primeira.ContatoId, pessoas)!, primeira.Via)
                    : null));
        // A nota do sistema (design do F15, D15) leva o nome fixo do autor do sistema, que não é pessoa.
        return [.. interacoes.Select(i => new InteracaoDto(
            i.Id,
            new Referencia(i.AutorId, AutoresDoSistema.Nome(i.AutorId) ?? pessoas.GetValueOrDefault(i.AutorId, string.Empty)),
            i.AutorEhCliente,
            AutoresDoSistema.Eh(i.AutorId),
            i.Texto,
            i.Visibilidade,
            i.Canal,
            i.RegistradaEm,
            [.. i.Anexos.OrderBy(a => a.NomeArquivo, StringComparer.Ordinal).Select(a => new AnexoConversaDto(
                a.Id, a.NomeArquivo, a.TipoConteudo, a.TamanhoBytes, entregaDoAnexo.GetValueOrDefault(a.Id)))]))];
    }

    public async Task<AnexoArmazenado?> AnexoAsync(Guid anexoId, CancellationToken cancellationToken = default) =>
        await _db.Interacoes.AsNoTracking()
            .SelectMany(i => i.Anexos)
            .Where(a => a.Id == anexoId)
            .Select(a => new AnexoArmazenado(a.ChaveArmazenamento, a.NomeArquivo, a.TipoConteudo))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> ResolvidasAteAsync(DateTimeOffset limite, CancellationToken cancellationToken = default) =>
        await _db.Solicitacoes.AsNoTracking()
            .Where(s => s.Status == StatusSolicitacao.Resolvida && s.ResolvidaEm != null && s.ResolvidaEm <= limite)
            .OrderBy(s => s.ResolvidaEm)
            .Select(s => s.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> CandidatasAAlertaDeSlaAsync(DateTimeOffset agora, CancellationToken cancellationToken = default) =>
        await _db.Solicitacoes.AsNoTracking()
            .Where(s => EmAberto.Contains(s.Status) && s.Sla != null && s.Sla.LimiteRisco <= agora)
            // Dados de exemplo (F14r, RF-EMP-05): fictícios, não geram alerta nem e-mail.
            .Where(s => !_db.Clientes.Any(c => c.Id == s.ClienteId && c.Exemplo))
            .OrderBy(s => s.Sla!.PrazoResolucao)
            .Select(s => s.Id)
            .ToListAsync(cancellationToken);

    private IQueryable<Solicitacao> Filtrar(
        IQueryable<Solicitacao> consulta, FiltroSolicitacoes filtro, DateTimeOffset agora, CalendarioUtil calendario)
    {
        if (filtro.Status is { Count: > 0 } status)
            consulta = consulta.Where(s => status.Contains(s.Status));
        if (filtro.ClienteId is { } clienteId)
            consulta = consulta.Where(s => s.ClienteId == clienteId);
        if (filtro.ResponsavelId is { } responsavelId)
            consulta = consulta.Where(s => s.ResponsavelId == responsavelId);
        if (filtro.SemResponsavel)
            consulta = consulta.Where(s => s.ResponsavelId == null);
        if (filtro.Prioridade is { } prioridade)
            consulta = consulta.Where(s => s.Prioridade == prioridade);
        if (filtro.CategoriaId is { } categoriaId)
            consulta = consulta.Where(s => s.CategoriaId == categoriaId);

        // F17-40 (design do F17, D8): ao menos uma entrega da solicitação sem nenhuma leitura. A desmarcada não existe mais
        // (a marca é removida); a lida por qualquer contato, por qualquer via, conta como lida. Os filtros globais põem a
        // empresa nas duas subconsultas, lidas pelos índices do F17a, que começam por ela (read side §8e e §9).
        if (filtro.EntregaNaoLida)
        {
            consulta = consulta.Where(s => _db.EntregasFormais.Any(e => e.SolicitacaoId == s.Id
                && !_db.LeiturasEntrega.Any(l => l.EntregaId == e.Id)));
        }

        if (filtro.AbertaDe is { } de)
        {
            var desde = Inicio(de, calendario);
            consulta = consulta.Where(s => s.AbertaEm >= desde);
        }

        if (filtro.AbertaAte is { } ate)
        {
            var antesDe = Inicio(ate.AddDays(1), calendario);
            consulta = consulta.Where(s => s.AbertaEm < antesDe);
        }
        if (!string.IsNullOrWhiteSpace(filtro.Busca))
        {
            var texto = filtro.Busca.Trim().TrimStart('#');
            var termo = $"%{texto.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal)}%";
            var numero = int.TryParse(texto, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : -1;
            consulta = consulta.Where(s => s.Numero == numero || EF.Functions.ILike(s.Titulo, termo));
        }

        return filtro.SituacaoSla switch
        {
            null => consulta,
            // Não pausada e em aberto: passou do prazo de resolução, ou do de primeira resposta sem resposta ainda.
            // Resolvida/fechada: resolvida depois do prazo.
            SituacaoSla.Violado => consulta.Where(s => s.Sla != null && (
                (EmAberto.Contains(s.Status) && s.Sla.PausadoDesde == null
                    && (agora > s.Sla.PrazoResolucao || (s.PrimeiraRespostaEm == null && agora > s.Sla.PrazoPrimeiraResposta)))
                || ((s.Status == StatusSolicitacao.Resolvida || s.Status == StatusSolicitacao.Fechada) && s.ResolvidaEm > s.Sla.PrazoResolucao))),
            // Em aberto, não pausada, já passou de 75% do prazo de resolução e ainda não violou.
            SituacaoSla.EmRisco => consulta.Where(s => s.Sla != null
                && EmAberto.Contains(s.Status) && s.Sla.PausadoDesde == null
                && s.Sla.LimiteRisco <= agora && agora <= s.Sla.PrazoResolucao
                && !(s.PrimeiraRespostaEm == null && agora > s.Sla.PrazoPrimeiraResposta)),
            _ => throw ErroDeCampo.Criar("situacaoSla", "O filtro de SLA aceita EM_RISCO ou VIOLADO."),
        };
    }

    /// <summary>
    /// Peso da prioridade pela gravidade, na ordem do enum (BAIXA 1 … URGENTE 4): a prioridade é gravada como texto, e a
    /// ordem pela coluna seguiria o alfabeto (ALTA, BAIXA, MEDIA, URGENTE; issue #300). O Npgsql traduz para um
    /// <c>CASE</c> na consulta, sem coluna nova nem migration. Cada valor do enum tem o seu ramo; um valor novo sem ramo
    /// cai no 0, e <c>OrdemFilaPorPrioridadeTests.Gravidade_CadaValorDoEnum_PesoIgualAoValor</c> falha.
    /// </summary>
    internal static readonly Expression<Func<Solicitacao, int>> Gravidade = s =>
        s.Prioridade == Prioridade.Urgente ? (int)Prioridade.Urgente
        : s.Prioridade == Prioridade.Alta ? (int)Prioridade.Alta
        : s.Prioridade == Prioridade.Media ? (int)Prioridade.Media
        : s.Prioridade == Prioridade.Baixa ? (int)Prioridade.Baixa
        : 0;

    /// <summary>
    /// Empate pela ordem padrão e, por fim, pelo número, único na empresa (F19-06: nenhuma linha repete nem some entre
    /// páginas). As ordens da fila são as de antes do F19, para os endereços salvos não mudarem de resultado (F19-05),
    /// menos a da prioridade, que segue a gravidade (issue #300): <c>prioridade</c> da BAIXA à URGENTE, <c>-prioridade</c>
    /// da URGENTE à BAIXA, e nos dois o empate pela abertura mais recente e pelo número.
    /// </summary>
    private static IQueryable<Solicitacao> Ordenar(IQueryable<Solicitacao> consulta, OrdemDaLista? ordem) => ordem switch
    {
        null or { Campo: "abertaEm", Decrescente: true } => consulta.OrderByDescending(s => s.AbertaEm).ThenByDescending(s => s.Numero),
        { Campo: "abertaEm" } => consulta.OrderBy(s => s.AbertaEm).ThenBy(s => s.Numero),
        { Campo: "numero", Decrescente: false } => consulta.OrderBy(s => s.Numero),
        { Campo: "numero" } => consulta.OrderByDescending(s => s.Numero),
        { Campo: "prioridade", Decrescente: false } =>
            consulta.OrderBy(Gravidade).ThenByDescending(s => s.AbertaEm).ThenByDescending(s => s.Numero),
        { Campo: "prioridade" } =>
            consulta.OrderByDescending(Gravidade).ThenByDescending(s => s.AbertaEm).ThenByDescending(s => s.Numero),
        // Sem SLA (prazo nulo) vai para o fim no crescente e para o começo no decrescente (NULLS LAST do Postgres), como antes.
        { Campo: "prazoResolucao", Decrescente: false } => consulta.OrderBy(s => s.Sla!.PrazoResolucao).ThenBy(s => s.Numero),
        _ => consulta.OrderByDescending(s => s.Sla!.PrazoResolucao).ThenBy(s => s.Numero),
    };

    /// <summary>Início do dia civil no fuso do tenant, em UTC.</summary>
    private static DateTimeOffset Inicio(DateOnly dia, CalendarioUtil calendario)
    {
        var local = dia.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, calendario.Fuso.GetUtcOffset(local)).ToUniversalTime();
    }

    private static Referencia? Pessoa(Guid? id, IReadOnlyDictionary<Guid, string> nomes) =>
        id is { } valor ? new Referencia(valor, nomes.GetValueOrDefault(valor, string.Empty)) : null;

    private async Task<Dictionary<Guid, string>> NomesDeClientesAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var lista = ids.Distinct().ToList();
        return await _db.Clientes.AsNoTracking()
            .Where(c => lista.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Nome, cancellationToken);
    }

    /// <summary>Nomes de pessoas (tabela global do Identity): só nomes, para quem já aparece num registro visível.</summary>
    private async Task<Dictionary<Guid, string>> NomesDeUsuariosAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var lista = ids.Distinct().ToList();
        if (lista.Count == 0)
            return [];
        return await _db.Users.AsNoTracking()
            .Where(u => lista.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.Nome, cancellationToken);
    }

    private sealed class Soma
    {
        public int Total { get; set; }
    }
}
