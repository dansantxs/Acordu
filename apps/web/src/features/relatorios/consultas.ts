import { keepPreviousData, queryOptions } from '@tanstack/react-query'
import { api } from '@/shared/api/cliente'
import type { components } from '@/shared/api/interno'
import { fimDoMes, mesAtual } from '@/shared/format/datas'

export type RelatorioHoras = components['schemas']['RelatorioHorasDto']
export type LinhaRelatorio = components['schemas']['LinhaRelatorioHorasDto']
export type Comparacao = components['schemas']['ComparacaoContratoDto']
export type AgrupamentoHoras = components['schemas']['AgrupamentoHoras']

/** Agrupamento no endereço, em minúsculas; `pessoa` é o padrão e fica fora dele. */
export type AgrupamentoNoEndereco = 'pessoa' | 'cliente' | 'contrato'

/**
 * Escolhas no endereço (`/relatorios/horas?de=&ate=&agrupamento=&cliente=&etiqueta=&responsavel=`, design §1.2):
 * sem `de` e `ate`, o mês corrente; sem agrupamento, por pessoa.
 */
export interface FiltrosRelatorio {
    de?: string
    ate?: string
    agrupamento?: AgrupamentoNoEndereco
    cliente?: string
    etiqueta?: string
    responsavel?: string
}

/** Parâmetros da API (os mesmos para a tela e o CSV). */
export interface ParametrosRelatorio {
    de: string
    ate: string
    agrupamento: AgrupamentoHoras
    clienteId?: string
    etiqueta?: string
    responsavelId?: string
}

/**
 * O período que vai para a API, no fuso da empresa: o mês corrente por padrão, e só `de` ou só `ate` completa o outro
 * lado com o mês corrente, como a API e o Panorama.
 */
export function periodo(f: FiltrosRelatorio, fuso: string): { de: string; ate: string } {
    const mes = mesAtual(fuso)
    return { de: f.de ?? `${mes}-01`, ate: f.ate ?? fimDoMes(mes) }
}

/**
 * Do endereço para a API. Os filtros de cliente, etiqueta e responsável só valem com `cliente.ver` (F16-56): sem ela a
 * tela não os mostra, e um filtro que veio no endereço também não vai, para não filtrar sem que a pessoa veja.
 */
export function parametros(f: FiltrosRelatorio, fuso: string, filtrosDeCliente: boolean): ParametrosRelatorio {
    return {
        ...periodo(f, fuso),
        agrupamento: (f.agrupamento ?? 'pessoa').toUpperCase() as AgrupamentoHoras,
        ...(filtrosDeCliente && {
            clienteId: f.cliente,
            etiqueta: f.etiqueta,
            responsavelId: f.responsavel,
        }),
    }
}

export function consultaRelatorioHoras(p: ParametrosRelatorio) {
    return queryOptions({
        queryKey: ['relatorios', 'horas', p],
        queryFn: async () => (await api.GET('/api/v1/relatorios/horas', { params: { query: p } })).data!,
        placeholderData: keepPreviousData,
    })
}

/** Mesma regra do `Content-Disposition` da API (F16-50): `horas-2026-10-01-a-2026-10-31.csv`. */
export function nomeDoArquivo(de: string, ate: string): string {
    return `horas-${de}-a-${ate}.csv`
}

/**
 * Baixa o CSV (convenções §4, "baixar arquivo gerado pela API"): o arquivo vem como `blob` com o Bearer do cliente e
 * sai por um `<a download>` temporário. Erro da rota (`400`, `403`, `404`) chega como `ErroApi`, sem arquivo.
 */
export async function baixarRelatorioHorasCsv(p: ParametrosRelatorio): Promise<void> {
    const { data } = await api.GET('/api/v1/relatorios/horas.csv', { params: { query: p }, parseAs: 'blob' })
    const url = URL.createObjectURL(data!)
    const link = document.createElement('a')
    link.href = url
    link.download = nomeDoArquivo(p.de, p.ate)
    link.hidden = true
    document.body.append(link)
    try {
        link.click()
    } finally {
        link.remove()
        // O Firefox e o Safari ainda leem a URL logo depois do clique: revoga um pouco depois.
        setTimeout(() => URL.revokeObjectURL(url), 1_000)
    }
}
