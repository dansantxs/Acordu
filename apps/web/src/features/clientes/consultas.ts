import { keepPreviousData, queryOptions } from '@tanstack/react-query'
import { api, seVersao } from '@/shared/api/cliente'
import type { components, paths } from '@/shared/api/interno'

export type ClienteResumo = components['schemas']['ClienteResumoDto']
export type Cliente = components['schemas']['ClienteDto']
export type Contato = components['schemas']['ContatoDto']
export type DadosCliente = components['schemas']['ClienteRequest']
export type DadosContato = components['schemas']['ContatoRequest']

export type Endereco = components['schemas']['EnderecoDto']

export interface FiltrosClientes {
    busca?: string
    inativos?: boolean
    etiqueta?: string
    responsavel?: string
    /** `nome` ou `-nome` (`ORDENS_CLIENTES`); a ordem padrão (nome) fica fora (F19-04). */
    ordem?: string
    pagina?: number
    /** Abre a janela de novo cliente (Ctrl+K); não filtra. */
    novo?: boolean
}

/** Mesmo limite do domínio (`Cliente.MaximoEtiquetas`). */
export const MAXIMO_ETIQUETAS = 10

export const TAMANHO_PAGINA = 50

/** Colunas ordenáveis da tabela e o campo de `ordem` na API (design do F19, §1.2): Nome. */
export const ORDENS_CLIENTES = { nome: 'nome' } as const

/** Colunas da lista, com os ids do catálogo da API (`coluna` do `/clientes.csv`). */
export type ColunaClientes = NonNullable<
    NonNullable<paths['/api/v1/clientes.csv']['get']['parameters']['query']>['coluna']
>[number]

/** Filtros da lista na API (os mesmos na lista e no `.csv`, F19-27). */
const filtrosNaApi = (filtros: FiltrosClientes) => ({
    busca: filtros.busca || undefined,
    // Sem "mostrar inativos", só os ativos; com ele, todos.
    ativo: filtros.inativos ? undefined : true,
    etiqueta: filtros.etiqueta,
    responsavelId: filtros.responsavel,
    ordem: filtros.ordem,
})

