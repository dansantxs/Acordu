import { createFileRoute } from '@tanstack/react-router'
import { retirarTokenDaUrl } from '@/features/sessao/rotas'

/** Link de confirmação da troca de e-mail (F20d; contrato §2): o token sai da URL na primeira carga. */
export const Route = createFileRoute('/_acesso/conta/email/$token')({
    beforeLoad: ({ params }) => {
        throw retirarTokenDaUrl('troca-email', params.token, '/conta/email')
    },
})
