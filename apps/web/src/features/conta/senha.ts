import { api } from '@/shared/api/cliente'

/**
 * Troca da senha da conta (F20c; contrato §2, `POST /auth/conta/senha`; design do F20, D4). A mesma rota para a equipe e
 * para o contato do portal (D13): é a conta da pessoa. As outras sessões da conta caem na requisição seguinte; esta
 * continua, sem pedir para entrar de novo. `codigo`: com o segundo fator ligado (F20-59).
 */
export async function trocarSenha(senhaAtual: string, senhaNova: string, codigo?: string): Promise<void> {
    await api.POST('/api/v1/auth/conta/senha', { body: { senhaAtual, senhaNova, codigo } })
}
