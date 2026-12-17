import { act, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { Grafico } from './Grafico'

// O jsdom não desenha em <canvas>: o Chart.js é trocado por um registro das configurações que o invólucro monta.
type Config = {
    data: { datasets: { backgroundColor: string[] }[] }
    options: { onClick: (evento: unknown, elementos: { index: number }[]) => void }
}
const graficos = vi.hoisted(() => ({ criados: [] as { config: Config; destruido: boolean }[] }))
vi.mock('chart.js', () => {
    class Chart {
        static register() {}
        registro: { config: Config; destruido: boolean }
        constructor(_canvas: HTMLCanvasElement, config: Config) {
            this.registro = { config, destruido: false }
            graficos.criados.push(this.registro)
        }
        destroy() {
            this.registro.destruido = true
        }
    }
    return { Chart, BarController: {}, BarElement: {}, CategoryScale: {}, LinearScale: {}, Tooltip: {}, Legend: {} }
})

const ativo = () => graficos.criados.filter((g) => !g.destruido).at(-1)!.config

let console_: ReturnType<typeof vi.spyOn>[] = []
beforeEach(() => {
    graficos.criados = []
    document.documentElement.style.setProperty('--acento', '#8a6a1f')
    document.documentElement.style.setProperty('--vermelho', '#a8322d')
    console_ = [vi.spyOn(console, 'warn'), vi.spyOn(console, 'error')]
})
afterEach(() => {
    for (const espiao of console_) {
        expect(espiao).not.toHaveBeenCalled()
        espiao.mockRestore()
    }
    delete document.documentElement.dataset.couro
})

function Consumo({ aoEscolher }: { aoEscolher?: (i: number) => void }) {
    return (
        <Grafico
            nome="Consumo do contrato"
            rotulos={['jan', 'fev', 'mar']}
            series={[{ nome: 'Horas usadas', valores: [10, 30, 55] }]}
            marcas={[{ valor: 50, rotulo: '100% da franquia', papel: 'marca100' }]}
            destaque={{ indice: 2, texto: 'passou da franquia' }}
            formatar={(v) => `${v}h`}
            aoEscolher={aoEscolher}
        />
    )
}

describe('gráfico (invólucro do Chart.js)', () => {
    it('dá nome ao canvas e monta a alternativa em texto com todos os números, as referências e o destaque', async () => {
        render(<Consumo />)
        expect(screen.getByRole('img', { name: 'Consumo do contrato' }).tagName).toBe('CANVAS')
        await userEvent.setup().click(screen.getByText('Ver os números'))
        const linhas = screen.getAllByRole('row').map((r) => r.textContent)
        expect(linhas).toEqual(['ItemHoras usadas', 'jan10h', 'fev30h', 'mar(passou da franquia)55h'])
        expect(screen.getByText('Referências: 100% da franquia (50h).')).toBeInTheDocument()
    })

    it('pinta as barras com as cores dos tokens e destaca o mês que passou', () => {
        render(<Consumo />)
        expect(ativo().data.datasets[0]!.backgroundColor).toEqual(['#8a6a1f', '#8a6a1f', '#a8322d'])
    })

    it('relê as cores quando o couro muda, sem recarregar', async () => {
        render(<Consumo />)
        document.documentElement.style.setProperty('--acento', '#2f4f7f')
        await act(async () => {
            document.documentElement.dataset.couro = 'bordo'
        })
        expect(ativo().data.datasets[0]!.backgroundColor[0]).toBe('#2f4f7f')
        expect(graficos.criados.filter((g) => !g.destruido)).toHaveLength(1)
    })

    it('o clique numa barra chama a ação com o índice', () => {
        const aoEscolher = vi.fn()
        render(<Consumo aoEscolher={aoEscolher} />)
        ativo().options.onClick({}, [{ index: 1 }])
        expect(aoEscolher).toHaveBeenCalledWith(1)
    })
})
