import { createFileRoute, redirect } from '@tanstack/react-router'
import { CascaOperacao, NaoEncontradaOperacao } from '@/areaOperacao/CascaOperacao'
import { sessaoOperacao } from '@/shared/sessao/sessaoOperacao'

/**
 * Guarda das telas da área (F14-64): sem sessão de operação (nunca entrou, o prazo acabou, saiu), nada da área aparece
 * e o endereço volta para a entrada, sem lembrar para onde ia.
 */
export const Route = createFileRoute('/operacao/_operacao')({
    beforeLoad: () => {
        if (!sessaoOperacao()) throw redirect({ to: '/operacao', replace: true })
    },
    component: CascaOperacao,
    notFoundComponent: NaoEncontradaOperacao,
})
