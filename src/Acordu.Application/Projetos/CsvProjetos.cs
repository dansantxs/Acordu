using Acordu.Application.Common.Csv;
using Acordu.Domain.Enums;

namespace Acordu.Application.Projetos;

/// <summary>
/// Colunas da lista de projetos no arquivo <c>GET /projetos.csv</c> (design do F19, §1.2; contrato §8.2), escritas do
/// <see cref="ProjetoResumoDto"/> da lista. A coluna fixa é <c>nome</c>, com o cliente que a tela mostra embaixo; o
/// "atrasado" que a tela marca em vermelho (em andamento com o prazo antes de hoje, no fuso da empresa) sai como Sim ou Não
/// num campo da coluna <c>prazo</c> (F19-32). A estimativa em minutos inteiros e em <c>hh:mm</c> (ADR 0004).
/// </summary>
public static class CsvProjetos
{
    public static readonly CatalogoCsv<ProjetoResumoDto> Catalogo = new("projetos", "nome",
    [
        new("nome", ["Projeto", "Cliente"], (csv, p, _) => csv.Texto(p.Nome).Texto(p.Cliente.Nome)),
        new("status", ["Status"], (csv, p, _) => csv.Valor(Rotulos.StatusProjeto(p.Status))),
        new("prazo", ["Início", "Prazo", "Atrasado"], (csv, p, contexto) =>
            csv.Valor(FormatoCsv.Data(p.Inicio)).Valor(FormatoCsv.Data(p.Prazo)).Valor(Rotulos.SimNao(Atrasado(p, contexto.DiaDeHoje)))),
        new("estimativa", ["Estimativa (min)", "Estimativa (hh:mm)"], (csv, p, _) => csv.Tempo(p.EstimativaMinutos)),
    ]);

    /// <summary>A regra da tela: em andamento, com prazo, e o prazo já passou (hoje no fuso da empresa).</summary>
    public static bool Atrasado(ProjetoResumoDto projeto, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(projeto);
        return projeto.Status == StatusProjeto.EmAndamento && projeto.Prazo is { } prazo && prazo < hoje;
    }
}
