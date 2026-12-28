using Acordu.Application.Abstractions;
using Acordu.Application.Anexos;
using Acordu.Application.Common;
using Acordu.Domain.Acesso;

namespace Acordu.Application.Clientes.Importacao;

/// <summary>
/// Prévia da importação de clientes (RF-CLI-09, RF-CLI-11; design do F21): lê o arquivo e diz a situação de cada linha, sem
/// gravar. No F21a só a leitura é conferida; as regras do cadastro e a comparação com quem já existe entram no F21b.
/// </summary>
public sealed class PreviaImportacaoClientes
{
    private readonly ITenantContext _contexto;

    public PreviaImportacaoClientes(ITenantContext contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        _contexto = contexto;
    }

    public async Task<PreviaImportacaoDto> PreverAsync(
        IReadOnlyList<ArquivoRecebido> arquivos, CancellationToken cancellationToken = default)
    {
        _contexto.Exigir(Permissoes.ClienteGerenciar);
        var arquivo = await LeituraDoArquivo.LerAsync(ColunasImportacao.Clientes, arquivos, cancellationToken);
        var linhas = arquivo.Linhas.Select(Conferir).ToList();
        var comErro = linhas.Count(l => l.Situacao == SituacaoDaLinha.ComErro);
        return new PreviaImportacaoDto(linhas.Count, linhas.Count - comErro, comErro, arquivo.ColunasIgnoradas, linhas);
    }

    private static LinhaDaPreviaDto Conferir(LinhaImportada linha)
    {
        var nome = linha.Valor(ColunasImportacao.Nome).Trim();
        var erros = new List<ErroDaLinhaDto>();
        if (linha.TemCamposAMais)
            erros.Add(new(null, "A linha tem mais campos do que o cabeçalho."));
        if (nome.Length == 0)
            erros.Add(new(ColunasImportacao.Nome, "O texto é obrigatório."));
        return new(
            linha.Numero, nome.Length == 0 ? null : nome, erros.Count == 0 ? SituacaoDaLinha.Nova : SituacaoDaLinha.ComErro, erros);
    }
}
