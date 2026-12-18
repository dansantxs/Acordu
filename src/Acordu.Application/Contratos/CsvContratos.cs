using Acordu.Application.Common.Csv;
using Acordu.Domain.Enums;

namespace Acordu.Application.Contratos;

/// <summary>
/// Colunas da lista de contratos no arquivo <c>GET /contratos.csv</c> (design do F19, §1.2; contrato §5), escritas do
/// <see cref="ContratoResumoDto"/> da lista. A coluna fixa é <c>cliente</c>. A franquia sai em minutos inteiros e em
/// <c>hh:mm</c> (ADR 0004), com "Horas por mês" no lugar do "/mês" da tela.
/// </summary>
public static class CsvContratos
{
    public static readonly CatalogoCsv<ContratoResumoDto> Catalogo = new("contratos", "cliente",
    [
        new("cliente", ["Cliente"], (csv, c, _) => csv.Texto(c.ClienteNome)),
        new("tipo", ["Tipo"], (csv, c, _) => csv.Valor(Rotulos.TipoContrato(c.Tipo))),
        new("vigencia", ["Início da vigência", "Fim da vigência"], (csv, c, _) =>
            csv.Valor(FormatoCsv.Data(c.Inicio)).Valor(FormatoCsv.Data(c.Fim))),
        new("horas", ["Horas (min)", "Horas (hh:mm)", "Horas por mês"], (csv, c, _) =>
            csv.Tempo(c.FranquiaMinutos)
                .Valor(c.FranquiaMinutos is null ? null : Rotulos.SimNao(c.Tipo == TipoContrato.MensalFixo))),
        new("situacao", ["Situação"], (csv, c, _) => csv.Valor(Rotulos.StatusContrato(c.Status))),
    ]);
}
