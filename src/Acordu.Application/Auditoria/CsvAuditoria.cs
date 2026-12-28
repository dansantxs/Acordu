using Acordu.Application.Common;
using Acordu.Application.Common.Csv;

namespace Acordu.Application.Auditoria;

/// <summary>Um registro da trilha com o número da solicitação do alvo, quando o alvo é uma solicitação.</summary>
public sealed record LinhaAuditoriaCsv(RegistroAuditoriaDto Registro, int? NumeroSolicitacao);

/// <summary>
/// Colunas da trilha no arquivo <c>GET /auditoria.csv</c> (design do F19, §1.2 e D5; contrato §11a), escritas do
/// <see cref="RegistroAuditoriaDto"/> da lista. A coluna fixa é <c>oQue</c>, a <c>frase</c> da <see cref="FraseAuditoria"/>.
/// O arquivo <b>não</b> leva o IP nem os campos alterados (<c>dados</c>) dos Detalhes (F19-63; ADR 0008): não há coluna
/// para eles. O Item é o tipo do alvo e, na solicitação, o número (<c>Solicitação #42</c>); nos demais, o tipo e o Id
/// (notas do arquiteto, premissa 7).
/// </summary>
public static class CsvAuditoria
{
    public const string TipoSolicitacao = "solicitacao";

    private static readonly Dictionary<string, string> Tipos = new(StringComparer.Ordinal)
    {
        [TipoSolicitacao] = "Solicitação",
        ["contrato"] = "Contrato",
        ["contato"] = "Contato",
        ["usuario"] = "Pessoa",
        ["convite_equipe"] = "Convite da equipe",
        ["apontamento"] = "Apontamento",
        ["empresa"] = "Empresa",
        ["triagem-email"] = "Triagem de e-mail",
        ["convite"] = "Convite",
        ["documento"] = "Documento",
        ["lista-espera"] = "Lista de espera",
        ["sessao"] = "Sessão",
        ["importacao"] = "Importação",
    };

    public static readonly CatalogoCsv<LinhaAuditoriaCsv> Catalogo = new("auditoria", "oQue",
    [
        new("ocorridoEm", ["Quando"], (csv, l, contexto) => csv.Valor(FormatoCsv.Instante(l.Registro.OcorridoEm, contexto.Fuso))),
        new("quem", ["Quem"], (csv, l, _) => csv.Texto(l.Registro.Usuario?.Nome ?? Rotulos.Sistema)),
        new("oQue", ["O que"], (csv, l, _) => csv.Texto(l.Registro.Frase)),
        new("item", ["Item"], (csv, l, _) => csv.Texto(Item(l))),
    ]);

    /// <summary>
    /// A leitura da exportação: a mesma consulta da lista (filtros, ordem, isolamento) e, só se algum registro tem uma
    /// solicitação como alvo, os números delas numa leitura.
    /// </summary>
    public static async Task<ResultadoPaginado<LinhaAuditoriaCsv>> LerAsync(
        IConsultasAuditoria consultas, FiltroAuditoria filtro, Paginacao paginacao, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(consultas);
        var lista = await consultas.ListarAsync(filtro, paginacao, cancellationToken);
        var solicitacoes = lista.Itens
            .Where(r => r.AlvoTipo == TipoSolicitacao && r.AlvoId is not null)
            .Select(r => r.AlvoId!.Value)
            .Distinct()
            .ToList();
        var numeros = solicitacoes.Count == 0
            ? new Dictionary<Guid, int>()
            : await consultas.NumerosDasSolicitacoesAsync(solicitacoes, cancellationToken);
        return new ResultadoPaginado<LinhaAuditoriaCsv>(
            [.. lista.Itens.Select(r => new LinhaAuditoriaCsv(
                r, r.AlvoTipo == TipoSolicitacao && r.AlvoId is { } id && numeros.TryGetValue(id, out var numero) ? numero : null))],
            lista.Pagina,
            lista.TamanhoPagina,
            lista.Total);
    }

    /// <summary>O tipo do alvo por extenso e, na solicitação, o número; nos demais, o Id. Sem alvo, vazio.</summary>
    public static string? Item(LinhaAuditoriaCsv linha)
    {
        ArgumentNullException.ThrowIfNull(linha);
        var (tipo, id) = (linha.Registro.AlvoTipo, linha.Registro.AlvoId);
        if (string.IsNullOrEmpty(tipo))
            return id?.ToString();
        var nome = Tipos.GetValueOrDefault(tipo, tipo);
        if (linha.NumeroSolicitacao is { } numero)
            return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{nome} #{numero}");
        return id is { } valor ? $"{nome} {valor}" : nome;
    }
}
