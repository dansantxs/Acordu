import { useQuery } from '@tanstack/react-query'
import { Link } from '@tanstack/react-router'
import { useMemo } from 'react'
import { mensagemDeErro } from '@/shared/api/mensagens'
import { nomeDoMes } from '@/shared/format/datas'
import { formatarDuracao } from '@/shared/format/duracao'
import { Grafico, type ColunaAlternativa, type SerieGrafico } from '@/shared/graficos/Grafico'
import { Alerta } from '@/shared/ui/Alerta'
import { consultaEvolucao, type Consumo, type Contrato } from './consultas'

/** Nome do gráfico: o `aria-label` do `<canvas>` e a legenda da alternativa em texto. */
export const NOME_EVOLUCAO = 'Evolução do consumo'

/** "2026-01" → "jan/26", o rótulo curto do eixo; a alternativa em texto usa o nome inteiro do mês. */
function mesCurto(mes: string): string {
    const nome = new Intl.DateTimeFormat('pt-BR', { month: 'short', timeZone: 'UTC' })
        .format(new Date(`${mes}-15T12:00:00Z`))
        .replace('.', '')
    return `${nome}/${mes.slice(2, 4)}`
}

// Os valores vão ao Chart.js em horas (eixo em números redondos); a dica, o eixo e a alternativa voltam aos minutos.
const emHoras = (minutos: number) => minutos / 60
const horasEmTexto = (horas: number) => formatarDuracao(Math.round(horas * 60))

/** `yyyy-MM` (o `MesReferencia` vem sem tipo no OpenAPI: é texto no formato do contrato §5). */
const periodoDe = (k: Consumo) => String(k.periodo)

type Forma = 'contratado' | 'saldo' | 'consumido'

/** Contratado do mês: franquia + ajustes, como o percentual do consumo (read side §3.1). */
const contratado = (k: Consumo) =>
    k.franquiaMinutos == null ? null : Number(k.franquiaMinutos) + Number(k.ajustesMinutos)

/** O que passou do mês, em texto (F19-77): o excedente sobre o contratado, ou o saldo negativo no fim do mês. */
function passou(forma: Forma, k: Consumo): string | null {
    if (forma === 'contratado') {
        const limite = contratado(k)
        const consumido = Number(k.consumidoMinutos)
        return limite != null && consumido > limite
            ? `passou do contratado em ${formatarDuracao(consumido - limite)}`
            : null
    }
    if (forma === 'saldo' && k.saldoMinutos != null && Number(k.saldoMinutos) < 0)
        return `passou do contratado: saldo negativo de ${formatarDuracao(Number(k.saldoMinutos))}`
    return null
}

/**
 * Evolução do consumo na página do contrato (F19m; F19-73 a F19-79): um gráfico dos meses que o
 * `GET /contratos/{id}/evolucao` devolve até o mês aberto, com a alternativa em texto. Mensal fixo com franquia:
 * consumido e contratado; banco de horas: consumido do mês e saldo no fim dele; avulso ou sem franquia: só o
 * consumido. O mês que passou fica em vermelho e diz "passou" no eixo e na alternativa. Escolher um mês (barra ou
 * link) abre aquele mês na página. Carregado com `lazy()` pela página: o arquivo dos gráficos só baixa aqui.
 */
export default function EvolucaoConsumo({
    contrato: c,
    ate,
    paraMes,
    aoEscolherMes,
}: {
    contrato: Contrato
    ate: string
    /** O `?mes=` de um mês (o corrente fica fora do endereço, como na navegação de hoje). */
    paraMes: (mes: string) => string | undefined
    aoEscolherMes: (mes: string) => void
}) {
    const evolucao = useQuery(consultaEvolucao(c.id, ate))
    const meses = useMemo(() => evolucao.data?.meses ?? [], [evolucao.data])
    const forma: Forma =
        evolucao.data?.tipo === 'BANCO_HORAS' && meses.some((k) => k.saldoMinutos != null)
            ? 'saldo'
            : evolucao.data?.tipo === 'MENSAL_FIXO' && meses.some((k) => k.franquiaMinutos != null)
              ? 'contratado'
              : 'consumido'

    const props = useMemo(() => {
        const passados = meses.map((k) => passou(forma, k))
        const consumidos = meses.map((k) => Number(k.consumidoMinutos))
        const consumido: SerieGrafico = {
            nome: forma === 'saldo' ? 'Consumido no mês' : 'Consumido',
            valores: consumidos.map(emHoras),
            // No mensal, a barra do consumido é a que passou; no banco de horas, a do saldo.
            tons: forma === 'contratado' ? passados.map((p) => (p ? 'passou' : undefined)) : undefined,
        }
        const series: SerieGrafico[] = [consumido]
        const colunas: ColunaAlternativa[] = [{ nome: consumido.nome, valor: (i) => formatarDuracao(consumidos[i]!) }]
        if (forma === 'contratado') {
            const limites = meses.map(contratado)
            series.push({ nome: 'Contratado', valores: limites.map((l) => (l == null ? null : emHoras(l))) })
            colunas.push({
                nome: 'Contratado',
                valor: (i) => (limites[i] == null ? 'sem franquia' : formatarDuracao(limites[i]!)),
            })
        }
        if (forma === 'saldo') {
            const saldos = meses.map((k) => (k.saldoMinutos == null ? null : Number(k.saldoMinutos)))
            series.push({
                nome: 'Saldo no fim do mês',
                valores: saldos.map((s) => (s == null ? null : emHoras(s))),
                tons: passados.map((p) => (p ? 'passou' : undefined)),
            })
            colunas.push({
                nome: 'Saldo no fim do mês',
                valor: (i) => (saldos[i] == null ? '—' : formatarDuracao(saldos[i]!)),
            })
        }
        if (forma !== 'consumido')
            colunas.push({ nome: 'Situação', valor: (i) => passados[i] ?? 'dentro do contratado' })
        return {
            rotulos: meses.map((k) => mesCurto(periodoDe(k))),
            // "Passou" em texto também no eixo, nunca só pela cor (convenções §4, "Gráficos").
            subrotulos: passados.map((p) => (p ? 'passou' : undefined)),
            series,
            colunas,
        }
    }, [meses, forma])

    if (evolucao.isPending) return <p className="text-sm text-suave">Carregando…</p>
    if (evolucao.isError) return <Alerta>{mensagemDeErro(evolucao.error)}</Alerta>
    if (meses.length === 0) return <p className="text-sm text-suave">Nenhum mês da vigência até {nomeDoMes(ate)}.</p>
    return (
        <Grafico
            nome={NOME_EVOLUCAO}
            rotulos={props.rotulos}
            subrotulos={props.subrotulos}
            series={props.series}
            formatar={horasEmTexto}
            aoEscolher={(i) => {
                const k = meses[i]
                if (k) aoEscolherMes(periodoDe(k))
            }}
            nomeDosItens="Mês"
            rotuloNaAlternativa={(i) => {
                const k = meses[i]!
                return (
                    <Link
                        to="/contratos/$id"
                        params={{ id: c.id }}
                        search={{ mes: paraMes(periodoDe(k)) }}
                        className="inline-block first-letter:uppercase hover:underline"
                    >
                        {nomeDoMes(periodoDe(k))}
                    </Link>
                )
            }}
            colunas={props.colunas}
        />
    )
}
