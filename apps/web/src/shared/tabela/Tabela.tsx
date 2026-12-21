import { useId, useRef, useState, useSyncExternalStore, type ReactNode } from 'react'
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
import type { Ordem } from '../listagens/ordem'
import { Marcador } from '../ui/Marcador'

/**
 * Tabela das listagens paginadas no servidor (ADR 0019, itens 1 e 2; design do F19, §1.2). Por dentro, o `Table` do
 * React Aria: uma grade (Tab entra e sai numa parada só; as setas andam pelas células e pelos controles delas). Não
 * ordena, não filtra nem pagina no navegador: a ordem e os filtros vêm de quem chama (do endereço) e voltam por
 * `aoOrdenar`. O invólucro faz o que a biblioteca não faz: a ordem de três estados, a marca de direção, a linha que se
 * expande (uma `Row` extra com uma `Cell` que ocupa todas as colunas) e o total anunciado fora da tabela.
 */

export type { Direcao, Ordem } from '../listagens/ordem'

/** Estado da linha que se expande, para o botão que a abre (`aria-expanded` e `aria-controls`). */
export type LinhaAberta = { aberta: boolean; alternar: () => void; controla: string }

export type ColunaTabela<T> = {
    id: string
    rotulo: string
    /** Coluna que identifica a linha: não se esconde e é o cabeçalho da linha para o leitor de tela. */
    fixa?: boolean
    ordenavel?: boolean
    /**
     * Coluna secundária, que some em tela estreita e só aparece a partir desta largura (`sm`, 40rem; `md`, 48rem; `lg`,
     * 64rem; `xl`, 80rem, as do Tailwind), a menos que a pessoa a tenha mostrado em "Colunas" (F19-26). Com filtro ativo
     * e sem caber, entra no aviso de filtros em colunas escondidas (F19-13).
     */
    largura?: Largura
    /** Classes da célula e do cabeçalho. */
    classe?: string
    celula: (linha: T, linhaAberta: LinhaAberta) => ReactNode
    /**
     * Filtro no cabeçalho: `resumo` é o valor ativo em texto ("Alta"), ou nada sem filtro; `rotulo` é o que o botão diz
     * depois de "Filtrar" quando o filtro não é a própria coluna ("Projeto por cliente"; padrão, o rótulo da coluna).
     */
    filtro?: { resumo?: string; rotulo?: string; conteudo: (fechar: () => void) => ReactNode }
}

export type Largura = 'sm' | 'md' | 'lg' | 'xl'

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
    /**
     * Página atual e quantidade de páginas: com mais de uma, o leitor de tela ouve também a página (", página 2 de 3")
     * junto do total, então trocar de página é anunciado como ordenar e filtrar (F19-90). Na tela, a `Paginacao` já diz.
     */
    pagina?: { atual: number; de: number }
    vazio: ReactNode
    /** Colunas que a pessoa escondeu em "Colunas" (a fixa nunca). */
    ocultas?: string[]
    /** Colunas secundárias que a pessoa mostrou em "Colunas": aparecem em qualquer largura (F19-26). */
    mostradas?: string[]
    /** Com ele, o botão "Colunas" aparece; recebe a escolha nova (`shared/tabela/colunasEscolhidas`). */
    aoMudarOcultas?: (ocultas: string[], mostradas: string[]) => void
    /** "Restaurar colunas", dentro de "Colunas": volta às colunas padrão da listagem (F19-22). */
    restaurarColunas?: () => void
    /** "Exportar CSV", depois de "Colunas" e antes da tabela (F19-87; `shared/tabela/exportacao`). */
    exportar?: { aoExportar: () => void; exportando: boolean }
    /** Conteúdo da linha aberta (Detalhes), mostrado numa linha logo abaixo dela. */
    detalhes?: (linha: T) => ReactNode
    /**
     * Tira todos os filtros (os de coluna e os de cima; a aba e a ordem ficam, F19-14). Quem chama só o passa com algum
     * filtro ativo: o botão "Limpar filtros" aparece com ele (F19-11).
     */
    limparFiltros?: () => void
    /** Linha aberta no painel lateral, em destaque (`data-atual`). */
    linhaAtual?: string
}

