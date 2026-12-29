using Acordu.Application.Common;
using Acordu.Domain.Entities;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.Clientes.Importacao;

/// <summary>
/// As regras do cadastro numa linha do arquivo, com todos os erros de uma vez (design do F21, D7; F21-16, F21-17, F21-34).
/// O domínio para no primeiro erro, então cada coluna vai sozinha à fábrica dele, com valores válidos nas outras. Nenhuma
/// regra nem mensagem do cadastro é escrita aqui.
/// </summary>
internal static class ValidacaoDaLinha
{
    private const string TextoValido = "x";

    private const string EmailValido = "x@x.com";

    private const string CepValido = "01001000";

    private const string UfValida = "SP";

    private static readonly Guid IdQualquer = Guid.NewGuid();

    private static readonly string[] ColunasDoEndereco =
    [
        ColunasImportacao.Cep, ColunasImportacao.Logradouro, ColunasImportacao.Numero, ColunasImportacao.Complemento,
        ColunasImportacao.Bairro, ColunasImportacao.Cidade, ColunasImportacao.Uf,
    ];

    /// <summary>Uma regra por coluna, na ordem do modelo. Documento e Responsável têm a própria conferência.</summary>
    private static readonly (string Coluna, Action<string> Regra)[] Regras =
    [
        (ColunasImportacao.Nome, v => Cliente.Criar(IdQualquer, IdQualquer, v, null, null)),
        (ColunasImportacao.RazaoSocial, v => Novo().DefinirCadastro(v, null, null, null, null)),
        (ColunasImportacao.InscricaoEstadual, v => Novo().DefinirCadastro(null, v, null, null, null)),
        (ColunasImportacao.Email, v => Novo().DefinirCadastro(null, null, v, null, null)),
        (ColunasImportacao.Telefone, v => Novo().DefinirCadastro(null, null, null, v, null)),
        (ColunasImportacao.Cep, v => _ = new Endereco(v, TextoValido, null, null, null, TextoValido, UfValida)),
        (ColunasImportacao.Logradouro, v => _ = new Endereco(CepValido, v, null, null, null, TextoValido, UfValida)),
        (ColunasImportacao.Numero, v => _ = new Endereco(CepValido, TextoValido, v, null, null, TextoValido, UfValida)),
        (ColunasImportacao.Complemento, v => _ = new Endereco(CepValido, TextoValido, null, v, null, TextoValido, UfValida)),
        (ColunasImportacao.Bairro, v => _ = new Endereco(CepValido, TextoValido, null, null, v, TextoValido, UfValida)),
        (ColunasImportacao.Cidade, v => _ = new Endereco(CepValido, TextoValido, null, null, null, v, UfValida)),
        (ColunasImportacao.Uf, v => _ = new Endereco(CepValido, TextoValido, null, null, null, TextoValido, v)),
        (ColunasImportacao.Observacoes, v => Cliente.Criar(IdQualquer, IdQualquer, TextoValido, null, v)),
        (ColunasImportacao.Etiquetas, v => Novo().DefinirEtiquetas(Etiquetas(v))),
    ];

    /// <summary>As do arquivo de contatos, na ordem do modelo. As duas colunas do cliente têm a própria conferência.</summary>
    private static readonly (string Coluna, Action<string> Regra)[] RegrasDoContato =
    [
        (ColunasImportacao.NomeDoContato, v => Novo().AdicionarContato(v, EmailValido, null, null)),
        (ColunasImportacao.Email, v => Novo().AdicionarContato(TextoValido, v, null, null)),
        (ColunasImportacao.Telefone, v => Novo().AdicionarContato(TextoValido, EmailValido, v, null)),
        (ColunasImportacao.Cargo, v => Novo().AdicionarContato(TextoValido, EmailValido, null, v)),
    ];

    /// <summary>As etiquetas da coluna, separadas por vírgula; aparar e juntar as repetidas é do domínio (F21-26).</summary>
    public static string[] Etiquetas(string valor) => valor.Split(',');

    /// <summary>Sem nenhuma das sete colunas do endereço, o cliente fica sem endereço, como no formulário.</summary>
    public static bool TemEndereco(LinhaImportada linha) =>
        ColunasDoEndereco.Any(c => !string.IsNullOrWhiteSpace(linha.Valor(c)));

    /// <summary>Os erros na ordem das colunas do modelo.</summary>
    public static IReadOnlyList<ErroDaLinhaDto> Conferir(LinhaImportada linha, DocumentoDaLinha documento, IndiceDaEquipe equipe)
    {
        var temEndereco = TemEndereco(linha);
        var erros = Erros(linha, Regras.Where(r => temEndereco || !ColunasDoEndereco.Contains(r.Coluna)))
            .ToDictionary(e => e.Coluna!, e => e.Mensagem, StringComparer.Ordinal);
        if (documento.Erro is { } doDocumento)
            erros[ColunasImportacao.Documento] = doDocumento;
        if (equipe.Procurar(linha.Valor(ColunasImportacao.Responsavel)).Erro is { } doResponsavel)
            erros[ColunasImportacao.Responsavel] = doResponsavel;
        return [.. ColunasImportacao.Clientes.Colunas.Where(erros.ContainsKey).Select(c => new ErroDaLinhaDto(c, erros[c]))];
    }

    /// <summary>Os erros das colunas do contato, na ordem do modelo; a ligação ao cliente é da <see cref="ClientesParaLigar"/>.</summary>
    public static IEnumerable<ErroDaLinhaDto> ConferirContato(LinhaImportada linha) => Erros(linha, RegrasDoContato);

    private static IEnumerable<ErroDaLinhaDto> Erros(LinhaImportada linha, IEnumerable<(string Coluna, Action<string> Regra)> regras)
    {
        foreach (var (coluna, regra) in regras)
        {
            string mensagem;
            try
            {
                regra(linha.Valor(coluna));
                continue;
            }
            catch (ArgumentException e)
            {
                mensagem = ErroDeCampo.Mensagem(e);
            }

            yield return new(coluna, mensagem);
        }
    }

    private static Cliente Novo() => Cliente.Criar(IdQualquer, IdQualquer, TextoValido, null, null);
}
