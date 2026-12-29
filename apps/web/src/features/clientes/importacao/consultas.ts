import { api } from '@/shared/api/cliente'
import type { components } from '@/shared/api/interno'
import { enviarSoPara, type DonoDaImportacao } from './sessaoDaImportacao'

/** O que o arquivo traz: são dois arquivos, importados um de cada vez (contrato §4.4). */
export type TipoImportacao = 'clientes' | 'contatos'

type LinhaDeClientes = components['schemas']['LinhaDaPreviaDto']
type LinhaDeContatos = components['schemas']['LinhaDaPreviaDeContatosDto']

export type SituacaoDaLinha = components['schemas']['SituacaoDaLinha']

/** Uma linha do arquivo, de qualquer um dos dois tipos: `clienteExistente` só vem na de clientes, `cliente` na de contatos. */
export type LinhaDoArquivo = Pick<LinhaDeClientes, 'numero' | 'nome' | 'situacao' | 'motivo' | 'erros'> &
    Partial<Pick<LinhaDeClientes, 'clienteExistente'>> &
    Partial<Pick<LinhaDeContatos, 'cliente'>>

export interface Previa {
    linhasDoArquivo: number
    novas: number
    jaExistem: number
    comErro: number
    colunasIgnoradas: string[]
    linhas: LinhaDoArquivo[]
    arquivoRecusadas: string | null
}

export interface Resultado {
    gravadas: number
    puladas: number
    recusadas: number
    linhas: LinhaDoArquivo[]
    arquivoRecusadas: string | null
}

/** Limites da API (contrato §4.4). O tamanho é conferido antes de enviar. */
export const TAMANHO_MAXIMO = 2 * 1024 * 1024
export const ARQUIVO_GRANDE = 'O arquivo passa do limite de 2 MB. Divida-o em arquivos menores.'

/** O arquivo nem chegou a sair do computador: grande demais, ou o navegador não o leu. A mensagem é para quem usa. */
export class ErroDoArquivo extends Error {}

/**
 * Os bytes do arquivo na memória. A prévia e a confirmação mandam a mesma cópia: se a planilha for salva de novo entre
 * as duas, entra o que a pessoa conferiu.
 */
export async function copiarArquivo(arquivo: File): Promise<Blob> {
    if (arquivo.size > TAMANHO_MAXIMO) throw new ErroDoArquivo(ARQUIVO_GRANDE)
    try {
        return new Blob([await arquivo.arrayBuffer()], { type: 'text/csv' })
    } catch {
        // Mudou, foi movido ou apagado depois de escolhido, ou outro programa o mantém preso (`NotReadableError`).
        throw new ErroDoArquivo(
            'O navegador não conseguiu ler o arquivo. Ele pode ter mudado de lugar ou sido salvo de novo depois de escolhido. Escolha o arquivo outra vez.',
        )
    }
}

/** Campo `arquivo`, com nome fixo: o da pessoa não importa para a API. */
function corpo(copia: Blob) {
    const formulario = new FormData()
    formulario.append('arquivo', copia, 'importacao.csv')
    // O openapi-fetch manda FormData como está e deixa o navegador pôr o boundary.
    return { body: formulario as never }
}

export async function preverImportacao(
    dono: DonoDaImportacao,
    tipo: TipoImportacao,
    copia: Blob,
    signal: AbortSignal,
): Promise<Previa> {
    const opcoes = { ...corpo(copia), fetch: enviarSoPara(dono), signal }
    const { data } =
        tipo === 'clientes'
            ? await api.POST('/api/v1/importacoes/clientes/previa', opcoes)
            : await api.POST('/api/v1/importacoes/contatos/previa', opcoes)
    const { linhasDoArquivo, novas, jaExistem, comErro, ...resto } = data!
    return {
        ...resto,
        linhasDoArquivo: Number(linhasDoArquivo),
        novas: Number(novas),
        jaExistem: Number(jaExistem),
        comErro: Number(comErro),
    }
}

export async function confirmarImportacao(
    dono: DonoDaImportacao,
    tipo: TipoImportacao,
    copia: Blob,
): Promise<Resultado> {
    const opcoes = { ...corpo(copia), fetch: enviarSoPara(dono) }
    const { data } =
        tipo === 'clientes'
            ? await api.POST('/api/v1/importacoes/clientes', opcoes)
            : await api.POST('/api/v1/importacoes/contatos', opcoes)
    const { gravadas, puladas, recusadas, ...resto } = data!
    return { ...resto, gravadas: Number(gravadas), puladas: Number(puladas), recusadas: Number(recusadas) }
}

export async function buscarModelo(tipo: TipoImportacao): Promise<Blob> {
    const { data } =
        tipo === 'clientes'
            ? await api.GET('/api/v1/importacoes/clientes/modelo.csv', { parseAs: 'blob' })
            : await api.GET('/api/v1/importacoes/contatos/modelo.csv', { parseAs: 'blob' })
    return data!
}

/** O CSV das recusadas vem pronto da API, em base64: os bytes são salvos como estão (BOM incluído). */
export function csvDasRecusadas(base64: string): Blob {
    return new Blob([Uint8Array.from(atob(base64), (c) => c.charCodeAt(0))], { type: 'text/csv;charset=utf-8' })
}
