import { createFileRoute } from '@tanstack/react-router'
import { ConfirmacaoDaTrocaDeEmail } from '@/features/conta/LinksDaTrocaDeEmail'
import { CapaAcesso } from '@/features/sessao/CapaAcesso'
import { lerTokenDeLink } from '@/shared/sessao/tokenDaUrl'

export const Route = createFileRoute('/_acesso/conta/email/')({
    component: () => (
        <CapaAcesso titulo="Novo e-mail da conta">
            <ConfirmacaoDaTrocaDeEmail token={lerTokenDeLink('troca-email')} />
        </CapaAcesso>
    ),
})