/** Classes das colunas secundárias, por largura (literais, para o Tailwind as achar). */
const CLASSE_LARGURA: Record<Largura, string> = {
    sm: 'hidden sm:table-cell',
    md: 'hidden md:table-cell',
    lg: 'hidden lg:table-cell',
    xl: 'hidden xl:table-cell',
}
const CONSULTA_LARGURA: Record<Largura, string> = {
    sm: '(min-width: 40rem)',
    md: '(min-width: 48rem)',
    lg: '(min-width: 64rem)',
    xl: '(min-width: 80rem)',
}

/** Quais larguras cabem agora (sem `matchMedia`, como no jsdom, tudo cabe). */
function cabeAgora(): string {
    const cabe = (l: Largura) =>
        typeof window === 'undefined' ? true : (window.matchMedia?.(CONSULTA_LARGURA[l])?.matches ?? true)
    return (Object.keys(CONSULTA_LARGURA) as Largura[]).filter(cabe).join(',')
}

function assinarLargura(avisar: () => void) {
    if (typeof window === 'undefined' || !window.matchMedia) return () => {}
    const consultas = Object.values(CONSULTA_LARGURA).map((c) => window.matchMedia(c))
    for (const c of consultas) c?.addEventListener?.('change', avisar)
    return () => {
        for (const c of consultas) c?.removeEventListener?.('change', avisar)
    }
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
    pagina,
    vazio,
    ocultas = [],
    mostradas = [],
    aoMudarOcultas,
    restaurarColunas,
    exportar,
    detalhes,
    limparFiltros,
    linhaAtual,
}: PropsTabela<T>) {
    const prefixo = useId()
    const [abertas, setAbertas] = useState<ReadonlySet<string>>(new Set())
    const grade = useRef<HTMLTableElement>(null)
    const cabem = useSyncExternalStore(assinarLargura, cabeAgora, () => 'sm,md,lg,xl')
    const visiveis = colunas.filter((c) => c.fixa || !ocultas.includes(c.id))
    // A secundária que a pessoa mostrou aparece em qualquer largura; as outras, só a partir da largura delas.
    const cabe = (c: ColunaTabela<T>) => !c.largura || mostradas.includes(c.id) || cabem.split(',').includes(c.largura)
    const aVista = (c: ColunaTabela<T>) => visiveis.includes(c) && cabe(c)
    // Filtro ativo em coluna que não está à vista, por escolha (Colunas) ou por largura (F19-13).
    const filtradasEscondidas = colunas.filter((c) => c.filtro?.resumo && !aVista(c))
    const classes = (c: ColunaTabela<T>) =>
        `${c.largura && !mostradas.includes(c.id) ? CLASSE_LARGURA[c.largura] : ''} ${c.classe ?? ''}`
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
                {/* O total muda junto com a ordem, os filtros e a página, e o leitor de tela o ouve sem sair do controle (F19-90). */}
                <p aria-live="polite">
                    {total}
                    {pagina && pagina.de > 1 && (
                        <span className="sr-only">
                            , página {pagina.atual} de {pagina.de}
                        </span>
                    )}
                </p>
                <div className="flex flex-wrap items-center gap-3">
                    {limparFiltros && (
                        <Button
                            // O botão some com os filtros: o foco vai para a tabela, sem se perder no fim da página.
                            onPress={() => {
                                limparFiltros()
                                grade.current?.focus()
                            }}
                            className={`rounded-couro px-1 text-sm font-semibold text-acento-texto underline-offset-4 hover:underline ${FOCO}`}
                        >
                            Limpar filtros
                        </Button>
                    )}
                    {aoMudarOcultas && (
                        <MenuColunas
                            colunas={colunas}
                            aVista={aVista}
                            aoMudar={(c, ver) =>
                                ver
                                    ? aoMudarOcultas(
                                          ocultas.filter((id) => id !== c.id),
                                          // Marcar a secundária a mostra também em tela estreita (F19-26).
                                          c.largura && !mostradas.includes(c.id) ? [...mostradas, c.id] : mostradas,
                                      )
                                    : aoMudarOcultas(
                                          [...ocultas, c.id],
                                          mostradas.filter((id) => id !== c.id),
                                      )
                            }
                            restaurar={restaurarColunas}
                        />
                    )}
                    {exportar && (
                        <Button
                            isPending={exportar.exportando}
                            onPress={exportar.aoExportar}
                            className={`${BOTAO_BARRA} data-[pending]:cursor-wait data-[pending]:opacity-70`}
                        >
                            Exportar CSV
                        </Button>
                    )}
                </div>
            </div>
            {filtradasEscondidas.length > 0 && (
                <p className="text-sm text-suave">
                    Filtros em colunas escondidas:{' '}
                    {filtradasEscondidas.map((c) => `${c.rotulo} (${c.filtro?.resumo})`).join(', ')}
                </p>
            )}
            <div className="overflow-x-auto rounded-couro border border-linha bg-superficie">
                <Table
                    ref={grade}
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
                                className={`px-4 py-2.5 font-semibold whitespace-nowrap data-[allows-sorting]:cursor-pointer ${FOCO} data-[focus-visible]:ring-inset ${classes(c)}`}
                            >
                                {({ sortDirection }) => (
                                    <span className="inline-flex items-center gap-1.5">
                                        <span>{c.rotulo}</span>
                                        {c.ordenavel && <MarcaOrdem direcao={sortDirection} />}
                                        {c.filtro && (
                                            <FiltroColuna
                                                rotulo={c.filtro.rotulo ?? c.rotulo}
                                                resumo={c.filtro.resumo}
                                                conteudo={c.filtro.conteudo}
                                            />
                                        )}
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
                                    data-atual={id === linhaAtual || undefined}
                                    className={`border-b border-linha hover:bg-trilho/50 data-[atual]:bg-acento-suave/60 ${FOCO} data-[focus-visible]:ring-inset`}
                                >
                                    {visiveis.map((c) => (
                                        <Cell key={c.id} className={`${CELULA} ${classes(c)}`}>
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

const BOTAO_BARRA = `rounded-couro border border-linha bg-superficie px-3 py-1.5 text-sm text-tinta hover:bg-trilho ${FOCO}`

/**
 * "Colunas": um `Marcador` por coluna, marcado quando a coluna está à vista agora (escolha e largura). A fixa aparece
 * marcada e indisponível, com o motivo no texto (F19-21). "Restaurar colunas" volta ao padrão da listagem (F19-22).
 */
function MenuColunas<T>({
    colunas,
    aVista,
    aoMudar,
    restaurar,
}: {
    colunas: ColunaTabela<T>[]
    aVista: (c: ColunaTabela<T>) => boolean
    aoMudar: (coluna: ColunaTabela<T>, ver: boolean) => void
    restaurar?: () => void
}) {
    return (
        <DialogTrigger>
            <Button className={BOTAO_BARRA}>Colunas</Button>
            <Popover
                placement="bottom end"
                className="min-w-56 rounded-couro border border-linha bg-superficie p-3 text-tinta shadow-lg"
            >
                <Dialog aria-label="Colunas" className="flex flex-col gap-2 outline-none">
                    {colunas.map((c) => (
                        <Marcador
                            key={c.id}
                            valor={Boolean(c.fixa) || aVista(c)}
                            isDisabled={c.fixa}
                            aoMudar={(ver) => aoMudar(c, ver)}
                        >
                            {c.rotulo}
                            {c.fixa && <span className="text-suave"> (sempre visível)</span>}
                        </Marcador>
                    ))}
                    {restaurar && (
                        <Button
                            onPress={restaurar}
                            className={`mt-1 self-start rounded-couro px-1 text-sm font-semibold text-acento-texto underline-offset-4 hover:underline ${FOCO}`}
                        >
                            Restaurar colunas
                        </Button>
                    )}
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
