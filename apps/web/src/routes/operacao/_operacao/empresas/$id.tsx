import { createFileRoute } from '@tanstack/react-router'
import { DetalheEmpresa } from '@/areaOperacao/DetalheEmpresa'

export const Route = createFileRoute('/operacao/_operacao/empresas/$id')({ component: Empresa })

function Empresa() {
    const { id } = Route.useParams()
    return <DetalheEmpresa key={id} id={id} />
}
