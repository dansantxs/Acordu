using Acordu.Application.Common.Csv;
using Acordu.Domain.Enums;

namespace Acordu.Application.Solicitacoes;

/// <summary>
/// Colunas da fila no arquivo <c>GET /solicitacoes.csv</c> (design do F19, §1.2; contrato §7): os ids e os cabeçalhos do
/// catálogo, na ordem da tela, escritos do <see cref="SolicitacaoResumoDto"/> da lista. A coluna fixa é <c>titulo</c>.
/// </summary>
public static class CsvSolicitacoes
{
    public static readonly CatalogoCsv<SolicitacaoResumoDto> Catalogo = new("solicitacoes", "titulo",
    [
        new("numero", ["#"], (csv, s, _) => csv.Numero(s.Numero)),
        new("titulo", ["Solicitação", "Cliente", "Origem"], (csv, s, _) =>
            csv.Texto(s.Titulo).Texto(s.Cliente.Nome).Valor(Rotulos.Origem(s.Origem))),
        new("status", ["Status"], (csv, s, _) => csv.Valor(Rotulos.Status(s.Status))),
        new("prioridade", ["Prioridade"], (csv, s, _) => csv.Valor(Rotulos.Prioridade(s.Prioridade))),
        new("responsavel", ["Responsável"], (csv, s, _) =>
        {
            if (s.Responsavel is { } responsavel)
                csv.Texto(responsavel.Nome);
            else
                csv.Valor(Rotulos.SemResponsavel);
        }),
        new("prazo", ["Prazo", "Situação do prazo"], (csv, s, contexto) =>
        {
            var situacao = Rotulos.SituacaoSla(s.SituacaoSla);
            if (s.PrazoResolucao is not { } prazo || situacao is null)
            {
                csv.Vazios(2);
                return;
            }

            csv.Valor(FormatoCsv.Instante(prazo, contexto.Fuso))
                .Valor(s.Status == StatusSolicitacao.AguardandoCliente ? Rotulos.Pausado : situacao);
        }),
        new("abertaEm", ["Aberta"], (csv, s, contexto) => csv.Valor(FormatoCsv.Instante(s.AbertaEm, contexto.Fuso))),
    ]);
}
