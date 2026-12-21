import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { reiniciarParaTestes } from '@/shared/sessao/sessao'
import { abrir, comPerfil } from './app'
import {
    LINHAS_DA_PADARIA,
    LISTAGENS_TROCADAS,
    PADARIA,
    rotasDaListagem,
    TOTAL_LINHAS,
    type ListagemTrocada,
} from './listagensTrocadas'

/**
 * Ordem e filtro pelo cabeçalho, total anunciado e teclado em todas as listagens trocadas pela `Tabela` (F19g; design
 * do F19, §1.2 e "Notas da divisão"). Cada PR de tela acrescenta a sua listagem a `LISTAGENS_TROCADAS`.
 */

const cabecalho = (rotulo: string) => screen.getByRole('columnheader', { name: new RegExp(`^${rotulo}`) })
const grade = (l: ListagemTrocada) => screen.getByRole('grid', { name: l.nome })
const linhasDaGrade = (l: ListagemTrocada) => within(grade(l)).getAllByRole('row').slice(1)
const chamadasDaLista = (chamadas: ReturnType<typeof comPerfil>, l: ListagemTrocada) =>
    chamadas.filter((c) => c.metodo === 'GET' && c.caminho === l.api)
const busca = (roteador: Awaited<ReturnType<typeof abrir>>) => roteador.state.location.search as Record<string, unknown>

async function abrirListagem(l: ListagemTrocada, endereco = l.rota, opcoes?: { semLinhas?: boolean }) {
    const chamadas = comPerfil(l.permissoes, rotasDaListagem(l, opcoes))
    const roteador = await abrir(endereco)
    await screen.findByRole('grid', { name: l.nome })
    return { chamadas, roteador, usuario: userEvent.setup() }
}

/** Abre o filtro de cliente do cabeçalho e escolhe a Padaria. */
async function filtrarPelaPadaria(l: ListagemTrocada, usuario: ReturnType<typeof userEvent.setup>) {
    await usuario.click(screen.getByRole('button', { name: `Filtrar ${l.filtroCliente.rotulo}` }))
    const filtro = await screen.findByRole('dialog', { name: `Filtrar ${l.filtroCliente.rotulo}` })
    await usuario.type(within(filtro).getByRole('combobox', { name: 'Cliente' }), 'pada')
    await usuario.click(await screen.findByRole('option', { name: 'Padaria Bom Grão' }))
}

