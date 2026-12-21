import { createFileRoute, Outlet } from '@tanstack/react-router'
import { ORDENS_FILA, VISOES, type FiltrosFila } from '@/features/solicitacoes/consultas'
import { FilaSolicitacoes } from '@/features/solicitacoes/FilaSolicitacoes'
import { PRIORIDADE } from '@/features/solicitacoes/rotulos'
import { lerOrdem } from '@/shared/listagens/ordem'

const texto = (v: unknown) => (typeof v === 'string' && v.trim() ? v.trim() : undefined)
const id = (v: unknown) => (typeof v === 'string' && /^[0-9a-f-]{36}$/i.test(v) ? v : undefined)
const de = <T extends string>(v: unknown, opcoes: readonly T[]) => (opcoes.includes(v as T) ? (v as T) : undefined)

/**
 * A fila fica embaixo e o detalhe (`$id`) abre em painel por cima, com os filtros preservados no endereço. Valor
 * desconhecido de qualquer filtro vira o padrão e não chega à API (F19-17).
 */
export const Route = createFileRoute('/_app/solicitacoes')({
    validateSearch: (busca: Record<string, unknown>): FiltrosFila => ({
        visao: de(busca.visao, Object.keys(VISOES) as (keyof typeof VISOES)[]),
        busca: texto(busca.busca),
        cliente: id(busca.cliente),
        responsavel:
            busca.responsavel === 'eu' || busca.responsavel === 'ninguem' ? busca.responsavel : id(busca.responsavel),
        prioridade: de(busca.prioridade, Object.keys(PRIORIDADE) as (keyof typeof PRIORIDADE)[]),
        categoria: id(busca.categoria),
        sla: de(busca.sla, ['EM_RISCO', 'VIOLADO'] as const),
        entregaNaoLida: busca.entregaNaoLida === true || busca.entregaNaoLida === 'true' ? true : undefined,
        // As ordens salvas antes do F19 continuam valendo (F19-05); a desconhecida some e não vai à API (F19-07).
        ordem: lerOrdem(busca.ordem, ORDENS_FILA),
        pagina: Number.isInteger(Number(busca.pagina)) && Number(busca.pagina) > 1 ? Number(busca.pagina) : undefined,
        nova: busca.nova === true || busca.nova === 1 || busca.nova === '1' || busca.nova === 'true' ? true : undefined,
    }),
    component: Solicitacoes,
})

function Solicitacoes() {
    const { perfil } = Route.useRouteContext()
    return (
        <>
            <FilaSolicitacoes perfil={perfil} filtros={Route.useSearch()} />
            <Outlet />
        </>
    )
}
