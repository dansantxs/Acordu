import { keepPreviousData, queryOptions } from '@tanstack/react-query'
import { api } from '@/shared/api/cliente'
import type { paths } from '@/shared/api/interno'
import { ErroApi } from '@/shared/api/problema'
import type { Registro } from './acoes'

/** Filtros no endereço (`/configuracoes/auditoria?de=&ate=&acao=&quem=&alvo=&ordem=&pagina=`). */
export interface FiltrosAuditoria {
    de?: string
    ate?: string
    acao?: string
    quem?: string
    alvo?: string
    /** `ocorridoEm` (o mais antigo primeiro) ou `-ocorridoEm`; a ordem padrão (o mais recente) fica fora (F19-62). */
    ordem?: string
    pagina?: number
}

export const TAMANHO_PAGINA = 50

/** Colunas da lista, com os ids do catálogo da API (`coluna` do `/auditoria.csv`). */
export type ColunaAuditoria = NonNullable<
    NonNullable<paths['/api/v1/auditoria.csv']['get']['parameters']['query']>['coluna']
>[number]

/**
 * Página da trilha. O período recusado pela API (`400` em `errors.de` ou `errors.ate`: data inválida, ou `de` depois de
 * `até`, F19-64) vem como página vazia com os erros, para a tabela continuar na tela, com o filtro de Quando à mão
 * para corrigir, e o erro aparecer no campo.
 */
export interface PaginaAuditoria {
    itens: Registro[]
    total: number
    erroDoPeriodo?: { de?: string; ate?: string }
}

/** Filtros da lista na API (os mesmos na lista e no `.csv`, F19-27). */
function filtrosNaApi(filtros: FiltrosAuditoria) {
    return {
        de: filtros.de,
        ate: filtros.ate,
        acao: filtros.acao,
        usuarioId: filtros.quem,
        alvoId: filtros.alvo,
        ordem: filtros.ordem,
    }
}

export function consultaAuditoria(filtros: FiltrosAuditoria) {
    return queryOptions({
        queryKey: ['auditoria', filtros],
        queryFn: async (): Promise<PaginaAuditoria> => {
            try {
                const { data } = await api.GET('/api/v1/auditoria', {
                    params: {
                        query: { ...filtrosNaApi(filtros), pagina: filtros.pagina ?? 1, tamanhoPagina: TAMANHO_PAGINA },
                    },
                })
                return { itens: data!.itens, total: Number(data!.total) }
            } catch (erro) {
                const de = erro instanceof ErroApi ? erro.doCampo('de') : undefined
                const ate = erro instanceof ErroApi ? erro.doCampo('ate') : undefined
                if (de || ate) return { itens: [], total: 0, erroDoPeriodo: { de, ate } }
                throw erro
            }
        },
        placeholderData: keepPreviousData,
    })
}

/**
 * O CSV da trilha inteira nos filtros e na ordem da tela, com as colunas da escolha (design do F19, §1.2). A API não
 * põe o IP nem os campos alterados dos Detalhes no arquivo (F19-63).
 */
export async function exportarAuditoria(filtros: FiltrosAuditoria, colunas: ColunaAuditoria[]): Promise<Blob> {
    const { data } = await api.GET('/api/v1/auditoria.csv', {
        params: { query: { ...filtrosNaApi(filtros), coluna: colunas } },
        parseAs: 'blob',
    })
    return data!
}
