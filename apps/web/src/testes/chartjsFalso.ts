/**
 * Chart.js falso para os testes de tela (o jsdom não desenha em `<canvas>`): registra a configuração que o invólucro
 * `Grafico` monta, por nome do gráfico (o `aria-label` do `<canvas>`), para o teste conferir rótulos, números, cores e
 * o clique numa barra. Ligado em todos os testes por `preparar.ts`; o teste do invólucro tem o seu.
 */

import { waitFor } from '@testing-library/react'

export type GraficoFalso = {
    nome: string
    config: {
        data: {
            labels: (string | string[])[]
            datasets: { label: string; data: (number | null)[]; backgroundColor: string[] }[]
        }
        options: {
            onClick?: (evento: unknown, elementos: { index: number }[]) => void
            scales: Record<string, { min?: number; suggestedMax?: number }>
        }
    }
    destruido: boolean
}

export const graficosFalsos: { criados: GraficoFalso[] } = { criados: [] }

class Chart {
    static register() {}
    private registro: GraficoFalso
    constructor(canvas: HTMLCanvasElement, config: GraficoFalso['config']) {
        this.registro = { nome: canvas.getAttribute('aria-label') ?? '', config, destruido: false }
        graficosFalsos.criados.push(this.registro)
    }
    destroy() {
        this.registro.destruido = true
    }
}

export const moduloChartJsFalso = {
    Chart,
    BarController: {},
    BarElement: {},
    CategoryScale: {},
    LinearScale: {},
    Tooltip: {},
    Legend: {},
}

/** O gráfico vivo (não destruído) com esse nome, o último criado. */
export function graficoNaTela(nome: string): GraficoFalso['config'] | undefined {
    return graficosFalsos.criados.filter((g) => !g.destruido && g.nome === nome).at(-1)?.config
}

/**
 * Espera o gráfico com esse nome existir e devolve a configuração dele. Use depois do `findByRole('img', ...)` e antes
 * de ler os dados: o `<canvas>` entra no DOM no commit do React, mas o `Chart` só é criado no `useEffect` do invólucro,
 * um efeito passivo que o React pode rodar numa tarefa seguinte; o `findByRole` pode resolver no meio (issue #377).
 */
export function esperarGrafico(nome: string): Promise<GraficoFalso['config']> {
    return waitFor(() => {
        const config = graficoNaTela(nome)
        if (!config) throw new Error(`O gráfico "${nome}" ainda não foi criado.`)
        return config
    })
}
