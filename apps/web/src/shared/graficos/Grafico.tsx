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
import { lerCores, lerMedidas, type Cores } from './cores'

// Só o que os gráficos do Acordu usam: barras, eixos, legenda e dica, nunca o `chart.js/auto` (ADR 0019, item 3).
// Tipo novo de gráfico é registrado aqui, no PR que o usa, com a medida de tamanho.
Chart.register(BarController, BarElement, CategoryScale, LinearScale, Tooltip, Legend)

/**
 * Gráfico do Acordu (ADR 0019, item 3; convenções §4, "Gráficos"): o Chart.js direto, só com barras (D3 do design do
 * F19). Monta o gráfico e a alternativa em texto do mesmo dado: o `<canvas>` não é lido pelo leitor de tela, então a
 * tabela abaixo tem todos os números e as ações (links). As cores vêm dos tokens e são relidas quando o tema ou
 * o couro mudam.
 */

/** Tom de uma barra só, fora da cor da série (o consumo do contrato: âmbar a partir de 80%, vermelho a partir de 100%). */
export type TomBarra = 'atencao' | 'passou'
/** `null`: item sem barra (o contrato sem franquia), que continua no eixo e na alternativa em texto. */
export type SerieGrafico = { nome: string; valores: (number | null)[]; tons?: (TomBarra | undefined)[] }
export type MarcaGrafico = { valor: number; rotulo: string; papel: 'marca80' | 'marca100' }
/** Coluna da alternativa em texto, quando os números da série sozinhos não bastam (consumido, franquia, "passou"). */
export type ColunaAlternativa = { nome: string; valor: (indice: number) => ReactNode }

export type PropsGrafico = {
    /** Nome do gráfico (o `aria-label` do `<canvas>`) e legenda da alternativa em texto. */
    nome: string
    orientacao?: 'vertical' | 'horizontal'
    empilhado?: boolean
    rotulos: string[]
    /** Segunda linha do rótulo no eixo (ex.: "17h15 de 20h"); vazia, só a primeira. */
    subrotulos?: (string | undefined)[]
    series: SerieGrafico[]
    /** Limites do eixo dos valores (ex.: o consumo em %, de 0 a pelo menos 100, para as marcas caberem). */
    eixo?: { min?: number; maxSugerido?: number }
    /** Traços de referência (80% e 100% do consumo), desenhados por um *plugin* nosso. */
    marcas?: MarcaGrafico[]
    /** Índice destacado (o mês que passou do limite); o texto do destaque vai na alternativa. */
    destaque?: { indice: number; texto: string }
    formatar?: (valor: number) => string
    /** Clique ou toque numa barra; a mesma ação fica na alternativa em texto, por `acao` ou `rotuloNaAlternativa`. */
    aoEscolher?: (indice: number) => void
    acao?: (indice: number) => ReactNode
    /** Cabeçalho da coluna dos itens na alternativa em texto (padrão "Item"). */
    nomeDosItens?: string
    /** Conteúdo do cabeçalho da linha na alternativa (ex.: o link do cliente); padrão, o rótulo. */
    rotuloNaAlternativa?: (indice: number) => ReactNode
    /** Colunas da alternativa no lugar de uma por série. */
    colunas?: ColunaAlternativa[]
}

const SERIES = ['serie1', 'serie2', 'serie3'] as const
// Padrão fixo: um `[]` novo a cada render recriaria o gráfico.
const SEM_MARCAS: MarcaGrafico[] = []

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

const menosMovimento = () => window.matchMedia?.('(prefers-reduced-motion: reduce)')?.matches ?? false

/** Altura da área do gráfico, em rem: na horizontal cresce com os itens, para cada barra ter onde caber. */
function alturaEmRem(horizontal: boolean, itens: number, comSubrotulo: boolean): number {
    if (!horizontal) return 16
    return Math.max(6, itens * (comSubrotulo ? 3.25 : 2.25) + 3)
}

