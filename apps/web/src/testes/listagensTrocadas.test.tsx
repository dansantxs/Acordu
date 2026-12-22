import { cleanup, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { filaDeAvisos } from '@/shared/avisos/avisos'
import { reiniciarParaTestes } from '@/shared/sessao/sessao'
import { abrir, abrirComoNaProducao, comPerfil, comSessao, json, semSessao, type Rotas } from './app'
import {
    colunaFixa,
    linhaIdentificada,
    LINHAS_NO_FILTRO,
    LISTAGENS_TROCADAS,
    primeiraCrescente,
    primeiraDecrescente,
    rotasDaListagem,
    TOTAL_LINHAS,
    type ListagemTrocada,
} from './listagensTrocadas'

/**
 * Ordem e filtro pelo cabeçalho, total anunciado e teclado (F19g), colunas escolhidas e exportação (F19h) em todas as
 * listagens trocadas pela `Tabela` (design do F19, §1.2 e "Notas da divisão"). Cada PR de tela acrescenta a sua
 * listagem a `LISTAGENS_TROCADAS` (a fila entrou no F19i, com os endereços com filtro, F19-12, e o cliente sem
 * `cliente.ver`, F19-16; a auditoria no F19j, com o item do menu sem a permissão, F19-40).
 */

const cabecalho = (rotulo: string) => screen.getByRole('columnheader', { name: new RegExp(`^${rotulo}`) })
const grade = (l: ListagemTrocada) => screen.getByRole('grid', { name: l.nome })
const linhasDaGrade = (l: ListagemTrocada) => within(grade(l)).getAllByRole('row').slice(1)
const chamadasDaLista = (chamadas: ReturnType<typeof comPerfil>, l: ListagemTrocada) =>
    chamadas.filter((c) => c.metodo === 'GET' && c.caminho === l.api)
const busca = (roteador: Awaited<ReturnType<typeof abrir>>) => roteador.state.location.search as Record<string, unknown>
type Usuario = ReturnType<typeof userEvent.setup>

async function abrirListagem(
    l: ListagemTrocada,
    endereco = l.rota,
    opcoes?: { semLinhas?: boolean; rotas?: Rotas; permissoes?: string[] },
) {
    const chamadas = comPerfil(opcoes?.permissoes ?? l.permissoes, { ...rotasDaListagem(l, opcoes), ...opcoes?.rotas })
    const roteador = await abrir(endereco)
    await screen.findByRole('grid', { name: l.nome })
    return { chamadas, roteador, usuario: userEvent.setup() }
}

/** Endereço com o filtro de coluna dos testes já aplicado. */
const comFiltro = (l: ListagemTrocada) => `${l.filtro.parametro}=${l.filtro.valor}`
/** A visão de cima no endereço (`situacao=concluidos&`), onde a listagem tem uma (a auditoria não tem). */
const comAba = (l: ListagemTrocada) => (l.aba ? `${l.aba.parametro}=${l.aba.valor}&` : '')
/** A visão de cima como parâmetro do endereço, para conferir que ficou. */
const abaNaBusca = (l: ListagemTrocada) => (l.aba ? { [l.aba.parametro]: l.aba.valor } : {})

/** Abre o filtro de coluna do cabeçalho e escolhe a opção dos testes. */
async function aplicarFiltro(l: ListagemTrocada, usuario: Usuario) {
    await usuario.click(screen.getByRole('button', { name: `Filtrar ${l.filtro.rotulo}` }))
    const filtro = await screen.findByRole('dialog', { name: `Filtrar ${l.filtro.rotulo}` })
    await usuario.type(within(filtro).getByRole('combobox', { name: l.filtro.campo }), l.filtro.digitar)
    await usuario.click(await screen.findByRole('option', { name: l.filtro.opcao }))
}

/** Na grade, do cabeçalho focado: pela seta para a direita, o botão do filtro de coluna (onde quer que esteja). */
async function irAoFiltro(l: ListagemTrocada, usuario: Usuario) {
    const botao = screen.getByRole('button', { name: new RegExp(`^Filtrar ${l.filtro.rotulo}`) })
    for (let i = 0; i < 10 && !botao.matches(':focus'); i++) await usuario.keyboard('{ArrowRight}')
    return botao
}

/** A visão de cima que "Limpar filtros" mantém: a aba escolhida ou "Mostrar inativos" ligado. */
function abaMarcada(l: ListagemTrocada) {
    if (!l.aba) return
    if (l.aba.papel === 'tab')
        expect(screen.getByRole('tab', { name: l.aba.nome })).toHaveAttribute('aria-selected', 'true')
    else expect(screen.getByRole('switch', { name: l.aba.nome })).toBeChecked()
}

/**
 * O último controle antes de "Colunas": a aba escolhida, "Mostrar inativos", na fila "Entrega não lida" e, na auditoria
 * (sem filtros de cima), o link da seção no menu de Configurações.
 */
const ultimoFiltroDeCima = (l: ListagemTrocada) =>
    l.ultimoDeCima
        ? screen.getByRole(l.ultimoDeCima.papel, { name: l.ultimoDeCima.nome })
        : l.aba!.papel === 'tab'
          ? screen.getByRole('tab', { selected: true })
          : screen.getByRole('switch', { name: l.aba!.nome })

/** Marca da ordem (a seta) no cabeçalho, fora do botão de filtro. */
const marcasDeOrdem = (cabecalhoDaColuna: HTMLElement) =>
    [...cabecalhoDaColuna.querySelectorAll('svg')].filter((svg) => !svg.closest('button'))

/** Rótulos dos cabeçalhos da grade, na ordem da tela. */
const rotulosNaTela = (l: ListagemTrocada) =>
    within(grade(l))
        .getAllByRole('columnheader')
        .map((c) => c.textContent?.trim())
const rotuloDe = (l: ListagemTrocada, id: string) => l.colunas.find((c) => c.id === id)!.rotulo
const chaveDasColunas = (l: ListagemTrocada, usuario = 'u1') => `acordu.colunas.${l.listagem}.${usuario}`

/** Abre "Colunas" e devolve o *popover*. */
async function abrirColunas(usuario: Usuario) {
    await usuario.click(screen.getByRole('button', { name: 'Colunas' }))
    return screen.findByRole('dialog', { name: 'Colunas' })
}

/** Esconde a coluna em "Colunas" e fecha o *popover*. */
async function esconder(l: ListagemTrocada, usuario: Usuario, id = l.escondivel) {
    const menu = await abrirColunas(usuario)
    await usuario.click(within(menu).getByRole('checkbox', { name: rotuloDe(l, id) }))
    await usuario.keyboard('{Escape}')
    await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Colunas' })).not.toBeInTheDocument())
}

/** O que a tela baixa: a URL do arquivo criada e o clique no `<a download>` temporário. */
function vigiarDownload() {
    const criar = vi.fn<(arquivo: Blob) => string>(() => 'blob:lista')
    vi.stubGlobal('URL', Object.assign(URL, { createObjectURL: criar, revokeObjectURL: vi.fn() }))
    const clique = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
    return { criar, clique }
}

const CONTEUDO_CSV = '\uFEFFColuna;Outra\r\n'
const arquivoCsv = () => new Response(CONTEUDO_CSV, { headers: { 'content-type': 'text/csv; charset=utf-8' } })
const problema = (status: number, tipo: string, detail?: string) =>
    json({ type: `https://acordu.app.br/erros/${tipo}`, title: tipo, status, detail }, status)

/** Parâmetros de uma chamada, sem os que não são filtro nem ordem, em ordem de nome. */
const filtrosEOrdem = (consulta: URLSearchParams) =>
    [...consulta.entries()].filter(([nome]) => !['pagina', 'tamanhoPagina', 'coluna'].includes(nome)).sort()

describe.each(LISTAGENS_TROCADAS)('listagem trocada: $listagem', (l) => {
    beforeEach(() => {
        reiniciarParaTestes()
        localStorage.clear()
        // Os avisos de erro ficam até serem fechados: os de um teste não passam para o seguinte.
        for (const aviso of filaDeAvisos.visibleToasts) filaDeAvisos.close(aviso.key)
    })
    afterEach(() => {
        vi.unstubAllGlobals()
        vi.restoreAllMocks()
        vi.useRealTimers()
        Reflect.deleteProperty(window, 'matchMedia')
    })

    // F19-94 (axe: `aria-valid-attr-value`): a aba escolhida aponta, pelo `aria-controls`, para o painel que existe na
    // tela, também depois de trocar de aba (o `TabPanel` com `key`, como no Panorama).
    it.runIf(l.aba?.papel === 'tab')('Listagem_TrocarDeAba_AriaControlsDaAbaEscolhidaTemOPainel', async () => {
        const { usuario } = await abrirListagem(l)
        const nomes = screen.getAllByRole('tab').map((aba) => aba.textContent!.trim())
        expect(nomes.length).toBeGreaterThan(1)
        for (const nome of [...nomes.slice(1), nomes[0]!]) {
            await usuario.click(screen.getByRole('tab', { name: nome }))
            await waitFor(() =>
                expect(screen.getByRole('tab', { name: nome })).toHaveAttribute('aria-selected', 'true'),
            )
            const aba = screen.getByRole('tab', { name: nome })
            const alvo = document.getElementById(aba.getAttribute('aria-controls')!)
            expect(alvo).not.toBeNull()
            expect(alvo).toHaveAttribute('role', 'tabpanel')
            expect(alvo).toContainElement(screen.getByRole('grid', { name: l.nome }))
        }
    })

    // F19-01
    it('Listagem_CabecalhoOrdenavelComVariasPaginas_ListaInteiraNaOrdemAPartirDaPagina1', async () => {
        const { chamadas, roteador, usuario } = await abrirListagem(l, `${l.rota}?pagina=2`)
        await within(grade(l)).findByRole(...linhaIdentificada(l, 51))

        await usuario.click(cabecalho(l.ordenavel.coluna))

        // A primeira linha da lista inteira na ordem crescente da coluna não estava na página da tela (a 2); onde a data
        // anda para trás, é a última da ordem padrão, que não estava nem na primeira página.
        await within(grade(l)).findByRole(...linhaIdentificada(l, primeiraCrescente(l)))
        expect(within(linhasDaGrade(l)[0]!).getByRole(...linhaIdentificada(l, primeiraCrescente(l)))).toBeVisible()
        expect(busca(roteador)).toEqual(expect.objectContaining({ ordem: l.ordenavel.campo }))
        expect(busca(roteador)).not.toHaveProperty('pagina')
        const ultima = chamadasDaLista(chamadas, l).at(-1)!
        expect(ultima.consulta.get('ordem')).toBe(l.ordenavel.campo)
        expect(ultima.consulta.get('pagina')).toBe('1')
    })

    // F19-02
    it('Listagem_MesmoCabecalhoDuasETresVezes_InverteEVoltaAOrdemPadraoForaDoEndereco', async () => {
        const { chamadas, roteador, usuario } = await abrirListagem(l)
        await usuario.click(cabecalho(l.ordenavel.coluna))
        await waitFor(() => expect(busca(roteador).ordem).toBe(l.ordenavel.campo))
        await usuario.click(cabecalho(l.ordenavel.coluna))
        await waitFor(() => expect(busca(roteador).ordem).toBe(`-${l.ordenavel.campo}`))
        await within(grade(l)).findByRole(...linhaIdentificada(l, primeiraDecrescente(l)))
        expect(within(linhasDaGrade(l)[0]!).getByRole(...linhaIdentificada(l, primeiraDecrescente(l)))).toBeVisible()
        expect(chamadasDaLista(chamadas, l).at(-1)!.consulta.get('ordem')).toBe(`-${l.ordenavel.campo}`)

        await usuario.click(cabecalho(l.ordenavel.coluna))
        await waitFor(() => expect(busca(roteador)).not.toHaveProperty('ordem'))
        expect(chamadasDaLista(chamadas, l).at(-1)!.consulta.has('ordem')).toBe(false)
        expect(cabecalho(l.ordenavel.coluna)).toHaveAttribute('aria-sort', 'none')
    })

    // F19-03
    it('Listagem_Ordenada_DirecaoPeloDesenhoDaSetaESoNasOrdenaveis', async () => {
        const { usuario } = await abrirListagem(l)
        const seta = () => cabecalho(l.ordenavel.coluna).querySelector('svg path')!.getAttribute('d')
        const semOrdem = seta()
        await usuario.click(cabecalho(l.ordenavel.coluna))
        await waitFor(() => expect(cabecalho(l.ordenavel.coluna)).toHaveAttribute('aria-sort', 'ascending'))
        const crescente = seta()
        await usuario.click(cabecalho(l.ordenavel.coluna))
        await waitFor(() => expect(cabecalho(l.ordenavel.coluna)).toHaveAttribute('aria-sort', 'descending'))
        // O sinal é a forma da seta, não só a cor: as três formas são diferentes.
        expect(new Set([semOrdem, crescente, seta()]).size).toBe(3)

        for (const rotulo of Object.keys(l.ordenaveis)) expect(cabecalho(rotulo)).toHaveAttribute('aria-sort')
        for (const rotulo of l.naoOrdenaveis) {
            expect(cabecalho(rotulo)).not.toHaveAttribute('aria-sort')
            expect(marcasDeOrdem(cabecalho(rotulo))).toHaveLength(0)
        }
    })

    // F19-04
    it('Listagem_EnderecoComOrdem_MesmaOrdemAoAbrirEPedidaAApi', async () => {
        const { chamadas } = await abrirListagem(l, `${l.rota}?ordem=-${l.ordenavel.campo}`)
        await within(grade(l)).findByRole(...linhaIdentificada(l, primeiraDecrescente(l)))
        expect(cabecalho(l.ordenavel.coluna)).toHaveAttribute('aria-sort', 'descending')
        expect(chamadasDaLista(chamadas, l).at(-1)!.consulta.get('ordem')).toBe(`-${l.ordenavel.campo}`)
    })

    // F19-07
    it('Listagem_EnderecoComOrdemDesconhecida_OrdemPadraoSemMandarAApi', async () => {
        const { chamadas, roteador } = await abrirListagem(l, `${l.rota}?ordem=xyz`)
        await within(grade(l)).findByRole(...linhaIdentificada(l, 1))
        expect(busca(roteador)).not.toHaveProperty('ordem')
        expect(chamadasDaLista(chamadas, l).every((c) => !c.consulta.has('ordem'))).toBe(true)
        for (const rotulo of Object.keys(l.ordenaveis)) expect(cabecalho(rotulo)).toHaveAttribute('aria-sort', 'none')
    })

    // F19-10
    it('Listagem_FiltroPeloCabecalhoComVariasPaginas_ListaInteiraFiltradaDaPagina1ComOTotalDoFiltro', async () => {
        const { chamadas, roteador, usuario } = await abrirListagem(l, `${l.rota}?pagina=2`)
        expect(await screen.findByText(`Página 2 de 3 · ${TOTAL_LINHAS} no total`)).toBeInTheDocument()

        await aplicarFiltro(l, usuario)

        await waitFor(() => expect(busca(roteador)[l.filtro.parametro]).toBe(l.filtro.valor))
        expect(busca(roteador)).not.toHaveProperty('pagina')
        const ultima = chamadasDaLista(chamadas, l).at(-1)!
        expect(ultima.consulta.get(l.filtro.api)).toBe(l.filtro.valor)
        expect(ultima.consulta.get('pagina')).toBe('1')
        await waitFor(() => expect(linhasDaGrade(l)).toHaveLength(LINHAS_NO_FILTRO))
        expect(screen.getByText(l.total(LINHAS_NO_FILTRO))).toBeInTheDocument()
        // Uma página só no filtro: a paginação some (como hoje com uma página).
        expect(screen.queryByRole('navigation', { name: 'Páginas' })).not.toBeInTheDocument()
    })

    // F19-11
    it('Listagem_FiltroAplicado_CabecalhoMostraEmTextoELimparFiltrosAparece', async () => {
        const { usuario } = await abrirListagem(l)
        expect(screen.queryByRole('button', { name: 'Limpar filtros' })).not.toBeInTheDocument()
        await aplicarFiltro(l, usuario)
        const botao = await screen.findByRole('button', {
            name: `Filtrar ${l.filtro.rotulo}, filtrado: ${l.filtro.opcao}`,
        })
        // O sinal não depende só de cor: o valor do filtro aparece em texto no cabeçalho.
        expect(within(cabecalho(l.filtro.coluna)).getByText(l.filtro.opcao)).toBeVisible()
        expect(cabecalho(l.filtro.coluna)).toContainElement(botao)
        expect(screen.getByRole('button', { name: 'Limpar filtros' })).toBeInTheDocument()
    })

    // F19-14
    it('Listagem_LimparFiltros_TiraOClienteEMantemAAbaEAOrdem', async () => {
        const { roteador, chamadas, usuario } = await abrirListagem(
            l,
            `${l.rota}?${comAba(l)}${comFiltro(l)}&ordem=${l.ordenavel.campo}`,
        )
        await usuario.click(await screen.findByRole('button', { name: 'Limpar filtros' }))
        await waitFor(() => expect(busca(roteador)).not.toHaveProperty(l.filtro.parametro))
        expect(busca(roteador)).toEqual(expect.objectContaining({ ...abaNaBusca(l), ordem: l.ordenavel.campo }))
        expect(chamadasDaLista(chamadas, l).at(-1)!.consulta.has(l.filtro.api)).toBe(false)
        abaMarcada(l)
        await waitFor(() => expect(screen.queryByRole('button', { name: 'Limpar filtros' })).not.toBeInTheDocument())
        // O botão some com os filtros, e o foco vai para a tabela (não se perde).
        expect(grade(l)).toContainElement(document.activeElement as HTMLElement)
    })

    // F19-12
    it('Listagem_EnderecoComFiltroAplicado_AoAbrirOuRecarregarMesmosFiltrosEMesmoResultado', async () => {
        const endereco = `${l.rota}?${comAba(l)}${comFiltro(l)}&ordem=${l.ordenavel.campo}`
        const { chamadas, roteador } = await abrirListagem(l, endereco)
        const conferir = async () => {
            await waitFor(() => expect(linhasDaGrade(l)).toHaveLength(LINHAS_NO_FILTRO))
            expect(
                await screen.findByRole('button', { name: `Filtrar ${l.filtro.rotulo}, filtrado: ${l.filtro.opcao}` }),
            ).toBeVisible()
            abaMarcada(l)
            expect(cabecalho(l.ordenavel.coluna)).toHaveAttribute('aria-sort', 'ascending')
            return filtrosEOrdem(chamadasDaLista(chamadas, l).at(-1)!.consulta)
        }
        const antes = await conferir()
        expect(new URLSearchParams(antes).get(l.filtro.api)).toBe(l.filtro.valor)
        // Recarregar (ou abrir o mesmo endereço em outra aba): os mesmos filtros e o mesmo pedido à API.
        const href = roteador.state.location.href
        cleanup()
        chamadas.length = 0
        await abrir(href)
        await screen.findByRole('grid', { name: l.nome })
        expect(await conferir()).toEqual(antes)
    })

    // F19-16 (na fila, o cliente fica acima da tabela: fila.test.tsx)
    it.runIf(Boolean(l.clienteNoCabecalho))(
        'Listagem_SemClienteVer_SemFiltroDeClienteNoCabecalhoEAAbaFiltra',
        async () => {
            const { chamadas, roteador, usuario } = await abrirListagem(l, l.rota, {
                permissoes: l.permissoes.filter((p) => p !== 'cliente.ver'),
            })
            await within(grade(l)).findByRole(...linhaIdentificada(l, 1))
            expect(screen.queryByRole('button', { name: new RegExp(`^Filtrar ${l.filtro.rotulo}`) })).toBeNull()
            expect(within(cabecalho(l.filtro.coluna)).queryByRole('button')).toBeNull()
            const antes = chamadasDaLista(chamadas, l).length
            await usuario.click(screen.getByRole('tab', { name: l.aba!.nome }))
            await waitFor(() => expect(busca(roteador)[l.aba!.parametro]).toBe(l.aba!.valor))
            await waitFor(() => expect(chamadasDaLista(chamadas, l).length).toBeGreaterThan(antes))
            expect(chamadas.some((c) => c.caminho === '/api/v1/clientes')).toBe(false)
        },
    )

    // F19-15
    it('Listagem_FiltroSemNenhumaLinha_EstadoVazioDeHojeComCabecalhoEFiltroAVista', async () => {
        await abrirListagem(l, `${l.rota}?${comFiltro(l)}`, { semLinhas: true })
        expect(await within(grade(l)).findByText(l.vazioComFiltro)).toBeVisible()
        expect(cabecalho(l.filtro.coluna)).toBeVisible()
        expect(
            await screen.findByRole('button', {
                name: `Filtrar ${l.filtro.rotulo}, filtrado: ${l.filtro.opcao}`,
            }),
        ).toBeVisible()
        expect(screen.getByRole('button', { name: 'Limpar filtros' })).toBeVisible()
        expect(screen.getByText(l.total(0))).toBeInTheDocument()
    })

    // F19-87
    it('Listagem_SoTeclado_FiltrosDeCimaTabelaPelasSetasEPaginacaoComFocoAVista', async () => {
        const { roteador, usuario } = await abrirListagem(l)
        await within(grade(l)).findByRole(...linhaIdentificada(l, 1))
        // Filtros de cima: as abas de situação (nos clientes, a busca e "Mostrar inativos"; na fila, as visões, a busca,
        // o cliente e "Entrega não lida").
        ultimoFiltroDeCima(l).focus()
        // Depois deles, "Colunas" e "Exportar CSV", com o foco à vista.
        await usuario.tab()
        const colunas = screen.getByRole('button', { name: 'Colunas' })
        expect(colunas).toHaveFocus()
        expect(colunas).toHaveAttribute('data-focus-visible')
        await usuario.tab()
        const exportar = screen.getByRole('button', { name: 'Exportar CSV' })
        expect(exportar).toHaveFocus()
        expect(exportar).toHaveAttribute('data-focus-visible')
        // Tab entra na tabela numa parada só (a primeira linha).
        await usuario.tab()
        expect(linhasDaGrade(l)[0]).toHaveFocus()
        expect(linhasDaGrade(l)[0]).toHaveAttribute('data-focus-visible')
        // Pelas setas: o cabeçalho ordenável (Enter ordena), o filtro de coluna e o link da linha.
        await usuario.keyboard('{ArrowUp}')
        const primeiro = within(grade(l)).getAllByRole('columnheader')[0]!
        expect(primeiro).toHaveFocus()
        expect(primeiro).toHaveAttribute('data-focus-visible')
        const filtro = await irAoFiltro(l, usuario)
        expect(filtro).toHaveFocus()
        // Do filtro, a seta para baixo desce à primeira linha, e as setas chegam ao link dela.
        await usuario.keyboard('{ArrowDown}')
        const link = within(linhasDaGrade(l)[0]!).getByRole('link', { name: l.linkDaLinha ?? l.identificacao(1) })
        for (let i = 0; i < 10 && !link.matches(':focus'); i++) await usuario.keyboard('{ArrowLeft}')
        // Na auditoria, o link (Item) fica à direita da coluna do filtro.
        for (let i = 0; i < 10 && !link.matches(':focus'); i++) await usuario.keyboard('{ArrowRight}')
        await waitFor(() => expect(link).toHaveFocus())
        // Tab sai da tabela para a paginação.
        await usuario.tab()
        const paginacao = screen.getByRole('navigation', { name: 'Páginas' })
        expect(paginacao).toContainElement(document.activeElement as HTMLElement)
        await usuario.tab()
        expect(within(paginacao).getByRole('link', { name: 'Próxima' })).toHaveFocus()
        expect(busca(roteador)).not.toHaveProperty('ordem')
    })

    // F19-88
    it('Listagem_FiltroAbertoPeloTeclado_EscOuEscolherFechaEFocoVoltaAoBotao', async () => {
        const { roteador, usuario } = await abrirListagem(l)
        const botao = screen.getByRole('button', { name: `Filtrar ${l.filtro.rotulo}` })
        // Na grade: da primeira linha, o cabeçalho e o botão do filtro de coluna.
        linhasDaGrade(l)[0]!.focus()
        await usuario.keyboard('{ArrowUp}')
        await irAoFiltro(l, usuario)
        expect(botao).toHaveFocus()
        await usuario.keyboard('{Enter}')
        const filtro = await screen.findByRole('dialog', { name: `Filtrar ${l.filtro.rotulo}` })
        const campo = within(filtro).getByRole('combobox', { name: l.filtro.campo })
        await waitFor(() => expect(campo).toHaveFocus())
        // Esc fecha a lista de opções e, de novo, o filtro; o foco volta ao botão.
        await usuario.keyboard('{Escape}')
        if (screen.queryByRole('dialog', { name: `Filtrar ${l.filtro.rotulo}` })) await usuario.keyboard('{Escape}')
        await waitFor(() =>
            expect(screen.queryByRole('dialog', { name: `Filtrar ${l.filtro.rotulo}` })).not.toBeInTheDocument(),
        )
        await waitFor(() => expect(botao).toHaveFocus())
        expect(busca(roteador)).not.toHaveProperty(l.filtro.parametro)

        // Escolher pelo teclado fecha e devolve o foco ao botão, que agora diz o filtro.
        await usuario.keyboard('{Enter}')
        const deNovo = await screen.findByRole('dialog', { name: `Filtrar ${l.filtro.rotulo}` })
        await usuario.type(within(deNovo).getByRole('combobox', { name: l.filtro.campo }), l.filtro.digitar)
        await screen.findByRole('option', { name: l.filtro.opcao })
        const opcao = screen.getByRole('option', { name: l.filtro.opcao })
        for (let i = 0; i < 3 && !opcao.hasAttribute('data-focused'); i++) await usuario.keyboard('{ArrowDown}')
        expect(opcao).toHaveAttribute('data-focused')
        await usuario.keyboard('{Enter}')
        await waitFor(() => expect(busca(roteador)[l.filtro.parametro]).toBe(l.filtro.valor))
        await waitFor(() =>
            expect(
                screen.getByRole('button', { name: `Filtrar ${l.filtro.rotulo}, filtrado: ${l.filtro.opcao}` }),
            ).toHaveFocus(),
        )
    })

    // F19-90
    it('Listagem_OrdenarFiltrarETrocarDePagina_TotalNovoNaRegiaoVivaSemTirarOFoco', async () => {
        const { usuario } = await abrirListagem(l)
        const total = screen.getByText(l.total(TOTAL_LINHAS))
        expect(total).toHaveAttribute('aria-live', 'polite')
        expect(total).toHaveTextContent(`${l.total(TOTAL_LINHAS)}, página 1 de 3`)

        // Ordenar pelo teclado: o foco fica no cabeçalho e a região continua lá, com o total.
        linhasDaGrade(l)[0]!.focus()
        await usuario.keyboard('{ArrowUp}')
        const coluna = within(grade(l))
            .getAllByRole('columnheader')
            .find((c) => c.textContent?.startsWith(l.ordenavel.coluna))!
        while (!coluna.contains(document.activeElement)) await usuario.keyboard('{ArrowRight}')
        await usuario.keyboard('{Enter}')
        await waitFor(() => expect(coluna).toHaveAttribute('aria-sort', 'ascending'))
        expect(coluna).toHaveFocus()
        expect(total).toBeInTheDocument()

        // Trocar de página: a região diz a página nova, e o foco fica no link usado.
        const proxima = screen.getByRole('link', { name: 'Próxima' })
        await usuario.click(proxima)
        await waitFor(() => expect(total).toHaveTextContent(`${l.total(TOTAL_LINHAS)}, página 2 de 3`))

        // Filtrar: o novo total na mesma região.
        await aplicarFiltro(l, usuario)
        await waitFor(() => expect(total).toHaveTextContent(new RegExp(`^${l.total(LINHAS_NO_FILTRO)}$`)))
    })

    // F19-91
    it('Listagem_BotaoDeFiltroDeColuna_NomeComAColunaEOFiltroAtivo', async () => {
        const { usuario } = await abrirListagem(l)
        const botao = within(cabecalho(l.filtro.coluna)).getByRole('button')
        expect(botao).toHaveAccessibleName(`Filtrar ${l.filtro.rotulo}`)
        await aplicarFiltro(l, usuario)
        await waitFor(() =>
            expect(within(cabecalho(l.filtro.coluna)).getByRole('button')).toHaveAccessibleName(
                `Filtrar ${l.filtro.rotulo}, filtrado: ${l.filtro.opcao}`,
            ),
        )
    })

    // F19-40
    it('Menu_SemAPermissaoDeVerAListagem_ItemNaoAparece', async () => {
        // A permissão de ver a listagem é a primeira; a pessoa tem todas as das outras listagens. A tela aberta é a da
        // auditoria (sem a permissão dela, a explicação de sempre), que mostra a barra lateral e o menu das seções.
        const [permissao] = l.permissoes
        const todas = [...new Set(LISTAGENS_TROCADAS.flatMap((o) => o.permissoes))]
        const auditoria = LISTAGENS_TROCADAS.find((o) => o.listagem === 'auditoria')!
        const menu = async () => (await screen.findAllByRole('navigation', { name: l.menu.navegacao }))[0]!

        comPerfil(todas, rotasDaListagem(auditoria))
        await abrir(auditoria.rota)
        expect(within(await menu()).getByRole('link', { name: l.menu.item })).toBeInTheDocument()

        cleanup()
        const chamadas = comPerfil(
            todas.filter((p) => p !== permissao),
            rotasDaListagem(auditoria),
        )
        await abrir(auditoria.rota)
        const semAPermissao = await menu()
        expect(within(semAPermissao).getAllByRole('link').length).toBeGreaterThan(0)
        expect(within(semAPermissao).queryByRole('link', { name: l.menu.item })).toBeNull()
        // Nem a lista nem a exportação são pedidas à API.
        expect(chamadas.some((c) => c.caminho === l.api || c.caminho === l.csv)).toBe(false)
    })

    // F19-18
    it('Colunas_PessoaQueNuncaEscolheu_ColunasDeHojeNaOrdemDeHoje', async () => {
        const { usuario } = await abrirListagem(l)
        expect(rotulosNaTela(l)).toEqual(l.colunas.map((c) => c.rotulo))
        const menu = await abrirColunas(usuario)
        const marcadores = within(menu).getAllByRole('checkbox')
        expect(marcadores.map((m) => m.closest('label')?.textContent)).toEqual(
            l.colunas.map((c) => (c === colunaFixa(l) ? `${c.rotulo} (sempre visível)` : c.rotulo)),
        )
        for (const marcador of marcadores) expect(marcador).toBeChecked()
    })

    // F19-19
    it('Colunas_EsconderUmaColuna_SomeDaTabelaSemMudarOEndereco', async () => {
        const { roteador, usuario } = await abrirListagem(l, `${l.rota}?ordem=${l.ordenavel.campo}`)
        const antes = roteador.state.location.href
        await esconder(l, usuario)
        expect(rotulosNaTela(l)).toEqual(l.colunas.filter((c) => c.id !== l.escondivel).map((c) => c.rotulo))
        expect(within(grade(l)).queryByRole('columnheader', { name: rotuloDe(l, l.escondivel) })).toBeNull()
        expect(roteador.state.location.href).toBe(antes)
    })

    // F19-20
    it('Colunas_ColunaEscondidaAoVoltarOuReabrirONavegador_ContinuaEscondidaSoNaquelaListagem', async () => {
        const { usuario } = await abrirListagem(l)
        await esconder(l, usuario)
        const semAEscondida = l.colunas.filter((c) => c.id !== l.escondivel).map((c) => c.rotulo)

        // Sai e volta (ou recarrega, ou fecha e abre o navegador): a escolha está no armazenamento do navegador.
        cleanup()
        await abrir(l.rota)
        await screen.findByRole('grid', { name: l.nome })
        expect(rotulosNaTela(l)).toEqual(semAEscondida)
        expect(Object.keys(localStorage)).toEqual([chaveDasColunas(l)])

        // Outra listagem continua com as colunas padrão dela.
        cleanup()
        const outra = LISTAGENS_TROCADAS.find((o) => o !== l)!
        comPerfil([...l.permissoes, ...outra.permissoes], rotasDaListagem(outra))
        await abrir(outra.rota)
        await screen.findByRole('grid', { name: outra.nome })
        expect(rotulosNaTela(outra)).toEqual(outra.colunas.map((c) => c.rotulo))
    })

    // F19-21
    it('Colunas_ColunaQueIdentificaALinha_MarcadaETravadaComOMotivo', async () => {
        const { usuario } = await abrirListagem(l)
        const menu = await abrirColunas(usuario)
        const fixa = within(menu).getByRole('checkbox', {
            name: new RegExp(`^${colunaFixa(l).rotulo}.*sempre visível`),
        })
        expect(fixa).toBeChecked()
        expect(fixa).toBeDisabled()
        await usuario.click(fixa)
        expect(fixa).toBeChecked()
        await usuario.keyboard('{Escape}')
        await waitFor(() => expect(rotulosNaTela(l)).toContain(colunaFixa(l).rotulo))
    })

    // F19-22
    it('Colunas_RestaurarColunas_VoltaAsColunasPadraoDaListagem', async () => {
        const { usuario } = await abrirListagem(l)
        await esconder(l, usuario)
        expect(localStorage.getItem(chaveDasColunas(l))).not.toBeNull()
        const menu = await abrirColunas(usuario)
        await usuario.click(within(menu).getByRole('button', { name: 'Restaurar colunas' }))
        expect(within(menu).getByRole('checkbox', { name: rotuloDe(l, l.escondivel) })).toBeChecked()
        expect(localStorage.getItem(chaveDasColunas(l))).toBeNull()
        await usuario.keyboard('{Escape}')
        await waitFor(() => expect(rotulosNaTela(l)).toEqual(l.colunas.map((c) => c.rotulo)))
    })

    // F19-23
    it('Colunas_OutraPessoaNoMesmoNavegador_ColunasPadraoSemAEscolhaDaPrimeira', async () => {
        // A pessoa A escondeu colunas neste navegador; a Ana (B) entra.
        const escolhaDeA = JSON.stringify({ versao: 1, ocultas: [l.escondivel], mostradas: [] })
        localStorage.setItem(chaveDasColunas(l, 'pessoa-a'), escolhaDeA)
        const { usuario } = await abrirListagem(l)
        expect(rotulosNaTela(l)).toEqual(l.colunas.map((c) => c.rotulo))

        // A escolha de B fica com B; a de A não muda.
        const outraColuna = l.colunas.at(-1)!.id
        await esconder(l, usuario, outraColuna)
        expect(JSON.parse(localStorage.getItem(chaveDasColunas(l))!)).toEqual({
            versao: 1,
            ocultas: [outraColuna],
            mostradas: [],
        })
        expect(localStorage.getItem(chaveDasColunas(l, 'pessoa-a'))).toBe(escolhaDeA)
    })

    // F19-24
    it('Colunas_MesmaPessoaEmOutroAparelho_ColunasPadrao', async () => {
        const { roteador, usuario } = await abrirListagem(l)
        await esconder(l, usuario)
        // O endereço não leva a escolha: o mesmo endereço, noutro navegador (sem nada guardado), abre o padrão.
        const endereco = roteador.state.location.href
        expect(endereco).toBe(l.rota)
        cleanup()
        localStorage.clear()
        await abrir(endereco)
        await screen.findByRole('grid', { name: l.nome })
        expect(rotulosNaTela(l)).toEqual(l.colunas.map((c) => c.rotulo))
    })

    // F19-25
    it('Colunas_EscolhaComColunaQueDeixouDeExistir_IgnoraAColunaVelhaEMostraAsNovas', async () => {
        localStorage.setItem(
            chaveDasColunas(l),
            JSON.stringify({ versao: 1, ocultas: ['coluna-que-saiu', l.escondivel], mostradas: ['outra-que-saiu'] }),
        )
        const { usuario } = await abrirListagem(l)
        // As válidas da escolha valem; a que não existe é ignorada; as que a escolha não cita (novas) aparecem.
        expect(rotulosNaTela(l)).toEqual(l.colunas.filter((c) => c.id !== l.escondivel).map((c) => c.rotulo))
        const menu = await abrirColunas(usuario)
        expect(within(menu).getAllByRole('checkbox')).toHaveLength(l.colunas.length)
    })

    // F19-26
    it('Colunas_TelaEstreita_IdentificacaoAVistaSecundariasSomemETabelaRolaDentroDaCaixa', async () => {
        // 375 px: nenhuma largura do Tailwind (40, 48 e 64rem) cabe.
        window.matchMedia = vi.fn((consulta: string) => ({
            matches: false,
            media: consulta,
            addEventListener: () => {},
            removeEventListener: () => {},
        })) as unknown as typeof window.matchMedia
        const { usuario } = await abrirListagem(l)
        expect(cabecalho(colunaFixa(l).rotulo)).not.toHaveClass('hidden')
        for (const rotulo of l.secundarias) expect(cabecalho(rotulo)).toHaveClass('hidden')
        for (const c of l.colunas.filter((c) => !l.secundarias.includes(c.rotulo)))
            expect(cabecalho(c.rotulo)).not.toHaveClass('hidden')
        // Se não couber, a tabela rola de lado dentro da própria caixa, não a página.
        expect(grade(l).parentElement).toHaveClass('overflow-x-auto')

        // A secundária que a pessoa mostra aparece também na tela estreita.
        const secundaria = l.secundarias[0]!
        const menu = await abrirColunas(usuario)
        const marcador = within(menu).getByRole('checkbox', { name: secundaria })
        expect(marcador).not.toBeChecked()
        await usuario.click(marcador)
        expect(marcador).toBeChecked()
        await usuario.keyboard('{Escape}')
        await waitFor(() => expect(cabecalho(secundaria)).not.toHaveClass('hidden'))
        const id = l.colunas.find((c) => c.rotulo === secundaria)!.id
        expect(JSON.parse(localStorage.getItem(chaveDasColunas(l))!).mostradas).toEqual([id])
    })

    // F19-33 (e a parte do front do F19-27 e do F19-28: os mesmos filtros e ordem da lista e as colunas visíveis)
    it('Exportar_ComFiltroOrdemEColunaEscondida_RotaCsvComOsParametrosDaListaENomeComADataDaEmpresa', async () => {
        // 18/12 às 01h30 em UTC ainda é 17/12 em São Paulo (o fuso da empresa).
        vi.useFakeTimers({ toFake: ['Date'] })
        vi.setSystemTime(new Date('2026-12-18T01:30:00Z'))
        const { criar, clique } = vigiarDownload()
        const { chamadas, usuario } = await abrirListagem(
            l,
            `${l.rota}?${comAba(l)}${comFiltro(l)}&ordem=-${l.ordenavel.campo}`,
            { rotas: { [`GET ${l.csv}`]: arquivoCsv } },
        )
        await esconder(l, usuario)
        await usuario.click(screen.getByRole('button', { name: 'Exportar CSV' }))
        await waitFor(() => expect(clique).toHaveBeenCalledOnce())

        const csv = chamadas.find((c) => c.caminho === l.csv)!
        const lista = chamadasDaLista(chamadas, l).at(-1)!
        expect(filtrosEOrdem(csv.consulta)).toEqual(filtrosEOrdem(lista.consulta))
        expect(csv.consulta.get(l.filtro.api)).toBe(l.filtro.valor)
        expect(csv.consulta.get('ordem')).toBe(`-${l.ordenavel.campo}`)
        expect(csv.consulta.has('pagina')).toBe(false)
        expect(csv.consulta.getAll('coluna')).toEqual(l.colunas.map((c) => c.id).filter((id) => id !== l.escondivel))
        // O nome é o da API (listagem e data de hoje no fuso da empresa), sem o nome do fornecedor.
        expect((clique.mock.contexts[0] as HTMLAnchorElement).download).toBe(`${l.listagem}-2026-12-17.csv`)
        expect(criar).toHaveBeenCalledOnce()
        // O arquivo é o da API, byte a byte (com o BOM).
        expect([...new Uint8Array(await criar.mock.calls[0]![0].arrayBuffer())]).toEqual([
            ...new TextEncoder().encode(CONTEUDO_CSV),
        ])
        expect(document.querySelector('a[download]')).toBeNull()
    })

    // F19-33 (premissa do desenvolvedor: a coluna que só some por falta de largura vai no arquivo)
    it('Exportar_TelaEstreitaComColunaSecundariaSumida_ArquivoLevaTodasAsColunasNaoEscondidas', async () => {
        window.matchMedia = vi.fn((consulta: string) => ({
            matches: false,
            media: consulta,
            addEventListener: () => {},
            removeEventListener: () => {},
        })) as unknown as typeof window.matchMedia
        const { criar, clique } = vigiarDownload()
        const { chamadas, usuario } = await abrirListagem(l, l.rota, { rotas: { [`GET ${l.csv}`]: arquivoCsv } })
        for (const rotulo of l.secundarias) expect(cabecalho(rotulo)).toHaveClass('hidden')
        await usuario.click(screen.getByRole('button', { name: 'Exportar CSV' }))
        await waitFor(() => expect(clique).toHaveBeenCalledOnce())
        expect(criar).toHaveBeenCalledOnce()
        const csv = chamadas.find((c) => c.caminho === l.csv)!
        expect(csv.consulta.getAll('coluna')).toEqual(l.colunas.map((c) => c.id))
    })

    // F19-35
    it('Exportar_ListaAcimaDoLimite_AvisaQuePassouEPedeParaFiltrarSemArquivo', async () => {
        const { criar, clique } = vigiarDownload()
        const { usuario } = await abrirListagem(l, l.rota, {
            rotas: {
                [`GET ${l.csv}`]: () =>
                    problema(422, 'exportacao-grande-demais', 'A lista passou de 10.000 linhas. Filtre para exportar.'),
            },
        })
        await usuario.click(screen.getByRole('button', { name: 'Exportar CSV' }))
        expect(await screen.findByText('A lista passou de 10.000 linhas. Filtre para exportar.')).toBeVisible()
        expect(criar).not.toHaveBeenCalled()
        expect(clique).not.toHaveBeenCalled()
    })

    // F19-37
    it.each([
        [
            'sem rede',
            () => {
                throw new TypeError('Failed to fetch')
            },
            'Sem conexão com o servidor. Confira a internet e tente de novo.',
        ],
        [
            'conexão que cai no meio do arquivo',
            () =>
                new Response(
                    new ReadableStream({
                        start(controle) {
                            controle.enqueue(new TextEncoder().encode('Coluna;Outra\r\nmetade;'))
                            controle.error(new TypeError('network error'))
                        },
                    }),
                    { headers: { 'content-type': 'text/csv; charset=utf-8' } },
                ),
            'Sem conexão com o servidor. Confira a internet e tente de novo.',
        ],
        [
            'erro da API',
            () => problema(500, 'erro-interno'),
            'O servidor não conseguiu concluir agora. Tente de novo em instantes.',
        ],
        [
            // Campo que a pessoa não escolheu como filtro (a coluna, a ordem): o aviso genérico, sem a mensagem técnica.
            '400 em campo que não é filtro (coluna): o aviso genérico',
            () =>
                json(
                    {
                        type: 'https://acordu.app.br/erros/validacao',
                        title: 'Dados inválidos',
                        status: 400,
                        errors: { coluna: ['A coluna xyz não existe nesta lista. Aceitas: nome.'] },
                    },
                    400,
                ),
            'Não deu para concluir.',
        ],
    ])('Exportar_FalhaAoMontarOArquivo_AvisaOErroSemArquivoParcial (%s)', async (_caso, resposta, aviso) => {
        const { criar, clique } = vigiarDownload()
        const { usuario } = await abrirListagem(l, l.rota, { rotas: { [`GET ${l.csv}`]: resposta } })
        await usuario.click(screen.getByRole('button', { name: 'Exportar CSV' }))
        expect(await screen.findByText(aviso)).toBeVisible()
        expect(criar).not.toHaveBeenCalled()
        expect(clique).not.toHaveBeenCalled()
        // O botão volta a funcionar para tentar de novo.
        expect(screen.getByRole('button', { name: 'Exportar CSV' })).toBeEnabled()
    })

    // F19-64 (na auditoria, o período): 400 num campo de filtro da tela avisa a mensagem do campo.
    it.runIf(Boolean(l.campoDoFiltro))('Exportar_FiltroRecusadoPelaApi_AvisaAMensagemDoCampoSemArquivo', async () => {
        const { criar, clique } = vigiarDownload()
        const { usuario } = await abrirListagem(l, l.rota, {
            rotas: {
                [`GET ${l.csv}`]: () =>
                    json(
                        {
                            type: 'https://acordu.app.br/erros/validacao',
                            title: 'Dados inválidos',
                            status: 400,
                            errors: { [l.campoDoFiltro!]: ['O filtro não vale para esta lista.'] },
                        },
                        400,
                    ),
            },
        })
        await usuario.click(screen.getByRole('button', { name: 'Exportar CSV' }))
        expect(await screen.findByText('O filtro não vale para esta lista.')).toBeVisible()
        expect(screen.queryByText('Não deu para concluir.')).toBeNull()
        expect(criar).not.toHaveBeenCalled()
        expect(clique).not.toHaveBeenCalled()
    })

    // F19-48
    it('Exportar_SessaoEncerradaNoMeio_SemArquivoEVaiAoLogin', async () => {
        const { criar, clique } = vigiarDownload()
        let renovacoes = 0
        comPerfil(l.permissoes, {
            ...rotasDaListagem(l),
            // A primeira renovação abre a sessão; a do meio da exportação é recusada.
            '/api/v1/auth/refresh': () => (renovacoes++ === 0 ? comSessao() : semSessao()),
            [`GET ${l.csv}`]: () => new Response(null, { status: 401 }),
        })
        const { roteador } = abrirComoNaProducao(l.rota)
        await screen.findByRole('grid', { name: l.nome })
        await userEvent.setup().click(screen.getByRole('button', { name: 'Exportar CSV' }))
        await waitFor(() => expect(roteador.state.location.pathname).toBe('/entrar'))
        expect(roteador.state.location.search).toEqual({ voltar: l.rota })
        expect(criar).not.toHaveBeenCalled()
        expect(clique).not.toHaveBeenCalled()
        expect(screen.queryByText('Erro 401')).not.toBeInTheDocument()
    })
})
