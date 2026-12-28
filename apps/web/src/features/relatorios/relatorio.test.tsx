import { cleanup, fireEvent, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi, type Mock } from 'vitest'
import { fimDoMes } from '@/shared/format/datas'
import { reiniciarParaTestes } from '@/shared/sessao/sessao'
import { abrir, comContato, comPerfil, comSessao, json, perfil, servidor, type Chamada, type Rotas } from '@/testes/app'
import { conferirPainelDeCadaAba } from '@/testes/abas'
import { comRelogioEm } from '@/testes/relogio'

// As datas daqui são de 2026 e aparecem sem o ano.
comRelogioEm('2026-10-20T15:00:00Z')

/** O mês corrente do relógio do arquivo. */
const mes = '2026-10'
const PADARIA = '0199f0a0-0000-7000-8000-0000000000c1'
const SILVA = '0199f0a0-0000-7000-8000-0000000000c2'
const RAFAEL = '0199f0a0-0000-7000-8000-000000000002'
const K1 = '0199f0a0-0000-7000-8000-0000000000e1'
const K2 = '0199f0a0-0000-7000-8000-0000000000e2'
const K3 = '0199f0a0-0000-7000-8000-0000000000e3'

const totais = (total: number, faturavel: number) => ({
    totalMinutos: total,
    faturavelMinutos: faturavel,
    naoFaturavelMinutos: total - faturavel,
})

/** Resposta da API com o período pedido (ou o mês corrente) e as linhas dadas; o total é a soma delas. */
const relatorio = (url: URL, linhas: Record<string, unknown>[], comparacaoVisivel = false) => {
    const soma = (campo: string) => linhas.reduce((s, l) => s + Number(l[campo]), 0)
    return json({
        de: url.searchParams.get('de') ?? `${mes}-01`,
        ate: url.searchParams.get('ate') ?? fimDoMes(mes),
        agrupamento: url.searchParams.get('agrupamento') ?? 'PESSOA',
        total: {
            totalMinutos: soma('totalMinutos'),
            faturavelMinutos: soma('faturavelMinutos'),
            naoFaturavelMinutos: soma('naoFaturavelMinutos'),
        },
        comparacaoVisivel,
        linhas,
    })
}

const porPessoa = [
    {
        pessoa: { id: 'u1', nome: 'Ana Prado' },
        cliente: null,
        contrato: null,
        ...totais(1215, 1035),
        passou: null,
        comparacoes: null,
    },
    {
        pessoa: { id: RAFAEL, nome: 'Rafael Moura' },
        cliente: null,
        contrato: null,
        ...totais(90, 0),
        passou: null,
        comparacoes: null,
    },
]

const comparacaoMes = (m: string, consumido: number) => ({
    referencia: 'MES',
    mes: m,
    ate: null,
    contratadoMinutos: 1200,
    consumidoMinutos: consumido,
    saldoMinutos: 1200 - consumido,
    percentual: Math.floor((consumido / 1200) * 100),
    passou: consumido > 1200,
})

/** Um contrato que passou no mês, um banco de horas dentro do saldo, um mensal em dois meses e um "Sem contrato". */
const porContrato = [
    {
        pessoa: null,
        cliente: { id: PADARIA, nome: 'Padaria Bom Grão' },
        contrato: { id: K1, tipo: 'MENSAL_FIXO', inicio: '2026-01-01' },
        ...totais(1260, 1260),
        passou: true,
        comparacoes: [comparacaoMes('2026-10', 1260)],
    },
    {
        pessoa: null,
        cliente: { id: SILVA, nome: 'Contábil Silva' },
        contrato: { id: K2, tipo: 'BANCO_HORAS', inicio: '2026-09-01' },
        ...totais(600, 600),
        passou: false,
        comparacoes: [
            {
                referencia: 'ACUMULADO',
                mes: null,
                ate: '2026-10-06',
                contratadoMinutos: 1800,
                consumidoMinutos: 900,
                saldoMinutos: 900,
                percentual: 50,
                passou: false,
            },
        ],
    },
    {
        pessoa: null,
        cliente: { id: SILVA, nome: 'Contábil Silva' },
        contrato: { id: K3, tipo: 'MENSAL_FIXO', inicio: '2025-03-01' },
        ...totais(400, 400),
        passou: true,
        comparacoes: [comparacaoMes('2026-09', 1300), comparacaoMes('2026-10', 600)],
    },
    {
        pessoa: null,
        cliente: { id: PADARIA, nome: 'Padaria Bom Grão' },
        contrato: null,
        ...totais(255, 255),
        passou: null,
        comparacoes: null,
    },
]

