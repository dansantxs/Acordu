import { PrimeReactProvider } from 'primereact/api'
import { Column } from 'primereact/column'
import { DataTable, type DataTableExpandedRows, type DataTableValueArray } from 'primereact/datatable'
import { useState, type ReactNode } from 'react'
import { Button, Dialog, DialogTrigger, Popover } from 'react-aria-components'
import { Marcador } from '../ui/Marcador'
import { ptTabela } from './passthrough'

/**
 * Tabela das listagens paginadas no servidor (ADR 0019; design do F19, §1.2). Por dentro, o `DataTable` do PrimeReact
 * sem estilo e em modo `lazy`: não ordena, não filtra nem pagina no navegador. A ordem e os filtros vêm de quem chama
 * (do endereço) e voltam por `aoOrdenar`; filtro de coluna e "Colunas" são *popovers* do React Aria no cabeçalho.
 */

export type Direcao = 'asc' | 'desc'
export type Ordem = { coluna: string; direcao: Direcao }

export type ColunaTabela<T> = {
    id: string
    rotulo: string
    /** Coluna que identifica a linha: não se esconde. */
    fixa?: boolean
    ordenavel?: boolean
    /** Classes da célula e do cabeçalho (ex.: `hidden md:table-cell`, a coluna secundária que some em tela estreita). */
    classe?: string
    celula: (linha: T, linhaAberta: { aberta: boolean; alternar: () => void }) => ReactNode
    /** Filtro no cabeçalho: `resumo` é o valor ativo em texto ("Alta"), ou nada sem filtro. */
    filtro?: { resumo?: string; conteudo: (fechar: () => void) => ReactNode }
}

export type PropsTabela<T> = {
    /** Nome da tabela para o leitor de tela. */
    nome: string
    colunas: ColunaTabela<T>[]
    linhas: T[]
    /** Campo que identifica a linha (chave do React e da linha aberta). */
    chave: keyof T & string
    ordem: Ordem | null
    aoOrdenar: (ordem: Ordem | null) => void
    /** Total anunciado ("42 projetos"), numa região viva fora da tabela. */
    total: string
    vazio: ReactNode
    ocultas?: string[]
    aoMudarOcultas?: (ocultas: string[]) => void
    /** Conteúdo da linha aberta (Detalhes), mostrado abaixo dela. */
    detalhes?: (linha: T) => ReactNode
}

const ORDEM_PRIME: Record<Direcao, 1 | -1> = { asc: 1, desc: -1 }

export function Tabela<T extends Record<string, unknown>>({
    nome,
    colunas,
    linhas,
    chave,
    ordem,
    aoOrdenar,
    total,
    vazio,
    ocultas = [],
    aoMudarOcultas,
    detalhes,
}: PropsTabela<T>) {
    const [abertas, setAbertas] = useState<DataTableExpandedRows>({})
    const visiveis = colunas.filter((c) => c.fixa || !ocultas.includes(c.id))
    const filtradasEscondidas = colunas.filter((c) => !visiveis.includes(c) && c.filtro?.resumo)
    const alternar = (id: string) =>
        setAbertas(({ [id]: aberta, ...resto }) => (aberta ? resto : { ...resto, [id]: true }))

    return (
        <PrimeReactProvider value={{ unstyled: true, ripple: false }}>
            <div className="flex flex-col gap-2">
                <div className="flex flex-wrap items-center justify-between gap-3 text-sm text-suave">
                    <p aria-live="polite">{total}</p>
                    {aoMudarOcultas && <MenuColunas colunas={colunas} ocultas={ocultas} aoMudar={aoMudarOcultas} />}
                </div>
                {filtradasEscondidas.length > 0 && (
                    <p className="text-sm text-suave">
                        Filtros em colunas escondidas:{' '}
                        {filtradasEscondidas.map((c) => `${c.rotulo} (${c.filtro?.resumo})`).join(', ')}
                    </p>
                )}
                <DataTable
                    value={linhas as DataTableValueArray}
                    dataKey={chave}
                    lazy
                    removableSort
                    sortMode="single"
                    sortField={ordem?.coluna}
                    sortOrder={ordem ? ORDEM_PRIME[ordem.direcao] : 0}
                    onSort={(e) =>
                        aoOrdenar(
                            e.sortOrder ? { coluna: e.sortField, direcao: e.sortOrder > 0 ? 'asc' : 'desc' } : null,
                        )
                    }
                    sortIcon={({ sorted, sortOrder }) => <MarcaOrdem direcao={sorted ? sortOrder : 0} />}
                    expandedRows={abertas}
                    rowExpansionTemplate={detalhes ? (linha: T) => detalhes(linha) : undefined}
                    emptyMessage={vazio}
                    pt={{ ...ptTabela, table: { ...ptTabela.table, 'aria-label': nome } }}
                >
                    {visiveis.map((c) => (
                        <Column
                            key={c.id}
                            field={c.id}
                            sortable={c.ordenavel}
                            header={<Cabecalho coluna={c} />}
                            headerClassName={c.classe}
                            bodyClassName={c.classe}
                            body={(linha: T) => {
                                const id = String(linha[chave])
                                return c.celula(linha, { aberta: Boolean(abertas[id]), alternar: () => alternar(id) })
                            }}
                        />
                    ))}
                </DataTable>
            </div>
        </PrimeReactProvider>
    )
}

