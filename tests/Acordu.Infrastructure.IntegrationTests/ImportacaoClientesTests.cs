using Acordu.Domain.Entities;
using Acordu.Infrastructure.Persistence.Importacao;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>As leituras da importação de clientes (design do F21, D6; read side §6d).</summary>
[Collection(ColecaoBanco.Nome)]
public sealed class ImportacaoClientesTests(BancoFixture banco)
{
    [Fact] // F21-49, F21-74, F21-20
    public async Task ClientesAsync_ExemploInativoEOutraEmpresa_SoOsDaEmpresaAtivosPrimeiroNumaConsulta()
    {
        var (tenant, outro) = (Guid.NewGuid(), Guid.NewGuid());
        var inativo = Cliente.Criar(Guid.NewGuid(), tenant, "Bar", null, null);
        inativo.Inativar();
        var ativo = Dados.Cliente(tenant, "Padaria");
        var exemplo = Dados.Cliente(tenant, "Exemplo");
        exemplo.MarcarComoExemplo();
        await using (var db = banco.DaEquipe(tenant))
        {
            db.AddRange(inativo, ativo, exemplo);
            await db.SaveChangesAsync();
        }

        await using (var db = banco.DaEquipe(outro))
        {
            db.Add(Dados.Cliente(outro));
            await db.SaveChangesAsync();
        }

        var captura = new PlanoDeConsulta.Captura();
        await using var leitura = PlanoDeConsulta.Contexto(banco.ConnectionString, Quem.Equipe(tenant), captura);
        var clientes = await new ImportacaoClientes(leitura).ClientesAsync();

        clientes.Select(c => (c.Id, c.Nome, c.Documento, c.Ativo)).Should().Equal(
            (ativo.Id, "Padaria", "11222333000181", true), (inativo.Id, "Bar", null, false));
        captura.Consultas.Should().ContainSingle();
    }
}
