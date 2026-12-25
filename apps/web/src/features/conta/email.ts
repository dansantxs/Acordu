import { queryOptions } from '@tanstack/react-query'
import { api } from '@/shared/api/cliente'
import type { components } from '@/shared/api/interno'

/**
 * Resumo da conta e troca de e-mail (F20d; contrato §2, `/auth/conta` e `/auth/conta/email/*`; design do F20, D11). Só a
 * equipe troca o e-mail (pergunta 6 da spec: o portal não tem a seção).
 */
export type ResumoDaConta = components['schemas']['ContaDto']

export const consultaConta = queryOptions({
    queryKey: ['conta', 'resumo'],
    queryFn: async (): Promise<ResumoDaConta> => (await api.GET('/api/v1/auth/conta')).data!,
})

/** Pede a troca: nada muda até o link do endereço novo ser aberto. Sempre `202`, tenha o endereço outra conta ou não. */
export async function pedirTrocaEmail(email: string, senha: string, codigo?: string): Promise<void> {
    await api.POST('/api/v1/auth/conta/email', { body: { email, senha, codigo } })
}

/** Cancela a troca pendente: o link do endereço novo deixa de valer. */
export async function cancelarTrocaEmail(): Promise<void> {
    await api.POST('/api/v1/auth/conta/email/cancelamento')
}

/** Confirma a troca pelo link do endereço novo (página pública, depois do clique em "Confirmar"). */
export async function confirmarTrocaEmail(token: string): Promise<void> {
    await api.POST('/api/v1/auth/conta/email/confirmacao', { body: { token } })
}

/** "Não fui eu" do aviso ao e-mail atual: cancela a troca pendente (página pública, depois do clique). */
export async function cancelarPeloAviso(token: string): Promise<void> {
    await api.POST('/api/v1/auth/conta/email/nao-fui-eu', { body: { token } })
}
