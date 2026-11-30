import { createFileRoute } from '@tanstack/react-router'
import { DetalheConvite } from '@/areaOperacao/DetalheConvite'

export const Route = createFileRoute('/operacao/_operacao/convites/$id')({ component: Convite })

function Convite() {
    const { id } = Route.useParams()
    return <DetalheConvite key={id} id={id} />
}