export function Grafico({
    nome,
    orientacao = 'vertical',
    empilhado = false,
    rotulos,
    subrotulos,
    series,
    eixo,
    marcas = SEM_MARCAS,
    destaque,
    formatar = String,
    aoEscolher,
    acao,
    nomeDosItens = 'Item',
    rotuloNaAlternativa,
    colunas,
}: PropsGrafico) {
    const cores = useCoresDoTema()
    const horizontal = orientacao === 'horizontal'
    // As funções de quem chama mudam a cada render; lidas na hora do uso, não recriam o gráfico.
    const funcoes = useRef({ formatar, aoEscolher })
    useEffect(() => {
        funcoes.current = { formatar, aoEscolher }
    })
    const clicavel = Boolean(aoEscolher)
    const comSubrotulo = Boolean(subrotulos?.some(Boolean))

    const dados = useMemo<ChartData<'bar'>>(
        () => ({
            labels: rotulos.map((r, i) => (subrotulos?.[i] ? [r, subrotulos[i]] : r)),
            datasets: series.map((s, i) => {
                const cor = cores[SERIES[i % SERIES.length]!]
                return {
                    label: s.nome,
                    data: s.valores,
                    backgroundColor: s.valores.map((_, j) => {
                        if (destaque?.indice === j) return cores.destaque
                        const tom = s.tons?.[j]
                        return tom ? cores[tom] : cor
                    }),
                    borderRadius: lerMedidas().raio,
                }
            }),
        }),
        [rotulos, subrotulos, series, cores, destaque?.indice],
    )

    const minimo = eixo?.min
    const maximoSugerido = eixo?.maxSugerido
    const opcoes = useMemo<ChartOptions<'bar'>>(() => {
        const { fonte, raio } = lerMedidas()
        const ticks = { color: cores.eixo, font: fonte }
        const valores = { ...ticks, callback: (v: string | number) => funcoes.current.formatar(Number(v)) }
        const base = { grid: { color: cores.grade }, border: { color: cores.eixo }, stacked: empilhado }
        const limites = { beginAtZero: true, min: minimo, suggestedMax: maximoSugerido }
        return {
            indexAxis: horizontal ? 'y' : 'x',
            // Quem pede menos movimento no sistema vê as barras já no lugar (WCAG 2.3.3).
            animation: menosMovimento() ? false : undefined,
            responsive: true,
            maintainAspectRatio: false,
            scales: {
                x: { ...base, ...(horizontal ? limites : {}), ticks: horizontal ? valores : ticks },
                y: { ...base, ...(horizontal ? {} : limites), ticks: horizontal ? ticks : valores },
            },
            plugins: {
                legend: { display: series.length > 1, labels: { color: cores.texto, font: fonte } },
                // A dica também vem dos tokens (o padrão do Chart.js é preto e branco fixos): texto do fundo sobre a tinta.
                tooltip: {
                    backgroundColor: cores.texto,
                    titleColor: cores.fundo,
                    bodyColor: cores.fundo,
                    titleFont: { ...fonte, weight: 'bold' },
                    bodyFont: fonte,
                    cornerRadius: raio,
                    multiKeyBackground: cores.texto,
                    callbacks: { label: (c) => `${c.dataset.label}: ${funcoes.current.formatar(Number(c.raw))}` },
                },
            },
            onClick: clicavel
                ? (_evento, elementos) => {
                      const indice = elementos[0]?.index
                      if (indice !== undefined) funcoes.current.aoEscolher?.(indice)
                  }
                : undefined,
            // A mãozinha diz que a barra abre algo (o cursor vai pelo CSSOM, que a CSP não barra).
            onHover: clicavel
                ? (evento, elementos) => {
                      const alvo = evento.native?.target
                      if (alvo instanceof HTMLElement) alvo.style.cursor = elementos.length > 0 ? 'pointer' : ''
                  }
                : undefined,
        }
    }, [cores, horizontal, empilhado, series.length, clicavel, minimo, maximoSugerido])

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

    const valor = (v: number | null | undefined) => (v == null ? '—' : formatar(v))
    const cabecalhos = colunas ?? series.map((s) => ({ nome: s.nome, valor: (i: number) => valor(s.valores[i]) }))

    return (
        <figure className="flex flex-col gap-2">
            <div
                className="relative w-full"
                style={{ height: `${alturaEmRem(horizontal, rotulos.length, comSubrotulo)}rem` }}
            >
                <canvas ref={canvas} role="img" aria-label={nome} />
            </div>
            <figcaption className="sr-only">{nome}</figcaption>
            <details className="text-sm">
                <summary className="cursor-pointer text-acento-texto">Ver os números</summary>
                <table className="mt-2 w-full text-sm">
                    <caption className="sr-only">{nome}</caption>
                    <thead className="border-b border-linha text-left text-xs text-suave">
                        <tr>
                            <th className="px-2 py-1.5 font-semibold">{nomeDosItens}</th>
                            {cabecalhos.map((c) => (
                                <th key={c.nome} className="px-2 py-1.5 font-semibold">
                                    {c.nome}
                                </th>
                            ))}
                            {acao && <th className="px-2 py-1.5 font-semibold">Abrir</th>}
                        </tr>
                    </thead>
                    <tbody>
                        {rotulos.map((rotulo, i) => (
                            <tr key={i} className="border-b border-linha last:border-0">
                                <th scope="row" className="px-2 py-1.5 text-left font-normal">
                                    {rotuloNaAlternativa ? rotuloNaAlternativa(i) : rotulo}
                                    {destaque?.indice === i && (
                                        <span className="ml-1 text-vermelho">({destaque.texto})</span>
                                    )}
                                </th>
                                {cabecalhos.map((c) => (
                                    <td key={c.nome} className="px-2 py-1.5 tabular-nums">
                                        {c.valor(i)}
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
