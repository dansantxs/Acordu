using Acordu.Application.Abstractions;
using Acordu.Application.Anexos;
using Acordu.Application.Auditoria;
using Acordu.Application.Common;
using Acordu.Domain.Acesso;
using Acordu.Domain.Entities;

namespace Acordu.Application.Clientes.Importacao;

/// <summary>
/// Confirmação da importação de clientes (RF-CLI-09, RF-CLI-11; design do F21, D3, D8, D13 e §1.4): recebe o mesmo arquivo da
/// prévia, confere tudo de novo e grava as linhas novas numa transação só, todas ou nenhuma. A ordem é: permissão, arquivo,
/// situação da empresa, trava, leitura dos clientes e da equipe, conferência, gravação e trilha.
/// </summary>
public sealed class ConfirmacaoImportacaoClientes
{
    /// <summary>Alvo do registro na trilha, sem id: a importação não fica guardada.</summary>
    public const string AlvoDaTrilha = "importacao";

    private readonly ITenantContext _contexto;
    private readonly ITenantAtual _tenant;
    private readonly IImportacaoClientes _importacao;
    private readonly IRepositorio<Cliente> _clientes;
    private readonly IAuditoria _auditoria;
    private readonly IUnitOfWork _unidade;

    public ConfirmacaoImportacaoClientes(
        ITenantContext contexto,
        ITenantAtual tenant,
        IImportacaoClientes importacao,
        IRepositorio<Cliente> clientes,
        IAuditoria auditoria,
        IUnitOfWork unidade)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(tenant);
        ArgumentNullException.ThrowIfNull(importacao);
        ArgumentNullException.ThrowIfNull(clientes);
        ArgumentNullException.ThrowIfNull(auditoria);
        ArgumentNullException.ThrowIfNull(unidade);
        _contexto = contexto;
        _tenant = tenant;
        _importacao = importacao;
        _clientes = clientes;
        _auditoria = auditoria;
        _unidade = unidade;
    }

    public async Task<ResultadoImportacaoDto> ConfirmarAsync(
        IReadOnlyList<ArquivoRecebido> arquivos, CancellationToken cancellationToken = default)
    {
        _contexto.Exigir(Permissoes.ClienteGerenciar);
        var arquivo = await LeituraDoArquivo.LerAsync(ColunasImportacao.Clientes, arquivos, cancellationToken);
        // A guarda da gravação não basta: sem nenhuma linha nova, nada seria gravado e ela não agiria (F21-52).
        var tenant = await _tenant.ObterAsync(cancellationToken);
        if (tenant.SomenteLeitura)
            throw new EmpresaSomenteLeituraException();

        await _importacao.TravarAsync(cancellationToken);
        var conferencia = new ConferenciaDeClientes(
            await _importacao.ClientesAsync(cancellationToken), await _importacao.EquipeAsync(cancellationToken));
        var linhas = arquivo.Linhas.Select(linha =>
        {
            var conferida = conferencia.Conferir(linha);
            if (conferida.Situacao != SituacaoDaLinha.Nova)
                return conferida;
            _clientes.Adicionar(conferencia.Criar(linha, tenant.Id));
            return conferida with { Situacao = SituacaoDaLinha.Gravada };
        }).ToList();

        var gravadas = linhas.Count(l => l.Situacao == SituacaoDaLinha.Gravada);
        var puladas = linhas.Count(l => l.Situacao == SituacaoDaLinha.JaExiste);
        var recusadas = linhas.Count(l => l.Situacao == SituacaoDaLinha.ComErro);
        if (gravadas > 0)
        {
            _auditoria.Registrar(
                AcoesAuditoria.ClienteImportacao, AlvoDaTrilha, null, new { tipo = "CLIENTES", gravadas, puladas, recusadas });
        }

        // Também sem linha nova: encerra a transação e solta a trava.
        await _unidade.SalvarAsync(cancellationToken);
        return new ResultadoImportacaoDto(
            gravadas,
            puladas,
            recusadas,
            linhas,
            LinhasRecusadas.Escrever(ColunasImportacao.Clientes, arquivo, arquivo.Linhas.Zip(linhas, (l, d) => (l, d.Erros))));
    }
}
