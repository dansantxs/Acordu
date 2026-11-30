import { createFileRoute } from '@tanstack/react-router'
import { paginaDaBusca, type FiltroPagina } from '@/areaOperacao/consultas'
import { ListaEspera } from '@/areaOperacao/ListaEspera'

export const Route = createFileRoute('/operacao/_operacao/lista-espera')({
    validateSearch: (busca: Record<string, unknown>): FiltroPagina => ({ pagina: paginaDaBusca(busca) }),
    component: Lista,
})

function Lista() {
    return <ListaEspera filtro={Route.useSearch()} />
}
