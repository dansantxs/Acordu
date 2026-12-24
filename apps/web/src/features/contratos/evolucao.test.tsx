import { act, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { mesAtual, nomeDoMes, somarMeses } from '@/shared/format/datas'
import { reiniciarParaTestes } from '@/shared/sessao/sessao'
import { abrir, comPerfil, json, type Rotas } from '@/testes/app'
import { esperarGrafico, graficoNaTela, graficosFalsos } from '@/testes/chartjsFalso'

/** Evolução do consumo na página do contrato (F19m; F19-73 a F19-79): o gráfico desenha o que a rota devolve. */
const ID = '0199f0a0-0000-7000-8000-0000000000e1'
const PADARIA = '0199f0a0-0000-7000-8000-0000000000c1'
const FUSO = 'America/Sao_Paulo'
const mes = mesAtual(FUSO)
const NOME = 'Evolução do consumo'

type Tipo = 'MENSAL_FIXO' | 'BANCO_HORAS' | 'AVULSO'

const sla = (['URGENTE', 'ALTA', 'MEDIA', 'BAIXA'] as const).map((prioridade) => ({
    prioridade,
    primeiraRespostaMinutos: 60,
    resolucaoMinutos: 240,
}))

const contrato = (tipo: Tipo, franquiaMinutos: number | null) => ({
    id: ID,
    clienteId: PADARIA,
    clienteNome: 'Padaria Bom Grão',
    tipo,
    inicio: `${somarMeses(mes, -20)}-01`,
    fim: null,
    franquiaMinutos,
    status: 'ATIVO',
    sla,
    periodosFechados: [],
    versao: '5',
    consumoAtual: null,
})

/** Um mês da evolução: o mesmo objeto do `/consumo` (contrato §5). */
const mesDe = (tipo: Tipo, periodo: string, mudancas: Record<string, unknown> = {}) => ({
    contratoId: ID,
    tipo,
    periodo,
    franquiaMinutos: tipo === 'AVULSO' ? null : 1200,
    consumidoMinutos: 600,
    naoFaturavelMinutos: 0,
    ajustesMinutos: 0,
    consumidoAcumuladoMinutos: tipo === 'BANCO_HORAS' ? 600 : null,
    saldoMinutos: tipo === 'BANCO_HORAS' ? 600 : null,
    percentual: tipo === 'AVULSO' ? null : 50,
    periodoFechado: false,
    ...mudancas,
})

/** Os 12 meses até `ate`, do mais antigo ao mais novo; `porMes(i)` muda o i-ésimo. */
const doze = (tipo: Tipo, ate: string, porMes: (i: number) => Record<string, unknown> = () => ({})) =>
    Array.from({ length: 12 }, (_, i) => mesDe(tipo, somarMeses(ate, i - 11), porMes(i)))

/** Responde a página do contrato; `meses(ate)` dá os meses da evolução até o mês pedido. */
function app(
    tipo: Tipo,
    franquia: number | null,
    meses: (ate: string) => unknown[],
    permissoes: string[] = ['contrato.ver'],
    rotas: Rotas = {},
) {
    return comPerfil(permissoes, {
        [`GET /api/v1/contratos/${ID}`]: () => json(contrato(tipo, franquia)),
        [`GET /api/v1/contratos/${ID}/consumo`]: (_, url) => json(mesDe(tipo, url.searchParams.get('periodo')!)),
        [`GET /api/v1/contratos/${ID}/evolucao`]: (_, url) => {
            const ate = url.searchParams.get('ate')!
            return json({ contratoId: ID, tipo, ate, meses: meses(ate) })
        },
        'GET /api/v1/apontamentos': () => json({ itens: [], pagina: 1, tamanhoPagina: 200, total: 0 }),
        ...rotas,
    })
}

/** Linhas da alternativa em texto (abre "Ver os números"). */
async function alternativa() {
    const figura = (await screen.findByRole('img', { name: NOME })).closest('figure')!
    const resumo = within(figura).getByText('Ver os números')
    if (!resumo.closest('details')!.open) await userEvent.setup().click(resumo)
    return within(within(figura).getByRole('table', { name: NOME }))
        .getAllByRole('row')
        .map((r) => [...r.querySelectorAll('th, td')].map((c) => c.textContent))
}

/** Os valores de uma série em minutos (o gráfico recebe horas). */
const emMinutos = (valores: (number | null)[]) => valores.map((h) => (h == null ? null : Math.round(h * 60)))

/** Fixa os tokens (o jsdom não carrega tokens.css): as cores da série e do "passou" ficam distintas. */
function fixarTokens(acento: string, verde: string, vermelho: string) {
    const raiz = document.documentElement.style
    raiz.setProperty('--acento', acento)
    raiz.setProperty('--verde', verde)
    raiz.setProperty('--vermelho', vermelho)
}

describe('evolução do consumo do contrato', () => {
    beforeEach(() => {
        reiniciarParaTestes()
        graficosFalsos.criados = []
    })
    afterEach(() => {
        vi.unstubAllGlobals()
        for (const v of ['--acento', '--verde', '--vermelho']) document.documentElement.style.removeProperty(v)
    })

    // F19-73
    it('PaginaContrato_MensalFixoComFranquia_DozeMesesAteOMesAbertoComConsumidoEContratadoIguaisAoConsumo', async () => {
        // Franquia de 20h; num mês, ajuste de +2h (o contratado é franquia + ajustes).
        const chamadas = app('MENSAL_FIXO', 1200, (ate) =>
            doze('MENSAL_FIXO', ate, (i) => ({
                consumidoMinutos: 60 * (i + 1),
                ...(i === 4 ? { ajustesMinutos: 120 } : {}),
            })),
        )
        await abrir(`/contratos/${ID}`)

        // A régua do mês continua, e o gráfico vem junto.
        expect(await screen.findByRole('meter', { name: 'Franquia do mês' })).toBeInTheDocument()
        await screen.findByRole('img', { name: NOME })
        expect(chamadas.find((c) => c.caminho.endsWith('/evolucao'))?.consulta.get('ate')).toBe(mes)

        const grafico = await esperarGrafico(NOME)
        expect(grafico.data.labels).toHaveLength(12)
        expect(grafico.data.datasets.map((d) => d.label)).toEqual(['Consumido', 'Contratado'])
        expect(emMinutos(grafico.data.datasets[0]!.data)).toEqual(Array.from({ length: 12 }, (_, i) => 60 * (i + 1)))
        expect(emMinutos(grafico.data.datasets[1]!.data)).toEqual(
            Array.from({ length: 12 }, (_, i) => (i === 4 ? 1320 : 1200)),
        )

        const linhas = await alternativa()
        expect(linhas[0]).toEqual(['Mês', 'Consumido', 'Contratado', 'Situação'])
        expect(linhas[1]).toEqual([nomeDoMes(somarMeses(mes, -11)), '1h', '20h', 'dentro do contratado'])
        expect(linhas[5]).toEqual([nomeDoMes(somarMeses(mes, -7)), '5h', '22h', 'dentro do contratado'])
        expect(linhas[12]![0]).toBe(nomeDoMes(mes))
    })

    // F19-74
    it('PaginaContrato_BancoDeHoras_ConsumidoDoMesESaldoNoFimDeCadaMesIguaisAoConsumoComRecargas', async () => {
        // 30h compradas; recarga de 10h no quarto mês; o saldo de cada mês é o acumulado no fim dele (da API).
        const saldos = [1500, 1200, 900, 1200, 900, 600, 300, 240, 180, 120, 60, 30]
        app('BANCO_HORAS', 1800, (ate) =>
            doze('BANCO_HORAS', ate, (i) => ({
                franquiaMinutos: 1800,
                consumidoMinutos: 300,
                ajustesMinutos: i === 3 ? 600 : 0,
                saldoMinutos: saldos[i],
            })),
        )
        await abrir(`/contratos/${ID}`)
        await screen.findByRole('img', { name: NOME })

        const grafico = await esperarGrafico(NOME)
        expect(grafico.data.datasets.map((d) => d.label)).toEqual(['Consumido no mês', 'Saldo no fim do mês'])
        expect(emMinutos(grafico.data.datasets[0]!.data)).toEqual(Array(12).fill(300))
        expect(emMinutos(grafico.data.datasets[1]!.data)).toEqual(saldos)

        const linhas = await alternativa()
        expect(linhas[0]).toEqual(['Mês', 'Consumido no mês', 'Saldo no fim do mês', 'Situação'])
        expect(linhas[4]).toEqual([nomeDoMes(somarMeses(mes, -8)), '5h', '20h', 'dentro do contratado'])
        expect(linhas[12]).toEqual([nomeDoMes(mes), '5h', '30min', 'dentro do contratado'])
    })

    // F19-75
    it.each([
        ['AVULSO', null],
        ['MENSAL_FIXO', null],
    ] as const)('PaginaContrato_%sSemFranquia_SoOConsumidoDeCadaMes', async (tipo, franquia) => {
        app(tipo, franquia, (ate) =>
            doze(tipo, ate, (i) => ({ franquiaMinutos: null, percentual: null, consumidoMinutos: 30 * i })),
        )
        await abrir(`/contratos/${ID}`)
        await screen.findByRole('img', { name: NOME })

        const grafico = await esperarGrafico(NOME)
        expect(grafico.data.datasets.map((d) => d.label)).toEqual(['Consumido'])
        expect(emMinutos(grafico.data.datasets[0]!.data)).toEqual(Array.from({ length: 12 }, (_, i) => 30 * i))
        const linhas = await alternativa()
        expect(linhas[0]).toEqual(['Mês', 'Consumido'])
        expect(linhas[3]).toEqual([nomeDoMes(somarMeses(mes, -9)), '1h'])
        expect(screen.queryByText(/contratado|saldo/i, { selector: 'th, td' })).not.toBeInTheDocument()
    })

    // F19-77
    it('PaginaContrato_MesQuePassouDoContratado_DestacadoEPassouEmTextoComOExcedente', async () => {
        fixarTokens('#111111', '#222222', '#333333')
        // Penúltimo mês: 22h30 de 20h.
        app('MENSAL_FIXO', 1200, (ate) =>
            doze('MENSAL_FIXO', ate, (i) => (i === 10 ? { consumidoMinutos: 1350, percentual: 113 } : {})),
        )
        await abrir(`/contratos/${ID}`)
        await screen.findByRole('img', { name: NOME })

        const grafico = await esperarGrafico(NOME)
        const [acento, verde, vermelho] = ['#111111', '#222222', '#333333']
        expect(grafico.data.datasets[0]!.backgroundColor).toEqual([...Array(10).fill(acento), vermelho, acento])
        expect(grafico.data.datasets[1]!.backgroundColor).toEqual(Array(12).fill(verde))
        // "Passou" no eixo, não só pela cor.
        expect(grafico.data.labels[10]).toEqual([expect.any(String), 'passou'])
        expect(typeof grafico.data.labels[9]).toBe('string')

        const linhas = await alternativa()
        expect(linhas[11]).toEqual([nomeDoMes(somarMeses(mes, -1)), '22h30', '20h', 'passou do contratado em 2h30'])
        expect(linhas.filter((l) => l.join(' ').includes('passou'))).toHaveLength(1)
    })

    // F19-77
    it('PaginaContrato_SaldoNegativoNoBancoDeHoras_DestacadoEPassouEmTextoComOSaldoEmHorasEMinutos', async () => {
        fixarTokens('#111111', '#222222', '#333333')
        app('BANCO_HORAS', 1800, (ate) =>
            doze('BANCO_HORAS', ate, (i) => ({ saldoMinutos: i === 11 ? -195 : 600 - i * 50 })),
        )
        await abrir(`/contratos/${ID}`)
        await screen.findByRole('img', { name: NOME })

        const grafico = await esperarGrafico(NOME)
        const [acento, verde, vermelho] = ['#111111', '#222222', '#333333']
        expect(grafico.data.datasets[0]!.backgroundColor).toEqual(Array(12).fill(acento))
        expect(grafico.data.datasets[1]!.backgroundColor).toEqual([...Array(11).fill(verde), vermelho])
        expect(emMinutos(grafico.data.datasets[1]!.data).at(-1)).toBe(-195)
        expect(grafico.data.labels[11]).toEqual([expect.any(String), 'passou'])

        const linhas = await alternativa()
        expect(linhas[12]).toEqual([nomeDoMes(mes), '10h', '−3h15', 'passou do contratado: saldo negativo de −3h15'])
        expect(linhas.slice(1, 12).some((l) => l.join(' ').includes('passou'))).toBe(false)
    })

    // F19-78
    it('PaginaContrato_EscolherMesNoGrafico_PaginaPassaAoMesPeloMousePeloToqueEPeloTeclado', async () => {
        const chamadas = app('BANCO_HORAS', 1800, (ate) => doze('BANCO_HORAS', ate), [
            'contrato.ver',
            'contrato.fechar_periodo',
        ])
        const roteador = await abrir(`/contratos/${ID}`)
        await screen.findByRole('img', { name: NOME })
        const grafico = await esperarGrafico(NOME)
        const ultima = (rota: string, campo: string) =>
            chamadas
                .filter((c) => c.caminho.endsWith(rota))
                .at(-1)
                ?.consulta.get(campo)
        const escolhido = somarMeses(mes, -3)

        // Mouse ou toque: o Chart.js entrega o clique (o toque vira clique no navegador) com a barra escolhida.
        act(() => grafico.options.onClick!({}, [{ index: 8 }]))
        await vi.waitFor(() => expect(roteador.state.location.search).toEqual({ mes: escolhido }))
        // A régua, os ajustes e o fechamento passam a ser daquele mês; o gráfico vai até ele.
        await vi.waitFor(() => expect(ultima('/consumo', 'periodo')).toBe(escolhido))
        await vi.waitFor(() => expect(ultima('/evolucao', 'ate')).toBe(escolhido))
        const consumo = screen.getByRole('region', { name: 'Consumo' })
        expect(within(consumo).getByText(nomeDoMes(escolhido))).toBeInTheDocument()
        expect(await within(consumo).findByRole('button', { name: 'Fechar o mês' })).toBeInTheDocument()

        // Teclado: a alternativa em texto tem o link de cada mês.
        const figura = (await screen.findByRole('img', { name: NOME })).closest('figure')!
        const usuario = userEvent.setup()
        within(figura).getByText('Ver os números').focus()
        await usuario.keyboard('{Enter}')
        const outro = somarMeses(escolhido, -5)
        const link = await within(figura).findByRole('link', { name: nomeDoMes(outro) })
        link.focus()
        await usuario.keyboard('{Enter}')
        await vi.waitFor(() => expect(roteador.state.location.search).toEqual({ mes: outro }))
        await vi.waitFor(() => expect(ultima('/evolucao', 'ate')).toBe(outro))

        // Escolher o mês corrente tira o `?mes=` do endereço, como as setas fazem.
        await roteador.navigate({ to: '/contratos/$id', params: { id: ID }, search: { mes: somarMeses(mes, -1) } })
        await vi.waitFor(() => expect(ultima('/evolucao', 'ate')).toBe(somarMeses(mes, -1)))
        await vi.waitFor(() => expect(graficoNaTela(NOME)!.data.labels).toHaveLength(12))
        roteador.history.push(`/contratos/${ID}`)
        await vi.waitFor(() => expect(ultima('/evolucao', 'ate')).toBe(mes))
        const doMesCorrente = await esperarGrafico(NOME)
        act(() => doMesCorrente.options.onClick!({}, [{ index: 10 }]))
        await vi.waitFor(() => expect(roteador.state.location.search).toEqual({ mes: somarMeses(mes, -1) }))
        act(() => graficoNaTela(NOME)!.options.onClick!({}, [{ index: 11 }]))
        await vi.waitFor(() => expect(roteador.state.location.search.mes).toBeUndefined())
    })

    // F19-79
    it('PaginaContrato_ApontamentoEditadoOuExcluidoOuAjusteDeSaldo_GraficoComOsNumerosNovosSemRecarregar', async () => {
        let consumidoDoMes = 600
        let saldoDoMes = 600
        const apontamento = {
            id: 'a1',
            tarefa: { id: 't1', nome: 'Conferir o caixa' },
            usuario: { id: 'u1', nome: 'Ana Prado' },
            data: `${mes}-01`,
            duracaoMinutos: 120,
            descricao: 'Conferência',
            descricaoExterna: null,
            faturavel: true,
            visivelCliente: true,
            versao: '1',
        }
        let itens = [apontamento]
        const chamadas = app(
            'BANCO_HORAS',
            1800,
            (ate) =>
                doze('BANCO_HORAS', ate, (i) =>
                    i === 11 ? { consumidoMinutos: consumidoDoMes, saldoMinutos: saldoDoMes } : {},
                ),
            ['contrato.ver', 'contrato.ajustar_saldo', 'apontamento.ver', 'apontamento.criar'],
            {
                'GET /api/v1/apontamentos': () => json({ itens, pagina: 1, tamanhoPagina: 200, total: itens.length }),
                'PATCH /api/v1/apontamentos/a1': () => {
                    itens = [{ ...apontamento, duracaoMinutos: 180, versao: '2' }]
                    consumidoDoMes = 660
                    saldoDoMes = 540
                    return json(itens[0])
                },
                'DELETE /api/v1/apontamentos/a1': () => {
                    itens = []
                    consumidoDoMes = 480
                    saldoDoMes = 720
                    return new Response(null, { status: 204 })
                },
                [`POST /api/v1/contratos/${ID}/ajustes`]: () => {
                    saldoDoMes = 1320
                    return new Response(null, { status: 201 })
                },
            },
        )
        await abrir(`/contratos/${ID}`)
        await screen.findByRole('img', { name: NOME })
        await esperarGrafico(NOME)
        const ultimo = (serie: number) => emMinutos(graficoNaTela(NOME)!.data.datasets[serie]!.data).at(-1)
        expect(ultimo(0)).toBe(600)
        expect(ultimo(1)).toBe(600)
        const usuario = userEvent.setup()

        // Editar e excluir um apontamento nas horas do mês: o gráfico busca de novo, sem recarregar a página.
        await usuario.click(await screen.findByRole('button', { name: 'Editar 2h de Conferência' }))
        const edicao = await screen.findByRole('dialog', { name: 'Editar horas' })
        const duracao = within(edicao).getByLabelText(/Duração/)
        await usuario.clear(duracao)
        await usuario.type(duracao, '3h')
        await usuario.click(within(edicao).getByRole('button', { name: 'Salvar' }))
        await vi.waitFor(() => expect(ultimo(0)).toBe(660))
        expect(ultimo(1)).toBe(540)

        await usuario.click(await screen.findByRole('button', { name: 'Excluir 3h de Conferência' }))
        const confirmacao = await screen.findByRole('dialog', { name: 'Excluir este apontamento?' })
        await usuario.click(within(confirmacao).getByRole('button', { name: 'Excluir apontamento' }))
        await vi.waitFor(() => expect(ultimo(0)).toBe(480))
        expect(ultimo(1)).toBe(720)

        // Ajuste de saldo: o mesmo.
        await usuario.click(screen.getByRole('button', { name: 'Ajustar saldo' }))
        const janela = await screen.findByRole('dialog', { name: 'Ajustar saldo' })
        await usuario.type(within(janela).getByLabelText(/^Horas/), '10h')
        await usuario.type(within(janela).getByLabelText(/Motivo/), 'Compra de horas')
        await usuario.click(within(janela).getByRole('button', { name: 'Adicionar' }))
        await vi.waitFor(() => expect(ultimo(1)).toBe(1320))
        expect((await alternativa()).at(-1)).toEqual([nomeDoMes(mes), '8h', '22h', 'dentro do contratado'])
        // Uma página só: nenhuma navegação, e a evolução buscada de novo a cada mudança.
        expect(chamadas.filter((c) => c.caminho.endsWith('/evolucao')).length).toBeGreaterThanOrEqual(3)
    })

    // F19-79 (cronômetro, que fica na casca e não na página)
    it('PaginaContrato_CronometroParadoComAPaginaAberta_GraficoComOsNumerosNovosSemRecarregar', async () => {
        let ativo: unknown = {
            id: 'k1',
            tarefa: { id: 't1', nome: 'Conferir o caixa' },
            iniciadoEm: new Date(Date.now() - 65 * 60_000).toISOString(),
            decorridoMinutos: 65,
        }
        let consumidoDoMes = 600
        app(
            'MENSAL_FIXO',
            1200,
            (ate) => doze('MENSAL_FIXO', ate, (i) => (i === 11 ? { consumidoMinutos: consumidoDoMes } : {})),
            ['contrato.ver', 'apontamento.ver', 'apontamento.criar'],
            {
                'GET /api/v1/cronometro': () => (ativo ? json(ativo) : new Response(null, { status: 204 })),
                'POST /api/v1/cronometro/parada': () => {
                    ativo = null
                    consumidoDoMes = 665
                    return json({ id: 'a1', duracaoMinutos: 65, tarefa: { id: 't1', nome: 'Conferir o caixa' } }, 201)
                },
            },
        )
        await abrir(`/contratos/${ID}`)
        await screen.findByRole('img', { name: NOME })
        await esperarGrafico(NOME)
        const ultimo = () => emMinutos(graficoNaTela(NOME)!.data.datasets[0]!.data).at(-1)
        expect(ultimo()).toBe(600)
        const usuario = userEvent.setup()
        const indicador = await screen.findByRole('status', { name: 'Cronômetro ativo' })
        await usuario.click(within(indicador).getByRole('button', { name: 'Parar' }))
        const janela = await screen.findByRole('dialog', { name: 'Parar cronômetro' })
        await usuario.click(within(janela).getByRole('button', { name: 'Parar e apontar' }))
        await vi.waitFor(() => expect(ultimo()).toBe(665))
    })

    // F19-77: o contratado é franquia + ajustes; o excedente é sobre ele
    it('PaginaContrato_MensalFixoComAjusteNoMes_ExcedenteContaSobreFranquiaMaisAjustes', async () => {
        fixarTokens('#111111', '#222222', '#333333')
        // 21h num mês de 20h + 2h de ajuste: dentro. 23h no seguinte, também com +2h: passou em 1h.
        app('MENSAL_FIXO', 1200, (ate) =>
            doze('MENSAL_FIXO', ate, (i) =>
                i === 9
                    ? { consumidoMinutos: 1260, ajustesMinutos: 120 }
                    : i === 10
                      ? { consumidoMinutos: 1380, ajustesMinutos: 120 }
                      : {},
            ),
        )
        await abrir(`/contratos/${ID}`)
        await screen.findByRole('img', { name: NOME })
        const grafico = await esperarGrafico(NOME)
        expect(grafico.data.datasets[0]!.backgroundColor).toEqual([...Array(10).fill('#111111'), '#333333', '#111111'])
        const linhas = await alternativa()
        expect(linhas[10]).toEqual([nomeDoMes(somarMeses(mes, -2)), '21h', '22h', 'dentro do contratado'])
        expect(linhas[11]).toEqual([nomeDoMes(somarMeses(mes, -1)), '23h', '22h', 'passou do contratado em 1h'])
    })

    // F19-73 a F19-75 (borda): contrato sem nenhum mês na janela
    it('PaginaContrato_EvolucaoSemMeses_DizNenhumMesESemGraficoMantendoARegua', async () => {
        app('BANCO_HORAS', 1800, () => [])
        await abrir(`/contratos/${ID}?mes=${somarMeses(mes, -30)}`)
        expect(await screen.findByText(/Nenhum mês da vigência até/)).toBeInTheDocument()
        expect(screen.queryByRole('img', { name: NOME })).not.toBeInTheDocument()
        expect(graficoNaTela(NOME)).toBeUndefined()
        expect(screen.getByRole('region', { name: 'Consumo' })).toBeInTheDocument()
    })

    // F19-74 (borda): banco de horas em que o saldo é nulo nos meses antes da primeira compra
    it('PaginaContrato_BancoDeHorasComMesesSemSaldo_MostraTracoNoSaldoSemInventarNumero', async () => {
        app('BANCO_HORAS', 1800, (ate) =>
            doze('BANCO_HORAS', ate, (i) => (i < 3 ? { saldoMinutos: null, consumidoAcumuladoMinutos: null } : {})),
        )
        await abrir(`/contratos/${ID}`)
        await screen.findByRole('img', { name: NOME })
        expect((await esperarGrafico(NOME)).data.datasets[1]!.data.slice(0, 3)).toEqual([null, null, null])
        const linhas = await alternativa()
        expect(linhas[1]).toEqual([nomeDoMes(somarMeses(mes, -11)), '10h', '—', 'dentro do contratado'])
    })
})
