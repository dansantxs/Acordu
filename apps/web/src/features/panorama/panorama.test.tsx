import { act, fireEvent, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { fimDoMes, mesAtual, somarMeses } from '@/shared/format/datas'
import { reiniciarParaTestes } from '@/shared/sessao/sessao'
import { abrir, comPerfil, json } from '@/testes/app'
import { esperarGrafico, graficoNaTela, graficosFalsos } from '@/testes/chartjsFalso'

const mes = mesAtual('America/Sao_Paulo')
const anterior = somarMeses(mes, -1)
const K = '0199f0a0-0000-7000-8000-0000000000e1'
const C = '0199f0a0-0000-7000-8000-0000000000c1'
const painel = (de: string, ate: string, comHoras = true) => ({
    de,
    ate,
    fila: { abertas: 14, emAndamento: 9, aguardandoCliente: 4, aguardandoTerceiro: 1, semResponsavel: 2 },
    sla: { emRisco: 3, violadas: 0, cumprimentoPeriodo: 93 },
    horas: comHoras
        ? {
              faturavelMinutos: 9120,
              naoFaturavelMinutos: 1340,
              porCliente: [{ clienteId: C, nome: 'Padaria Bom Grão', minutos: 1035 }],
          }
        : null,
    contratos: [
        {
            contratoId: K,
            cliente: 'Padaria Bom Grão',
            tipo: 'MENSAL_FIXO',
            franquiaMinutos: 1200,
            consumidoMinutos: 1035,
            percentual: 86,
        },
    ],
    tarefas: { vencidas: 2, proximasRecorrentes: null },
})

describe('panorama', () => {
    beforeEach(() => {
        reiniciarParaTestes()
        graficosFalsos.criados = []
    })
    afterEach(() => vi.unstubAllGlobals())

    it('mostra os blocos do período, com atalhos para a fila e a régua do contrato', async () => {
        const chamadas = comPerfil(['dashboard.ver'], {
            'GET /api/v1/dashboard': (_, url) =>
                json(painel(url.searchParams.get('de')!, url.searchParams.get('ate')!)),
        })
        const roteador = await abrir('/panorama')
        const fila = await screen.findByRole('region', { name: 'Fila agora' })
        expect(within(fila).getByRole('link', { name: /Sem responsável/ })).toHaveAttribute(
            'href',
            '/solicitacoes?responsavel=ninguem',
        )
        expect(screen.getByText('93%')).toBeInTheDocument()
        expect(screen.getByText(/174h00|174h/)).toBeInTheDocument()
        await screen.findByRole('img', { name: 'Consumo dos contratos este mês' })
        expect((await esperarGrafico('Consumo dos contratos este mês')).data.datasets[0]?.data).toEqual([86])
        expect(chamadas.find((c) => c.caminho === '/api/v1/dashboard')?.consulta.get('de')).toBe(`${mes}-01`)

        await userEvent.setup().click(screen.getByRole('tab', { name: 'Mês passado' }))
        await vi.waitFor(() => expect(roteador.state.location.search).toEqual({ periodo: 'anterior' }))
        await vi.waitFor(() =>
            expect(
                chamadas
                    .filter((c) => c.caminho === '/api/v1/dashboard')
                    .at(-1)
                    ?.consulta.get('ate'),
            ).toBe(fimDoMes(anterior)),
        )
    })

    it('bloco sem permissão vem nulo e some', async () => {
        comPerfil(['dashboard.ver'], {
            'GET /api/v1/dashboard': (_, url) =>
                json(painel(url.searchParams.get('de')!, url.searchParams.get('ate')!, false)),
        })
        await abrir('/panorama')
        expect(await screen.findByRole('region', { name: 'Fila agora' })).toBeInTheDocument()
        expect(screen.queryByRole('region', { name: 'Horas no período' })).not.toBeInTheDocument()
    })

    it('próximas recorrentes: a por etiqueta mostra a etiqueta no lugar do cliente (F18-57)', async () => {
        comPerfil(['dashboard.ver', 'tarefa.ver', 'recorrencia.ver'], {
            'GET /api/v1/dashboard': (_, url) => {
                const base = painel(url.searchParams.get('de')!, url.searchParams.get('ate')!)
                return json({
                    ...base,
                    tarefas: {
                        vencidas: 0,
                        proximasRecorrentes: [
                            {
                                recorrenciaId: 'r1',
                                titulo: 'Vistoria',
                                cliente: null,
                                etiqueta: 'condomínio',
                                data: `${mes}-20`,
                            },
                            {
                                recorrenciaId: 'r2',
                                titulo: 'Fechamento',
                                cliente: 'Padaria Bom Grão',
                                etiqueta: null,
                                data: `${mes}-21`,
                            },
                        ],
                    },
                })
            },
        })
        await abrir('/panorama')
        const vistoria = await screen.findByRole('link', { name: /Vistoria/ })
        expect(vistoria).toHaveTextContent('Vistoria Etiqueta condomínio')
        expect(vistoria).toHaveAttribute('href', '/recorrencias/r1')
        expect(screen.getByRole('link', { name: /Fechamento/ })).toHaveTextContent('Fechamento Padaria Bom Grão')
    })
})

// Panorama em gráficos (F19k; ADR 0019): horas e contratos pelo invólucro `Grafico`, com os números e a ordem do
// `GET /dashboard` e a alternativa em texto; o Chart.js é o falso de `testes/chartjsFalso.ts`.
describe('panorama em gráficos', () => {
    const C2 = '0199f0a0-0000-7000-8000-0000000000c2'
    const C3 = '0199f0a0-0000-7000-8000-0000000000c3'
    const K2 = '0199f0a0-0000-7000-8000-0000000000e2'
    const K3 = '0199f0a0-0000-7000-8000-0000000000e3'
    const K4 = '0199f0a0-0000-7000-8000-0000000000e4'
    const HORAS = 'Horas faturáveis e não faturáveis no período'
    const POR_CLIENTE = 'Horas faturáveis por cliente no período'
    const CONTRATOS = 'Consumo dos contratos este mês'

    /** Como a API devolve: horas por cliente com mais minutos primeiro; contratos pelo percentual, sem franquia no fim. */
    const completo = (de: string, ate: string) => ({
        ...painel(de, ate),
        horas: {
            faturavelMinutos: 9120,
            naoFaturavelMinutos: 1340,
            porCliente: [
                { clienteId: C, nome: 'Padaria Bom Grão', minutos: 1035 },
                { clienteId: C2, nome: 'Oficina Roda Viva', minutos: 600 },
                { clienteId: C3, nome: 'Escola Aprender', minutos: 45 },
            ],
        },
        contratos: [
            {
                contratoId: K2,
                cliente: 'Oficina Roda Viva',
                tipo: 'BANCO_HORAS',
                franquiaMinutos: 600,
                consumidoMinutos: 780,
                percentual: 130,
            },
            {
                contratoId: K,
                cliente: 'Padaria Bom Grão',
                tipo: 'MENSAL_FIXO',
                franquiaMinutos: 1200,
                consumidoMinutos: 1035,
                percentual: 86,
            },
            {
                contratoId: K3,
                cliente: 'Escola Aprender',
                tipo: 'MENSAL_FIXO',
                franquiaMinutos: 1200,
                consumidoMinutos: 300,
                percentual: 25,
            },
            {
                contratoId: K4,
                cliente: 'Clínica Sorriso',
                tipo: 'AVULSO',
                franquiaMinutos: null,
                consumidoMinutos: 150,
                percentual: null,
            },
        ],
    })

    const comDados = (permissoes: string[], corpo: (de: string, ate: string) => unknown = completo) =>
        comPerfil(permissoes, {
            'GET /api/v1/dashboard': (_, url) => json(corpo(url.searchParams.get('de')!, url.searchParams.get('ate')!)),
        })

    /** Linhas da alternativa em texto do gráfico (abre "Ver os números" do gráfico com esse nome). */
    async function alternativa(nome: string) {
        const figura = (await screen.findByRole('img', { name: nome })).closest('figure')!
        await userEvent.setup().click(within(figura).getByText('Ver os números'))
        const tabela = within(figura).getByRole('table', { name: nome })
        return within(tabela)
            .getAllByRole('row')
            .map((r) => [...r.querySelectorAll('th, td')].map((c) => c.textContent))
    }

    beforeEach(() => {
        reiniciarParaTestes()
        graficosFalsos.criados = []
    })
    afterEach(() => vi.unstubAllGlobals())

    it('Panorama_HorasNoPeriodo_FaturavelENaoFaturavelEPorClienteComOsNumerosEAOrdemDoDashboard', async () => {
        comDados(['dashboard.ver'])
        await abrir('/panorama')
        const horas = await screen.findByRole('region', { name: 'Horas no período' })
        expect(horas).toHaveTextContent('174h20 apontadas: 152h faturáveis e 22h20 não faturáveis')

        await within(horas).findByRole('img', { name: HORAS })
        const divisao = await esperarGrafico(HORAS)
        expect(divisao.data.labels).toEqual(['Faturáveis', 'Não faturáveis'])
        expect(divisao.data.datasets[0]!.data.map((h) => Math.round(h! * 60))).toEqual([9120, 1340])
        expect(await alternativa(HORAS)).toEqual([
            ['Item', 'Horas'],
            ['Faturáveis', '152h'],
            ['Não faturáveis', '22h20'],
        ])

        await within(horas).findByRole('img', { name: POR_CLIENTE })
        const porCliente = await esperarGrafico(POR_CLIENTE)
        expect(porCliente.data.labels).toEqual(['Padaria Bom Grão', 'Oficina Roda Viva', 'Escola Aprender'])
        expect(porCliente.data.datasets[0]!.data.map((h) => Math.round(h! * 60))).toEqual([1035, 600, 45])
        expect(await alternativa(POR_CLIENTE)).toEqual([
            ['Cliente', 'Horas faturáveis'],
            ['Padaria Bom Grão', '17h15'],
            ['Oficina Roda Viva', '10h'],
            ['Escola Aprender', '45min'],
        ])
    })

    it('Panorama_EscolherClienteNoGrafico_AbreAFichaPeloMousePeloToqueEPeloTeclado', async () => {
        comDados(['dashboard.ver', 'cliente.ver'])
        const roteador = await abrir('/panorama')
        await screen.findByRole('img', { name: POR_CLIENTE })
        const porCliente = await esperarGrafico(POR_CLIENTE)

        // Mouse ou toque: o Chart.js entrega o clique (o toque vira clique no navegador) com a barra escolhida.
        act(() => porCliente.options.onClick!({}, [{ index: 1 }]))
        await vi.waitFor(() => expect(roteador.state.location.pathname).toBe(`/clientes/${C2}`))

        // Teclado: a alternativa em texto tem o link de cada cliente, como o link de hoje.
        await roteador.navigate({ to: '/panorama' })
        const figura = (await screen.findByRole('img', { name: POR_CLIENTE })).closest('figure')!
        const usuario = userEvent.setup()
        within(figura).getByText('Ver os números').focus()
        await usuario.keyboard('{Enter}')
        const link = within(figura).getByRole('link', { name: 'Padaria Bom Grão' })
        expect(link).toHaveAttribute('href', `/clientes/${C}`)
        await usuario.tab()
        expect(link).toHaveFocus()
        await usuario.keyboard('{Enter}')
        await vi.waitFor(() => expect(roteador.state.location.pathname).toBe(`/clientes/${C}`))
    })

    it('Panorama_ContratosAtivos_ConsumoNaOrdemComMarcasECoresESemFranquiaSoComOConsumido', async () => {
        fixarTokens('#111111', '#222222', '#333333')
        comDados(['dashboard.ver', 'contrato.ver'])
        const roteador = await abrir('/panorama')
        const bloco = await screen.findByRole('region', { name: 'Contratos este mês' })
        await within(bloco).findByRole('img', { name: CONTRATOS })
        const consumo = await esperarGrafico(CONTRATOS)
        expect(consumo.data.labels).toEqual([
            ['Oficina Roda Viva (Banco de horas)', '13h de 10h · 130% (passou do contratado)'],
            ['Padaria Bom Grão (Mensal fixo)', '17h15 de 20h · 86%'],
            ['Escola Aprender (Mensal fixo)', '5h de 20h · 25%'],
            ['Clínica Sorriso (Avulso)', '2h30'],
        ])
        // O contrato sem franquia fica no eixo sem barra; o eixo vai até 100% pelo menos, para as marcas caberem.
        expect(consumo.data.datasets[0]!.data).toEqual([130, 86, 25, null])
        expect(consumo.options.scales.x).toMatchObject({ min: 0, suggestedMax: 100 })
        // Cor de hoje: vermelho a partir de 100%, âmbar a partir de 80%, acento abaixo (os tokens do documento).
        const [acento, ambar, vermelho] = ['#111111', '#222222', '#333333']
        expect(consumo.data.datasets[0]!.backgroundColor).toEqual([vermelho, ambar, acento, acento])

        expect(await alternativa(CONTRATOS)).toEqual([
            ['Contrato', 'Consumido', 'Franquia', 'Consumo'],
            ['Oficina Roda Viva Banco de horas', '13h', '10h', '130% (passou do contratado)'],
            ['Padaria Bom Grão Mensal fixo', '17h15', '20h', '86%'],
            ['Escola Aprender Mensal fixo', '5h', '20h', '25%'],
            ['Clínica Sorriso Avulso', '2h30', 'sem franquia', '—'],
        ])
        expect(within(bloco).getByText('Referências: atenção (80%), contratado (100%).')).toBeVisible()
        expect(within(bloco).getByRole('link', { name: /Padaria Bom Grão/ })).toHaveAttribute('href', `/contratos/${K}`)

        act(() => consumo.options.onClick!({}, [{ index: 0 }]))
        await vi.waitFor(() => expect(roteador.state.location.pathname).toBe(`/contratos/${K2}`))
    })

    it('Panorama_ContratoQuePassouDe100_PassouEmTextoNoGraficoENaAlternativa', async () => {
        comDados(['dashboard.ver', 'contrato.ver'])
        await abrir('/panorama')
        await screen.findByRole('img', { name: CONTRATOS })
        // No eixo do gráfico, ao lado da barra, e na alternativa: o percentual acima de 100 e o "passou" em texto.
        expect((await esperarGrafico(CONTRATOS)).data.labels[0]).toEqual([
            'Oficina Roda Viva (Banco de horas)',
            '13h de 10h · 130% (passou do contratado)',
        ])
        const linhas = await alternativa(CONTRATOS)
        expect(linhas[1]).toEqual(['Oficina Roda Viva Banco de horas', '13h', '10h', '130% (passou do contratado)'])
        // Só o que passou de 100% diz "passou".
        expect(linhas.slice(2).some((l) => l.join(' ').includes('passou'))).toBe(false)
    })

    it('Panorama_SemHorasOuSemContratos_SemGraficoVazioComTotalZeroENenhumContratoAtivo', async () => {
        comDados(['dashboard.ver', 'contrato.ver'], (de, ate) => ({
            ...painel(de, ate),
            horas: { faturavelMinutos: 0, naoFaturavelMinutos: 0, porCliente: [] },
            contratos: [],
        }))
        await abrir('/panorama')
        const horas = await screen.findByRole('region', { name: 'Horas no período' })
        expect(horas).toHaveTextContent('0min apontadas: 0min faturáveis e 0min não faturáveis')
        const contratos = screen.getByRole('region', { name: 'Contratos este mês' })
        expect(within(contratos).getByText('Nenhum contrato ativo.')).toBeVisible()
        expect(screen.queryByRole('img')).not.toBeInTheDocument()
        expect(screen.queryByText('Ver os números')).not.toBeInTheDocument()
        expect(graficosFalsos.criados).toEqual([])
    })

    it('Panorama_SemContratoVerOuSemApontamentoVer_BlocoSomeEAtalhoSegueOF16_57', async () => {
        // Sem `contrato.ver` a API manda o bloco nulo; sem `apontamento.ver` o atalho "Ver relatório" some (F16-57).
        comDados(['dashboard.ver'], (de, ate) => ({ ...completo(de, ate), contratos: null }))
        await abrir('/panorama')
        const horas = await screen.findByRole('region', { name: 'Horas no período' })
        await within(horas).findByRole('img', { name: POR_CLIENTE })
        expect(screen.queryByRole('region', { name: 'Contratos este mês' })).not.toBeInTheDocument()
        expect(screen.queryByRole('img', { name: CONTRATOS })).not.toBeInTheDocument()
        expect(within(horas).queryByRole('link', { name: 'Ver relatório' })).not.toBeInTheDocument()
    })

    it('Panorama_SemContratoVerOuSemApontamentoVer_ComApontamentoVerAtalhoComOPeriodo', async () => {
        comDados(['dashboard.ver', 'apontamento.ver'], (de, ate) => ({ ...completo(de, ate), contratos: null }))
        await abrir('/panorama?periodo=anterior')
        const horas = await screen.findByRole('region', { name: 'Horas no período' })
        expect(within(horas).getByRole('link', { name: 'Ver relatório' })).toHaveAttribute(
            'href',
            `/relatorios/horas?de=${anterior}-01&ate=${fimDoMes(anterior)}`,
        )
    })

    it('Panorama_TrocarOPeriodo_GraficosComOsNumerosDoNovoPeriodoEPeriodoNoEndereco', async () => {
        // Cada período com números próprios: o mês passado e o intervalo trazem outros minutos e outro cliente.
        comDados(['dashboard.ver', 'contrato.ver'], (de, ate) => {
            const base = completo(de, ate)
            if (de === `${mes}-01`) return base
            const minutos = de === `${anterior}-01` ? 480 : 120
            return {
                ...base,
                horas: {
                    faturavelMinutos: minutos,
                    naoFaturavelMinutos: 60,
                    porCliente: [{ clienteId: C3, nome: 'Escola Aprender', minutos }],
                },
            }
        })
        const roteador = await abrir('/panorama')
        await screen.findByRole('img', { name: POR_CLIENTE })
        expect((await esperarGrafico(POR_CLIENTE)).data.labels).toHaveLength(3)

        const usuario = userEvent.setup()
        await usuario.click(screen.getByRole('tab', { name: 'Mês passado' }))
        await vi.waitFor(() => expect(roteador.state.location.search).toEqual({ periodo: 'anterior' }))
        await vi.waitFor(() => expect(graficoNaTela(POR_CLIENTE)!.data.labels).toEqual(['Escola Aprender']))
        expect(graficoNaTela(POR_CLIENTE)!.data.datasets[0]!.data.map((h) => Math.round(h! * 60))).toEqual([480])
        expect(graficoNaTela(HORAS)!.data.datasets[0]!.data.map((h) => Math.round(h! * 60))).toEqual([480, 60])

        await usuario.click(screen.getByRole('tab', { name: 'Intervalo' }))
        fireEvent.change(screen.getByLabelText('De'), { target: { value: `${anterior}-10` } })
        await vi.waitFor(() =>
            expect(roteador.state.location.search).toEqual({ de: `${anterior}-10`, ate: fimDoMes(anterior) }),
        )
        await vi.waitFor(() =>
            expect(graficoNaTela(HORAS)!.data.datasets[0]!.data.map((h) => Math.round(h! * 60))).toEqual([120, 60]),
        )
    })

    it('Panorama_FilaSlaETarefas_NumerosComLinkSemGrafico', async () => {
        comDados(['dashboard.ver', 'contrato.ver'])
        await abrir('/panorama')
        for (const nome of ['Fila agora', 'SLA', 'Tarefas']) {
            const bloco = await screen.findByRole('region', { name: nome })
            expect(within(bloco).queryByRole('img')).not.toBeInTheDocument()
            expect(within(bloco).queryByText('Ver os números')).not.toBeInTheDocument()
        }
        const fila = screen.getByRole('region', { name: 'Fila agora' })
        expect(within(fila).getByRole('link', { name: /^14\s*Abertas$/ })).toHaveAttribute('href', '/solicitacoes')
        expect(
            within(screen.getByRole('region', { name: 'SLA' })).getByRole('link', { name: /^3\s*Em risco agora$/ }),
        ).toHaveAttribute('href', '/solicitacoes?sla=EM_RISCO')
        expect(
            within(screen.getByRole('region', { name: 'Tarefas' })).getByRole('link', { name: /^2\s*Vencidas$/ }),
        ).toHaveAttribute('href', '/tarefas')
        // Os gráficos são só os de horas e de contratos.
        await screen.findByRole('img', { name: CONTRATOS })
        expect(screen.getAllByRole('img').map((g) => g.getAttribute('aria-label'))).toEqual([
            HORAS,
            POR_CLIENTE,
            CONTRATOS,
        ])
    })

    /** Fixa os tokens com valores distintos (o jsdom não carrega tokens.css: sem isso as três cores seriam vazias e iguais). */
    function fixarTokens(acento: string, ambar: string, vermelho: string) {
        const raiz = document.documentElement.style
        raiz.setProperty('--acento', acento)
        raiz.setProperty('--ambar', ambar)
        raiz.setProperty('--vermelho', vermelho)
    }
    afterEach(() => {
        for (const v of ['--acento', '--ambar', '--vermelho']) document.documentElement.style.removeProperty(v)
        delete document.documentElement.dataset.tema
    })

    it('Panorama_ConsumoNosDoisTemas_CorPorFaixaVemDeCoresTsENaTrocaDeTemaOGraficoReleAsCores', async () => {
        fixarTokens('#111111', '#222222', '#333333')
        comDados(['dashboard.ver', 'contrato.ver'])
        await abrir('/panorama')
        await screen.findByRole('img', { name: CONTRATOS })
        const [acento, ambar, vermelho] = ['#111111', '#222222', '#333333']
        expect((await esperarGrafico(CONTRATOS)).data.datasets[0]!.backgroundColor).toEqual([
            vermelho,
            ambar,
            acento,
            acento,
        ])

        // Outro tema: os tokens mudam e o gráfico lê de novo, sem recarregar a tela.
        fixarTokens('#aaaaaa', '#bbbbbb', '#cccccc')
        await act(async () => {
            document.documentElement.dataset.tema = 'escuro'
        })
        await vi.waitFor(() =>
            expect(graficoNaTela(CONTRATOS)!.data.datasets[0]!.backgroundColor).toEqual([
                '#cccccc',
                '#bbbbbb',
                '#aaaaaa',
                '#aaaaaa',
            ]),
        )
    })

    it('Panorama_ConsumoNosLimitesDasFaixas_80EAtencao100EVermelhoMasSo101DizPassouEmTexto', async () => {
        fixarTokens('#111111', '#222222', '#333333')
        const contrato = (id: string, cliente: string, percentual: number) => ({
            contratoId: id,
            cliente,
            tipo: 'MENSAL_FIXO',
            franquiaMinutos: 1000,
            consumidoMinutos: percentual * 10,
            percentual,
        })
        comDados(['dashboard.ver', 'contrato.ver'], (de, ate) => ({
            ...completo(de, ate),
            contratos: [
                contrato(K2, 'Cem Um', 101),
                contrato(K, 'Cem', 100),
                contrato(K3, 'Oitenta', 80),
                contrato(K4, 'Setenta e nove', 79),
            ],
        }))
        await abrir('/panorama')
        await screen.findByRole('img', { name: CONTRATOS })
        expect((await esperarGrafico(CONTRATOS)).data.datasets[0]!.backgroundColor).toEqual([
            '#333333',
            '#333333',
            '#222222',
            '#111111',
        ])
        const sublinhas = graficoNaTela(CONTRATOS)!.data.labels.map((r) => (r as string[])[1]!)
        expect(sublinhas.map((t) => t.includes('passou'))).toEqual([true, false, false, false])
        const consumo = (await alternativa(CONTRATOS)).slice(1).map((l) => l[3])
        expect(consumo).toEqual(['101% (passou do contratado)', '100%', '80%', '79%'])
    })

    it('Panorama_ConsumoMarcas_TracosEm80E100NasCoresDeAtencaoEPassouEOEixoCabeAte100', async () => {
        fixarTokens('#111111', '#222222', '#333333')
        comDados(['dashboard.ver', 'contrato.ver'])
        await abrir('/panorama')
        await screen.findByRole('img', { name: CONTRATOS })
        const config = (await esperarGrafico(CONTRATOS)) as unknown as {
            plugins: { id: string; afterDatasetsDraw: (g: unknown) => void }[]
        }
        const plugin = config.plugins.find((p) => p.id === 'marcasAcordu')!
        const tracos: { x: number; cor: string }[] = []
        const ctx = {
            save() {},
            restore() {},
            setLineDash() {},
            beginPath() {},
            stroke() {},
            lineTo() {},
            lineWidth: 0,
            strokeStyle: '',
            moveTo(x: number) {
                tracos.push({ x, cor: this.strokeStyle })
            },
        }
        plugin.afterDatasetsDraw({
            ctx,
            chartArea: { top: 0, bottom: 10, left: 0, right: 10 },
            scales: { x: { getPixelForValue: (v: number) => v } },
        })
        expect(tracos).toEqual([
            { x: 80, cor: '#222222' },
            { x: 100, cor: '#333333' },
        ])
    })

    it('Panorama_SoContratosSemFranquia_SemBarraSemMarcasEComConsumidoNoRotuloEHifenNaAlternativa', async () => {
        comDados(['dashboard.ver', 'contrato.ver'], (de, ate) => ({
            ...completo(de, ate),
            contratos: [
                {
                    contratoId: K4,
                    cliente: 'Clínica Sorriso',
                    tipo: 'AVULSO',
                    franquiaMinutos: null,
                    consumidoMinutos: 150,
                    percentual: null,
                },
            ],
        }))
        const roteador = await abrir('/panorama')
        const bloco = await screen.findByRole('region', { name: 'Contratos este mês' })
        await within(bloco).findByRole('img', { name: CONTRATOS })
        const config = (await esperarGrafico(CONTRATOS)) as unknown as {
            plugins: { id: string; afterDatasetsDraw: (g: unknown) => void }[]
            data: { datasets: { data: unknown[] }[] }
        }
        expect(config.data.datasets[0]!.data).toEqual([null])
        // Sem percentual nenhum, não há marca a desenhar nem texto de referências.
        let desenhos = 0
        config.plugins[0]!.afterDatasetsDraw({
            ctx: { save: () => desenhos++ },
            chartArea: {},
            scales: { x: { getPixelForValue: () => 0 } },
        })
        expect(desenhos).toBe(0)
        expect(within(bloco).queryByText(/Referências/)).not.toBeInTheDocument()
        expect(await alternativa(CONTRATOS)).toEqual([
            ['Contrato', 'Consumido', 'Franquia', 'Consumo'],
            ['Clínica Sorriso Avulso', '2h30', 'sem franquia', '—'],
        ])
        expect(roteador.state.location.pathname).toBe('/panorama')
    })

    it('Panorama_TrocarDeAba_TabPanelTemOIdDaAbaEscolhidaEOAriaControlsTemAlvo', async () => {
        comDados(['dashboard.ver', 'contrato.ver'])
        await abrir('/panorama')
        await screen.findByRole('img', { name: POR_CLIENTE })
        const usuario = userEvent.setup()
        for (const nome of ['Mês passado', 'Intervalo', 'Este mês']) {
            await usuario.click(screen.getByRole('tab', { name: nome }))
            const aba = screen.getByRole('tab', { name: nome })
            expect(aba).toHaveAttribute('aria-selected', 'true')
            const alvo = document.getElementById(aba.getAttribute('aria-controls')!)
            expect(alvo).not.toBeNull()
            expect(alvo).toHaveAttribute('role', 'tabpanel')
        }
    })
})
