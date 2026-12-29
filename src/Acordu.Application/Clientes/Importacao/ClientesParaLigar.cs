using Acordu.Application.Common;

namespace Acordu.Application.Clientes.Importacao;

/// <summary>De que cliente é o contato de uma linha (F21-29 a F21-33, F21-72, F21-73).</summary>
/// <param name="Cliente">O único que a linha identifica, ativo ou não; nulo se nenhum ou mais de um.</param>
/// <param name="Erro">Por que o contato não pode entrar nele; nulo só com um cliente ativo.</param>
internal sealed record LigacaoAoCliente(ClienteCadastrado? Cliente, ErroDaLinhaDto? Erro);

/// <summary>
/// Os clientes da empresa, para ligar cada contato ao seu (design do F21, D6 e §1.4). O documento decide; o nome, pela
/// <see cref="ChaveDeNome"/>, só vale sem documento. Dado de dois clientes não identifica nenhum, por isso este índice guarda
/// todos os de cada chave, e não só o primeiro, como o <see cref="IndiceDeClientes{T}"/>.
/// </summary>
internal sealed class ClientesParaLigar
{
    private const string NaoEncontrado = "Cliente não encontrado. Importe os clientes antes.";

    private readonly ILookup<string, ClienteCadastrado> _porDocumento;

    private readonly ILookup<string, ClienteCadastrado> _porNome;

    public ClientesParaLigar(IReadOnlyCollection<ClienteCadastrado> clientes)
    {
        _porDocumento = clientes.Where(c => c.Documento is not null).ToLookup(c => c.Documento!, StringComparer.Ordinal);
        _porNome = clientes.ToLookup(c => ChaveDeNome.De(c.Nome), StringComparer.Ordinal);
    }

    /// <summary>Os clientes que as linhas identificam, cada um uma vez.</summary>
    public static IReadOnlyList<Guid> Citados(IEnumerable<LigacaoAoCliente> ligacoes) =>
        [.. ligacoes.Select(l => l.Cliente?.Id).OfType<Guid>().Distinct()];

    public LigacaoAoCliente Ligar(LinhaImportada linha)
    {
        var documento = DocumentoDaLinha.Ler(linha.Valor(ColunasImportacao.DocumentoDoCliente));
        var nome = ChaveDeNome.De(linha.Valor(ColunasImportacao.Cliente));
        if (documento.Erro is { } invalido)
            return Recusa(ColunasImportacao.DocumentoDoCliente, invalido);
        if (documento.Valor is { } valor)
        {
            return Unico(
                _porDocumento[valor],
                ColunasImportacao.DocumentoDoCliente,
                DocumentoSemCliente(nome),
                "Há mais de um cliente com este documento. Deixe o documento vazio para ligar pelo nome, ou cadastre o contato na ficha do cliente.");
        }

        return nome.Length > 0
            ? Unico(
                _porNome[nome],
                ColunasImportacao.Cliente,
                NaoEncontrado,
                "Há mais de um cliente com este nome. Preencha o documento do cliente, ou cadastre o contato na ficha dele.")
            : Recusa(
                ColunasImportacao.DocumentoDoCliente,
                "Falta dizer de que cliente é o contato. Preencha o documento ou o nome do cliente.");
    }

    /// <summary>
    /// O nome não serve no lugar do documento, mas um cliente cadastrado sem documento só é achado por ele, então a mensagem o
    /// sugere (F21-73). Se o cliente do nome tem outro documento, pode ser outra empresa (spec §2), e ela avisa antes.
    /// </summary>
    private string DocumentoSemCliente(string nome) => nome.Length == 0 ? NaoEncontrado : _porNome[nome].Take(2).ToList() switch
    {
        [{ Documento: null }] =>
            "Cliente não encontrado por este documento. Para ligar pelo nome da coluna Cliente, deixe o documento vazio.",
        [_] =>
            "Cliente não encontrado por este documento. O cliente com o nome da coluna Cliente tem outro documento: confira se é o "
            + "mesmo e corrija o documento, ou deixe-o vazio para ligar pelo nome.",
        _ => NaoEncontrado,
    };

    private static LigacaoAoCliente Unico(
        IEnumerable<ClienteCadastrado> achados, string coluna, string nenhum, string maisDeUm)
    {
        var clientes = achados.Take(2).ToList();
        return clientes switch
        {
            [] => Recusa(coluna, nenhum),
            [{ Ativo: true } cliente] => new(cliente, null),
            [var inativo] => new(inativo, new(coluna, "O cliente está inativo. Reative o cliente antes de importar os contatos dele.")),
            _ => Recusa(coluna, maisDeUm),
        };
    }

    private static LigacaoAoCliente Recusa(string coluna, string mensagem) => new(null, new(coluna, mensagem));
}
