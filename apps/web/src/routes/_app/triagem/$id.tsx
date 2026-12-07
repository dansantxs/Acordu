import { createFileRoute } from '@tanstack/react-router'
import { PainelTriagem } from '@/features/triagem/PainelTriagem'

export const Route = createFileRoute('/_app/triagem/$id')({ component: ItemTriagem })

function ItemTriagem() {
    const { perfil } = Route.useRouteContext()
    const { id } = Route.useParams()
    // `key`: trocar de item na lista não reaproveita janelas abertas do anterior.
    return <PainelTriagem key={id} perfil={perfil} id={id} />
}
