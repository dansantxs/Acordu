namespace Acordu.Application.Clientes.Importacao;

/// <summary>
/// A situação de cada linha do arquivo de contatos (spec do F21 §2; design, §1.4), sem ir ao banco: a ligação ao cliente e os
/// contatos ativos chegam prontos. As linhas são conferidas na ordem do arquivo, porque a repetição compara com as aceitas até
/// ali. Vale para um arquivo só.
/// </summary>
internal sealed class ConferenciaDeContatos(IEnumerable<ContatoCadastrado> ativos)
{
    private readonly HashSet<ContatoCadastrado> _ativos = [.. ativos];

    /// <summary>O número da linha aceita com cada contato.</summary>
    private readonly Dictionary<ContatoCadastrado, int> _aceitos = [];

    public LinhaDaPreviaDeContatosDto Conferir(LinhaImportada linha, LigacaoAoCliente ligacao)
    {
        var contato = ligacao.Cliente is { } cliente && Email(linha) is { } email ? new ContatoCadastrado(cliente.Id, email) : null;

        // Como na de clientes: "já existe" vence os outros erros da linha, inclusive o do cliente inativo, porque nada dela
        // seria gravado. Só não vence os campos a mais, que podem ter trocado os valores de coluna (F21-10).
        if (!linha.TemCamposAMais && contato is not null && _ativos.Contains(contato))
            return Linha(SituacaoDaLinha.JaExiste, "O cliente já tem um contato ativo com este e-mail.", []);

        var erros = new List<ErroDaLinhaDto>();
        if (linha.ErroDosCamposAMais is { } daLinha)
            erros.Add(new(null, daLinha));
        if (ligacao.Erro is { } doCliente)
            erros.Add(doCliente);
        erros.AddRange(ValidacaoDaLinha.ConferirContato(linha));
        if (contato is not null && _aceitos.TryGetValue(contato, out var repetida))
            erros.Add(new(ColunasImportacao.Email, $"É o mesmo contato da linha {repetida}. Deixe só uma das duas."));
        if (erros.Count > 0)
            return Linha(SituacaoDaLinha.ComErro, null, erros);

        _aceitos.Add(contato!, linha.Numero);
        return Linha(SituacaoDaLinha.Nova, null, []);

        LinhaDaPreviaDeContatosDto Linha(SituacaoDaLinha situacao, string? motivo, IReadOnlyList<ErroDaLinhaDto> erros)
        {
            var nome = linha.Valor(ColunasImportacao.NomeDoContato).Trim();
            return new(
                linha.Numero, nome.Length == 0 ? null : nome, linha.TemCamposAMais ? null : ligacao.Cliente?.Nome, situacao, motivo, erros);
        }
    }

    /// <summary>Como o domínio o guarda; nulo se vazio ou inválido, que não identifica ninguém.</summary>
    private static string? Email(LinhaImportada linha)
    {
        try
        {
            return Domain.Common.Email.Normalizar(linha.Valor(ColunasImportacao.Email), ColunasImportacao.Email);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
