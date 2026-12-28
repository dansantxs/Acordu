using Acordu.Application.Common;

namespace Acordu.Application.Clientes.Importacao;

/// <summary>
/// A situação de cada linha do arquivo de clientes (spec do F21 §2; design, §1.4), sem ir ao banco: os clientes e a equipe
/// chegam lidos. As linhas são conferidas na ordem do arquivo, porque a repetição compara com as aceitas até ali. Vale para um
/// arquivo só.
/// </summary>
internal sealed class ConferenciaDeClientes
{
    private readonly IndiceDeClientes<ClienteCadastrado> _cadastrados = new();

    private readonly IndiceDeClientes<int> _aceitas = new();

    private readonly IndiceDaEquipe _equipe;

    public ConferenciaDeClientes(IEnumerable<ClienteCadastrado> cadastrados, IEnumerable<PessoaDaEquipe> equipe)
    {
        foreach (var cliente in cadastrados)
            _cadastrados.Incluir(cliente.Nome, cliente.Documento, cliente);
        _equipe = new IndiceDaEquipe(equipe);
    }

    public LinhaDaPreviaDto Conferir(LinhaImportada linha)
    {
        var nome = linha.Valor(ColunasImportacao.Nome).Trim();
        var documento = DocumentoDaLinha.Ler(linha.Valor(ColunasImportacao.Documento));
        var exemplo = ChaveDeNome.De(linha.Valor(ColunasImportacao.Exemplo));

        // "Já existe" vence os erros das colunas, porque nada da linha seria gravado. Não vence os dois casos em que a spec diz
        // que a linha fica com erro: os campos a mais, que podem ter trocado os valores de coluna (F21-10), e o cliente de
        // exemplo (F21-77).
        if (!linha.TemCamposAMais && exemplo != "SIM" && _cadastrados.Procurar(nome, documento) is { } achado)
        {
            var (id, cadastrado, _, ativo) = achado.Valor;
            var motivo = achado.Coluna == ColunasImportacao.Documento
                ? "Já existe um cliente com este documento."
                : "Já existe um cliente com este nome.";
            return Linha(SituacaoDaLinha.JaExiste, motivo, [], new ClienteExistenteDto(id, cadastrado, ativo));
        }

        var erros = new List<ErroDaLinhaDto>();
        if (linha.TemCamposAMais)
            erros.Add(new(null, "A linha tem mais campos do que o cabeçalho."));
        erros.AddRange(ValidacaoDaLinha.Conferir(linha, documento, _equipe));
        if (ErroDoExemplo(exemplo) is { } doExemplo)
            erros.Add(new(ColunasImportacao.Exemplo, doExemplo));
        if (_aceitas.Procurar(nome, documento) is { } repetida)
            erros.Add(new(repetida.Coluna, $"É o mesmo cliente da linha {repetida.Valor}. Deixe só uma das duas."));
        if (erros.Count > 0)
            return Linha(SituacaoDaLinha.ComErro, null, erros, null);

        _aceitas.Incluir(nome, documento.Valor, linha.Numero);
        return Linha(SituacaoDaLinha.Nova, null, [], null);

        LinhaDaPreviaDto Linha(
            SituacaoDaLinha situacao, string? motivo, IReadOnlyList<ErroDaLinhaDto> erros, ClienteExistenteDto? existente) =>
            new(linha.Numero, nome.Length == 0 ? null : nome, situacao, motivo, erros, existente);
    }

    /// <summary>Outro valor também é erro, para um engano não virar cliente real.</summary>
    private static string? ErroDoExemplo(string chave) => chave switch
    {
        "" or "NAO" => null,
        "SIM" => "Cliente de exemplo não é importado. Tire a linha do arquivo.",
        _ => "Use Sim ou Não.",
    };
}
