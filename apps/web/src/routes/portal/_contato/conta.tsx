import { createFileRoute } from '@tanstack/react-router'
import { ContaPortal } from '@/features/conta/ContaPortal'

/** Minha conta do contato com conta (D13 do F20): sessões abertas da própria conta. */
export const Route = createFileRoute('/portal/_contato/conta')({ component: Conta })

function Conta() {
    const { perfil } = Route.useRouteContext()
    return <ContaPortal perfil={perfil} />
}
