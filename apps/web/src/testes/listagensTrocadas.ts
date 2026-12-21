import { json, type Rotas } from './app'

/**
 * Listagens trocadas pela `Tabela` (design do F19, "Notas da divisão": os cenários de "todas as listagens trocadas"
 * são um teste parametrizado por esta lista; cada PR de tela acrescenta a sua). A API é simulada como o servidor:
 * filtra pelo cliente, ordena pelo campo de `ordem` (com `-` decrescente; sem ele, pela ordem padrão) e só então pagina.
 */

export const PADARIA = '0199f0a0-0000-7000-8000-0000000000c1'
export const OUTRO = '0199f0a0-0000-7000-8000-0000000000c2'
export const RAFAEL = '0199f0a0-0000-7000-8000-0000000000a1'
export const TOTAL_LINHAS = 120
/** Linhas que passam no filtro de coluna (uma a cada 40): três, numa página só. */
export const LINHAS_NO_FILTRO = 3
const noFiltro = (i: number) => i % 40 === 0

const tres = (n: number) => String(n).padStart(3, '0')
/** Data que anda para trás com `i`: ordenar por ela em ordem crescente inverte a ordem padrão (pelo nome). */
const dataDe = (i: number) => new Date(Date.UTC(2027, 0, 1) - i * 86_400_000).toISOString().slice(0, 10)
/** Data que anda para a frente com `i`: ordenar por ela em ordem crescente dá a ordem padrão. */
const dataAte = (i: number) => new Date(Date.UTC(2027, 0, 1) + i * 86_400_000).toISOString().slice(0, 10)

export interface ListagemTrocada {
    listagem: string
    rota: string
    api: string
    /** Rota da exportação (F19h). */
    csv: string
    /** Nome da tabela (`aria-label` da grade). */
    nome: string
    permissoes: string[]
    /** Texto do link da coluna que identifica a linha `i`. */
    identificacao: (i: number) => string
    linha: (i: number) => Record<string, unknown>
    /**
     * Coluna ordenável e o campo dela na API. `inverte`: a ordem crescente dela inverte a ordem padrão (a primeira linha
     * passa a ser a última da lista inteira); sem isso, a crescente começa pela mesma linha da padrão (clientes por Nome,
     * recorrências por Próxima).
     */
    ordenavel: { coluna: string; campo: string; inverte: boolean }
    /** Todas as colunas ordenáveis (rótulo → campo) e as que não ordenam (design do F19, §1.2). */
    ordenaveis: Record<string, string>
    naoOrdenaveis: string[]
    /**
     * Filtro de coluna usado nos testes: a coluna, o que o botão diz depois de "Filtrar", o campo do *popover*, o que se
     * digita e a opção escolhida (o resumo no cabeçalho), o parâmetro no endereço e na API e o valor.
     */
    filtro: {
        coluna: string
        rotulo: string
        campo: string
        digitar: string
        opcao: string
        parametro: string
        api: string
        valor: string
    }
    /** Visão de cima que "Limpar filtros" mantém (aba de situação; nos clientes, "Mostrar inativos"). */
    aba: { nome: string; parametro: string; valor: string | boolean; papel: 'tab' | 'switch' }
    total: (n: number) => string
    /** Estado vazio de hoje com o filtro (F19-15). */
    vazioComFiltro: string
    /** Catálogo de colunas na ordem de hoje (id da API e rótulo); a primeira é a fixa (design do F19, §1.2). */
    colunas: { id: string; rotulo: string }[]
    /** Rótulos das colunas secundárias (somem em tela estreita, F19-26). */
    secundarias: string[]
    /** Id da coluna que os testes de "Colunas" escondem. */
    escondivel: string
}

const filtroDeCliente = (coluna: string, rotulo: string) => ({
    coluna,
    rotulo,
    campo: 'Cliente',
    digitar: 'pada',
    opcao: 'Padaria Bom Grão',
    parametro: 'cliente',
    api: 'clienteId',
    valor: PADARIA,
})

