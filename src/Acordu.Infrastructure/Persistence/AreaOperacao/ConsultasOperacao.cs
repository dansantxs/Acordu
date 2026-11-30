using System.Globalization;
using Acordu.Application.Common;
using Acordu.Application.Empresas;
using Acordu.Application.AreaOperacao;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Infrastructure.MultiTenancy;
using Acordu.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Infrastructure.Persistence.AreaOperacao;

/// <summary>
/// Consultas da área de operação (ADR 0014, item 3; read side "Área de operação"). A sessão de operação não tem tenant, então
/// os filtros globais não devolvem nada: este é um ponto revisado de <c>IgnoreQueryFilters</c> (convenções §1), que lê só
/// o <c>Tenant</c>, a conta de quem o criou e a contagem dos vínculos da equipe, e projeta só os campos da relação com a
/// o fornecedor. Nenhuma entidade de negócio do prestador é lida aqui (teste de arquitetura). Os convites de empresa (F14n) e a
/// lista de espera (F14o) são de tabelas globais, sem filtro: a leitura deles não precisa de exceção.
/// </summary>
public sealed class ConsultasOperacao : IConsultasOperacao
{
    private static readonly string[] Filtros = [FiltrosGlobais.Tenant, FiltrosGlobais.Cliente];

    private readonly AcorduDbContext _db;
    private readonly OpcoesEmpresas _empresas;
    private readonly TimeProvider _relogio;

