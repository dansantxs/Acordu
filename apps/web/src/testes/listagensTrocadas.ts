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
    /** Texto do link da coluna que identifica a linha `i` (na auditoria, a frase, sem link). */
    identificacao: (i: number) => string
    /**
     * Papel do que identifica a linha na grade: o link da coluna fixa (padrão) ou, na auditoria, a própria célula de
     * cabeçalho da linha (`rowheader`, a frase do registro).
     */
    identificaPor?: 'link' | 'rowheader'
    /** Link da linha que as setas alcançam (F19-87); sem ele, o link da identificação. */
    linkDaLinha?: string
    /**
     * Campo de filtro da API cujo `400` a exportação avisa com a mensagem do campo (na auditoria, o período: `ate`); nas
     * outras, nenhum (o `400` cai no aviso genérico).
     */
    campoDoFiltro?: string
    /** Item do menu que leva à listagem (F19-40): na barra lateral ("Principal") ou nas seções de Configurações. */
    menu: { navegacao: 'Principal' | 'Seções'; item: string }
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
    /**
     * Visão de cima que "Limpar filtros" mantém (aba de situação; nos clientes, "Mostrar inativos"). A auditoria não tem
     * visão: todos os filtros dela ficam no cabeçalho.
     */
    aba?: { nome: string; parametro: string; valor: string | boolean; papel: 'tab' | 'switch' }
    /**
     * Último controle antes de "Colunas" e "Exportar CSV" (F19-87), quando não é a própria aba: na fila, "Entrega não
     * lida", depois da busca, do cliente e da categoria; na auditoria, sem filtros de cima, o último link do menu das
     * seções de Configurações.
     */
    ultimoDeCima?: { papel: 'checkbox' | 'link'; nome: string }
    /**
     * Filtro de cliente no cabeçalho (o `filtro` dos testes): some sem `cliente.ver`, e o resto filtra (F19-16). Na fila,
     * o cliente fica acima da tabela (testado em `fila.test.tsx`); nos clientes, não há filtro de cliente.
     */
    clienteNoCabecalho?: boolean
    /** Ordem padrão da API simulada (sem `ordem`); sem ela, a primeira das `ordenaveis`, crescente. */
    padrao?: string
    /** Rotas a mais que a tela pede (categorias da fila). */
    rotas?: Rotas
    total: (n: number) => string
    /** Estado vazio de hoje com o filtro (F19-15). */
    vazioComFiltro: string
    /**
     * Catálogo de colunas na ordem de hoje (id da API e rótulo) (design do F19, §1.2). A fixa é a marcada (na fila, a
     * segunda: Solicitação, depois de #; na auditoria, a terceira: O que); sem marca, a primeira.
     */
    colunas: { id: string; rotulo: string; fixa?: boolean }[]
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
        menu: { navegacao: 'Principal', item: 'Projetos' },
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
        clienteNoCabecalho: true,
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
        menu: { navegacao: 'Principal', item: 'Contratos' },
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
        clienteNoCabecalho: true,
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
        menu: { navegacao: 'Principal', item: 'Clientes' },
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
        menu: { navegacao: 'Principal', item: 'Recorrências' },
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
        clienteNoCabecalho: true,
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
    {
        listagem: 'solicitacoes',
        menu: { navegacao: 'Principal', item: 'Solicitações' },
        rota: '/solicitacoes',
        api: '/api/v1/solicitacoes',
        csv: '/api/v1/solicitacoes.csv',
        nome: 'Solicitações',
        permissoes: ['solicitacao.ver', 'cliente.ver'],
        identificacao: (i) => `Solicitação ${tres(i)}`,
        linha: (i) => ({
            id: `0199f0a0-0000-7000-8000-000000005${tres(i)}`,
            numero: i,
            titulo: `Solicitação ${tres(i)}`,
            cliente: { id: OUTRO, nome: 'Casa Verde' },
            prioridade: 'MEDIA',
            status: 'EM_ANDAMENTO',
            statusExterno: 'EM_ANDAMENTO',
            origem: 'PORTAL',
            responsavel: noFiltro(i) ? { id: RAFAEL, nome: 'Rafael Lima' } : null,
            // Aberta e prazo andam para trás com `i`: a ordem padrão (aberta mais recente primeiro) começa por 1.
            abertaEm: `${dataDe(i)}T12:00:00Z`,
            prazoResolucao: `${dataDe(i)}T18:00:00Z`,
            situacaoSla: 'NO_PRAZO',
        }),
        ordenavel: { coluna: 'Prazo', campo: 'prazoResolucao', inverte: true },
        ordenaveis: { '#': 'numero', Prioridade: 'prioridade', Prazo: 'prazoResolucao', Aberta: 'abertaEm' },
        naoOrdenaveis: ['Solicitação', 'Status', 'Responsável'],
        padrao: '-abertaEm',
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
        aba: { nome: 'Resolvidas', parametro: 'visao', valor: 'resolvidas', papel: 'tab' },
        ultimoDeCima: { papel: 'checkbox', nome: 'Entrega não lida' },
        total: (n) => `${n} ${n === 1 ? 'solicitação' : 'solicitações'}`,
        vazioComFiltro: 'Nenhuma solicitação com esses filtros',
        colunas: [
            { id: 'numero', rotulo: '#' },
            { id: 'titulo', rotulo: 'Solicitação', fixa: true },
            { id: 'status', rotulo: 'Status' },
            { id: 'prioridade', rotulo: 'Prioridade' },
            { id: 'responsavel', rotulo: 'Responsável' },
            { id: 'prazo', rotulo: 'Prazo' },
            { id: 'abertaEm', rotulo: 'Aberta' },
        ],
        secundarias: ['Status', 'Prioridade', 'Responsável', 'Aberta'],
        escondivel: 'status',
        rotas: { 'GET /api/v1/categorias': () => json([]) },
    },
    {
        listagem: 'auditoria',
        menu: { navegacao: 'Seções', item: 'Auditoria' },
        rota: '/configuracoes/auditoria',
        api: '/api/v1/auditoria',
        csv: '/api/v1/auditoria.csv',
        nome: 'Registros da auditoria',
        permissoes: ['auditoria.ver'],
        // A linha se identifica pela frase (O que, a coluna fixa), que não é link; o link da linha é o do Item.
        identificacao: (i) => `Registro ${tres(i)}`,
        identificaPor: 'rowheader',
        linkDaLinha: 'Solicitação',
        campoDoFiltro: 'ate',
        linha: (i) => ({
            id: `0199f0a0-0000-7000-8000-000000006${tres(i)}`,
            // Anda para trás com `i`: a ordem padrão (o mais recente primeiro) começa por 1.
            ocorridoEm: `${dataDe(i)}T12:00:00Z`,
            acao: 'solicitacao.status',
            frase: `Registro ${tres(i)}`,
            usuario: noFiltro(i) ? { id: RAFAEL, nome: 'Rafael Lima' } : { id: 'u1', nome: 'Ana Prado' },
            alvoTipo: 'solicitacao',
            alvoId: `0199f0a0-0000-7000-8000-000000007${tres(i)}`,
            dados: null,
            ip: null,
        }),
        ordenavel: { coluna: 'Quando', campo: 'ocorridoEm', inverte: true },
        ordenaveis: { Quando: 'ocorridoEm' },
        naoOrdenaveis: ['Quem', 'O que', 'Item'],
        padrao: '-ocorridoEm',
        filtro: {
            coluna: 'Quem',
            rotulo: 'Quem',
            campo: 'Quem',
            digitar: 'raf',
            opcao: 'Rafael Lima',
            parametro: 'quem',
            api: 'usuarioId',
            valor: RAFAEL,
        },
        ultimoDeCima: { papel: 'link', nome: 'Auditoria' },
        total: (n) => `${n} ${n === 1 ? 'registro' : 'registros'}`,
        vazioComFiltro: 'Nada com esses filtros',
        colunas: [
            { id: 'ocorridoEm', rotulo: 'Quando' },
            { id: 'quem', rotulo: 'Quem' },
            { id: 'oQue', rotulo: 'O que', fixa: true },
            { id: 'item', rotulo: 'Item' },
        ],
        secundarias: ['Item'],
        escondivel: 'quem',
    },
]

/** O que identifica a linha `i` na grade (papel e nome, para `getByRole`). */
export const linhaIdentificada = (l: ListagemTrocada, i: number) =>
    [l.identificaPor ?? 'link', { name: l.identificacao(i) }] as const

/** Coluna que identifica a linha (não se esconde). */
export const colunaFixa = (l: ListagemTrocada) => l.colunas.find((c) => c.fixa) ?? l.colunas[0]!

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
    const padrao = l.padrao ?? Object.values(l.ordenaveis)[0]!
    return {
        ...l.rotas,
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
