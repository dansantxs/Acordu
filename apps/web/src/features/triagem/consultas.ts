import { keepPreviousData, queryOptions } from '@tanstack/react-query'
import { api } from '@/shared/api/cliente'
import type { components } from '@/shared/api/interno'

export type ItemTriagemResumo = components['schemas']['ItemTriagemResumoDto']
export type MotivoTriagem = components['schemas']['MotivoTriagem']

/** Por que o e-mail não abriu solicitação sozinho (design do F15, D10), em linguagem de quem usa. */
export const MOTIVO_TRIAGEM: Record<MotivoTriagem, string> = {
    DESCONHECIDO: 'Remetente desconhecido',
    CONTATO_INATIVO: 'Contato ou cliente inativo',
    MAIS_DE_UM_CLIENTE: 'Contato em mais de um cliente',
    REMETENTE_NAO_CONFIRMADO: 'Remetente não confirmado',
    NAO_CONTATO_DA_SOLICITACAO: 'Resposta de quem não é contato',
}

/** Filtros no endereço (`/triagem?pagina=`). */
export interface FiltrosTriagem {
    pagina?: number
}

export const TAMANHO_PAGINA = 50

/** Prefixo das consultas da triagem: o descarte e as outras ações (F15o) invalidam a lista e a contagem juntas. */
export const CHAVE_TRIAGEM = ['triagem-email'] as const

export function consultaTriagem(filtros: FiltrosTriagem) {
    return queryOptions({
        queryKey: [...CHAVE_TRIAGEM, 'lista', filtros],
        queryFn: async () =>
            (
                await api.GET('/api/v1/triagem-email', {
                    params: { query: { pagina: filtros.pagina ?? 1, tamanhoPagina: TAMANHO_PAGINA } },
                })
            ).data!,
        placeholderData: keepPreviousData,
    })
}

/**
 * Quantos e-mails aguardam na triagem, para a capa (F15-71): lido ao abrir a casca e de novo ao voltar à janela, sem
 * polling (design do F15, §1.2).
 */
export const consultaResumoTriagem = queryOptions({
    queryKey: [...CHAVE_TRIAGEM, 'resumo'],
    queryFn: async () => (await api.GET('/api/v1/triagem-email/resumo')).data!,
    refetchOnWindowFocus: 'always',
})
