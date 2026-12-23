import { queryOptions } from '@tanstack/react-query'
import { api } from '@/shared/api/cliente'
import type { components } from '@/shared/api/interno'

/**
 * Sessões abertas da conta (F20b; contrato §2, `/auth/conta/sessoes`; ADR 0020). As mesmas rotas para a equipe e para o
 * contato do portal (D13 do F20): é a conta da pessoa, não dado do cliente.
 */
export type SessaoDaConta = components['schemas']['SessaoDaContaDto']

export const consultaSessoes = queryOptions({
    queryKey: ['conta', 'sessoes'],
    queryFn: async (): Promise<SessaoDaConta[]> => (await api.GET('/api/v1/auth/conta/sessoes')).data!,
})

/** Encerra outra sessão da conta: ela cai na requisição seguinte. A atual não se encerra aqui (sai pelo menu). */
export async function encerrarSessao(id: string): Promise<void> {
    await api.POST('/api/v1/auth/conta/sessoes/{id}/encerramento', { params: { path: { id } } })
}

/** Encerra todas as sessões da conta menos esta. */
export async function encerrarOutrasSessoes(): Promise<void> {
    await api.POST('/api/v1/auth/conta/sessoes/encerramento')
}

/** "Firefox 133 no Windows"; sem o sistema (navegador que o servidor não reconheceu), só o navegador. */
export function descricaoDaSessao(s: Pick<SessaoDaConta, 'navegador' | 'sistema'>): string {
    return s.sistema ? `${s.navegador} no ${s.sistema}` : s.navegador
}

/** Onde a sessão está: o nome da empresa (equipe) ou o portal dela. */
export function ondeEstaASessao(s: Pick<SessaoDaConta, 'superficie' | 'empresa'>): string {
    return s.superficie === 'PORTAL' ? `Portal de ${s.empresa}` : s.empresa
}

/** O último uso mais recente primeiro (F20-25); a API já ordena, e a tela não depende disso. */
export function emOrdemDeUso(sessoes: SessaoDaConta[]): SessaoDaConta[] {
    return [...sessoes].sort(
        (a, b) => Date.parse(b.ultimoUsoEm) - Date.parse(a.ultimoUsoEm) || a.id.localeCompare(b.id),
    )
}
