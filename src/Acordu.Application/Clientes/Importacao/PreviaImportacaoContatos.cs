using Acordu.Application.Abstractions;
using Acordu.Application.Anexos;
using Acordu.Application.Common;
using Acordu.Domain.Acesso;

namespace Acordu.Application.Clientes.Importacao;

/// <summary>
/// Prévia da importação de contatos (RF-CLI-10, RF-CLI-11; design do F21): lê o arquivo, liga cada linha ao cliente e diz a
/// situação dela, sem gravar. O banco só é lido depois de o arquivo ser aceito, em duas consultas, qualquer que seja o número
/// de linhas: os clientes e, só dos que o arquivo cita, os contatos ativos.
/// </summary>
public sealed class PreviaImportacaoContatos
{
    private readonly ITenantContext _contexto;
    private readonly IImportacaoClientes _importacao;

    public PreviaImportacaoContatos(ITenantContext contexto, IImportacaoClientes importacao)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(importacao);
        _contexto = contexto;
        _importacao = importacao;
    }

    public async Task<PreviaImportacaoContatosDto> PreverAsync(
        IReadOnlyList<ArquivoRecebido> arquivos, CancellationToken cancellationToken = default)
    {
        _contexto.Exigir(Permissoes.ClienteGerenciar);
        var arquivo = await LeituraDoArquivo.LerAsync(ColunasImportacao.Contatos, arquivos, cancellationToken);
        var clientes = new ClientesParaLigar(await _importacao.ClientesAsync(cancellationToken));
        var ligacoes = arquivo.Linhas.Select(clientes.Ligar).ToList();
        var citados = ligacoes.Select(l => l.Cliente?.Id).OfType<Guid>().Distinct().ToList();
        var conferencia = new ConferenciaDeContatos(await _importacao.ContatosAtivosAsync(citados, cancellationToken));
        var linhas = arquivo.Linhas.Zip(ligacoes, conferencia.Conferir).ToList();
        return new PreviaImportacaoContatosDto(
            linhas.Count,
            linhas.Count(l => l.Situacao == SituacaoDaLinha.Nova),
            linhas.Count(l => l.Situacao == SituacaoDaLinha.JaExiste),
            linhas.Count(l => l.Situacao == SituacaoDaLinha.ComErro),
            arquivo.ColunasIgnoradas,
            linhas,
            LinhasRecusadas.Escrever(ColunasImportacao.Contatos, arquivo, arquivo.Linhas.Zip(linhas, (l, d) => (l, d.Erros))));
    }
}
