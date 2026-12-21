import { json, type Rotas } from './app'

/**
 * Listagens trocadas pela `Tabela` (design do F19, "Notas da divisão": os cenários de "todas as listagens trocadas"
 * são um teste parametrizado por esta lista; cada PR de tela acrescenta a sua). A API é simulada como o servidor:
 * filtra pelo cliente, ordena pelo campo de `ordem` (com `-` decrescente; sem ele, pela ordem padrão) e só então pagina.
 */

export const PADARIA = '0199f0a0-0000-7000-8000-0000000000c1'
export const OUTRO = '0199f0a0-0000-7000-8000-0000000000c2'
export const TOTAL_LINHAS = 120
/** Linhas da Padaria (uma a cada 40): três, numa página só. */
export const LINHAS_DA_PADARIA = 3

const tres = (n: number) => String(n).padStart(3, '0')
/** Data que anda para trás com `i`: ordenar por ela em ordem crescente inverte a ordem padrão (pelo nome). */
const dataDe = (i: number) => new Date(Date.UTC(2027, 0, 1) - i * 86_400_000).toISOString().slice(0, 10)

export interface ListagemTrocada {
    listagem: string
    rota: string
    api: string
    /** Nome da tabela (`aria-label` da grade). */
    nome: string
    permissoes: string[]
    /** Texto do link da coluna que identifica a linha `i`. */
    identificacao: (i: number) => string
    linha: (i: number) => Record<string, unknown>
    /** Coluna ordenável que não é a ordem padrão, e o campo dela na API. */
    ordenavel: { coluna: string; campo: string }
    /** Todas as colunas ordenáveis (rótulo → campo) e as que não ordenam (design do F19, §1.2). */
    ordenaveis: Record<string, string>
    naoOrdenaveis: string[]
    /** Coluna do filtro de cliente e o que o botão diz depois de "Filtrar". */
    filtroCliente: { coluna: string; rotulo: string }
    /** Aba de cima e o parâmetro dela no endereço. */
    aba: { nome: string; parametro: string; valor: string }
    total: (n: number) => string
    /** Estado vazio de hoje com o filtro de cliente (F19-15). */
    vazioComFiltro: string
}

export const LISTAGENS_TROCADAS: ListagemTrocada[] = [
    {
        listagem: 'projetos',
        rota: '/projetos',
        api: '/api/v1/projetos',
        nome: 'Projetos',
        permissoes: ['projeto.ver', 'cliente.ver'],
        identificacao: (i) => `Projeto ${tres(i)}`,
        linha: (i) => ({
            id: `0199f0a0-0000-7000-8000-000000001${tres(i)}`,
            nome: `Projeto ${tres(i)}`,
            cliente: i % 40 === 0 ? { id: PADARIA, nome: 'Padaria Bom Grão' } : { id: OUTRO, nome: 'Casa Verde' },
            contratoId: null,
            inicio: null,
            prazo: dataDe(i),
            estimativaMinutos: 600,
            status: 'EM_ANDAMENTO',
        }),
        ordenavel: { coluna: 'Prazo', campo: 'prazo' },
        ordenaveis: { Projeto: 'nome', Prazo: 'prazo' },
        naoOrdenaveis: ['Status', 'Estimativa'],
        filtroCliente: { coluna: 'Projeto', rotulo: 'Projeto por cliente' },
        aba: { nome: 'Concluídos', parametro: 'situacao', valor: 'concluidos' },
        total: (n) => `${n} ${n === 1 ? 'projeto' : 'projetos'}`,
        vazioComFiltro: 'Nenhum projeto deste cliente aqui',
    },
    {
        listagem: 'contratos',
        rota: '/contratos',
        api: '/api/v1/contratos',
        nome: 'Contratos',
        permissoes: ['contrato.ver', 'cliente.ver'],
        identificacao: (i) => `Cliente ${tres(i)}`,
        linha: (i) => ({
            id: `0199f0a0-0000-7000-8000-000000002${tres(i)}`,
            clienteId: i % 40 === 0 ? PADARIA : OUTRO,
            clienteNome: `Cliente ${tres(i)}`,
            tipo: 'BANCO_HORAS',
            inicio: dataDe(i),
            fim: null,
            franquiaMinutos: 1800,
            status: 'ATIVO',
        }),
        ordenavel: { coluna: 'Vigência', campo: 'inicio' },
        ordenaveis: { Cliente: 'clienteNome', Vigência: 'inicio' },
        naoOrdenaveis: ['Tipo', 'Horas', 'Situação'],
        filtroCliente: { coluna: 'Cliente', rotulo: 'Cliente' },
        aba: { nome: 'Encerrados', parametro: 'estado', valor: 'encerrados' },
        total: (n) => `${n} ${n === 1 ? 'contrato' : 'contratos'}`,
        vazioComFiltro: 'Nenhum contrato aqui',
    },
]

/** Campo da linha para a ordem e para o filtro de cliente. */
function valor(linha: Record<string, unknown>, campo: string): string {
    return String(linha[campo] ?? '')
}
const clienteDa = (linha: Record<string, unknown>) =>
    String((linha.cliente as { id?: string } | undefined)?.id ?? linha.clienteId)

/**
 * Rotas da API simulada para a listagem: a lista (filtrada, ordenada e paginada) e os clientes do filtro. `semLinhas`
 * devolve a lista vazia quando há filtro de cliente.
 */
export function rotasDaListagem(l: ListagemTrocada, { semLinhas = false } = {}): Rotas {
    const todas = Array.from({ length: TOTAL_LINHAS }, (_, n) => l.linha(n + 1))
    const padrao = Object.values(l.ordenaveis)[0]!
    return {
        [`GET ${l.api}`]: (_, url) => {
            const cliente = url.searchParams.get('clienteId')
            const ordem = url.searchParams.get('ordem') ?? padrao
            const campo = ordem.replace(/^-/, '')
            const sinal = ordem.startsWith('-') ? -1 : 1
            const filtradas = todas
                .filter((linha) => !cliente || (!semLinhas && clienteDa(linha) === cliente))
                .sort((a, b) => sinal * valor(a, campo).localeCompare(valor(b, campo)))
            const pagina = Number(url.searchParams.get('pagina') ?? 1)
            const tamanho = Number(url.searchParams.get('tamanhoPagina') ?? 50)
            return json({
                itens: filtradas.slice((pagina - 1) * tamanho, pagina * tamanho),
                pagina,
                tamanhoPagina: tamanho,
                total: filtradas.length,
            })
        },
        'GET /api/v1/clientes': () =>
            json({ itens: [{ id: PADARIA, nome: 'Padaria Bom Grão' }], pagina: 1, tamanhoPagina: 20, total: 1 }),
        [`GET /api/v1/clientes/${PADARIA}`]: () => json({ id: PADARIA, nome: 'Padaria Bom Grão', contatos: [] }),
    }
}
