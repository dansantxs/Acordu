using Acordu.Application.Abstractions;
using Acordu.Application.Anexos;
using Acordu.Domain.Entities;

namespace Acordu.Application.Clientes.Importacao;

/// <summary>
/// Confirmação da importação de clientes (RF-CLI-09, RF-CLI-11; design do F21, D3, D8, D13 e §1.4): recebe o mesmo arquivo da
/// prévia, confere tudo de novo e grava as linhas novas numa transação só, todas ou nenhuma. A leitura dos clientes e da
/// equipe vem depois da trava (<see cref="GravacaoDaImportacao"/>).
/// </summary>
public sealed class ConfirmacaoImportacaoClientes
{
    private readonly IImportacaoClientes _importacao;
    private readonly IRepositorio<Cliente> _clientes;
    private readonly GravacaoDaImportacao _gravacao;

    public ConfirmacaoImportacaoClientes(
        ITenantContext contexto,
        ITenantAtual tenant,
        IImportacaoClientes importacao,
        IRepositorio<Cliente> clientes,
        IAuditoria auditoria,
        IUnitOfWork unidade)
    {
        ArgumentNullException.ThrowIfNull(clientes);
        _gravacao = new GravacaoDaImportacao(contexto, tenant, importacao, auditoria, unidade);
        _importacao = importacao;
        _clientes = clientes;
    }

    public async Task<ResultadoImportacaoDto> ConfirmarAsync(
        IReadOnlyList<ArquivoRecebido> arquivos, CancellationToken cancellationToken = default)
    {
        var (arquivo, tenantId) = await _gravacao.ComecarAsync(ColunasImportacao.Clientes, arquivos, cancellationToken);
        var conferencia = new ConferenciaDeClientes(
            await _importacao.ClientesAsync(cancellationToken), await _importacao.EquipeAsync(cancellationToken));
        var linhas = arquivo.Linhas.Select(linha =>
        {
            var conferida = conferencia.Conferir(linha);
            if (conferida.Situacao != SituacaoDaLinha.Nova)
                return conferida;
            _clientes.Adicionar(conferencia.Criar(linha, tenantId));
            return conferida with { Situacao = SituacaoDaLinha.Gravada };
        }).ToList();

        var (gravadas, puladas, recusadas) = await _gravacao.TerminarAsync(
            "CLIENTES", [.. linhas.Select(l => l.Situacao)], cancellationToken);
        return new ResultadoImportacaoDto(
            gravadas,
            puladas,
            recusadas,
            linhas,
            LinhasRecusadas.Escrever(ColunasImportacao.Clientes, arquivo, arquivo.Linhas.Zip(linhas, (l, d) => (l, d.Erros))));
    }
}
