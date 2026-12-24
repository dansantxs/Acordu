import { createFileRoute } from '@tanstack/react-router'
import { retirarTokenDaUrl } from '@/features/sessao/rotas'

/** "Não fui eu" do aviso de troca de e-mail (F20d; contrato §2): o token sai da URL na primeira carga. */
export const Route = createFileRoute('/_acesso/conta/email/nao-fui-eu/$token')({
    beforeLoad: ({ params }) => {
        throw retirarTokenDaUrl('nao-fui-eu', params.token, '/conta/email/nao-fui-eu')
    },
})
