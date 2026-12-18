import { useId, useState, type ReactNode } from 'react'
import {
    Button,
    Cell,
    Column,
    Dialog,
    DialogTrigger,
    Popover,
    Row,
    Table,
    TableBody,
    TableHeader,
    type SortDescriptor,
} from 'react-aria-components'
import { Marcador } from '../ui/Marcador'

/**
 * Tabela das listagens paginadas no servidor (ADR 0019, itens 1 e 2; design do F19, §1.2). Por dentro, o `Table` do
 * React Aria: uma grade (Tab entra e sai numa parada só; as setas andam pelas células e pelos controles delas). Não
 * ordena, não filtra nem pagina no navegador: a ordem e os filtros vêm de quem chama (do endereço) e voltam por
 * `aoOrdenar`. O invólucro faz o que a biblioteca não faz: a ordem de três estados, a marca de direção, a linha que se
 * expande (uma `Row` extra com uma `Cell` que ocupa todas as colunas) e o total anunciado fora da tabela.
 */

export type Direcao = 'asc' | 'desc'
export type Ordem = { coluna: string; direcao: Direcao }

/** Estado da linha que se expande, para o botão que a abre (`aria-expanded` e `aria-controls`). */
export type LinhaAberta = { aberta: boolean; alternar: () => void; controla: string }

export type ColunaTabela<T> = {
    id: string
    rotulo: string
    /** Coluna que identifica a linha: não se esconde e é o cabeçalho da linha para o leitor de tela. */
    fixa?: boolean
    ordenavel?: boolean
    /** Classes da célula e do cabeçalho (ex.: `hidden md:table-cell`, a coluna secundária que some em tela estreita). */
    classe?: string
    celula: (linha: T, linhaAberta: LinhaAberta) => ReactNode
    /** Filtro no cabeçalho: `resumo` é o valor ativo em texto ("Alta"), ou nada sem filtro. */
    filtro?: { resumo?: string; conteudo: (fechar: () => void) => ReactNode }
}

export type PropsTabela<T> = {
    /** Nome da tabela para o leitor de tela. */
    nome: string
    colunas: ColunaTabela<T>[]
    linhas: T[]
    /** Campo que identifica a linha (chave da `Row` e da linha aberta). */
    chave: keyof T & string
    ordem: Ordem | null
    aoOrdenar: (ordem: Ordem | null) => void
    /** Total anunciado ("42 projetos"), numa região viva fora da tabela. */
    total: string
    vazio: ReactNode
    ocultas?: string[]
    aoMudarOcultas?: (ocultas: string[]) => void
    /** Conteúdo da linha aberta (Detalhes), mostrado numa linha logo abaixo dela. */
    detalhes?: (linha: T) => ReactNode
}

