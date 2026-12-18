using Acordu.Application.Common.Csv;

namespace Acordu.Application.Clientes;

/// <summary>
/// Colunas da lista de clientes no arquivo <c>GET /clientes.csv</c> (design do F19, §1.2; contrato §4.1), escritas do
/// <see cref="ClienteResumoDto"/> da lista. A coluna fixa é <c>nome</c>; as marcas "inativo" e "exemplo" da tela saem
/// como Sim ou Não em campos próprios dela (F19-32).
/// </summary>
public static class CsvClientes
{
    public static readonly CatalogoCsv<ClienteResumoDto> Catalogo = new("clientes", "nome",
    [
        new("nome", ["Nome", "Razão social", "Inativo", "Exemplo"], (csv, c, _) =>
            csv.Texto(c.Nome).Texto(c.RazaoSocial).Valor(Rotulos.SimNao(!c.Ativo)).Valor(Rotulos.SimNao(c.Exemplo))),
        new("documento", ["Documento"], (csv, c, _) => csv.Texto(FormatoCsv.Documento(c.Documento))),
        new("responsavel", ["Responsável"], (csv, c, _) => csv.Texto(c.Responsavel?.Nome)),
        new("etiquetas", ["Etiquetas"], (csv, c, _) => csv.Texto(string.Join(", ", c.Etiquetas))),
    ]);
}
