import { createFileRoute } from '@tanstack/react-router'
import { paginaDaBusca, type FiltroPagina } from '@/areaOperacao/consultas'
import { ListaConvites } from '@/areaOperacao/ListaConvites'

export const Route = createFileRoute('/operacao/_operacao/convites/')({
    validateSearch: (busca: Record<string, unknown>): FiltroPagina => ({ pagina: paginaDaBusca(busca) }),
    component: Convites,
})

function Convites() {
    return <ListaConvites filtro={Route.useSearch()} />
}