describe.each(LISTAGENS_TROCADAS)('listagem trocada: $listagem', (l) => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    // F19-01
    it('Listagem_CabecalhoOrdenavelComVariasPaginas_ListaInteiraNaOrdemAPartirDaPagina1', async () => {
        const { chamadas, roteador, usuario } = await abrirListagem(l, `${l.rota}?pagina=2`)
        await within(grade(l)).findByRole('link', { name: l.identificacao(51) })

        await usuario.click(cabecalho(l.ordenavel.coluna))

        // A última linha da lista inteira na ordem padrão é a primeira na ordem crescente da coluna (a data anda para
        // trás): não estava nem na página da tela nem na primeira.
        await within(grade(l)).findByRole('link', { name: l.identificacao(TOTAL_LINHAS) })
        expect(within(linhasDaGrade(l)[0]!).getByRole('link', { name: l.identificacao(TOTAL_LINHAS) })).toBeVisible()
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
        await within(grade(l)).findByRole('link', { name: l.identificacao(1) })
        expect(within(linhasDaGrade(l)[0]!).getByRole('link', { name: l.identificacao(1) })).toBeVisible()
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
            expect(cabecalho(rotulo).querySelector('svg')).toBeNull()
        }
    })

    // F19-04
    it('Listagem_EnderecoComOrdem_MesmaOrdemAoAbrirEPedidaAApi', async () => {
        const { chamadas } = await abrirListagem(l, `${l.rota}?ordem=-${l.ordenavel.campo}`)
        await within(grade(l)).findByRole('link', { name: l.identificacao(1) })
        expect(cabecalho(l.ordenavel.coluna)).toHaveAttribute('aria-sort', 'descending')
        expect(chamadasDaLista(chamadas, l).at(-1)!.consulta.get('ordem')).toBe(`-${l.ordenavel.campo}`)
    })

    // F19-07
    it('Listagem_EnderecoComOrdemDesconhecida_OrdemPadraoSemMandarAApi', async () => {
        const { chamadas, roteador } = await abrirListagem(l, `${l.rota}?ordem=xyz`)
        await within(grade(l)).findByRole('link', { name: l.identificacao(1) })
        expect(busca(roteador)).not.toHaveProperty('ordem')
        expect(chamadasDaLista(chamadas, l).every((c) => !c.consulta.has('ordem'))).toBe(true)
        for (const rotulo of Object.keys(l.ordenaveis)) expect(cabecalho(rotulo)).toHaveAttribute('aria-sort', 'none')
    })

    // F19-10
    it('Listagem_FiltroPeloCabecalhoComVariasPaginas_ListaInteiraFiltradaDaPagina1ComOTotalDoFiltro', async () => {
        const { chamadas, roteador, usuario } = await abrirListagem(l, `${l.rota}?pagina=2`)
        expect(await screen.findByText(`Página 2 de 3 · ${TOTAL_LINHAS} no total`)).toBeInTheDocument()

        await filtrarPelaPadaria(l, usuario)

        await waitFor(() => expect(busca(roteador).cliente).toBe(PADARIA))
        expect(busca(roteador)).not.toHaveProperty('pagina')
        const ultima = chamadasDaLista(chamadas, l).at(-1)!
        expect(ultima.consulta.get('clienteId')).toBe(PADARIA)
        expect(ultima.consulta.get('pagina')).toBe('1')
        await waitFor(() => expect(linhasDaGrade(l)).toHaveLength(LINHAS_DA_PADARIA))
        expect(screen.getByText(l.total(LINHAS_DA_PADARIA))).toBeInTheDocument()
        // Uma página só no filtro: a paginação some (como hoje com uma página).
        expect(screen.queryByRole('navigation', { name: 'Páginas' })).not.toBeInTheDocument()
    })

    // F19-11
    it('Listagem_FiltroAplicado_CabecalhoMostraEmTextoELimparFiltrosAparece', async () => {
        const { usuario } = await abrirListagem(l)
        expect(screen.queryByRole('button', { name: 'Limpar filtros' })).not.toBeInTheDocument()
        await filtrarPelaPadaria(l, usuario)
        const botao = await screen.findByRole('button', {
            name: `Filtrar ${l.filtroCliente.rotulo}, filtrado: Padaria Bom Grão`,
        })
        // O sinal não depende só de cor: o nome do cliente aparece em texto no cabeçalho.
        expect(within(cabecalho(l.filtroCliente.coluna)).getByText('Padaria Bom Grão')).toBeVisible()
        expect(cabecalho(l.filtroCliente.coluna)).toContainElement(botao)
        expect(screen.getByRole('button', { name: 'Limpar filtros' })).toBeInTheDocument()
    })

    // F19-14
    it('Listagem_LimparFiltros_TiraOClienteEMantemAAbaEAOrdem', async () => {
        const { roteador, chamadas, usuario } = await abrirListagem(
            l,
            `${l.rota}?${l.aba.parametro}=${l.aba.valor}&cliente=${PADARIA}&ordem=${l.ordenavel.campo}`,
        )
        await usuario.click(await screen.findByRole('button', { name: 'Limpar filtros' }))
        await waitFor(() => expect(busca(roteador)).not.toHaveProperty('cliente'))
        expect(busca(roteador)).toEqual(
            expect.objectContaining({ [l.aba.parametro]: l.aba.valor, ordem: l.ordenavel.campo }),
        )
        expect(chamadasDaLista(chamadas, l).at(-1)!.consulta.has('clienteId')).toBe(false)
        expect(screen.getByRole('tab', { name: l.aba.nome })).toHaveAttribute('aria-selected', 'true')
        await waitFor(() => expect(screen.queryByRole('button', { name: 'Limpar filtros' })).not.toBeInTheDocument())
        // O botão some com os filtros, e o foco vai para a tabela (não se perde).
        expect(grade(l)).toContainElement(document.activeElement as HTMLElement)
    })

    // F19-15
    it('Listagem_FiltroSemNenhumaLinha_EstadoVazioDeHojeComCabecalhoEFiltroAVista', async () => {
        await abrirListagem(l, `${l.rota}?cliente=${PADARIA}`, { semLinhas: true })
        expect(await within(grade(l)).findByText(l.vazioComFiltro)).toBeVisible()
        expect(cabecalho(l.filtroCliente.coluna)).toBeVisible()
        expect(
            await screen.findByRole('button', {
                name: `Filtrar ${l.filtroCliente.rotulo}, filtrado: Padaria Bom Grão`,
            }),
        ).toBeVisible()
        expect(screen.getByRole('button', { name: 'Limpar filtros' })).toBeVisible()
        expect(screen.getByText(l.total(0))).toBeInTheDocument()
    })

    // F19-87
    it('Listagem_SoTeclado_FiltrosDeCimaTabelaPelasSetasEPaginacaoComFocoAVista', async () => {
        const { roteador, usuario } = await abrirListagem(l)
        await within(grade(l)).findByRole('link', { name: l.identificacao(1) })
        // Filtros de cima: as abas de situação.
        screen.getByRole('tab', { selected: true }).focus()
        // Tab entra na tabela numa parada só (a primeira linha).
        await usuario.tab()
        expect(linhasDaGrade(l)[0]).toHaveFocus()
        expect(linhasDaGrade(l)[0]).toHaveAttribute('data-focus-visible')
        // Pelas setas: o cabeçalho ordenável (Enter ordena), o filtro de coluna e o link da linha.
        await usuario.keyboard('{ArrowUp}')
        const primeiro = within(grade(l)).getAllByRole('columnheader')[0]!
        expect(primeiro).toHaveFocus()
        expect(primeiro).toHaveAttribute('data-focus-visible')
        await usuario.keyboard('{ArrowRight}')
        expect(screen.getByRole('button', { name: `Filtrar ${l.filtroCliente.rotulo}` })).toHaveFocus()
        // Do filtro, a seta para baixo chega ao link da primeira linha.
        await usuario.keyboard('{ArrowDown}')
        const link = within(linhasDaGrade(l)[0]!).getByRole('link', { name: l.identificacao(1) })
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
        const botao = screen.getByRole('button', { name: `Filtrar ${l.filtroCliente.rotulo}` })
        // Na grade: da primeira linha, o cabeçalho e o botão do filtro dele.
        linhasDaGrade(l)[0]!.focus()
        await usuario.keyboard('{ArrowUp}{ArrowRight}')
        expect(botao).toHaveFocus()
        await usuario.keyboard('{Enter}')
        const filtro = await screen.findByRole('dialog', { name: `Filtrar ${l.filtroCliente.rotulo}` })
        const campo = within(filtro).getByRole('combobox', { name: 'Cliente' })
        await waitFor(() => expect(campo).toHaveFocus())
        // Esc fecha a lista de clientes e, de novo, o filtro; o foco volta ao botão.
        await usuario.keyboard('{Escape}')
        if (screen.queryByRole('dialog', { name: `Filtrar ${l.filtroCliente.rotulo}` }))
            await usuario.keyboard('{Escape}')
        await waitFor(() =>
            expect(screen.queryByRole('dialog', { name: `Filtrar ${l.filtroCliente.rotulo}` })).not.toBeInTheDocument(),
        )
        await waitFor(() => expect(botao).toHaveFocus())
        expect(busca(roteador)).not.toHaveProperty('cliente')

        // Escolher pelo teclado fecha e devolve o foco ao botão, que agora diz o filtro.
        await usuario.keyboard('{Enter}')
        const deNovo = await screen.findByRole('dialog', { name: `Filtrar ${l.filtroCliente.rotulo}` })
        await usuario.type(within(deNovo).getByRole('combobox', { name: 'Cliente' }), 'pada')
        await screen.findByRole('option', { name: 'Padaria Bom Grão' })
        const padaria = screen.getByRole('option', { name: 'Padaria Bom Grão' })
        for (let i = 0; i < 3 && !padaria.hasAttribute('data-focused'); i++) await usuario.keyboard('{ArrowDown}')
        expect(padaria).toHaveAttribute('data-focused')
        await usuario.keyboard('{Enter}')
        await waitFor(() => expect(busca(roteador).cliente).toBe(PADARIA))
        await waitFor(() =>
            expect(
                screen.getByRole('button', { name: `Filtrar ${l.filtroCliente.rotulo}, filtrado: Padaria Bom Grão` }),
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
        await filtrarPelaPadaria(l, usuario)
        await waitFor(() => expect(total).toHaveTextContent(new RegExp(`^${l.total(LINHAS_DA_PADARIA)}$`)))
    })

    // F19-91
    it('Listagem_BotaoDeFiltroDeColuna_NomeComAColunaEOFiltroAtivo', async () => {
        const { usuario } = await abrirListagem(l)
        const botao = within(cabecalho(l.filtroCliente.coluna)).getByRole('button')
        expect(botao).toHaveAccessibleName(`Filtrar ${l.filtroCliente.rotulo}`)
        await filtrarPelaPadaria(l, usuario)
        await waitFor(() =>
            expect(within(cabecalho(l.filtroCliente.coluna)).getByRole('button')).toHaveAccessibleName(
                `Filtrar ${l.filtroCliente.rotulo}, filtrado: Padaria Bom Grão`,
            ),
        )
    })
})
