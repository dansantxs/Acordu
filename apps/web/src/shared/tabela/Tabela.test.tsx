import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { Tabela, type ColunaTabela, type Ordem } from './Tabela'

type Linha = { id: string; nome: string; prioridade: string }

const LINHAS: Linha[] = [
    { id: 'a', nome: 'Arte', prioridade: 'Alta' },
    { id: 'b', nome: 'Banco', prioridade: 'Baixa' },
]

function Exemplo({ linhas = LINHAS, filtro }: { linhas?: Linha[]; filtro?: string }) {
    const [ordem, setOrdem] = useState<Ordem | null>(null)
    const [ocultas, setOcultas] = useState<string[]>([])
    const colunas: ColunaTabela<Linha>[] = [
        {
            id: 'nome',
            rotulo: 'Projeto',
            fixa: true,
            ordenavel: true,
            celula: (l, { aberta, alternar, controla }) => (
                <button
                    type="button"
                    aria-expanded={aberta}
                    aria-controls={aberta ? controla : undefined}
                    onClick={alternar}
                >
                    {l.nome}
                </button>
            ),
        },
        {
            id: 'prioridade',
            rotulo: 'Prioridade',
            ordenavel: true,
            celula: (l) => l.prioridade,
            filtro: { resumo: filtro, conteudo: () => <p>Campo do filtro</p> },
        },
    ]
    return (
        <>
            <Tabela
                nome="Projetos"
                colunas={colunas}
                linhas={linhas}
                chave="id"
                ordem={ordem}
                aoOrdenar={setOrdem}
                total={`${linhas.length} projetos`}
                vazio="Nenhum projeto aqui"
                ocultas={ocultas}
                aoMudarOcultas={setOcultas}
                detalhes={(l) => <p>Detalhes da {l.nome}</p>}
            />
            <p data-testid="ordem">{ordem ? `${ordem.coluna} ${ordem.direcao}` : 'padrão'}</p>
        </>
    )
}

const cabecalho = (nome: string) => screen.getByRole('columnheader', { name: new RegExp(`^${nome}`) })

// Critério 4 do D1 (design do F19): a tabela não registra aviso nem erro no console.
let console_: ReturnType<typeof vi.spyOn>[] = []
beforeEach(() => {
    console_ = [vi.spyOn(console, 'warn'), vi.spyOn(console, 'error')]
})
afterEach(() => {
    for (const espiao of console_) {
        expect(espiao).not.toHaveBeenCalled()
        espiao.mockRestore()
    }
})

