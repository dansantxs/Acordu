using System.Globalization;
using Acordu.Application.Abstractions;
using Acordu.Application.Common;
using Acordu.Domain.Acesso;
using Acordu.Domain.ValueObjects;

namespace Acordu.Application.Contratos;

/// <summary>
/// Evolução do consumo do contrato (contrato §5, <c>GET /contratos/{id}/evolucao</c>; read side §3.6; design do F19, D6):
/// uma linha por mês de <c>[ate − 11, ate]</c> que tem algum dia na vigência (F19-76), cada uma igual ao
/// <c>GET /contratos/{id}/consumo</c> daquele mês. As somas vêm de uma leitura só (as duas consultas agrupadas por mês) e
/// toda conta passa pelo <see cref="CalculoConsumo"/> (convenções §1, "Consumo do contrato numa fórmula só"; ADR 0004).
/// <c>ate</c> chega como texto para o erro sair no campo (<c>errors.ate</c>, F19-104). Ordem das conferências: permissão
/// (<c>403</c>) → <c>ate</c> (<c>400</c>, sem ler nada) → contrato que não existe ou não é visível (<c>404</c>, F19-80).
/// Só lê: nada de <c>If-Match</c>, e a empresa só leitura responde normalmente (ADR 0015).
/// </summary>
public sealed class LeituraEvolucaoConsumo
{
    /// <summary>Meses da janela: o pedido e os onze anteriores.</summary>
    public const int Meses = 12;

    private const string FormatoMes = "yyyy-MM";

    private readonly ITenantContext _contexto;
    private readonly IConsultasContrato _consultas;
    private readonly RelogioDoTenant _relogio;

    public LeituraEvolucaoConsumo(ITenantContext contexto, IConsultasContrato consultas, RelogioDoTenant relogio)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(consultas);
        ArgumentNullException.ThrowIfNull(relogio);
        _contexto = contexto;
        _consultas = consultas;
        _relogio = relogio;
    }

    /// <param name="ate">Último mês (<c>yyyy-MM</c>); vazio = o mês corrente no fuso da empresa.</param>
    public async Task<EvolucaoConsumoDto> ObterAsync(Guid contratoId, string? ate, CancellationToken cancellationToken = default)
    {
        _contexto.Exigir(Permissoes.ContratoVer);
        var pedido = Mes(ate);
        var hoje = await _relogio.HojeAsync(cancellationToken);
        var ultimo = pedido ?? MesReferencia.De(hoje);
        var somas = await _consultas.SomasEvolucaoAsync(contratoId, ultimo, hoje, cancellationToken)
            ?? throw new NaoEncontradoException("Contrato não encontrado.");

        var porMes = somas.Meses.ToDictionary(m => m.Mes);
        var fechados = somas.PeriodosFechados.ToHashSet();
        var meses = new List<ConsumoContratoDto>(Meses);
        int consumidoAteHoje = 0, ajustesAteHoje = 0;
        // Os acumulados somam os meses em ordem, desde o primeiro com apontamento ou ajuste: o de cada mês é o de tudo até
        // o fim dele ou até hoje, o que vier antes, como o ConsumoAsync daquele mês.
        foreach (var soma in somas.Meses.Where(m => m.Mes < Primeiro(ultimo)).OrderBy(m => m.Mes))
        {
            consumidoAteHoje += soma.ConsumidoAteHoje;
            ajustesAteHoje += soma.AjustesAteHoje;
        }

        foreach (var mes in Janela(ultimo))
        {
            var soma = porMes.GetValueOrDefault(mes);
            consumidoAteHoje += soma?.ConsumidoAteHoje ?? 0;
            ajustesAteHoje += soma?.AjustesAteHoje ?? 0;
            if (!NaVigencia(somas, mes))
                continue;

            var consumo = CalculoConsumo.Calcular(
                contratoId,
                somas.Tipo,
                mes,
                somas.FranquiaMinutos,
                new SomasConsumo(soma?.Consumido ?? 0, soma?.NaoFaturavel ?? 0, consumidoAteHoje, soma?.Ajustes ?? 0, ajustesAteHoje));
            meses.Add(consumo with { PeriodoFechado = fechados.Contains(mes) });
        }

        return new EvolucaoConsumoDto(contratoId, somas.Tipo, ultimo, meses);
    }

    /// <summary>O mês mais antigo da janela; perto do ano 1, o primeiro mês que existe.</summary>
    private static MesReferencia Primeiro(MesReferencia ultimo)
    {
        var indice = (ultimo.Ano * 12) + ultimo.Mes - 1 - (Meses - 1);
        return indice < 12 ? new MesReferencia(1, 1) : new MesReferencia(indice / 12, (indice % 12) + 1);
    }

    /// <summary>Os meses da janela em ordem; o último não pede o seguinte (dezembro de 9999 não tem).</summary>
    private static IEnumerable<MesReferencia> Janela(MesReferencia ultimo)
    {
        for (var mes = Primeiro(ultimo); ; mes = Seguinte(mes))
        {
            yield return mes;
            if (mes == ultimo)
                yield break;
        }
    }

    private static MesReferencia Seguinte(MesReferencia mes) =>
        mes.Mes == 12 ? new MesReferencia(mes.Ano + 1, 1) : new MesReferencia(mes.Ano, mes.Mes + 1);

    /// <summary>O mês tem algum dia na vigência (a franquia é cheia no mês parcial, read side §3.1), como no relatório de horas.</summary>
    private static bool NaVigencia(SomasEvolucaoConsumo contrato, MesReferencia mes) =>
        mes.UltimoDia >= contrato.Inicio && (contrato.Fim is not { } fim || mes.PrimeiroDia <= fim);

    private static MesReferencia? Mes(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor))
            return null;
        return DateOnly.TryParseExact(valor.Trim(), FormatoMes, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia)
            ? MesReferencia.De(dia)
            : throw ErroDeCampo.Criar("ate", "Mês inválido: use o formato aaaa-mm, como 2026-09.");
    }
}
