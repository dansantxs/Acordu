using Acordu.Application.Abstractions;
using Acordu.Application.Anexos;
using Acordu.Application.Auditoria;
using Acordu.Application.Common;
using Acordu.Domain.Acesso;

namespace Acordu.Application.Clientes.Importacao;

/// <summary>
/// O que as duas confirmações têm em comum (design do F21, D8, D13 e §1.4). No começo, nesta ordem: permissão, arquivo,
/// situação da empresa e trava. No fim: contagem, trilha e a transação, que grava todas as linhas ou nenhuma.
/// </summary>
internal sealed class GravacaoDaImportacao
{
    /// <summary>Alvo do registro na trilha, sem id: a importação não fica guardada.</summary>
    private const string AlvoDaTrilha = "importacao";

    private readonly ITenantContext _contexto;
    private readonly ITenantAtual _tenant;
    private readonly IImportacaoClientes _importacao;
    private readonly IAuditoria _auditoria;
    private readonly IUnitOfWork _unidade;

    public GravacaoDaImportacao(
        ITenantContext contexto, ITenantAtual tenant, IImportacaoClientes importacao, IAuditoria auditoria, IUnitOfWork unidade)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(tenant);
        ArgumentNullException.ThrowIfNull(importacao);
        ArgumentNullException.ThrowIfNull(auditoria);
        ArgumentNullException.ThrowIfNull(unidade);
        _contexto = contexto;
        _tenant = tenant;
        _importacao = importacao;
        _auditoria = auditoria;
        _unidade = unidade;
    }

    /// <summary>O arquivo aceito e a empresa, já com a trava: o que decide a gravação é lido depois.</summary>
    public async Task<(ArquivoImportado Arquivo, Guid TenantId)> ComecarAsync(
        EsquemaImportacao esquema, IReadOnlyList<ArquivoRecebido> arquivos, CancellationToken cancellationToken)
    {
        _contexto.Exigir(Permissoes.ClienteGerenciar);
        var arquivo = await LeituraDoArquivo.LerAsync(esquema, arquivos, cancellationToken);
        // A guarda da gravação não basta: sem nenhuma linha nova, nada seria gravado e ela não agiria (F21-52).
        var tenant = await _tenant.ObterAsync(cancellationToken);
        if (tenant.SomenteLeitura)
            throw new EmpresaSomenteLeituraException();

        await _importacao.TravarAsync(cancellationToken);
        return (arquivo, tenant.Id);
    }

    /// <param name="tipo">O <c>dados.tipo</c> da trilha: CLIENTES ou CONTATOS (contrato §11a).</param>
    public async Task<(int Gravadas, int Puladas, int Recusadas)> TerminarAsync(
        string tipo, IReadOnlyCollection<SituacaoDaLinha> linhas, CancellationToken cancellationToken)
    {
        var gravadas = linhas.Count(l => l == SituacaoDaLinha.Gravada);
        var puladas = linhas.Count(l => l == SituacaoDaLinha.JaExiste);
        var recusadas = linhas.Count(l => l == SituacaoDaLinha.ComErro);
        if (gravadas > 0)
            _auditoria.Registrar(AcoesAuditoria.ClienteImportacao, AlvoDaTrilha, null, new { tipo, gravadas, puladas, recusadas });

        // Também sem linha nova: encerra a transação e solta a trava.
        await _unidade.SalvarAsync(cancellationToken);
        return (gravadas, puladas, recusadas);
    }
}