const app = (permissoes: string[], rotas: Rotas = {}) =>
    comPerfil(permissoes, {
        'GET /api/v1/relatorios/horas': (_, url) => relatorio(url, porPessoa),
        'GET /api/v1/clientes/etiquetas': () => json(['Varejo', 'Serviços']),
        'GET /api/v1/equipe': () =>
            json([
                { id: 'u1', nome: 'Ana Prado' },
                { id: RAFAEL, nome: 'Rafael Moura' },
            ]),
        ...rotas,
    })

const ultima = (chamadas: Chamada[]) =>
    chamadas.filter((c) => c.caminho === '/api/v1/relatorios/horas').at(-1)?.consulta
const tabela = () => screen.findByRole('table', { name: /Horas de/ })
/** Texto das células da linha (sem o cabeçalho da linha), na ordem das colunas. */
const celulas = (r: HTMLElement) =>
    within(r)
        .getAllByRole('cell')
        .map((c) => c.textContent)
const linha = (t: HTMLElement, nome: RegExp | string) =>
    within(t)
        .getAllByRole('row')
        .find((r) => within(r).queryByRole('rowheader', { name: nome }))!

describe('relatório de horas', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => {
        vi.unstubAllGlobals()
        vi.restoreAllMocks()
    })

    it('Menu_ComApontamentoVer_RelatorioNoAcompanhamentoDepoisDoPanorama', async () => {
        app(['apontamento.ver', 'dashboard.ver'])
        await abrir('/')
        const capa = await screen.findByRole('navigation', { name: 'Principal' })
        const acompanhamento = within(capa).getByRole('list', { name: 'Acompanhamento' })
        expect(
            within(acompanhamento)
                .getAllByRole('link')
                .map((l) => l.textContent),
        ).toEqual(['Horas trabalhadas', 'Panorama', 'Relatório de horas'])
        expect(within(capa).getByRole('link', { name: 'Relatório de horas' })).toHaveAttribute(
            'href',
            '/relatorios/horas',
        )
    })

    it('Menu_SemApontamentoVer_SemORelatorio', async () => {
        app(['dashboard.ver', 'cliente.ver', 'contrato.ver'])
        await abrir('/')
        const capa = await screen.findByRole('navigation', { name: 'Principal' })
        expect(within(capa).queryByRole('link', { name: 'Relatório de horas' })).not.toBeInTheDocument()
        expect(within(within(capa).getByRole('list', { name: 'Acompanhamento' })).getAllByRole('link')).toHaveLength(2)
    })

    it('Tela_SemPeriodo_MesCorrentePorPessoaComTemposEmHorasEMinutos', async () => {
        const chamadas = app(['apontamento.ver'])
        await abrir('/relatorios/horas')
        expect(await screen.findByRole('heading', { level: 1, name: 'Relatório de horas' })).toBeInTheDocument()
        const t = await tabela()
        expect(within(t).getByRole('columnheader', { name: 'Pessoa' })).toBeInTheDocument()
        expect(
            within(t)
                .getAllByRole('columnheader')
                .map((c) => c.textContent),
        ).toEqual(['Pessoa', 'Total', 'Faturável', 'Não faturável'])
        expect(celulas(linha(t, 'Ana Prado'))).toEqual(['20h15', '17h15', '3h'])
        expect(celulas(linha(t, 'Rafael Moura'))).toEqual(['1h30', '0min', '1h30'])
        expect(celulas(linha(t, 'Total'))).toEqual(['21h45', '17h15', '4h30'])
        expect(ultima(chamadas)?.get('de')).toBe(`${mes}-01`)
        expect(ultima(chamadas)?.get('ate')).toBe(fimDoMes(mes))
        expect(ultima(chamadas)?.get('agrupamento')).toBe('PESSOA')
    })

    // F19-94 (axe, `aria-valid-attr-value`): o painel da aba acompanha a aba escolhida.
    it('Abas_TrocarAgrupamento_AriaControlsDaAbaEscolhidaTemOPainel', async () => {
        app(['apontamento.ver', 'cliente.ver'])
        await abrir('/relatorios/horas')
        await tabela()
        await conferirPainelDeCadaAba(userEvent.setup(), ['Cliente', 'Contrato', 'Pessoa'])
    })

    it('Endereco_TrocarAgrupamentoEFiltro_GuardaAsEscolhasEReabreIgual', async () => {
        const chamadas = app(['apontamento.ver', 'cliente.ver'])
        const roteador = await abrir('/relatorios/horas?de=2026-09-01&ate=2026-10-31')
        await tabela()
        expect(ultima(chamadas)?.get('de')).toBe('2026-09-01')
        expect(ultima(chamadas)?.get('ate')).toBe('2026-10-31')
        const usuario = userEvent.setup()

        await usuario.click(screen.getByRole('tab', { name: 'Cliente' }))
        await vi.waitFor(() =>
            expect(roteador.state.location.search).toEqual({
                de: '2026-09-01',
                ate: '2026-10-31',
                agrupamento: 'cliente',
            }),
        )
        await vi.waitFor(() => expect(ultima(chamadas)?.get('agrupamento')).toBe('CLIENTE'))

        await usuario.type(screen.getByRole('combobox', { name: 'Etiqueta' }), 'vare')
        await usuario.click(await screen.findByRole('option', { name: 'Varejo' }))
        await vi.waitFor(() => expect(roteador.state.location.search).toMatchObject({ etiqueta: 'Varejo' }))
        await vi.waitFor(() => expect(ultima(chamadas)?.get('etiqueta')).toBe('Varejo'))

        fireEvent.change(screen.getByLabelText('De'), { target: { value: '2026-10-01' } })
        await vi.waitFor(() =>
            expect(roteador.state.location.search).toEqual({
                de: '2026-10-01',
                ate: '2026-10-31',
                agrupamento: 'cliente',
                etiqueta: 'Varejo',
            }),
        )
        const endereco = roteador.state.location.href

        // Abrir o mesmo endereço de novo (recarregar) pede o mesmo relatório.
        cleanup()
        reiniciarParaTestes()
        const deNovo = app(['apontamento.ver', 'cliente.ver'])
        await abrir(endereco)
        await tabela()
        const consulta = ultima(deNovo)!
        expect(Object.fromEntries(consulta)).toEqual({
            de: '2026-10-01',
            ate: '2026-10-31',
            agrupamento: 'CLIENTE',
            etiqueta: 'Varejo',
        })
        expect(screen.getByRole('tab', { name: 'Cliente', selected: true })).toBeInTheDocument()
        expect(screen.getByLabelText('De')).toHaveValue('2026-10-01')
    })

    it('Endereco_ClienteEResponsavel_VaoParaAApi', async () => {
        const chamadas = app(['apontamento.ver', 'cliente.ver'], {
            [`GET /api/v1/clientes/${PADARIA}`]: () => json({ id: PADARIA, nome: 'Padaria Bom Grão' }),
        })
        await abrir(`/relatorios/horas?agrupamento=contrato&cliente=${PADARIA}&responsavel=${RAFAEL}`)
        await tabela()
        expect(ultima(chamadas)?.get('agrupamento')).toBe('CONTRATO')
        expect(ultima(chamadas)?.get('clienteId')).toBe(PADARIA)
        expect(ultima(chamadas)?.get('responsavelId')).toBe(RAFAEL)
    })

    it('PorContrato_ContratoQuePassou_LinhaDestacadaComSaldoNegativo', async () => {
        app(['apontamento.ver', 'contrato.ver'], {
            'GET /api/v1/relatorios/horas': (_, url) => relatorio(url, porContrato, true),
        })
        await abrir('/relatorios/horas?agrupamento=contrato')
        const t = await tabela()
        const padaria = linha(t, /Padaria Bom Grão Mensal fixo/)
        expect(padaria).toHaveAttribute('data-passou', 'true')
        expect(celulas(padaria)).toEqual(['21h', '21h', '0min', 'Mês de out/26', '20h', '21h', '−1h', '105%', 'Passou'])
        expect(within(padaria).getByText('−1h')).toHaveClass('text-vermelho')

        const banco = linha(t, /Contábil Silva Banco de horas/)
        expect(banco).not.toHaveAttribute('data-passou')
        expect(celulas(banco)).toEqual([
            '10h',
            '10h',
            '0min',
            expect.stringMatching(/^Saldo até 06\/10/),
            '30h',
            '15h',
            '15h',
            '50%',
            'Dentro',
        ])

        const semContrato = linha(t, /Padaria Bom Grão Sem contrato/)
        expect(semContrato).not.toHaveAttribute('data-passou')
        expect(celulas(semContrato)).toEqual(['4h15', '4h15', '0min', '—', '', '', '', '', '—'])
    })

    it('PorContrato_MensalEmDoisMeses_SublinhaDeCadaMesSemHoras', async () => {
        app(['apontamento.ver', 'contrato.ver'], {
            'GET /api/v1/relatorios/horas': (_, url) => relatorio(url, porContrato, true),
        })
        await abrir('/relatorios/horas?agrupamento=contrato&de=2026-09-01&ate=2026-10-31')
        const t = await tabela()
        const contrato = linha(t, /Contábil Silva Mensal fixo/)
        expect(celulas(contrato)).toEqual([
            '6h40',
            '6h40',
            '0min',
            'por mês, abaixo',
            '',
            '',
            '',
            '',
            'Passou em set/26',
        ])

        const linhas = within(t).getAllByRole('row')
        const i = linhas.indexOf(contrato)
        const setembro = linhas[i + 1]!
        const outubro = linhas[i + 2]!
        // As sublinhas não têm horas: o total continua a soma das linhas dos contratos.
        expect(within(setembro).getByRole('rowheader')).toHaveTextContent('Mês de set/26')
        expect(setembro).toHaveAttribute('data-passou', 'true')
        expect(celulas(setembro)).toEqual(['', '', '', '20h', '21h40', '−1h40', '108%', 'Passou'])
        expect(within(outubro).getByRole('rowheader')).toHaveTextContent('Mês de out/26')
        expect(outubro).not.toHaveAttribute('data-passou')
        expect(celulas(outubro)).toEqual(['', '', '', '20h', '10h', '10h', '50%', 'Dentro'])
    })

    it('PorContrato_SemContratoVer_SoAsHoras', async () => {
        const semComparacao = porContrato.map((l) => ({ ...l, passou: null, comparacoes: null }))
        app(['apontamento.ver'], {
            'GET /api/v1/relatorios/horas': (_, url) => relatorio(url, semComparacao, false),
        })
        await abrir('/relatorios/horas?agrupamento=contrato')
        const t = await tabela()
        expect(within(t).queryByRole('columnheader', { name: 'Saldo' })).not.toBeInTheDocument()
        expect(within(t).queryByText(/Passou/)).not.toBeInTheDocument()
        expect(celulas(linha(t, /Padaria Bom Grão Mensal fixo/))).toEqual(['21h', '21h', '0min'])
    })

    it('Filtros_SemClienteVer_NaoAparecemENaoVaoParaAApi', async () => {
        const chamadas = app(['apontamento.ver'])
        await abrir(`/relatorios/horas?cliente=${PADARIA}&etiqueta=Varejo&responsavel=${RAFAEL}`)
        await tabela()
        expect(screen.queryByRole('combobox', { name: 'Cliente' })).not.toBeInTheDocument()
        expect(screen.queryByRole('combobox', { name: 'Etiqueta' })).not.toBeInTheDocument()
        expect(screen.queryByRole('combobox', { name: 'Responsável' })).not.toBeInTheDocument()
        const consulta = ultima(chamadas)!
        expect(consulta.has('clienteId')).toBe(false)
        expect(consulta.has('etiqueta')).toBe(false)
        expect(consulta.has('responsavelId')).toBe(false)
        expect(chamadas.some((c) => c.caminho.startsWith('/api/v1/clientes') || c.caminho === '/api/v1/equipe')).toBe(
            false,
        )
        expect(celulas(linha(await tabela(), 'Ana Prado'))).toEqual(['20h15', '17h15', '3h'])
    })

    it('Filtros_ComClienteVer_AparecemOsTres', async () => {
        app(['apontamento.ver', 'cliente.ver'])
        await abrir('/relatorios/horas')
        await tabela()
        expect(screen.getByRole('combobox', { name: 'Cliente' })).toBeInTheDocument()
        expect(screen.getByRole('combobox', { name: 'Etiqueta' })).toBeInTheDocument()
        expect(screen.getByRole('combobox', { name: 'Responsável' })).toBeInTheDocument()
    })

    it('Vazio_PeriodoSemApontamentos_ExplicaEExportaComTotaisZero', async () => {
        const criar = vi.fn(() => 'blob:relatorio')
        vi.stubGlobal('URL', Object.assign(URL, { createObjectURL: criar, revokeObjectURL: vi.fn() }))
        const clique = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
        const chamadas = app(['apontamento.ver'], {
            'GET /api/v1/relatorios/horas': (_, url) => relatorio(url, []),
            'GET /api/v1/relatorios/horas.csv': () =>
                new Response('﻿Pessoa;Total (min)\r\nTotal;0\r\n', {
                    headers: { 'content-type': 'text/csv; charset=utf-8' },
                }),
        })
        await abrir('/relatorios/horas?de=2026-10-01&ate=2026-10-31')
        expect(await screen.findByText('Nenhuma hora no período')).toBeInTheDocument()
        expect(screen.getByText(/Não há horas apontadas de 01\/10 a 31\/10/)).toBeInTheDocument()
        expect(screen.getByText(/A exportação continua disponível, com os totais em zero/)).toBeInTheDocument()
        expect(screen.queryByRole('table')).not.toBeInTheDocument()

        const exportar = screen.getByRole('button', { name: 'Exportar CSV' })
        expect(exportar).toBeEnabled()
        await userEvent.setup().click(exportar)
        await vi.waitFor(() => expect(clique).toHaveBeenCalledOnce())
        const csv = chamadas.find((c) => c.caminho === '/api/v1/relatorios/horas.csv')!
        expect(Object.fromEntries(csv.consulta)).toEqual({ de: '2026-10-01', ate: '2026-10-31', agrupamento: 'PESSOA' })
        const a = clique.mock.contexts[0] as HTMLAnchorElement
        expect(a.download).toBe('horas-2026-10-01-a-2026-10-31.csv')
        expect(a.href).toBe('blob:relatorio')
        expect(criar).toHaveBeenCalledOnce()
        // O link temporário sai da página depois do clique.
        expect(document.querySelector('a[download]')).toBeNull()
    })

    it('Exportar_ComFiltroEAgrupamento_PedeOCsvComOsMesmosParametrosEOBearer', async () => {
        vi.stubGlobal('URL', Object.assign(URL, { createObjectURL: vi.fn(() => 'blob:x'), revokeObjectURL: vi.fn() }))
        vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
        let autorizacao: string | null = null
        const chamadas = app(['apontamento.ver', 'cliente.ver'])
        const fetchSimulado = globalThis.fetch as unknown as Mock<(r: Request) => Promise<Response>>
        const original = fetchSimulado.getMockImplementation()!
        fetchSimulado.mockImplementation(async (r: Request) => {
            if (new URL(r.url).pathname === '/api/v1/relatorios/horas.csv') {
                autorizacao = r.headers.get('Authorization')
                return new Response('csv', { headers: { 'content-type': 'text/csv' } })
            }
            return original(r)
        })
        await abrir('/relatorios/horas?agrupamento=cliente&etiqueta=Varejo&de=2026-10-01&ate=2026-10-15')
        await tabela()
        await userEvent.setup().click(screen.getByRole('button', { name: 'Exportar CSV' }))
        await vi.waitFor(() => expect(autorizacao).toBe('Bearer a'))
        expect(Object.fromEntries(ultima(chamadas)!)).toEqual({
            de: '2026-10-01',
            ate: '2026-10-15',
            agrupamento: 'CLIENTE',
            etiqueta: 'Varejo',
        })
    })

    it('Exportar_ErroDaRota_AvisaSemBaixarArquivo', async () => {
        const criar = vi.fn(() => 'blob:x')
        vi.stubGlobal('URL', Object.assign(URL, { createObjectURL: criar, revokeObjectURL: vi.fn() }))
        const clique = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
        app(['apontamento.ver'], {
            'GET /api/v1/relatorios/horas.csv': () =>
                new Response(
                    JSON.stringify({
                        type: 'https://acordu.app.br/problemas/sem-permissao',
                        title: 'Sem permissão',
                        status: 403,
                        detail: 'Seu papel não permite ver apontamentos.',
                    }),
                    { status: 403, headers: { 'content-type': 'application/problem+json' } },
                ),
        })
        await abrir('/relatorios/horas')
        await tabela()
        await userEvent.setup().click(screen.getByRole('button', { name: 'Exportar CSV' }))
        expect(await screen.findByText(/não permite/)).toBeInTheDocument()
        expect(criar).not.toHaveBeenCalled()
        expect(clique).not.toHaveBeenCalled()
    })

    it('Endereco_ParametrosInvalidos_ViramOPadraoENaoChegamNaApi', async () => {
        const chamadas = app(['apontamento.ver', 'cliente.ver'])
        await abrir('/relatorios/horas?de=ontem&ate=31/10/2026&agrupamento=semana&cliente=nao-e-id&responsavel=123')
        await tabela()
        expect(Object.fromEntries(ultima(chamadas)!)).toEqual({
            de: `${mes}-01`,
            ate: fimDoMes(mes),
            agrupamento: 'PESSOA',
        })
        expect(screen.getByRole('tab', { name: 'Pessoa', selected: true })).toBeInTheDocument()
        expect(screen.getByLabelText('De')).toHaveValue(`${mes}-01`)
    })

    it('Vazio_ComFiltro_DizQueEDestesFiltros', async () => {
        app(['apontamento.ver', 'cliente.ver'], { 'GET /api/v1/relatorios/horas': (_, url) => relatorio(url, []) })
        await abrir('/relatorios/horas?de=2026-10-01&ate=2026-10-31&etiqueta=Varejo')
        expect(await screen.findByText(/com estes filtros/)).toBeInTheDocument()
        expect(screen.getByRole('button', { name: 'Exportar CSV' })).toBeEnabled()
    })

    it('Exportar_EmpresaSoLeitura_BotaoAtivoEBaixaOArquivo', async () => {
        const criar = vi.fn(() => 'blob:sl')
        vi.stubGlobal('URL', Object.assign(URL, { createObjectURL: criar, revokeObjectURL: vi.fn() }))
        const clique = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
        const rotas: Rotas = {
            '/api/v1/auth/refresh': comSessao,
            '/api/v1/auth/eu': () =>
                json({
                    ...perfil,
                    permissoes: ['apontamento.ver'],
                    tenant: {
                        ...perfil.tenant,
                        situacao: 'VENCIDA',
                        fimDoTeste: '2026-11-09T15:00:00Z',
                        somenteLeituraDesde: '2026-11-10T09:00:00Z',
                        expurgoPrevistoEm: '2026-12-10T09:00:00Z',
                    },
                }),
            '/api/v1/notificacoes': () => json({ itens: [], pagina: 1, tamanhoPagina: 10, total: 0, naoLidas: 0 }),
            'GET /api/v1/relatorios/horas': (_, url) => relatorio(url, porPessoa),
            'GET /api/v1/relatorios/horas.csv': () => new Response('csv', { headers: { 'content-type': 'text/csv' } }),
        }
        servidor(rotas)
        await abrir('/relatorios/horas?de=2026-10-01&ate=2026-10-31')
        await tabela()
        const exportar = screen.getByRole('button', { name: 'Exportar CSV' })
        expect(exportar).toBeEnabled()
        expect(exportar).not.toHaveAttribute('aria-disabled', 'true')
        await userEvent.setup().click(exportar)
        await vi.waitFor(() => expect(clique).toHaveBeenCalledOnce())
        expect(criar).toHaveBeenCalledOnce()
    })

    it('Exportar_PeriodoInvalido400_AvisaSemBaixarArquivo', async () => {
        const criar = vi.fn(() => 'blob:x')
        vi.stubGlobal('URL', Object.assign(URL, { createObjectURL: criar, revokeObjectURL: vi.fn() }))
        const clique = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
        app(['apontamento.ver'], {
            'GET /api/v1/relatorios/horas.csv': () =>
                json(
                    {
                        type: 'https://acordu.app.br/problemas/validacao',
                        title: 'Dados inválidos',
                        status: 400,
                        errors: { ate: ['O período vai até 366 dias.'] },
                    },
                    400,
                ),
        })
        await abrir('/relatorios/horas?de=2026-10-01&ate=2026-10-31')
        await tabela()
        await userEvent.setup().click(screen.getByRole('button', { name: 'Exportar CSV' }))
        // Erro de campo não tem mensagem geral: o aviso diz o genérico (o motivo fica no campo da tela).
        expect(await screen.findByText('Não deu para concluir.')).toBeInTheDocument()
        expect(criar).not.toHaveBeenCalled()
        expect(clique).not.toHaveBeenCalled()
        expect(document.querySelector('a[download]')).toBeNull()
    })

    it('Periodo_InvalidoNaApi_ErroNoCampoAte', async () => {
        app(['apontamento.ver'], {
            'GET /api/v1/relatorios/horas': () =>
                json(
                    {
                        type: 'https://acordu.app.br/problemas/validacao',
                        title: 'Dados inválidos',
                        status: 400,
                        errors: { ate: ['O período vai até 366 dias.'] },
                    },
                    400,
                ),
        })
        await abrir('/relatorios/horas?de=2025-01-01&ate=2026-10-31')
        expect(await screen.findByText('O período vai até 366 dias.')).toBeInTheDocument()
        expect(screen.getByLabelText('Até')).toHaveAttribute('aria-invalid', 'true')
    })

    it('Tela_SemApontamentoVer_ExplicaSemPedirORelatorio', async () => {
        const chamadas = app(['dashboard.ver'])
        await abrir('/relatorios/horas')
        expect(await screen.findByText('Sem acesso às horas')).toBeInTheDocument()
        expect(chamadas.some((c) => c.caminho.startsWith('/api/v1/relatorios'))).toBe(false)
        expect(screen.queryByRole('button', { name: 'Exportar CSV' })).not.toBeInTheDocument()
    })
})

