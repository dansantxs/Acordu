import { infiniteQueryOptions, keepPreviousData, queryOptions } from '@tanstack/react-query'
import { TIPO_CONTRATO } from '@/features/solicitacoes/rotulos'
import { api, seVersao } from '@/shared/api/cliente'
import type { components, paths } from '@/shared/api/interno'
import { dataCurta } from '@/shared/format/datas'

export type RecorrenciaResumo = components['schemas']['RecorrenciaResumoDto']
export type Recorrencia = components['schemas']['RecorrenciaDto']
export type Regra = components['schemas']['RegraRecorrenciaDto']
export type Modelo = components['schemas']['ModeloTarefaDto']
export type Periodicidade = components['schemas']['Periodicidade']
export type StatusRecorrencia = components['schemas']['StatusRecorrencia']
export type TipoContrato = components['schemas']['TipoContrato']
export type ClientesNoAlvo = components['schemas']['ClientesNoAlvoDto']
export type ClienteNoAlvo = components['schemas']['ClienteNoAlvoDto']
export type TarefaDaRecorrencia = components['schemas']['TarefaDaRecorrenciaDto']

export const PERIODICIDADE: Record<Periodicidade, string> = {
    SEMANAL: 'Toda semana',
    MENSAL: 'Todo mês',
    TRIMESTRAL: 'A cada 3 meses',
    ANUAL: 'Todo ano',
}

export const STATUS_RECORRENCIA: Record<StatusRecorrencia, string> = {
    ATIVA: 'Ativa',
    PAUSADA: 'Pausada',
    ENCERRADA: 'Encerrada',
}

export const ESTILO_STATUS_RECORRENCIA: Record<StatusRecorrencia, string> = {
    ATIVA: 'bg-verde-suave text-verde',
    PAUSADA: 'bg-ambar-suave text-ambar-texto',
    ENCERRADA: 'bg-trilho text-tinta/80',
}

export const ABAS_RECORRENCIA = {
    ativas: { rotulo: 'Ativas', status: ['ATIVA'] },
    pausadas: { rotulo: 'Pausadas', status: ['PAUSADA'] },
    encerradas: { rotulo: 'Encerradas', status: ['ENCERRADA'] },
    todas: { rotulo: 'Todas', status: [] },
} satisfies Record<string, { rotulo: string; status: StatusRecorrencia[] }>

export type AbaRecorrencia = keyof typeof ABAS_RECORRENCIA

/**
 * Filtros no endereço (`/recorrencias?status=&cliente=&pagina=`); `nova` abre a janela de criar. O nome `status` não
 * colide com o de outra rota (convenções §4: `aba`, `situacao` e `estado` já têm outros valores).
 */
export interface FiltrosRecorrencias {
    status?: AbaRecorrencia
    cliente?: string
    /** `proximaData` ou `-proximaData` (`ORDENS_RECORRENCIAS`); a ordem padrão (situação, próxima) fica fora (F19-04). */
    ordem?: string
    pagina?: number
    nova?: boolean
}

export const TAMANHO_PAGINA = 50

/** Colunas ordenáveis da tabela e o campo de `ordem` na API (design do F19, §1.2): Próxima. */
export const ORDENS_RECORRENCIAS = { proximaData: 'proximaData' } as const

/** Responsável da linha na lista e no CSV (os mesmos textos da `Rotulos` da API, `tests/fixtures/rotulos-listas.json`). */
export const SEM_RESPONSAVEL = 'Sem responsável'
export const RESPONSAVEL_DE_CADA_CLIENTE = 'O de cada cliente'
export const PESSOA_QUE_SAIU = 'Pessoa que saiu'

/** Colunas da lista, com os ids do catálogo da API (`coluna` do `/recorrencias.csv`). */
export type ColunaRecorrencias = NonNullable<
    NonNullable<paths['/api/v1/recorrencias.csv']['get']['parameters']['query']>['coluna']
>[number]

/** Filtros da lista na API (os mesmos na lista e no `.csv`, F19-27). */
function filtrosNaApi(filtros: FiltrosRecorrencias) {
    const status = ABAS_RECORRENCIA[filtros.status ?? 'ativas'].status
    return {
        clienteId: filtros.cliente,
        status: status.length ? status.join(',') : undefined,
        ordem: filtros.ordem,
    }
}

