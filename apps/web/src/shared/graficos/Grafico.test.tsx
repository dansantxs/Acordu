import { act, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { Grafico } from './Grafico'

// O jsdom não desenha em <canvas>: o Chart.js é trocado por um registro das configurações que o invólucro monta.
type Config = {
    data: { labels: (string | string[])[]; datasets: { data: (number | null)[]; backgroundColor: string[] }[] }
    options: {
        onClick: (evento: unknown, elementos: { index: number }[]) => void
        scales: Record<
            string,
            { min?: number; suggestedMax?: number; ticks?: { color: string; font: { size: number } } }
        >
        plugins: { tooltip: Record<string, unknown> }
    }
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
    document.documentElement.style.setProperty('--ambar', '#b07a12')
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
    it('Grafico_ComSeriesEMarcas_DaNomeAoCanvasEMontaAlternativaEmTextoComTodosOsNumeros', async () => {
        render(<Consumo />)
        expect(screen.getByRole('img', { name: 'Consumo do contrato' }).tagName).toBe('CANVAS')
        await userEvent.setup().click(screen.getByText('Ver os números'))
        const linhas = screen.getAllByRole('row').map((r) => r.textContent)
        expect(linhas).toEqual(['ItemHoras usadas', 'jan10h', 'fev30h', 'mar(passou da franquia)55h'])
        expect(screen.getByText('Referências: 100% da franquia (50h).')).toBeInTheDocument()
    })

    it('Grafico_MesQuePassou_PintaComAsCoresDosTokensEDestacaOMes', () => {
        render(<Consumo />)
        expect(ativo().data.datasets[0]!.backgroundColor).toEqual(['#8a6a1f', '#8a6a1f', '#a8322d'])
    })

    it('Grafico_CouroMuda_ReleAsCoresSemRecarregar', async () => {
        render(<Consumo />)
        document.documentElement.style.setProperty('--acento', '#2f4f7f')
        await act(async () => {
            document.documentElement.dataset.couro = 'bordo'
        })
        expect(ativo().data.datasets[0]!.backgroundColor[0]).toBe('#2f4f7f')
        expect(graficos.criados.filter((g) => !g.destruido)).toHaveLength(1)
    })

    // F19-85 e F19-86: a dica do Chart.js (preta e branca no padrão), a fonte e o raio vêm do tema, e a troca de tema
    // os relê junto com as barras.
    it('Grafico_DicaFonteERaio_VemDosTokensEMudamComOTema', async () => {
        const raiz = document.documentElement
        raiz.style.setProperty('--tinta', '#2a211a')
        raiz.style.setProperty('--superficie', '#fbf8f1')
        raiz.style.setProperty('--suave', '#6e6153')
        raiz.style.setProperty('--raio', '6px')
        raiz.style.fontSize = '16px'
        render(<Consumo />)
        const dica = () => ativo().options.plugins.tooltip
        expect(dica()).toMatchObject({
            backgroundColor: '#2a211a',
            titleColor: '#fbf8f1',
            bodyColor: '#fbf8f1',
            multiKeyBackground: '#2a211a',
            cornerRadius: 3,
            bodyFont: { size: 12 },
        })
        expect(ativo().options.scales.x!.ticks).toMatchObject({ color: '#6e6153', font: { size: 12 } })
        expect((ativo().data.datasets[0] as { borderRadius?: number }).borderRadius).toBe(3)

        raiz.style.setProperty('--tinta', '#efe6d6')
        raiz.style.setProperty('--superficie', '#241d17')
        await act(async () => {
            raiz.dataset.tema = 'escuro'
            await Promise.resolve()
        })
        expect(dica()).toMatchObject({ backgroundColor: '#efe6d6', titleColor: '#241d17', bodyColor: '#241d17' })
        for (const v of ['--tinta', '--superficie', '--suave', '--raio']) raiz.style.removeProperty(v)
        raiz.style.fontSize = ''
        await act(async () => {
            delete raiz.dataset.tema
            await Promise.resolve()
        })
    })

    it('Grafico_CliqueNumaBarra_ChamaAcaoComOIndice', () => {
        const aoEscolher = vi.fn()
        render(<Consumo aoEscolher={aoEscolher} />)
        ativo().options.onClick({}, [{ index: 1 }])
        expect(aoEscolher).toHaveBeenCalledWith(1)
    })

    it('Grafico_TonsPorBarraEValorNulo_PintaCadaBarraPeloTomEDeixaOItemSemBarra', async () => {
        render(
            <Grafico
                nome="Consumo dos contratos"
                orientacao="horizontal"
                rotulos={['A', 'B', 'C', 'D']}
                subrotulos={['13h de 10h', '17h de 20h', undefined, '2h30']}
                series={[{ nome: 'Consumo', valores: [130, 86, 25, null], tons: ['passou', 'atencao'] }]}
                eixo={{ min: 0, maxSugerido: 100 }}
                formatar={(v) => `${v}%`}
            />,
        )
        expect(ativo().data.datasets[0]!.backgroundColor).toEqual(['#a8322d', '#b07a12', '#8a6a1f', '#8a6a1f'])
        expect(ativo().data.datasets[0]!.data).toEqual([130, 86, 25, null])
        expect(ativo().data.labels).toEqual([['A', '13h de 10h'], ['B', '17h de 20h'], 'C', ['D', '2h30']])
        expect(ativo().options.scales.x).toMatchObject({ min: 0, suggestedMax: 100 })
        await userEvent.setup().click(screen.getByText('Ver os números'))
        expect(screen.getAllByRole('row').map((r) => r.textContent)).toEqual([
            'ItemConsumo',
            'A130%',
            'B86%',
            'C25%',
            'D—',
        ])
    })

    it('Grafico_ColunasERotuloNaAlternativa_TabelaComAsColunasDeQuemChamaEOLinkNaLinha', async () => {
        render(
            <Grafico
                nome="Horas por cliente"
                rotulos={['Padaria', 'Oficina']}
                series={[{ nome: 'Horas', valores: [2, 1] }]}
                nomeDosItens="Cliente"
                rotuloNaAlternativa={(i) => <a href={`/clientes/${i}`}>{['Padaria', 'Oficina'][i]}</a>}
                colunas={[
                    { nome: 'Usado', valor: (i) => `${[2, 1][i]}h` },
                    { nome: 'Situação', valor: (i) => (i === 0 ? 'passou' : 'ok') },
                ]}
            />,
        )
        await userEvent.setup().click(screen.getByText('Ver os números'))
        expect(screen.getAllByRole('row').map((r) => r.textContent)).toEqual([
            'ClienteUsadoSituação',
            'Padaria2hpassou',
            'Oficina1hok',
        ])
        expect(screen.getByRole('rowheader', { name: 'Oficina' })).toContainElement(
            screen.getByRole('link', { name: 'Oficina' }),
        )
    })

    it('Grafico_SemMarcasEmNovoRender_NaoRecriaOGrafico', () => {
        const props = {
            nome: 'Horas',
            rotulos: ['a', 'b'],
            series: [{ nome: 'Horas', valores: [1, 2] }],
        }
        const { rerender } = render(<Grafico {...props} />)
        rerender(<Grafico {...props} />)
        rerender(<Grafico {...props} />)
        expect(graficos.criados).toHaveLength(1)
        expect(graficos.criados[0]!.destruido).toBe(false)
    })

    it('Grafico_PrefereMenosMovimento_MontaSemAnimacaoESemIssoUsaOPadrao', () => {
        const original = window.matchMedia
        const props = { nome: 'Horas', rotulos: ['a'], series: [{ nome: 'Horas', valores: [1] }] }
        try {
            window.matchMedia = vi.fn((consulta: string) => ({
                matches: consulta.includes('prefers-reduced-motion: reduce'),
            })) as unknown as typeof window.matchMedia
            const { unmount } = render(<Grafico {...props} />)
            expect((ativo().options as { animation?: unknown }).animation).toBe(false)
            unmount()

            window.matchMedia = vi.fn(() => ({ matches: false })) as unknown as typeof window.matchMedia
            render(<Grafico {...props} />)
            expect((ativo().options as { animation?: unknown }).animation).toBeUndefined()
        } finally {
            window.matchMedia = original
        }
    })

    it('Grafico_BarraClicavel_CursorDeMaoSobreABarraEPadraoFora', () => {
        render(<Consumo aoEscolher={vi.fn()} />)
        const opcoes = ativo().options as unknown as {
            onHover: (e: { native: { target: HTMLElement } }, el: unknown[]) => void
        }
        const alvo = document.createElement('canvas')
        opcoes.onHover({ native: { target: alvo } }, [{}])
        expect(alvo.style.cursor).toBe('pointer')
        opcoes.onHover({ native: { target: alvo } }, [])
        expect(alvo.style.cursor).toBe('')
    })

    it('Grafico_SemAoEscolher_SemCursorDeMao', () => {
        render(<Consumo />)
        expect((ativo().options as unknown as { onHover?: unknown }).onHover).toBeUndefined()
    })
})