describe('tabela de listagem (invólucro do Table do React Aria)', () => {
    it('Tabela_TresCliquesNoCabecalho_OrdenaCrescenteDecrescenteEVoltaAoPadrao', async () => {
        render(<Exemplo />)
        const usuario = userEvent.setup()
        expect(screen.getByRole('grid', { name: 'Projetos' })).toBeInTheDocument()
        expect(screen.getByText('2 projetos')).toHaveAttribute('aria-live', 'polite')

        const projeto = cabecalho('Projeto')
        expect(projeto).toHaveAttribute('aria-sort', 'none')
        await usuario.click(projeto)
        expect(screen.getByTestId('ordem')).toHaveTextContent('nome asc')
        expect(cabecalho('Projeto')).toHaveAttribute('aria-sort', 'ascending')
        await usuario.click(cabecalho('Projeto'))
        expect(screen.getByTestId('ordem')).toHaveTextContent('nome desc')
        expect(cabecalho('Projeto')).toHaveAttribute('aria-sort', 'descending')
        await usuario.click(cabecalho('Projeto'))
        expect(screen.getByTestId('ordem')).toHaveTextContent('padrão')
        expect(cabecalho('Projeto')).toHaveAttribute('aria-sort', 'none')
    })

    it('Tabela_TecladoNaGrade_EnterEEspacoOrdenamESetaChegaAoFiltroSemOrdenar', async () => {
        render(<Exemplo filtro="Alta" />)
        const usuario = userEvent.setup()
        await usuario.tab()
        expect(screen.getByRole('button', { name: 'Colunas' })).toHaveFocus()
        // Grade: Tab entra na tabela pela primeira linha; as setas andam pelas células e pelos cabeçalhos.
        await usuario.tab()
        expect(screen.getAllByRole('row')[1]).toHaveFocus()
        await usuario.keyboard('{ArrowUp}')
        expect(cabecalho('Projeto')).toHaveFocus()
        await usuario.keyboard('{Enter}')
        expect(screen.getByTestId('ordem')).toHaveTextContent('nome asc')
        await usuario.keyboard(' ')
        expect(screen.getByTestId('ordem')).toHaveTextContent('nome desc')
        await usuario.keyboard('{Enter}')
        expect(screen.getByTestId('ordem')).toHaveTextContent('padrão')

        await usuario.keyboard('{ArrowRight}')
        expect(cabecalho('Prioridade')).toHaveFocus()
        await usuario.keyboard('{ArrowRight}')
        const filtro = screen.getByRole('button', { name: 'Filtrar Prioridade, filtrado: Alta' })
        expect(filtro).toHaveFocus()
        await usuario.keyboard('{Enter}')
        expect(await screen.findByRole('dialog', { name: 'Filtrar Prioridade' })).toBeInTheDocument()
        await usuario.keyboard('{Escape}')
        await waitFor(() => expect(filtro).toHaveFocus())
        expect(screen.getByTestId('ordem')).toHaveTextContent('padrão')

        // Grade: Tab sai da tabela numa parada só.
        await usuario.tab()
        expect(screen.getByRole('grid', { name: 'Projetos' })).not.toContainElement(
            document.activeElement as HTMLElement,
        )
    })

    it('Tabela_BotaoDeFiltroNoCabecalho_AbrePopoverSemOrdenarEEscVoltaAoBotao', async () => {
        render(<Exemplo filtro="Alta" />)
        const usuario = userEvent.setup()
        await usuario.click(screen.getByRole('button', { name: 'Filtrar Prioridade, filtrado: Alta' }))
        expect(await screen.findByRole('dialog', { name: 'Filtrar Prioridade' })).toHaveTextContent('Campo do filtro')
        await usuario.keyboard('{Escape}')
        await waitFor(() =>
            expect(screen.getByRole('button', { name: 'Filtrar Prioridade, filtrado: Alta' })).toHaveFocus(),
        )
        expect(screen.getByTestId('ordem')).toHaveTextContent('padrão')
        expect(cabecalho('Prioridade')).toHaveAttribute('aria-sort', 'none')
    })

    it('Tabela_ColunaEscondidaComFiltro_AvisaAcimaDaTabelaEAFixaNaoSeEsconde', async () => {
        render(<Exemplo filtro="Alta" />)
        const usuario = userEvent.setup()
        await usuario.click(screen.getByRole('button', { name: 'Colunas' }))
        const menu = await screen.findByRole('dialog', { name: 'Colunas' })
        expect(within(menu).getByRole('checkbox', { name: /^Projeto.*sempre visível/ })).toBeDisabled()
        await usuario.click(within(menu).getByRole('checkbox', { name: 'Prioridade' }))
        await usuario.keyboard('{Escape}')
        expect(screen.queryByRole('columnheader', { name: /^Prioridade/ })).not.toBeInTheDocument()
        expect(screen.getByText('Filtros em colunas escondidas: Prioridade (Alta)')).toBeInTheDocument()
    })

    it('Tabela_DetalhesDaLinha_AbremNumaLinhaAbaixoQueOcupaTodasAsColunas', async () => {
        render(<Exemplo />)
        const usuario = userEvent.setup()
        const arte = screen.getByRole('button', { name: 'Arte' })
        expect(screen.getAllByRole('row')).toHaveLength(3)
        await usuario.click(arte)
        expect(arte).toHaveAttribute('aria-expanded', 'true')
        const detalhes = screen.getByText('Detalhes da Arte')
        expect(arte).toHaveAttribute('aria-controls', detalhes.parentElement!.id)
        const linhas = screen.getAllByRole('row')
        expect(linhas).toHaveLength(4)
        expect(linhas[2]).toContainElement(detalhes)
        expect(detalhes.closest('td')).toHaveAttribute('colspan', '2')
        await usuario.click(arte)
        expect(screen.queryByText('Detalhes da Arte')).not.toBeInTheDocument()
        expect(arte).toHaveFocus()
    })

    it('Tabela_ListaVazia_MostraOEstadoVazioDentroDaTabela', () => {
        render(<Exemplo linhas={[]} />)
        expect(within(screen.getByRole('grid', { name: 'Projetos' })).getByText('Nenhum projeto aqui')).toBeVisible()
        expect(screen.getByText('0 projetos')).toBeInTheDocument()
    })
})

/** Filtro de Prioridade com estado, "Limpar filtros" e a coluna secundária (some abaixo de `md`). */
function ComFiltro({ largura }: { largura?: 'md' | 'lg' | 'xl' }) {
    const [filtro, setFiltro] = useState<string | undefined>('Alta')
    const [ocultas, setOcultas] = useState<string[]>([])
    const colunas: ColunaTabela<Linha>[] = [
        { id: 'nome', rotulo: 'Projeto', fixa: true, celula: (l) => l.nome },
        {
            id: 'prioridade',
            rotulo: 'Prioridade',
            largura,
            celula: (l) => l.prioridade,
            filtro: { resumo: filtro, conteudo: () => <p>Campo do filtro</p> },
        },
    ]
    return (
        <Tabela
            nome="Projetos"
            colunas={colunas}
            linhas={LINHAS}
            chave="id"
            ordem={null}
            aoOrdenar={() => {}}
            total="2 projetos"
            vazio="Nenhum projeto aqui"
            ocultas={ocultas}
            aoMudarOcultas={setOcultas}
            limparFiltros={filtro ? () => setFiltro(undefined) : undefined}
        />
    )
}

