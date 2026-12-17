import type { DataTablePassThroughOptions } from 'primereact/datatable'

/**
 * Visual do `DataTable` sem estilo (ADR 0019, item 2): só classes dos tokens (`shared/tema/tokens.css`), as mesmas das
 * tabelas escritas à mão (tarefas, triagem). Nenhuma cor nem medida fixa; o anel de foco do cabeçalho é o de
 * `shared/ui` (`ring-2 ring-acento`).
 */
export const ptTabela: DataTablePassThroughOptions = {
    root: { className: 'overflow-x-auto rounded-couro border border-linha bg-superficie' },
    header: { className: 'flex flex-wrap items-center justify-between gap-3 border-b border-linha px-4 py-2.5' },
    table: { className: 'w-full text-sm' },
    thead: { className: 'border-b border-linha text-left text-xs text-suave' },
    bodyRow: { className: 'border-b border-linha last:border-0 hover:bg-trilho/50 aria-[current]:bg-acento-suave/60' },
    rowExpansion: { className: 'border-b border-linha bg-trilho/40 last:border-0' },
    emptyMessage: { className: 'text-suave' },
    column: {
        headerCell: {
            className:
                'px-4 py-2.5 font-semibold whitespace-nowrap aria-[sort]:cursor-pointer focus-visible:ring-2 focus-visible:ring-acento focus-visible:outline-none',
        },
        headerContent: { className: 'inline-flex items-center gap-1.5' },
        sort: { className: 'inline-flex text-suave' },
        bodyCell: { className: 'px-4 py-2.5 align-top' },
    },
}
