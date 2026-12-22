using Acordu.Application.Abstractions;
using Acordu.Application.Common;
using Acordu.Application.Solicitacoes;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Infrastructure.Persistence.Consultas;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// Ordem da fila pela prioridade (issue #300; contrato §7): segue a gravidade, não o texto gravado no banco
/// (ALTA, BAIXA, MEDIA, URGENTE), com o desempate de antes (a abertura mais recente e o maior número), ordenada no
/// banco por um <c>CASE</c> na consulta.
/// </summary>
[Collection(ColecaoBanco.Nome)]
public sealed class OrdemFilaPorPrioridadeTests(BancoFixture banco)
{
    private readonly Guid _tenant = Guid.NewGuid();

    [Theory] // issue #300
    [InlineData("-prioridade")]
    [InlineData("prioridade")]
    public async Task ListarAsync_OrdemPelaPrioridade_PelaGravidadeComODesempateDaAberturaEDoNumero(string ordem)
    {
        var cliente = Dados.Cliente(_tenant);
        var agora = Dados.Agora;
        // Duas URGENTE com aberturas diferentes e duas ALTA na mesma abertura: decidem a abertura e o número.
        var baixa = Nova(cliente, 1, Prioridade.Baixa, agora);
        var urgenteAntiga = Nova(cliente, 2, Prioridade.Urgente, agora.AddHours(-2));
        var media = Nova(cliente, 3, Prioridade.Media, agora);
        var alta4 = Nova(cliente, 4, Prioridade.Alta, agora);
        var urgenteNova = Nova(cliente, 5, Prioridade.Urgente, agora);
        var alta6 = Nova(cliente, 6, Prioridade.Alta, agora);
        await using (var db = banco.DaEquipe(_tenant))
        {
            db.Add(cliente);
            db.AddRange(baixa, urgenteAntiga, media, alta4, urgenteNova, alta6);
            await db.SaveChangesAsync();
        }

        var captura = new PlanoDeConsulta.Captura();
        IReadOnlyList<SolicitacaoResumoDto> itens;
        await using (var db = PlanoDeConsulta.Contexto(banco.ConnectionString, Quem.Equipe(_tenant), captura))
        {
            var consultas = new ConsultasSolicitacao(db, new ConsultaSql(db, Quem.Equipe(_tenant)), new Calendarios(_tenant), TimeProvider.System);
            itens = (await consultas.ListarAsync(new FiltroSolicitacoes(Ordem: ordem), new Paginacao(1, 50))).Itens;
        }

        var gravidade = new[] { urgenteNova, urgenteAntiga, alta6, alta4, media, baixa };
        var crescente = new[] { baixa, media, alta6, alta4, urgenteNova, urgenteAntiga };
        itens.Select(i => i.Numero).Should().Equal((ordem.StartsWith('-') ? gravidade : crescente).Select(s => s.Numero));
        captura.Consultas.Should().Contain(c => c.Texto.Contains("ORDER BY CASE", StringComparison.Ordinal),
            "a gravidade é ordenada no banco, antes da página");
    }

    [Fact] // issue #300: o enum ganhou um valor e o CASE não o pesou
    public void Gravidade_CadaValorDoEnum_PesoIgualAoValor()
    {
        var peso = ConsultasSolicitacao.Gravidade.Compile();
        var cliente = Dados.Cliente(_tenant);

        foreach (var prioridade in Enum.GetValues<Prioridade>())
            peso(Nova(cliente, 1, prioridade, Dados.Agora)).Should().Be((int)prioridade,
                $"a prioridade {prioridade} precisa do seu ramo na gravidade da ordem da fila");
    }

    private Solicitacao Nova(Cliente cliente, int numero, Prioridade prioridade, DateTimeOffset abertaEm) =>
        Solicitacao.Abrir(
            Guid.NewGuid(), _tenant, cliente.Id, numero, "Pedido " + numero, null, prioridade, OrigemSolicitacao.Interna,
            null, null, null, null, null, abertaEm, CalendarioUtil.Padrao(_tenant));

    private sealed class Calendarios(Guid tenant) : ICalendarios
    {
        public Task<CalendarioUtil> DoTenantAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CalendarioUtil.Padrao(tenant));

        public Task<CalendarioUtil> ParaEdicaoAsync(CancellationToken cancellationToken = default) => DoTenantAsync(cancellationToken);
    }
}
