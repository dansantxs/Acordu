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
            celula: (l, { aberta, alternar }) => (
                <button type="button" aria-expanded={aberta} onClick={alternar}>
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

describe('tabela de listagem (invólucro do DataTable)', () => {
    it('tem nome, anuncia o total e ordena em três estados pelo cabeçalho', async () => {
        render(<Exemplo />)
        const usuario = userEvent.setup()
        expect(screen.getByRole('table', { name: 'Projetos' })).toBeInTheDocument()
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

    it('o botão de filtro no cabeçalho abre o popover sem ordenar a coluna', async () => {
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

    it('"Colunas" esconde a coluna e avisa o filtro que ficou nela; a coluna fixa não se esconde', async () => {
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

    it('abre e fecha a linha com os detalhes', async () => {
        render(<Exemplo />)
        const usuario = userEvent.setup()
        const arte = screen.getByRole('button', { name: 'Arte' })
        await usuario.click(arte)
        expect(arte).toHaveAttribute('aria-expanded', 'true')
        expect(screen.getByText('Detalhes da Arte')).toBeInTheDocument()
        await usuario.click(arte)
        expect(screen.queryByText('Detalhes da Arte')).not.toBeInTheDocument()
    })

    it('mostra o estado vazio dentro da tabela', () => {
        render(<Exemplo linhas={[]} />)
        expect(within(screen.getByRole('table', { name: 'Projetos' })).getByText('Nenhum projeto aqui')).toBeVisible()
        expect(screen.getByText('0 projetos')).toBeInTheDocument()
    })
})

describe('F19-84: sem folha de tema de biblioteca', () => {
    it('nenhum arquivo do app importa folha de estilo do PrimeReact nem do Chart.js', () => {
        const fontes = import.meta.glob<string>(['/src/**/*.{ts,tsx,css}', '!/src/**/*.test.tsx'], {
            query: '?raw',
            import: 'default',
            eager: true,
        })
        const proibido = /(primereact|chart\.js)[^'"]*\.css|primereact\/resources/
        expect(Object.keys(fontes).length).toBeGreaterThan(100)
        expect(Object.keys(fontes).filter((f) => proibido.test(fontes[f]!))).toEqual([])
    })
})
