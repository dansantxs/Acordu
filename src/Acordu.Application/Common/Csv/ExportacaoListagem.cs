using System.Globalization;
using Acordu.Application.Abstractions;

namespace Acordu.Application.Common.Csv;

/// <summary>Arquivo pronto para a resposta: o conteúdo em UTF-8 com BOM e o nome.</summary>
public sealed record ArquivoCsv(byte[] Conteudo, string Nome)
{
    public const string TipoDeConteudo = "text/csv; charset=utf-8";
}

/// <summary>
/// Exportação CSV de uma listagem (convenções §3, "Exportação CSV"; design do F19, D4 e §1.2, "Rotas .csv"). A ordem das
/// recusas é a da rota: a permissão fica na rota (<c>403</c>); aqui, as colunas pedidas (<c>400</c> em <c>errors.coluna</c>)
/// antes de qualquer leitura; depois a leitura da lista, pela mesma consulta da rota JSON, que recusa filtros e
/// <c>ordem</c> (<c>400</c>) e o que não existe (<c>404</c>) do mesmo jeito; a lista é lida numa consulta só, com
/// <c>LIMIT máximo + 1</c>: passou do máximo → <c>422 exportacao-grande-demais</c>, sem arquivo. O arquivo sai do mesmo
/// DTO da tela, com os filtros e a ordem pedidos e o estado do banco naquela leitura (F19-39).
/// </summary>
public sealed class ExportacaoListagem
{
    private readonly ICalendarios _calendarios;
    private readonly TimeProvider _relogio;
    private readonly OpcoesExportacao _opcoes;

    public ExportacaoListagem(ICalendarios calendarios, TimeProvider relogio, OpcoesExportacao opcoes)
    {
        ArgumentNullException.ThrowIfNull(calendarios);
        ArgumentNullException.ThrowIfNull(relogio);
        ArgumentNullException.ThrowIfNull(opcoes);
        _calendarios = calendarios;
        _relogio = relogio;
        _opcoes = opcoes;
    }

    /// <param name="colunas">O <c>?coluna=</c> repetido, na ordem da tela; vazio, as colunas padrão.</param>
    /// <param name="ler">A leitura da lista da rota JSON, com a paginação que esta classe passa.</param>
    public async Task<ArquivoCsv> ExportarAsync<T>(
        CatalogoCsv<T> catalogo,
        IReadOnlyList<string>? colunas,
        Func<Paginacao, CancellationToken, Task<ResultadoPaginado<T>>> ler,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(catalogo);
        ArgumentNullException.ThrowIfNull(ler);
        var escolhidas = catalogo.Escolher(colunas);
        var lidas = await ler(Paginacao.Exportacao(_opcoes.MaximoLinhas + 1), cancellationToken);
        if (lidas.Itens.Count > _opcoes.MaximoLinhas)
            throw new ExportacaoGrandeDemaisException(_opcoes.MaximoLinhas);

        var calendario = await _calendarios.DoTenantAsync(cancellationToken);
        var hoje = TimeZoneInfo.ConvertTime(_relogio.GetUtcNow(), calendario.Fuso);
        var nome = string.Create(CultureInfo.InvariantCulture, $"{catalogo.Listagem}-{hoje:yyyy-MM-dd}.csv");
        var csv = catalogo.Escrever(escolhidas, lidas.Itens, new ContextoCsv(calendario.Fuso, DateOnly.FromDateTime(hoje.DateTime)));
        return new ArquivoCsv(csv.ParaBytes(), nome);
    }
}