describe('panorama: atalho do relatório', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    const painel = (url: URL) =>
        json({
            de: url.searchParams.get('de'),
            ate: url.searchParams.get('ate'),
            fila: null,
            sla: null,
            horas: { faturavelMinutos: 600, naoFaturavelMinutos: 60, porCliente: [] },
            contratos: null,
            tarefas: null,
        })

    it('Atalho_ComApontamentoVer_AbreORelatorioComOMesmoPeriodo', async () => {
        const chamadas = app(['apontamento.ver', 'dashboard.ver'], { 'GET /api/v1/dashboard': (_, url) => painel(url) })
        const roteador = await abrir('/panorama?de=2026-09-10&ate=2026-10-20')
        const horas = await screen.findByRole('region', { name: 'Horas no período' })
        const atalho = within(horas).getByRole('link', { name: 'Ver relatório' })
        expect(atalho).toHaveAttribute('href', '/relatorios/horas?de=2026-09-10&ate=2026-10-20')

        await userEvent.setup().click(atalho)
        await vi.waitFor(() => expect(roteador.state.location.pathname).toBe('/relatorios/horas'))
        await tabela()
        expect(ultima(chamadas)?.get('de')).toBe('2026-09-10')
        expect(ultima(chamadas)?.get('ate')).toBe('2026-10-20')
    })

    it('Atalho_MesPassadoNoPanorama_LevaOMesPassado', async () => {
        app(['apontamento.ver', 'dashboard.ver'], { 'GET /api/v1/dashboard': (_, url) => painel(url) })
        await abrir('/panorama?periodo=anterior')
        const horas = await screen.findByRole('region', { name: 'Horas no período' })
        const [ano, m] = mes.split('-').map(Number)
        const anterior = m === 1 ? `${ano! - 1}-12` : `${ano}-${String(m! - 1).padStart(2, '0')}`
        expect(within(horas).getByRole('link', { name: 'Ver relatório' })).toHaveAttribute(
            'href',
            `/relatorios/horas?de=${anterior}-01&ate=${fimDoMes(anterior)}`,
        )
    })

    it('Atalho_SemApontamentoVer_NaoAparece', async () => {
        app(['dashboard.ver'], { 'GET /api/v1/dashboard': (_, url) => painel(url) })
        await abrir('/panorama')
        const horas = await screen.findByRole('region', { name: 'Horas no período' })
        expect(within(horas).queryByRole('link', { name: 'Ver relatório' })).not.toBeInTheDocument()
    })
})