/** O CSV da lista inteira nos filtros e na ordem da tela, com as colunas da escolha (design do F19, §1.2). */
export async function exportarRecorrencias(filtros: FiltrosRecorrencias, colunas: ColunaRecorrencias[]): Promise<Blob> {
    const { data } = await api.GET('/api/v1/recorrencias.csv', {
        params: { query: { ...filtrosNaApi(filtros), coluna: colunas } },
        parseAs: 'blob',
    })
    return data!
}

export function consultaRecorrencias({ nova, ...filtros }: FiltrosRecorrencias) {
    return queryOptions({
        queryKey: ['recorrencias', 'lista', filtros],
        queryFn: async () =>
            (
                await api.GET('/api/v1/recorrencias', {
                    params: {
                        query: {
                            ...filtrosNaApi(filtros),
                            pagina: filtros.pagina ?? 1,
                            tamanhoPagina: TAMANHO_PAGINA,
                        },
                    },
                })
            ).data!,
        placeholderData: keepPreviousData,
    })
}

export function consultaRecorrencia(id: string) {
    return queryOptions({
        queryKey: ['recorrencias', 'detalhe', id],
        queryFn: async () => (await api.GET('/api/v1/recorrencias/{id}', { params: { path: { id } } })).data!,
    })
}

/** Próximas datas de uma recorrência salva (ativa: a partir da próxima; pausada: se retomasse hoje). */
export function consultaPrevia(id: string, versao: string) {
    return queryOptions({
        queryKey: ['recorrencias', 'previa', id, versao],
        queryFn: async () =>
            (
                await api.GET('/api/v1/recorrencias/{id}/previa', {
                    params: { path: { id }, query: { quantidade: 6 } },
                })
            ).data!,
    })
}

/** Prévia de uma regra ainda não salva (`POST /recorrencias/previa`, contrato §10): o mesmo gerador do job. */
export async function previaDaRegra(regra: Regra): Promise<string[]> {
    return (await api.POST('/api/v1/recorrencias/previa', { body: { regra, quantidade: 6 } })).data!
}

/** Parâmetros da prévia do alvo: a etiqueta ainda não salva, o tipo de contrato e o responsável do formulário. */
export interface ParametrosAlvo {
    etiqueta: string
    tipoContrato: TipoContrato | null
    responsavelId: string | null
}

/**
 * Prévia do alvo (`GET /recorrencias/alvo`, F18-71): os clientes ativos com a etiqueta hoje, com o contrato e o
 * responsável que cada tarefa teria, sem gravar. Mesma resposta dos clientes no alvo de uma recorrência salva.
 */
export async function previaDoAlvo(p: ParametrosAlvo): Promise<ClientesNoAlvo> {
    return (
        await api.GET('/api/v1/recorrencias/alvo', {
            params: {
                query: {
                    etiqueta: p.etiqueta,
                    tipoContrato: p.tipoContrato ?? undefined,
                    responsavelId: p.responsavelId ?? undefined,
                },
            },
        })
    ).data!
}

/** O contrato de um cliente no alvo: o contrato só com `contrato.ver`; sem ela, se tem contrato do tipo (F18-75). */
export function descreverContratoNoAlvo(item: ClienteNoAlvo): string {
    if (item.contrato) return `${TIPO_CONTRATO[item.contrato.tipo]} desde ${dataCurta(item.contrato.inicio)}`
    return item.temContrato ? 'Tem contrato do tipo' : 'Horas avulsas'
}

/**
 * Clientes no alvo hoje de uma recorrência salva (`GET /recorrencias/{id}/clientes`, F18-18): a versão na chave
 * faz a lista vir de novo depois de editar a etiqueta, o tipo de contrato ou o responsável.
 */
export function consultaClientesNoAlvo(id: string, versao: string) {
    return queryOptions({
        queryKey: ['recorrencias', 'clientes', id, versao],
        queryFn: async () => (await api.GET('/api/v1/recorrencias/{id}/clientes', { params: { path: { id } } })).data!,
    })
}

export const TAMANHO_PAGINA_HISTORICO = 50