function Cabecalho<T>({ coluna }: { coluna: ColunaTabela<T> }) {
    if (!coluna.filtro) return <span>{coluna.rotulo}</span>
    const { resumo, conteudo } = coluna.filtro
    return (
        <span className="inline-flex items-center gap-1.5">
            <span>{coluna.rotulo}</span>
            {/* O clique no filtro não chega ao <th>, que ordenaria (ADR 0019, riscos; design do F19, R2). */}
            <span onClick={(e) => e.stopPropagation()}>
                <DialogTrigger>
                    <Button
                        aria-label={`Filtrar ${coluna.rotulo}${resumo ? `, filtrado: ${resumo}` : ''}`}
                        className="inline-flex items-center gap-1 rounded-couro px-1 font-normal text-suave hover:bg-trilho data-[focus-visible]:ring-2 data-[focus-visible]:ring-acento data-[focus-visible]:outline-none"
                    >
                        <IconeFiltro ativo={Boolean(resumo)} />
                        {resumo && <span className="text-acento-texto">{resumo}</span>}
                    </Button>
                    <Popover
                        placement="bottom start"
                        className="min-w-56 rounded-couro border border-linha bg-superficie p-3 text-sm text-tinta shadow-lg"
                    >
                        <Dialog aria-label={`Filtrar ${coluna.rotulo}`} className="outline-none">
                            {({ close }) => conteudo(close)}
                        </Dialog>
                    </Popover>
                </DialogTrigger>
            </span>
        </span>
    )
}

function MenuColunas<T>({
    colunas,
    ocultas,
    aoMudar,
}: {
    colunas: ColunaTabela<T>[]
    ocultas: string[]
    aoMudar: (ocultas: string[]) => void
}) {
    return (
        <DialogTrigger>
            <Button className="rounded-couro border border-linha bg-superficie px-3 py-1.5 text-sm text-tinta hover:bg-trilho data-[focus-visible]:ring-2 data-[focus-visible]:ring-acento data-[focus-visible]:outline-none">
                Colunas
            </Button>
            <Popover
                placement="bottom end"
                className="min-w-56 rounded-couro border border-linha bg-superficie p-3 text-tinta shadow-lg"
            >
                <Dialog aria-label="Colunas" className="flex flex-col gap-2 outline-none">
                    {colunas.map((c) => (
                        <Marcador
                            key={c.id}
                            valor={c.fixa || !ocultas.includes(c.id)}
                            isDisabled={c.fixa}
                            aoMudar={(ver) => aoMudar(ver ? ocultas.filter((id) => id !== c.id) : [...ocultas, c.id])}
                        >
                            {c.rotulo}
                            {c.fixa && <span className="text-suave"> (sempre visível)</span>}
                        </Marcador>
                    ))}
                </Dialog>
            </Popover>
        </DialogTrigger>
    )
}

/** Marca de direção da ordem; a direção para o leitor de tela é o `aria-sort` do cabeçalho. */
function MarcaOrdem({ direcao }: { direcao: number | null | undefined }) {
    const caminho =
        direcao === 1 ? 'M12 19V5m-6 6 6-6 6 6' : direcao === -1 ? 'M12 5v14m6-6-6 6-6-6' : 'M8 9l4-4 4 4M8 15l4 4 4-4'
    return (
        <svg
            viewBox="0 0 24 24"
            fill="none"
            stroke="currentColor"
            strokeWidth={1.8}
            strokeLinecap="round"
            strokeLinejoin="round"
            aria-hidden="true"
            className={`size-3.5 ${direcao ? 'text-acento-texto' : 'opacity-50'}`}
        >
            <path d={caminho} />
        </svg>
    )
}

function IconeFiltro({ ativo }: { ativo: boolean }) {
    return (
        <svg
            viewBox="0 0 24 24"
            fill={ativo ? 'currentColor' : 'none'}
            stroke="currentColor"
            strokeWidth={1.8}
            strokeLinejoin="round"
            aria-hidden="true"
            className={`size-3.5 ${ativo ? 'text-acento-texto' : ''}`}
        >
            <path d="M3 5h18l-7 8v6l-4 2v-8z" />
        </svg>
    )
}
