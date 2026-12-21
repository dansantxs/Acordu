import { createFileRoute } from '@tanstack/react-router'
import { ListaClientes } from '@/features/clientes/ListaClientes'
import { ORDENS_CLIENTES, type FiltrosClientes } from '@/features/clientes/consultas'
import { lerOrdem } from '@/shared/listagens/ordem'

export const Route = createFileRoute('/_app/clientes/')({
    validateSearch: (busca: Record<string, unknown>): FiltrosClientes => ({
        busca: typeof busca.busca === 'string' && busca.busca.trim() ? busca.busca.trim() : undefined,
        inativos: busca.inativos === true || busca.inativos === 'true' || busca.inativos === 1 ? true : undefined,
        etiqueta: typeof busca.etiqueta === 'string' && busca.etiqueta.trim() ? busca.etiqueta.trim() : undefined,
        responsavel:
            typeof busca.responsavel === 'string' && /^[0-9a-f-]{36}$/i.test(busca.responsavel)
                ? busca.responsavel
                : undefined,
        ordem: lerOrdem(busca.ordem, ORDENS_CLIENTES),
        novo: busca.novo === true || busca.novo === 1 || busca.novo === '1' || busca.novo === 'true' ? true : undefined,
        pagina: Number.isInteger(Number(busca.pagina)) && Number(busca.pagina) > 1 ? Number(busca.pagina) : undefined,
    }),
    component: Clientes,
})

function Clientes() {
    const { perfil } = Route.useRouteContext()
    const filtros = Route.useSearch()
    return <ListaClientes perfil={perfil} filtros={filtros} />
}