/**
 * Histórico das ocorrências (`GET /recorrencias/{id}/tarefas`, F18-52): as tarefas geradas, da data mais recente,
 * com o filtro por cliente. Pede `tarefa.ver`. "Ver mais" traz a página seguinte.
 */
export function consultaHistoricoRecorrencia(id: string, clienteId: string | null) {
    return infiniteQueryOptions({
        queryKey: ['recorrencias', 'historico', id, clienteId],
        queryFn: async ({ pageParam }) =>
            (
                await api.GET('/api/v1/recorrencias/{id}/tarefas', {
                    params: {
                        path: { id },
                        query: {
                            clienteId: clienteId ?? undefined,
                            pagina: pageParam,
                            tamanhoPagina: TAMANHO_PAGINA_HISTORICO,
                        },
                    },
                })
            ).data!,
        initialPageParam: 1,
        getNextPageParam: (ultima, todas) => {
            const lidas = todas.reduce((soma, p) => soma + p.itens.length, 0)
            return lidas < Number(ultima.total) && ultima.itens.length > 0 ? Number(ultima.pagina) + 1 : undefined
        },
    })
}

export async function criarRecorrencia(dados: components['schemas']['NovaRecorrenciaRequest']): Promise<Recorrencia> {
    return (await api.POST('/api/v1/recorrencias', { body: dados })).data!
}

export async function editarRecorrencia(
    r: Recorrencia,
    dados: components['schemas']['EdicaoRecorrenciaRequest'],
): Promise<Recorrencia> {
    return (
        await api.PATCH('/api/v1/recorrencias/{id}', {
            params: { path: { id: r.id } },
            body: dados,
            ...seVersao(r.versao),
        })
    ).data!
}

export async function pausarOuRetomar(r: Recorrencia, acao: 'pausa' | 'retomada'): Promise<Recorrencia> {
    const opcoes = { params: { path: { id: r.id } }, ...seVersao(r.versao) }
    return acao === 'pausa'
        ? (await api.POST('/api/v1/recorrencias/{id}/pausa', opcoes)).data!
        : (await api.POST('/api/v1/recorrencias/{id}/retomada', opcoes)).data!
}

/** Encerrar é final: a recorrência fica como histórico e não gera mais tarefas. */
export async function encerrarRecorrencia(r: Recorrencia): Promise<void> {
    await api.DELETE('/api/v1/recorrencias/{id}', { params: { path: { id: r.id } }, ...seVersao(r.versao) })
}

const DIAS_SEMANA = ['segunda', 'terça', 'quarta', 'quinta', 'sexta', 'sábado', 'domingo']
export const NOME_DIA_SEMANA = DIAS_SEMANA.map((d, i) => (i < 5 ? `${d}-feira` : d))

const MESES = [
    'janeiro',
    'fevereiro',
    'março',
    'abril',
    'maio',
    'junho',
    'julho',
    'agosto',
    'setembro',
    'outubro',
    'novembro',
    'dezembro',
]

/**
 * A regra em uma frase ("Todo mês, no dia 31 (ou no último dia)"). TRIMESTRAL e ANUAL tiram o mês do início
 * (contrato §10); sem início, o mês de hoje.
 */
export function descreverRegra(regra: Regra, hoje: string): string {
    const dia = Number(regra.diaReferencia)
    const mes = Number((regra.inicio ?? hoje).slice(5, 7)) - 1
    const fimDoMes = dia > 28 ? ' (ou no último dia)' : ''
    switch (regra.periodicidade) {
        case 'SEMANAL':
            return `Toda ${NOME_DIA_SEMANA[dia - 1] ?? 'semana'}`
        case 'MENSAL':
            return `Todo mês, no dia ${dia}${fimDoMes}`
        case 'TRIMESTRAL':
            return `A cada 3 meses, no dia ${dia}${fimDoMes}, a partir de ${MESES[mes]}`
        case 'ANUAL':
            return `Todo ano, em ${dia} de ${MESES[mes]}${fimDoMes}`
    }
}

/** Quando a tarefa aparece em relação à data de referência (o prazo dela). */
export function descreverAntecedencia(dias: number): string {
    if (dias === 0) return 'A tarefa aparece no próprio dia.'
    return `A tarefa aparece ${dias === 1 ? '1 dia' : `${dias} dias`} antes, com prazo na data.`
}
