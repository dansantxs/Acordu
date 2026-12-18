import {
    BarController,
    BarElement,
    CategoryScale,
    Chart,
    Legend,
    LinearScale,
    Tooltip,
    type ChartData,
    type ChartOptions,
    type Plugin,
} from 'chart.js'
import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { lerCores, type Cores } from './cores'

// Só o que os gráficos do Acordu usam: barras, eixos, legenda e dica, nunca o `chart.js/auto` (ADR 0019, item 3).
// Tipo novo de gráfico é registrado aqui, no PR que o usa, com a medida de tamanho.
Chart.register(BarController, BarElement, CategoryScale, LinearScale, Tooltip, Legend)

/**
 * Gráfico do Acordu (ADR 0019, item 3; convenções §4, "Gráficos"): o Chart.js direto, só com barras (D3 do design do
 * F19). Monta o gráfico e a alternativa em texto do mesmo dado: o `<canvas>` não é lido pelo leitor de tela, então a
 * tabela abaixo tem todos os números e as ações (links). As cores vêm dos tokens e são relidas quando o tema ou
 * o couro mudam.
 */

export type SerieGrafico = { nome: string; valores: number[] }
export type MarcaGrafico = { valor: number; rotulo: string; papel: 'marca80' | 'marca100' }

export type PropsGrafico = {
    /** Nome do gráfico (o `aria-label` do `<canvas>`) e legenda da alternativa em texto. */
    nome: string
    orientacao?: 'vertical' | 'horizontal'
    empilhado?: boolean
    rotulos: string[]
    series: SerieGrafico[]
    /** Traços de referência (80% e 100% do consumo), desenhados por um *plugin* nosso. */
    marcas?: MarcaGrafico[]
    /** Índice destacado (o mês que passou do limite); o texto do destaque vai na alternativa. */
    destaque?: { indice: number; texto: string }
    formatar?: (valor: number) => string
    /** Clique numa barra; a mesma ação fica na alternativa em texto, por `acao`. */
    aoEscolher?: (indice: number) => void
    acao?: (indice: number) => ReactNode
}

const SERIES = ['serie1', 'serie2', 'serie3'] as const

/** Tema e couro ficam no `<html>`: quando mudam, as cores são lidas de novo, sem recarregar. */
function useCoresDoTema(): Cores {
    const [cores, setCores] = useState(lerCores)
    useEffect(() => {
        const observador = new MutationObserver(() => setCores(lerCores()))
        observador.observe(document.documentElement, { attributes: true, attributeFilter: ['data-tema', 'data-couro'] })
        return () => observador.disconnect()
    }, [])
    return cores
}

function pluginMarcas(marcas: MarcaGrafico[], cores: Cores, horizontal: boolean): Plugin<'bar'> {
    return {
        id: 'marcasAcordu',
        afterDatasetsDraw(grafico) {
            const { ctx, chartArea, scales } = grafico
            const escala = horizontal ? scales.x : scales.y
            if (!escala) return
            for (const marca of marcas) {
                const posicao = escala.getPixelForValue(marca.valor)
                ctx.save()
                ctx.strokeStyle = cores[marca.papel]
                ctx.lineWidth = 2
                ctx.setLineDash([6, 4])
                ctx.beginPath()
                if (horizontal) {
                    ctx.moveTo(posicao, chartArea.top)
                    ctx.lineTo(posicao, chartArea.bottom)
                } else {
                    ctx.moveTo(chartArea.left, posicao)
                    ctx.lineTo(chartArea.right, posicao)
                }
                ctx.stroke()
                ctx.restore()
            }
        },
    }
}

