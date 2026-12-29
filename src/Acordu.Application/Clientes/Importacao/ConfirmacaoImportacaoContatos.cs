using Acordu.Application.Abstractions;
using Acordu.Application.Anexos;
using Acordu.Application.Common;

namespace Acordu.Application.Clientes.Importacao;

/// <summary>
/// Confirmação da importação de contatos (RF-CLI-10, RF-CLI-11; design do F21, D3, D8, D13 e §1.4): como a de clientes, com
/// cada linha nova gravada pelo domínio no cliente a que se liga. Nenhum e-mail, convite ou acesso ao portal sai daqui
/// (F21-46).
/// </summary>
public sealed class ConfirmacaoImportacaoContatos
{
    private const string DadosMudaram = "Os dados mudaram durante a importação. Nada foi gravado; tente de novo.";

    private readonly IImportacaoClientes _importacao;
    private readonly GravacaoDaImportacao _gravacao;

    public ConfirmacaoImportacaoContatos(
        ITenantContext contexto, ITenantAtual tenant, IImportacaoClientes importacao, IAuditoria auditoria, IUnitOfWork unidade)
    {
        _gravacao = new GravacaoDaImportacao(contexto, tenant, importacao, auditoria, unidade);
        _importacao = importacao;
    }

    public async Task<ResultadoImportacaoContatosDto> ConfirmarAsync(
        IReadOnlyList<ArquivoRecebido> arquivos, CancellationToken cancellationToken = default)
    {
        var (arquivo, _) = await _gravacao.ComecarAsync(ColunasImportacao.Contatos, arquivos, cancellationToken);
        var paraLigar = new ClientesParaLigar(await _importacao.ClientesAsync(cancellationToken));
        var ligacoes = arquivo.Linhas.Select(paraLigar.Ligar).ToList();
        var citados = ClientesParaLigar.Citados(ligacoes);
        var clientes = (await _importacao.ClientesComContatosAsync(citados, cancellationToken)).ToDictionary(c => c.Id);
        if (clientes.Count != citados.Count)
            throw new ListaDesatualizadaException(DadosMudaram);

        // Os contatos ativos saem dos mesmos clientes em que se grava, e não de outra consulta: um contato cadastrado à mão
        // entre as duas passaria pela conferência e seria recusado pelo domínio.
        var conferencia = new ConferenciaDeContatos(
            clientes.Values.SelectMany(c => c.Contatos.Where(x => x.Ativo), (c, x) => new ContatoCadastrado(c.Id, x.Email)));
        var linhas = arquivo.Linhas.Zip(ligacoes, (linha, ligacao) =>
        {
            var conferida = conferencia.Conferir(linha, ligacao);
            if (conferida.Situacao != SituacaoDaLinha.Nova)
                return conferida;
            var cliente = clientes[ligacao.Cliente!.Id];

            // Ativo na lista e inativado antes de ser carregado: ao enviar de novo, a linha sai com o erro dela (#394).
            if (!cliente.Ativo)
                throw new ListaDesatualizadaException(DadosMudaram);
            cliente.AdicionarContato(
                linha.Valor(ColunasImportacao.NomeDoContato), linha.Valor(ColunasImportacao.Email),
                linha.Valor(ColunasImportacao.Telefone), linha.Valor(ColunasImportacao.Cargo));
            return conferida with { Situacao = SituacaoDaLinha.Gravada };
        }).ToList();

        var (gravadas, puladas, recusadas) = await TerminarAsync([.. linhas.Select(l => l.Situacao)], cancellationToken);
        return new ResultadoImportacaoContatosDto(
            gravadas,
            puladas,
            recusadas,
            linhas,
            LinhasRecusadas.Escrever(ColunasImportacao.Contatos, arquivo, arquivo.Linhas.Zip(linhas, (l, d) => (l, d.Erros))));
    }

    private async Task<(int Gravadas, int Puladas, int Recusadas)> TerminarAsync(
        IReadOnlyCollection<SituacaoDaLinha> linhas, CancellationToken cancellationToken)
    {
        try
        {
            return await _gravacao.TerminarAsync("CONTATOS", linhas, cancellationToken);
        }
        catch (Exception excecao) when (_importacao.ContatoSimultaneo(excecao))
        {
            throw new ListaDesatualizadaException(DadosMudaram, excecao);
        }
    }
}