/** Chaves sob `clientes` (convenções §4): o sinal de tempo real `cliente` invalida lista e fichas juntas. */
export function consultaClientes({ novo, ...filtros }: FiltrosClientes) {
    return queryOptions({
        queryKey: ['clientes', 'lista', filtros],
        queryFn: async () =>
            (
                await api.GET('/api/v1/clientes', {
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

/** O CSV da lista inteira nos filtros e na ordem da tela, com as colunas da escolha (design do F19, §1.2). */
export async function exportarClientes(filtros: FiltrosClientes, colunas: ColunaClientes[]): Promise<Blob> {
    const { data } = await api.GET('/api/v1/clientes.csv', {
        params: { query: { ...filtrosNaApi(filtros), coluna: colunas } },
        parseAs: 'blob',
    })
    return data!
}

/** Etiquetas em uso, para sugerir no formulário e montar o filtro. */
export const consultaEtiquetas = queryOptions({
    queryKey: ['clientes', 'etiquetas'],
    queryFn: async () => (await api.GET('/api/v1/clientes/etiquetas')).data!,
})

export function consultaCliente(id: string) {
    return queryOptions({
        queryKey: ['clientes', id],
        queryFn: async () => (await api.GET('/api/v1/clientes/{id}', { params: { path: { id } } })).data!,
    })
}

export async function criarCliente(dados: DadosCliente): Promise<Cliente> {
    return (await api.POST('/api/v1/clientes', { body: dados })).data!
}

export async function editarCliente(cliente: Cliente, dados: DadosCliente): Promise<Cliente> {
    const { data } = await api.PATCH('/api/v1/clientes/{id}', {
        params: { path: { id: cliente.id } },
        body: dados,
        ...seVersao(cliente.versao),
    })
    return data!
}

export async function inativarCliente(cliente: Cliente): Promise<void> {
    await api.DELETE('/api/v1/clientes/{id}', { params: { path: { id: cliente.id } }, ...seVersao(cliente.versao) })
}

export async function reativarCliente(cliente: Cliente): Promise<void> {
    await api.POST('/api/v1/clientes/{id}/reativacao', {
        params: { path: { id: cliente.id } },
        ...seVersao(cliente.versao),
    })
}

export async function reativarContato(cliente: Cliente, contato: Contato): Promise<void> {
    await api.POST('/api/v1/clientes/{id}/contatos/{contatoId}/reativacao', {
        params: { path: { id: cliente.id, contatoId: contato.id } },
        ...seVersao(cliente.versao),
    })
}

export async function adicionarContato(cliente: Cliente, dados: DadosContato): Promise<Contato> {
    return (await api.POST('/api/v1/clientes/{id}/contatos', { params: { path: { id: cliente.id } }, body: dados }))
        .data!
}

export async function editarContato(cliente: Cliente, contato: Contato, dados: DadosContato): Promise<Contato> {
    const { data } = await api.PATCH('/api/v1/clientes/{id}/contatos/{contatoId}', {
        params: { path: { id: cliente.id, contatoId: contato.id } },
        body: dados,
        ...seVersao(cliente.versao),
    })
    return data!
}

export type PreviaAnonimizacao = components['schemas']['PreviaAnonimizacaoDto']

/**
 * O que a confirmação da anonimização mostra (contrato §4.2). Fora da chave `clientes` e sem cache: cada abertura confere de
 * novo, e só a janela decide quando reler. Sem rede, falha na hora em vez de esperar em silêncio. O e-mail entra na chave porque a
 * triagem e os outros cadastros são achados por ele: se mudar com a janela aberta, a prévia antiga não vale.
 */
export function consultaPreviaAnonimizacao(clienteId: string, { id: contatoId, email }: Pick<Contato, 'id' | 'email'>) {
    return queryOptions({
        queryKey: ['previa-anonimizacao', clienteId, contatoId, email],
        queryFn: async () =>
            (
                await api.GET('/api/v1/clientes/{id}/contatos/{contatoId}/anonimizacao', {
                    params: { path: { id: clienteId, contatoId } },
                })
            ).data!,
        staleTime: 0,
        gcTime: 0,
        refetchOnWindowFocus: false,
        refetchOnReconnect: false,
        networkMode: 'always',
    })
}

/** Apaga os dados de identificação do contato, sem volta (F22). Repetir é seguro: o já anonimizado volta como está. */
export async function anonimizarContato(cliente: Cliente, contato: Contato): Promise<void> {
    await api.POST('/api/v1/clientes/{id}/contatos/{contatoId}/anonimizacao', {
        params: { path: { id: cliente.id, contatoId: contato.id } },
        ...seVersao(cliente.versao),
    })
}

export async function inativarContato(cliente: Cliente, contato: Contato): Promise<void> {
    await api.DELETE('/api/v1/clientes/{id}/contatos/{contatoId}', {
        params: { path: { id: cliente.id, contatoId: contato.id } },
        ...seVersao(cliente.versao),
    })
}

/** Texto opcional: vazio vira `null`, como a API guarda. */
export function opcional(valor: FormDataEntryValue | null): string | null {
    const texto = typeof valor === 'string' ? valor.trim() : ''
    return texto === '' ? null : texto
}

export type EscopoPortal = NonNullable<components['schemas']['EscopoPortal']>

/** Convida (ou reconvida: o convite pendente anterior deixa de valer) o contato para o portal (contrato §4.2). */
export async function convidarParaPortal(cliente: Cliente, contato: Contato, escopo: EscopoPortal): Promise<void> {
    await api.POST('/api/v1/clientes/{id}/contatos/{contatoId}/acesso-portal', {
        params: { path: { id: cliente.id, contatoId: contato.id } },
        body: { escopoPortal: escopo },
    })
}

/** Muda o que o contato vê no portal; vale para o acesso ativo ou para o convite pendente. */
export async function mudarEscopoPortal(cliente: Cliente, contato: Contato, escopo: EscopoPortal): Promise<void> {
    await api.PATCH('/api/v1/clientes/{id}/contatos/{contatoId}/acesso-portal', {
        params: { path: { id: cliente.id, contatoId: contato.id } },
        body: { escopoPortal: escopo },
    })
}

/** Revoga o acesso, o convite pendente e os links por solicitação do contato; dá para convidar de novo. */
export async function revogarPortal(cliente: Cliente, contato: Contato): Promise<void> {
    await api.DELETE('/api/v1/clientes/{id}/contatos/{contatoId}/acesso-portal', {
        params: { path: { id: cliente.id, contatoId: contato.id } },
    })
}
