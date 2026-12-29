using Acordu.Application.Common;
using Acordu.Domain.Entities;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.Clientes.Importacao;

/// <summary>
/// As regras do cadastro numa linha do arquivo, com todos os erros de uma vez (design do F21, D7; F21-16, F21-17). O domínio
/// para no primeiro erro, então cada coluna vai sozinha à fábrica dele, com valores válidos nas outras. Nenhuma regra nem
/// mensagem do cadastro é escrita aqui.
/// </summary>
internal static class ValidacaoDaLinha
{
    private const string TextoValido = "x";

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

    /// <summary>As etiquetas da coluna, separadas por vírgula; aparar e juntar as repetidas é do domínio (F21-26).</summary>
    public static string[] Etiquetas(string valor) => valor.Split(',');

    /// <summary>Sem nenhuma das sete colunas do endereço, o cliente fica sem endereço, como no formulário.</summary>
    public static bool TemEndereco(LinhaImportada linha) =>
        ColunasDoEndereco.Any(c => !string.IsNullOrWhiteSpace(linha.Valor(c)));

    /// <summary>Os erros na ordem das colunas do modelo.</summary>
    public static IReadOnlyList<ErroDaLinhaDto> Conferir(LinhaImportada linha, DocumentoDaLinha documento, IndiceDaEquipe equipe)
    {
        var temEndereco = TemEndereco(linha);
        var erros = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (coluna, regra) in Regras)
        {
            if (!temEndereco && ColunasDoEndereco.Contains(coluna))
                continue;
            try
            {
                regra(linha.Valor(coluna));
            }
            catch (ArgumentException e)
            {
                erros[coluna] = ErroDeCampo.Mensagem(e);
            }
        }

        if (documento.Erro is { } doDocumento)
            erros[ColunasImportacao.Documento] = doDocumento;
        if (equipe.Procurar(linha.Valor(ColunasImportacao.Responsavel)).Erro is { } doResponsavel)
            erros[ColunasImportacao.Responsavel] = doResponsavel;
        return [.. ColunasImportacao.Clientes.Colunas.Where(erros.ContainsKey).Select(c => new ErroDaLinhaDto(c, erros[c]))];
    }

    private static Cliente Novo() => Cliente.Criar(IdQualquer, IdQualquer, TextoValido, null, null);
}
