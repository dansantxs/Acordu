using Acordu.Application.Abstractions;
using Acordu.Application.Anexos;
using Acordu.Application.Common;
using Acordu.Domain.Acesso;

namespace Acordu.Application.Clientes.Importacao;

/// <summary>
/// Prévia da importação de clientes (RF-CLI-09, RF-CLI-11; design do F21): lê o arquivo e diz a situação de cada linha, sem
/// gravar. O banco só é lido depois de o arquivo ser aceito, em duas consultas, qualquer que seja o número de linhas.
/// </summary>
public sealed class PreviaImportacaoClientes
{
    private readonly ITenantContext _contexto;
    private readonly IImportacaoClientes _importacao;

    public PreviaImportacaoClientes(ITenantContext contexto, IImportacaoClientes importacao)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(importacao);
        _contexto = contexto;
        _importacao = importacao;
    }

    public async Task<PreviaImportacaoDto> PreverAsync(
        IReadOnlyList<ArquivoRecebido> arquivos, CancellationToken cancellationToken = default)
    {
        _contexto.Exigir(Permissoes.ClienteGerenciar);
        var arquivo = await LeituraDoArquivo.LerAsync(ColunasImportacao.Clientes, arquivos, cancellationToken);
        var conferencia = new ConferenciaDeClientes(
            await _importacao.ClientesAsync(cancellationToken), await _importacao.EquipeAsync(cancellationToken));
        var linhas = arquivo.Linhas.Select(conferencia.Conferir).ToList();
        return new PreviaImportacaoDto(
            linhas.Count,
            linhas.Count(l => l.Situacao == SituacaoDaLinha.Nova),
            linhas.Count(l => l.Situacao == SituacaoDaLinha.JaExiste),
            linhas.Count(l => l.Situacao == SituacaoDaLinha.ComErro),
            arquivo.ColunasIgnoradas,
            linhas,
            LinhasRecusadas.Escrever(ColunasImportacao.Clientes, arquivo, arquivo.Linhas.Zip(linhas, (l, d) => (l, d.Erros))));
    }
}
