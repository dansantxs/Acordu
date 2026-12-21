/**
 * Chart.js falso para os testes de tela (o jsdom não desenha em `<canvas>`): registra a configuração que o invólucro
 * `Grafico` monta, por nome do gráfico (o `aria-label` do `<canvas>`), para o teste conferir rótulos, números, cores e
 * o clique numa barra. Ligado em todos os testes por `preparar.ts`; o teste do invólucro tem o seu.
 */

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
