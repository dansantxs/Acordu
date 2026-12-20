using Acordu.Application.Common;
using Acordu.Application.Common.Csv;
using Acordu.Domain.Enums;

namespace Acordu.Application.Recorrencias;

/// <summary>Uma recorrência da lista com o responsável já em texto, como a tela o mostra.</summary>
public sealed record LinhaRecorrenciaCsv(RecorrenciaResumoDto Recorrencia, string Responsavel);

/// <summary>
/// Colunas da lista de recorrências no arquivo <c>GET /recorrencias.csv</c> (design do F19, §1.2; contrato §10), escritas
/// do <see cref="RecorrenciaResumoDto"/> da lista. A coluna fixa é <c>titulo</c>; o alvo que a tela mostra embaixo da tarefa
/// (o cliente, ou a etiqueta com a quantidade de clientes e o aviso de alvo vazio) sai em campos próprios dela (F19-32).
/// O responsável sai pelo nome, como a tela: "O de cada cliente" na por etiqueta, "Pessoa que saiu" para quem não está
/// mais na equipe e "Sem responsável".
/// </summary>
public static class CsvRecorrencias
{
    public static readonly CatalogoCsv<LinhaRecorrenciaCsv> Catalogo = new("recorrencias", "titulo",
    [
        new("titulo", ["Tarefa", "Alvo", "Cliente", "Etiqueta", "Clientes no alvo", "Alvo vazio"], (csv, l, _) =>
        {
            var r = l.Recorrencia;
            var porEtiqueta = r.TipoAlvo == TipoAlvoRecorrencia.Etiqueta;
            csv.Texto(r.Titulo)
                .Valor(porEtiqueta ? "Etiqueta" : "Cliente")
                .Texto(porEtiqueta ? null : r.ClienteNome)
                .Texto(porEtiqueta ? r.Etiqueta : null)
                .Numero(porEtiqueta ? r.QuantidadeClientes ?? 0 : null)
                .Valor(porEtiqueta && r.Status != StatusRecorrencia.Encerrada ? Rotulos.SimNao((r.QuantidadeClientes ?? 0) == 0) : null);
        }),
        new("periodicidade", ["Repete"], (csv, l, _) => csv.Valor(Rotulos.Periodicidade(l.Recorrencia.Periodicidade))),
        new("proximaData", ["Próxima"], (csv, l, _) =>
            csv.Valor(l.Recorrencia.Status == StatusRecorrencia.Ativa ? FormatoCsv.Data(l.Recorrencia.ProximaData) : null)),
        new("responsavel", ["Responsável"], (csv, l, _) => csv.Texto(l.Responsavel)),
        new("status", ["Status"], (csv, l, _) => csv.Valor(Rotulos.StatusRecorrencia(l.Recorrencia.Status))),
    ]);

    /// <summary>
    /// A leitura da exportação: a mesma consulta da lista (filtros, ordem, isolamento) e, só se alguma linha tem responsável,
    /// a equipe da empresa numa leitura, para o nome (quem não está nela é "Pessoa que saiu", como a tela).
    /// </summary>
    public static async Task<ResultadoPaginado<LinhaRecorrenciaCsv>> LerAsync(
        IConsultasRecorrencia consultas,
        Guid? clienteId,
        StatusRecorrencia? status,
        string? ordem,
        Paginacao paginacao,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(consultas);
        var lista = await consultas.ListarAsync(clienteId, status, ordem, paginacao, cancellationToken);
        var comResponsavel = lista.Itens.Any(r => r.TipoAlvo == TipoAlvoRecorrencia.Cliente && r.ResponsavelId is not null);
        var equipe = comResponsavel ? await consultas.EquipeAsync(cancellationToken) : [];
        var nomes = equipe.DistinctBy(p => p.Id).ToDictionary(p => p.Id, p => p.Nome);
        return new ResultadoPaginado<LinhaRecorrenciaCsv>(
            [.. lista.Itens.Select(r => new LinhaRecorrenciaCsv(r, Responsavel(r, nomes)))], lista.Pagina, lista.TamanhoPagina, lista.Total);
    }

    /// <summary>O texto da coluna Responsável da tela.</summary>
    public static string Responsavel(RecorrenciaResumoDto recorrencia, IReadOnlyDictionary<Guid, string> equipe)
    {
        ArgumentNullException.ThrowIfNull(recorrencia);
        ArgumentNullException.ThrowIfNull(equipe);
        if (recorrencia.TipoAlvo == TipoAlvoRecorrencia.Etiqueta)
            return Rotulos.ResponsavelDeCadaCliente;
        return recorrencia.ResponsavelId is { } id ? equipe.GetValueOrDefault(id, Rotulos.PessoaQueSaiu) : Rotulos.SemResponsavel;
    }
}
