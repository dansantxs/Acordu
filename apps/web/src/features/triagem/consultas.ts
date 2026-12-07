import { keepPreviousData, queryOptions } from '@tanstack/react-query'
import { api } from '@/shared/api/cliente'
import type { components } from '@/shared/api/interno'

export type ItemTriagemResumo = components['schemas']['ItemTriagemResumoDto']
export type ItemTriagem = components['schemas']['ItemTriagemDto']
export type MotivoTriagem = components['schemas']['MotivoTriagem']
export type MotivoRecusaAnexo = components['schemas']['MotivoRecusaAnexo']
export type Conversao = components['schemas']['ConversaoTriagemRequest']
export type Juncao = components['schemas']['JuncaoTriagemRequest']

/** Por que o e-mail não abriu solicitação sozinho (design do F15, D10), em linguagem de quem usa. */
export const MOTIVO_TRIAGEM: Record<MotivoTriagem, string> = {
    DESCONHECIDO: 'Remetente desconhecido',
    CONTATO_INATIVO: 'Contato ou cliente inativo',
    MAIS_DE_UM_CLIENTE: 'Contato em mais de um cliente',
    REMETENTE_NAO_CONFIRMADO: 'Remetente não confirmado',
    NAO_CONTATO_DA_SOLICITACAO: 'Resposta de quem não é contato',
}

/** Por que um anexo do e-mail ficou de fora (RNF-SEG-07; design do F15, D14), com as palavras da nota do sistema. */
export const MOTIVO_RECUSA_ANEXO: Record<MotivoRecusaAnexo, string> = {
    GRANDE_DEMAIS: 'maior que 20 MB',
    TIPO_NAO_PERMITIDO: 'tipo de arquivo não permitido',
    ALEM_DO_LIMITE: 'além do limite de 5 anexos por e-mail',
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

/** Um item com o texto, os clientes possíveis, a solicitação respondida e os anexos (F15o). */
export function consultaItemTriagem(id: string) {
    return queryOptions({
        queryKey: [...CHAVE_TRIAGEM, 'item', id],
        queryFn: async () => (await api.GET('/api/v1/triagem-email/{id}', { params: { path: { id } } })).data!,
    })
}

/** Baixa um anexo do item pela rota da triagem (o anexo só sai se for daquele item da empresa). */
export async function baixarAnexoTriagem(itemId: string, anexoId: string): Promise<void> {
    const { url } = (
        await api.GET('/api/v1/triagem-email/{id}/anexos/{anexoId}', { params: { path: { id: itemId, anexoId } } })
    ).data!
    globalThis.location.assign(url)
}

/** Converte em solicitação (F15-73, F15-74): devolve o id da solicitação criada. */
export async function converterItemTriagem(id: string, corpo: Conversao): Promise<string> {
    return (await api.POST('/api/v1/triagem-email/{id}/conversao', { params: { path: { id } }, body: corpo })).data!
        .solicitacaoId
}

/** Junta a uma solicitação aberta à conversa (F15-75). */
export async function juntarItemTriagem(id: string, corpo: Juncao): Promise<void> {
    await api.POST('/api/v1/triagem-email/{id}/juncao', { params: { path: { id } }, body: corpo })
}

/** Descarta o item e os anexos dele (F15-76). */
export async function descartarItemTriagem(id: string): Promise<void> {
    await api.DELETE('/api/v1/triagem-email/{id}', { params: { path: { id } } })
}