export const LISTAGENS_TROCADAS: ListagemTrocada[] = [
    {
        listagem: 'projetos',
        rota: '/projetos',
        api: '/api/v1/projetos',
        csv: '/api/v1/projetos.csv',
        nome: 'Projetos',
        permissoes: ['projeto.ver', 'cliente.ver'],
        identificacao: (i) => `Projeto ${tres(i)}`,
        linha: (i) => ({
            id: `0199f0a0-0000-7000-8000-000000001${tres(i)}`,
            nome: `Projeto ${tres(i)}`,
            cliente: noFiltro(i) ? { id: PADARIA, nome: 'Padaria Bom Grão' } : { id: OUTRO, nome: 'Casa Verde' },
            contratoId: null,
            inicio: null,
            prazo: dataDe(i),
            estimativaMinutos: 600,
            status: 'EM_ANDAMENTO',
        }),
        ordenavel: { coluna: 'Prazo', campo: 'prazo', inverte: true },
        ordenaveis: { Projeto: 'nome', Prazo: 'prazo' },
        naoOrdenaveis: ['Status', 'Estimativa'],
        filtro: filtroDeCliente('Projeto', 'Projeto por cliente'),
        aba: { nome: 'Concluídos', parametro: 'situacao', valor: 'concluidos', papel: 'tab' },
        total: (n) => `${n} ${n === 1 ? 'projeto' : 'projetos'}`,
        vazioComFiltro: 'Nenhum projeto deste cliente aqui',
        colunas: [
            { id: 'nome', rotulo: 'Projeto' },
            { id: 'status', rotulo: 'Status' },
            { id: 'prazo', rotulo: 'Prazo' },
            { id: 'estimativa', rotulo: 'Estimativa' },
        ],
        secundarias: ['Status', 'Estimativa'],
        escondivel: 'status',
    },
    {
        listagem: 'contratos',
        rota: '/contratos',
        api: '/api/v1/contratos',
        csv: '/api/v1/contratos.csv',
        nome: 'Contratos',
        permissoes: ['contrato.ver', 'cliente.ver'],
        identificacao: (i) => `Cliente ${tres(i)}`,
        linha: (i) => ({
            id: `0199f0a0-0000-7000-8000-000000002${tres(i)}`,
            clienteId: noFiltro(i) ? PADARIA : OUTRO,
            clienteNome: `Cliente ${tres(i)}`,
            tipo: 'BANCO_HORAS',
            inicio: dataDe(i),
            fim: null,
            franquiaMinutos: 1800,
            status: 'ATIVO',
        }),
        ordenavel: { coluna: 'Vigência', campo: 'inicio', inverte: true },
        ordenaveis: { Cliente: 'clienteNome', Vigência: 'inicio' },
        naoOrdenaveis: ['Tipo', 'Horas', 'Situação'],
        filtro: filtroDeCliente('Cliente', 'Cliente'),
        aba: { nome: 'Encerrados', parametro: 'estado', valor: 'encerrados', papel: 'tab' },
        total: (n) => `${n} ${n === 1 ? 'contrato' : 'contratos'}`,
        vazioComFiltro: 'Nenhum contrato aqui',
        colunas: [
            { id: 'cliente', rotulo: 'Cliente' },
            { id: 'tipo', rotulo: 'Tipo' },
            { id: 'vigencia', rotulo: 'Vigência' },
            { id: 'horas', rotulo: 'Horas' },
            { id: 'situacao', rotulo: 'Situação' },
        ],
        secundarias: ['Vigência', 'Horas', 'Situação'],
        escondivel: 'tipo',
    },
    {
        listagem: 'clientes',
        rota: '/clientes',
        api: '/api/v1/clientes',
        csv: '/api/v1/clientes.csv',
        nome: 'Clientes',
        permissoes: ['cliente.ver'],
        identificacao: (i) => `Cliente ${tres(i)}`,
        linha: (i) => ({
            id: `0199f0a0-0000-7000-8000-000000003${tres(i)}`,
            nome: `Cliente ${tres(i)}`,
            documento: null,
            ativo: true,
            razaoSocial: null,
            responsavel: noFiltro(i) ? { id: RAFAEL, nome: 'Rafael Lima' } : null,
            etiquetas: [],
            exemplo: false,
        }),
        ordenavel: { coluna: 'Nome', campo: 'nome', inverte: false },
        ordenaveis: { Nome: 'nome' },
        naoOrdenaveis: ['Documento', 'Responsável', 'Etiquetas'],
        filtro: {
            coluna: 'Responsável',
            rotulo: 'Responsável',
            campo: 'Responsável',
            digitar: 'raf',
            opcao: 'Rafael Lima',
            parametro: 'responsavel',
            api: 'responsavelId',
            valor: RAFAEL,
        },
        aba: { nome: 'Mostrar inativos', parametro: 'inativos', valor: true, papel: 'switch' },
        total: (n) => `${n} ${n === 1 ? 'cliente' : 'clientes'}`,
        vazioComFiltro: 'Nenhum cliente encontrado',
        colunas: [
            { id: 'nome', rotulo: 'Nome' },
            { id: 'documento', rotulo: 'Documento' },
            { id: 'responsavel', rotulo: 'Responsável' },
            { id: 'etiquetas', rotulo: 'Etiquetas' },
        ],
        secundarias: ['Documento', 'Responsável', 'Etiquetas'],
        escondivel: 'documento',
    },
    {
        listagem: 'recorrencias',
        rota: '/recorrencias',
        api: '/api/v1/recorrencias',
        csv: '/api/v1/recorrencias.csv',
        nome: 'Recorrências',
        permissoes: ['recorrencia.ver', 'cliente.ver'],
        identificacao: (i) => `Tarefa ${tres(i)}`,
        linha: (i) => ({
            id: `0199f0a0-0000-7000-8000-000000004${tres(i)}`,
            tipoAlvo: 'CLIENTE',
            clienteId: noFiltro(i) ? PADARIA : OUTRO,
            clienteNome: noFiltro(i) ? 'Padaria Bom Grão' : 'Casa Verde',
            etiqueta: null,
            quantidadeClientes: null,
            contratoId: null,
            tipoContrato: null,
            titulo: `Tarefa ${tres(i)}`,
            responsavelId: null,
            periodicidade: 'MENSAL',
            proximaData: dataAte(i),
            status: 'ATIVA',
        }),
        ordenavel: { coluna: 'Próxima', campo: 'proximaData', inverte: false },
        ordenaveis: { Próxima: 'proximaData' },
        naoOrdenaveis: ['Tarefa', 'Repete', 'Responsável', 'Status'],
        filtro: filtroDeCliente('Tarefa', 'Tarefa por cliente'),
        aba: { nome: 'Pausadas', parametro: 'status', valor: 'pausadas', papel: 'tab' },
        total: (n) => `${n} ${n === 1 ? 'recorrência' : 'recorrências'}`,
        vazioComFiltro: 'Nenhuma recorrência deste cliente aqui',
        colunas: [
            { id: 'titulo', rotulo: 'Tarefa' },
            { id: 'periodicidade', rotulo: 'Repete' },
            { id: 'proximaData', rotulo: 'Próxima' },
            { id: 'responsavel', rotulo: 'Responsável' },
            { id: 'status', rotulo: 'Status' },
        ],
        secundarias: ['Repete', 'Responsável', 'Status'],
        escondivel: 'periodicidade',
    },
]

