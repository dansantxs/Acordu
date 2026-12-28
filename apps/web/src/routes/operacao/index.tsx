import { createFileRoute, redirect } from '@tanstack/react-router'
import { EntradaOperacao } from '@/areaOperacao/EntradaOperacao'
import { sessaoOperacao } from '@/shared/sessao/sessaoOperacao'

/** Entrada da área: sem sessão de operação, pede e-mail e senha e, depois, o código do segundo fator; com ela, segue para as empresas. */
export const Route = createFileRoute('/operacao/')({
    beforeLoad: () => {
        if (sessaoOperacao()) throw redirect({ to: '/operacao/empresas', replace: true })
    },
    component: EntradaOperacao,
})