    public ConsultasOperacao(AcorduDbContext db, OpcoesEmpresas empresas, TimeProvider relogio)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(empresas);
        ArgumentNullException.ThrowIfNull(relogio);
        _db = db;
        _empresas = empresas;
        _relogio = relogio;
    }

    public async Task<ResultadoPaginado<EmpresaResumoOperacaoDto>> ListarEmpresasAsync(
        SituacaoEmpresa? situacao, Paginacao paginacao, CancellationToken cancellationToken = default)
    {
        var empresas = _db.Tenants.IgnoreQueryFilters(Filtros).AsNoTracking();
        if (situacao is { } filtro)
            empresas = empresas.Where(t => t.Situacao == filtro);

        var total = await empresas.CountAsync(cancellationToken);
        var linhas = await Projetar(empresas
                .OrderByDescending(t => t.CriadoEm)
                .ThenByDescending(t => t.Id)
                .Skip(paginacao.Pular)
                .Take(paginacao.TamanhoPagina))
            .ToListAsync(cancellationToken);
        return new ResultadoPaginado<EmpresaResumoOperacaoDto>(
            linhas.Select(l => new EmpresaResumoOperacaoDto(
                l.Id, l.Nome, l.Documento, l.Situacao, l.Demonstracao, l.CriadoEm, l.FimDoTeste, l.SomenteLeituraDesde, l.CanceladaEm,
                ExpurgoPrevistoEm(l), Criador(l), l.PessoasNaEquipe)).ToList(),
            paginacao.Pagina,
            paginacao.TamanhoPagina,
            total);
    }

    public async Task<EmpresaOperacaoDto?> ObterEmpresaAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var l = await Projetar(_db.Tenants.IgnoreQueryFilters(Filtros).AsNoTracking().Where(t => t.Id == id))
            .SingleOrDefaultAsync(cancellationToken);
        return l is null
            ? null
            : new EmpresaOperacaoDto(
                l.Id, l.Nome, l.Documento, l.Situacao, l.Demonstracao, l.CriadoEm, l.FimDoTeste, l.SomenteLeituraDesde, l.CanceladaEm,
                ExpurgoPrevistoEm(l), Criador(l), l.PessoasNaEquipe, l.Versao.ToString(CultureInfo.InvariantCulture));
    }

    public async Task<ResultadoPaginado<ConviteEmpresaOperacaoDto>> ListarConvitesAsync(
        Paginacao paginacao, CancellationToken cancellationToken = default)
    {
        var convites = _db.Set<ConviteEmpresa>().AsNoTracking();
        var total = await convites.CountAsync(cancellationToken);
        var pagina = await convites
            .OrderByDescending(c => c.CriadoEm)
            .ThenByDescending(c => c.Id)
            .Skip(paginacao.Pular)
            .Take(paginacao.TamanhoPagina)
            .ToListAsync(cancellationToken);
        var agora = _relogio.GetUtcNow();
        return new ResultadoPaginado<ConviteEmpresaOperacaoDto>(
            pagina.Select(c => Convite(c, agora)).ToList(), paginacao.Pagina, paginacao.TamanhoPagina, total);
    }

    public async Task<ConviteEmpresaOperacaoDto?> ObterConviteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var convite = await _db.Set<ConviteEmpresa>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        return convite is null ? null : Convite(convite, _relogio.GetUtcNow());
    }

    public async Task<ResultadoPaginado<EntradaListaEsperaOperacaoDto>> ListarListaEsperaAsync(
        Paginacao paginacao, CancellationToken cancellationToken = default)
    {
        var entradas = _db.Set<EntradaListaEspera>().AsNoTracking();
        var total = await entradas.CountAsync(cancellationToken);
        // Ordem de chegada (F14-75); o convite que saiu de cada entrada, o mais recente, se ainda existe.
        var linhas = await entradas
            .OrderBy(e => e.CriadaEm)
            .ThenBy(e => e.Id)
            .Skip(paginacao.Pular)
            .Take(paginacao.TamanhoPagina)
            .Select(e => new
            {
                Entrada = e,
                ConviteId = _db.Set<ConviteEmpresa>()
                    .Where(c => c.EntradaListaEsperaId == e.Id)
                    .OrderByDescending(c => c.CriadoEm)
                    .Select(c => (Guid?)c.Id)
                    .FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);
        return new ResultadoPaginado<EntradaListaEsperaOperacaoDto>(
            linhas.Select(l => new EntradaListaEsperaOperacaoDto(
                l.Entrada.Id, l.Entrada.Nome, l.Entrada.Email, l.Entrada.NomeEmpresa, l.Entrada.Mensagem, l.Entrada.Situacao,
                l.Entrada.CriadaEm, l.Entrada.ConvidadaEm, l.ConviteId)).ToList(),
            paginacao.Pagina,
            paginacao.TamanhoPagina,
            total);
    }

    /// <summary>Só o e-mail, a situação e as datas: nunca o hash do token.</summary>
    private static ConviteEmpresaOperacaoDto Convite(ConviteEmpresa c, DateTimeOffset agora) =>
        new(c.Id, c.Email, c.SituacaoEm(agora), c.CriadoEm, c.EnviadoEm, c.ExpiraEm, c.UsadoEm, c.RevogadoEm);

    /// <summary>
    /// Os campos da relação, numa consulta só: a conta de quem criou (nome e e-mail) e as pessoas da equipe (vínculos sem
    /// cliente; os contatos do portal não contam).
    /// </summary>
    private IQueryable<LinhaEmpresa> Projetar(IQueryable<Domain.Entities.Tenant> empresas) =>
        empresas.Select(t => new LinhaEmpresa
        {
            Id = t.Id,
            Nome = t.Nome,
            Documento = t.Documento,
            Situacao = t.Situacao,
            Demonstracao = t.Demonstracao,
            CriadoEm = t.CriadoEm,
            FimDoTeste = t.FimDoTeste,
            SomenteLeituraDesde = t.SomenteLeituraDesde,
            CanceladaEm = t.CanceladaEm,
            CriadorNome = _db.Users.Where(u => u.Id == t.CriadoPorUsuarioId).Select(u => u.Nome).FirstOrDefault(),
            CriadorEmail = _db.Users.Where(u => u.Id == t.CriadoPorUsuarioId).Select(u => u.Email).FirstOrDefault(),
            PessoasNaEquipe = _db.Vinculos.IgnoreQueryFilters(Filtros).Count(v => v.TenantId == t.Id && v.ClienteId == null),
            Versao = EF.Property<uint>(t, ConfiguracaoRaiz.Versao),
        });

    /// <summary>Como o <c>/auth/eu</c> (<c>Tenant.ExpurgoPrevistoEm</c>): início do só leitura + o prazo; nulo fora dele.</summary>
    private DateTimeOffset? ExpurgoPrevistoEm(LinhaEmpresa linha) =>
        linha.Situacao.SomenteLeitura() && linha.SomenteLeituraDesde is { } desde ? desde + _empresas.PrazoAteExpurgo : null;

    private static CriadorEmpresaDto? Criador(LinhaEmpresa linha) =>
        linha.CriadorNome is null ? null : new CriadorEmpresaDto(linha.CriadorNome, linha.CriadorEmail);

    private sealed class LinhaEmpresa
    {
        public Guid Id { get; init; }

        public required string Nome { get; init; }

        public string? Documento { get; init; }

        public SituacaoEmpresa Situacao { get; init; }

        public bool Demonstracao { get; init; }

        public DateTimeOffset CriadoEm { get; init; }

        public DateTimeOffset? FimDoTeste { get; init; }

        public DateTimeOffset? SomenteLeituraDesde { get; init; }

        public DateTimeOffset? CanceladaEm { get; init; }

        public string? CriadorNome { get; init; }

        public string? CriadorEmail { get; init; }

        public int PessoasNaEquipe { get; init; }

        public uint Versao { get; init; }
    }
}
