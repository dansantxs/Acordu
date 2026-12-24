import { createFileRoute } from '@tanstack/react-router'
import { CancelamentoPeloAviso } from '@/features/conta/LinksDaTrocaDeEmail'
import { CapaAcesso } from '@/features/sessao/CapaAcesso'
import { lerTokenDeLink } from '@/shared/sessao/tokenDaUrl'

export const Route = createFileRoute('/_acesso/conta/email/nao-fui-eu/')({
    component: () => (
        <CapaAcesso titulo="Não fui eu">
            <CancelamentoPeloAviso token={lerTokenDeLink('nao-fui-eu')} />
        </CapaAcesso>
    ),
})