const FOCO = 'data-[focus-visible]:ring-2 data-[focus-visible]:ring-acento data-[focus-visible]:outline-none'
const CELULA = `px-4 py-2.5 align-top ${FOCO} data-[focus-visible]:ring-inset`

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
    const prefixo = useId()
    const [abertas, setAbertas] = useState<ReadonlySet<string>>(new Set())
    const visiveis = colunas.filter((c) => c.fixa || !ocultas.includes(c.id))
    const filtradasEscondidas = colunas.filter((c) => !visiveis.includes(c) && c.filtro?.resumo)
    const alternar = (id: string) =>
        setAbertas((atuais) => {
            const novas = new Set(atuais)
            if (!novas.delete(id)) novas.add(id)
            return novas
        })

    // Três estados (F19-02): a biblioteca alterna crescente e decrescente; na coluna que já está decrescente, o
    // invólucro volta à ordem padrão, que não marca coluna.
    const aoMudarOrdem = ({ column }: SortDescriptor) => {
        const coluna = String(column)
        if (ordem?.coluna !== coluna) aoOrdenar({ coluna, direcao: 'asc' })
        else aoOrdenar(ordem.direcao === 'asc' ? { coluna, direcao: 'desc' } : null)
    }

    return (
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
            <div className="overflow-x-auto rounded-couro border border-linha bg-superficie">
                <Table
                    aria-label={nome}
                    sortDescriptor={
                        ordem
                            ? { column: ordem.coluna, direction: ordem.direcao === 'asc' ? 'ascending' : 'descending' }
                            : undefined
                    }
                    onSortChange={aoMudarOrdem}
                    className="w-full text-sm"
                >
                    <TableHeader className="border-b border-linha text-left text-xs text-suave">
                        {visiveis.map((c) => (
                            <Column
                                key={c.id}
                                id={c.id}
                                isRowHeader={c.fixa}
                                allowsSorting={c.ordenavel}
                                // O cabeçalho recebe o foco (Enter e Espaço ordenam); a seta para a direita chega ao
                                // botão de filtro dentro dele.
                                focusMode="cell"
                                className={`px-4 py-2.5 font-semibold whitespace-nowrap data-[allows-sorting]:cursor-pointer ${FOCO} data-[focus-visible]:ring-inset ${c.classe ?? ''}`}
                            >
                                {({ sortDirection }) => (
                                    <span className="inline-flex items-center gap-1.5">
                                        <span>{c.rotulo}</span>
                                        {c.ordenavel && <MarcaOrdem direcao={sortDirection} />}
                                        {c.filtro && <FiltroColuna rotulo={c.rotulo} {...c.filtro} />}
                                    </span>
                                )}
                            </Column>
                        ))}
                    </TableHeader>
                    <TableBody
                        renderEmptyState={() => <div className="px-4 py-2.5 text-suave">{vazio}</div>}
                        className="[&>tr:last-child]:border-0"
                    >
                        {linhas.flatMap((linha) => {
                            const id = String(linha[chave])
                            const aberta = abertas.has(id)
                            const controla = `${prefixo}-detalhes-${id}`
                            const itens = [
                                <Row
                                    key={id}
                                    id={id}
                                    className={`border-b border-linha hover:bg-trilho/50 ${FOCO} data-[focus-visible]:ring-inset`}
                                >
                                    {visiveis.map((c) => (
                                        <Cell key={c.id} className={`${CELULA} ${c.classe ?? ''}`}>
                                            {c.celula(linha, { aberta, alternar: () => alternar(id), controla })}
                                        </Cell>
                                    ))}
                                </Row>,
                            ]
                            if (aberta && detalhes)
                                itens.push(
                                    <Row
                                        key={`${id}:detalhes`}
                                        id={`${id}:detalhes`}
                                        className={`border-b border-linha bg-trilho/40 ${FOCO} data-[focus-visible]:ring-inset`}
                                    >
                                        <Cell colSpan={visiveis.length} className={CELULA}>
                                            <div id={controla}>{detalhes(linha)}</div>
                                        </Cell>
                                    </Row>,
                                )
                            return itens
                        })}
                    </TableBody>
                </Table>
            </div>
        </div>
    )
}

/**
 * Ao fechar o *popover*, o React Aria devolve o foco a quem o abriu, mas avisa antes com este evento, e a grade o
 * intercepta para focar a célula (pensado para listas que reaproveitam linhas). O filtro para o aviso no próprio botão,
 * como o `FocusScope` do React Aria faz nos nós dele, e o foco volta ao botão (F19-88).
 */
const RESTAURAR_FOCO = 'react-aria-focus-scope-restore'
const pararAviso = (e: Event) => e.stopPropagation()

function FiltroColuna({
    rotulo,
    resumo,
    conteudo,
}: {
    rotulo: string
    resumo?: string
    conteudo: (fechar: () => void) => ReactNode
}) {
    // O `Button` do React Aria para o toque dentro dele: abrir o filtro não ordena a coluna (design do F19, R2).
    return (
        <DialogTrigger>
            <Button
                ref={(botao) => {
                    botao?.addEventListener(RESTAURAR_FOCO, pararAviso)
                    return () => botao?.removeEventListener(RESTAURAR_FOCO, pararAviso)
                }}
                aria-label={`Filtrar ${rotulo}${resumo ? `, filtrado: ${resumo}` : ''}`}
                className={`inline-flex items-center gap-1 rounded-couro px-1 font-normal text-suave hover:bg-trilho ${FOCO}`}
            >
                <IconeFiltro ativo={Boolean(resumo)} />
                {resumo && <span className="text-acento-texto">{resumo}</span>}
            </Button>
            <Popover
                placement="bottom start"
                className="min-w-56 rounded-couro border border-linha bg-superficie p-3 text-sm text-tinta shadow-lg"
            >
                <Dialog aria-label={`Filtrar ${rotulo}`} className="outline-none">
                    {({ close }) => conteudo(close)}
                </Dialog>
            </Popover>
        </DialogTrigger>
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
            <Button
                className={`rounded-couro border border-linha bg-superficie px-3 py-1.5 text-sm text-tinta hover:bg-trilho ${FOCO}`}
            >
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

/**
 * Marca de direção da ordem pelo desenho da seta, não só pela cor (F19-03); para o leitor de tela, a direção é o
 * `aria-sort` do cabeçalho.
 */
function MarcaOrdem({ direcao }: { direcao: 'ascending' | 'descending' | undefined }) {
    const caminho =
        direcao === 'ascending'
            ? 'M12 19V5m-6 6 6-6 6 6'
            : direcao === 'descending'
              ? 'M12 5v14m6-6-6 6-6-6'
              : 'M8 9l4-4 4 4M8 15l4 4 4-4'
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