describe('F19-13: filtro em coluna escondida', () => {
    afterEach(() => {
        Reflect.deleteProperty(window, 'matchMedia')
    })

    it('Tabela_FiltroEmColunaEscondidaPelaPessoa_AvisaAcimaDaTabelaELimparFiltrosTira', async () => {
        render(<ComFiltro />)
        const usuario = userEvent.setup()
        expect(screen.queryByText(/Filtros em colunas escondidas/)).not.toBeInTheDocument()
        await usuario.click(screen.getByRole('button', { name: 'Colunas' }))
        await usuario.click(
            within(await screen.findByRole('dialog', { name: 'Colunas' })).getByRole('checkbox', {
                name: 'Prioridade',
            }),
        )
        await usuario.keyboard('{Escape}')
        // O filtro continua valendo (o resumo não muda) e a tela diz que está numa coluna escondida.
        expect(screen.getByText('Filtros em colunas escondidas: Prioridade (Alta)')).toBeVisible()
        await usuario.click(screen.getByRole('button', { name: 'Limpar filtros' }))
        expect(screen.queryByText(/Filtros em colunas escondidas/)).not.toBeInTheDocument()
        expect(screen.queryByRole('button', { name: 'Limpar filtros' })).not.toBeInTheDocument()
        expect(screen.getByRole('grid', { name: 'Projetos' })).toContainElement(document.activeElement as HTMLElement)
    })

    it('Tabela_FiltroEmColunaQueNaoCabeNaLargura_AvisaAcimaDaTabela', () => {
        // Tela estreita: nada a partir de 48rem cabe.
        window.matchMedia = vi.fn((consulta: string) => ({
            matches: false,
            media: consulta,
            addEventListener: () => {},
            removeEventListener: () => {},
        })) as unknown as typeof window.matchMedia
        render(<ComFiltro largura="md" />)
        expect(screen.getByText('Filtros em colunas escondidas: Prioridade (Alta)')).toBeVisible()
        expect(cabecalho('Prioridade')).toHaveClass('hidden', 'md:table-cell')
    })

    it('Tabela_LarguraDe70rem_ColunaLgAparecePassaEXlFicaEscondidaComAviso', () => {
        // Tela de 70rem: cabe até `lg` (64rem), não cabe `xl` (80rem).
        const larguraRem = 70
        window.matchMedia = vi.fn((consulta: string) => ({
            matches: larguraRem >= Number(/min-width:\s*([\d.]+)rem/.exec(consulta)![1]),
            media: consulta,
            addEventListener: () => {},
            removeEventListener: () => {},
        })) as unknown as typeof window.matchMedia

        const { unmount } = render(<ComFiltro largura="lg" />)
        expect(cabecalho('Prioridade')).toHaveClass('hidden', 'lg:table-cell')
        expect(screen.queryByText(/Filtros em colunas escondidas/)).not.toBeInTheDocument()
        unmount()

        render(<ComFiltro largura="xl" />)
        expect(cabecalho('Prioridade')).toHaveClass('hidden', 'xl:table-cell')
        expect(screen.getByText('Filtros em colunas escondidas: Prioridade (Alta)')).toBeVisible()
    })

    it('Tabela_FiltroEmColunaSecundariaQueCabe_SemAviso', () => {
        window.matchMedia = vi.fn((consulta: string) => ({
            matches: true,
            media: consulta,
            addEventListener: () => {},
            removeEventListener: () => {},
        })) as unknown as typeof window.matchMedia
        render(<ComFiltro largura="md" />)
        expect(screen.queryByText(/Filtros em colunas escondidas/)).not.toBeInTheDocument()
        expect(screen.getByRole('button', { name: 'Limpar filtros' })).toBeInTheDocument()
    })
})

describe('F19-84: sem folha de tema de biblioteca', () => {
    it('FontesDoApp_QualquerArquivo_NaoImportaFolhaDeEstiloDeBiblioteca', () => {
        const fontes = import.meta.glob<string>(['/src/**/*.{ts,tsx,css}', '!/src/**/*.test.tsx'], {
            query: '?raw',
            import: 'default',
            eager: true,
        })
        // Só o CSS do próprio app (estilos.css, tokens) e as fontes: nenhum `.css` de pacote de componentes ou gráficos.
        const proibido =
            /import\s+['"](?!@fontsource-variable\/|\.{1,2}\/|@\/)[^'"]+\.css['"]|(react-aria|chart\.js)[^'"]*\.css/
        expect(Object.keys(fontes).length).toBeGreaterThan(100)
        expect(Object.keys(fontes).filter((f) => proibido.test(fontes[f]!))).toEqual([])
    })
})