/** Primeira linha da lista inteira na ordem crescente e na decrescente da coluna ordenável (F19-01, F19-02, F19-04). */
export const primeiraCrescente = (l: ListagemTrocada) => (l.ordenavel.inverte ? TOTAL_LINHAS : 1)
export const primeiraDecrescente = (l: ListagemTrocada) => (l.ordenavel.inverte ? 1 : TOTAL_LINHAS)

/** Campo da linha para a ordem. */
function valor(linha: Record<string, unknown>, campo: string): string {
    return String(linha[campo] ?? '')
}

/**
 * Rotas da API simulada para a listagem: a lista (filtrada, ordenada e paginada), os clientes e a equipe dos filtros e
 * as etiquetas em uso. O filtro de coluna deixa as linhas de `noFiltro`. `semLinhas` devolve a lista vazia quando há
 * filtro.
 */
export function rotasDaListagem(l: ListagemTrocada, { semLinhas = false } = {}): Rotas {
    const todas = Array.from({ length: TOTAL_LINHAS }, (_, n) => l.linha(n + 1))
    const padrao = Object.values(l.ordenaveis)[0]!
    return {
        'GET /api/v1/clientes': () =>
            json({ itens: [{ id: PADARIA, nome: 'Padaria Bom Grão' }], pagina: 1, tamanhoPagina: 20, total: 1 }),
        [`GET /api/v1/clientes/${PADARIA}`]: () => json({ id: PADARIA, nome: 'Padaria Bom Grão', contatos: [] }),
        'GET /api/v1/clientes/etiquetas': () => json(['Varejo']),
        'GET /api/v1/equipe': () =>
            json([
                { id: 'u1', nome: 'Ana Prado' },
                { id: RAFAEL, nome: 'Rafael Lima' },
            ]),
        [`GET ${l.api}`]: (_, url) => {
            const filtro = url.searchParams.get(l.filtro.api)
            const ordem = url.searchParams.get('ordem') ?? padrao
            const campo = ordem.replace(/^-/, '')
            const sinal = ordem.startsWith('-') ? -1 : 1
            const filtradas = todas
                .filter((_, n) => !filtro || (!semLinhas && filtro === l.filtro.valor && noFiltro(n + 1)))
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
    }
}