export function Grafico({
    nome,
    orientacao = 'vertical',
    empilhado = false,
    rotulos,
    series,
    marcas = [],
    destaque,
    formatar = String,
    aoEscolher,
    acao,
}: PropsGrafico) {
    const cores = useCoresDoTema()
    const horizontal = orientacao === 'horizontal'
    // As funções de quem chama mudam a cada render; lidas na hora do uso, não recriam o gráfico.
    const funcoes = useRef({ formatar, aoEscolher })
    useEffect(() => {
        funcoes.current = { formatar, aoEscolher }
    })
    const clicavel = Boolean(aoEscolher)

    const dados = useMemo<ChartData<'bar'>>(
        () => ({
            labels: rotulos,
            datasets: series.map((s, i) => {
                const cor = cores[SERIES[i % SERIES.length]!]
                return {
                    label: s.nome,
                    data: s.valores,
                    backgroundColor: s.valores.map((_, j) => (destaque?.indice === j ? cores.destaque : cor)),
                    borderRadius: 3,
                }
            }),
        }),
        [rotulos, series, cores, destaque?.indice],
    )

    const opcoes = useMemo<ChartOptions<'bar'>>(() => {
        const fonte = { family: getComputedStyle(document.documentElement).fontFamily, size: 12 }
        const ticks = { color: cores.eixo, font: fonte }
        const valores = { ...ticks, callback: (v: string | number) => funcoes.current.formatar(Number(v)) }
        const eixo = { grid: { color: cores.grade }, border: { color: cores.eixo }, stacked: empilhado }
        return {
            indexAxis: horizontal ? 'y' : 'x',
            responsive: true,
            maintainAspectRatio: false,
            scales: {
                x: { ...eixo, ticks: horizontal ? valores : ticks },
                y: { ...eixo, ticks: horizontal ? ticks : valores },
            },
            plugins: {
                legend: { display: series.length > 1, labels: { color: cores.texto, font: fonte } },
                tooltip: {
                    callbacks: { label: (c) => `${c.dataset.label}: ${funcoes.current.formatar(Number(c.raw))}` },
                },
            },
            onClick: clicavel
                ? (_evento, elementos) => {
                      const indice = elementos[0]?.index
                      if (indice !== undefined) funcoes.current.aoEscolher?.(indice)
                  }
                : undefined,
        }
    }, [cores, horizontal, empilhado, series.length, clicavel])

    const canvas = useRef<HTMLCanvasElement>(null)
    useEffect(() => {
        if (!canvas.current) return
        const grafico = new Chart(canvas.current, {
            type: 'bar',
            data: dados,
            options: opcoes,
            plugins: [pluginMarcas(marcas, cores, horizontal)],
        })
        return () => grafico.destroy()
    }, [dados, opcoes, marcas, cores, horizontal])

    return (
        <figure className="flex flex-col gap-2">
            <div className="relative h-64 w-full">
                <canvas ref={canvas} role="img" aria-label={nome} />
            </div>
            <figcaption className="sr-only">{nome}</figcaption>
            <details className="text-sm">
                <summary className="cursor-pointer text-acento-texto">Ver os números</summary>
                <table className="mt-2 w-full text-sm">
                    <caption className="sr-only">{nome}</caption>
                    <thead className="border-b border-linha text-left text-xs text-suave">
                        <tr>
                            <th className="px-2 py-1.5 font-semibold">Item</th>
                            {series.map((s) => (
                                <th key={s.nome} className="px-2 py-1.5 font-semibold">
                                    {s.nome}
                                </th>
                            ))}
                            {acao && <th className="px-2 py-1.5 font-semibold">Abrir</th>}
                        </tr>
                    </thead>
                    <tbody>
                        {rotulos.map((rotulo, i) => (
                            <tr key={rotulo} className="border-b border-linha last:border-0">
                                <th scope="row" className="px-2 py-1.5 text-left font-normal">
                                    {rotulo}
                                    {destaque?.indice === i && (
                                        <span className="ml-1 text-vermelho">({destaque.texto})</span>
                                    )}
                                </th>
                                {series.map((s) => (
                                    <td key={s.nome} className="px-2 py-1.5">
                                        {formatar(s.valores[i] ?? 0)}
                                    </td>
                                ))}
                                {acao && <td className="px-2 py-1.5">{acao(i)}</td>}
                            </tr>
                        ))}
                    </tbody>
                </table>
                {marcas.length > 0 && (
                    <p className="mt-1 text-suave">
                        Referências: {marcas.map((m) => `${m.rotulo} (${formatar(m.valor)})`).join(', ')}.
                    </p>
                )}
            </details>
        </figure>
    )
}
