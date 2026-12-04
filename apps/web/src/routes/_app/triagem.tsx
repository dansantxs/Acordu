import { createFileRoute } from '@tanstack/react-router'
import type { FiltrosTriagem } from '@/features/triagem/consultas'
import { TelaTriagem } from '@/features/triagem/TelaTriagem'

export const Route = createFileRoute('/_app/triagem')({
    validateSearch: (busca: Record<string, unknown>): FiltrosTriagem => ({
        pagina: Number.isInteger(Number(busca.pagina)) && Number(busca.pagina) > 1 ? Number(busca.pagina) : undefined,
    }),
    component: Triagem,
})

function Triagem() {
    const { perfil } = Route.useRouteContext()
    return <TelaTriagem perfil={perfil} filtros={Route.useSearch()} />
}