describe('portal: sem relatório', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    const K = '0199f0a0-0000-7000-8000-0000000000e1'
    /**
     * O extrato como a API o monta com apontamentos dos três tipos (RF-POR-07): o faturável visível com a descrição para
     * o cliente, o faturável não visível com a linha genérica e nada do não faturável nem da descrição interna.
     */
    const extrato = (periodo: string) => ({
        contrato: { tipo: 'MENSAL_FIXO', franquiaMinutos: 1200 },
        periodo,
        consumidoMinutos: 135,
        saldoMinutos: 1065,
        percentual: 11,
        itens: [
            {
                data: `${periodo}-05`,
                solicitacaoNumero: 1042,
                solicitacaoTitulo: 'Ajustar banner',
                descricao: 'Arte refeita',
                duracaoMinutos: 90,
            },
            {
                data: `${periodo}-07`,
                solicitacaoNumero: null,
                solicitacaoTitulo: null,
                descricao: 'Atendimento',
                duracaoMinutos: 45,
            },
        ],
    })

    it('Portal_NavegacaoEExtrato_SemRelatorioESemONaoFaturavelNemADescricaoInterna', async () => {
        const chamadas = comContato({
            '/api/v1/portal/solicitacoes': () => json({ itens: [], pagina: 1, tamanhoPagina: 20, total: 0 }),
            '/api/v1/portal/contratos': () =>
                json([{ id: K, tipo: 'MENSAL_FIXO', inicio: '2026-01-01', fim: null, franquiaMinutos: 1200 }]),
            [`/api/v1/portal/contratos/${K}/extrato`]: (_, url) => json(extrato(url.searchParams.get('periodo')!)),
        })
        await abrir('/portal')
        const nav = await screen.findByRole('navigation', { name: 'Portal' })
        const links = within(nav)
            .getAllByRole('link')
            .map((l) => l.textContent ?? '')
        expect(links.some((l) => /relat/i.test(l))).toBe(false)
        expect(document.querySelector('a[href*="relatorios"]')).toBeNull()

        await userEvent.setup().click(within(nav).getByRole('link', { name: 'Contratos' }))
        const secao = await screen.findByRole('region', { name: /Mensal fixo/ })
        expect(await within(secao).findByText('Arte refeita')).toBeInTheDocument()
        expect(within(secao).getByText('Atendimento')).toBeInTheDocument()
        expect(within(secao).queryByText('Reunião interna')).not.toBeInTheDocument()
        expect(within(secao).queryByText('Revisão de código')).not.toBeInTheDocument()
        expect(document.querySelector('a[href*="relatorios"]')).toBeNull()
        expect(chamadas.some((c) => c.caminho.includes('relatorios'))).toBe(false)
    })

    it('Portal_ContatoAbreOEnderecoDoRelatorio_VoltaParaOPortalSemPedirNada', async () => {
        const chamadas = comContato({
            '/api/v1/portal/solicitacoes': () => json({ itens: [], pagina: 1, tamanhoPagina: 20, total: 0 }),
        })
        const roteador = await abrir('/relatorios/horas')
        await vi.waitFor(() => expect(roteador.state.location.pathname).toBe('/portal'))
        expect(chamadas.some((c) => c.caminho.includes('relatorios'))).toBe(false)
    })
})
