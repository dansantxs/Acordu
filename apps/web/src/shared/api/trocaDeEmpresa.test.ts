import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { abrirSessao, estadoSessao, reiniciarParaTestes, tokenAtual } from '../sessao/sessao'
import { trocarEmpresa } from '../sessao/acoes'
import { api } from './cliente'
import { mensagemDeErro } from './mensagens'
import { ErroApi } from './problema'

/**
 * Corrida da troca de empresa (F20a; design do F20, D2; ADR 0020, item 2): depois da troca, o servidor recusa o access
 * token da empresa anterior e o refresh anterior está revogado. Quem leva esse 401 não pode apresentar o refresh velho
 * (a sessão acabaria), nem repetir na empresa nova o que foi feito para a anterior.
 */
const daquiA = (ms: number) => new Date(Date.now() + ms).toISOString()
const json = (corpo: unknown, status = 200) =>
    new Response(JSON.stringify(corpo), { status, headers: { 'content-type': 'application/json' } })
const jwt = (tenant: string, n = 1) => `cab.${btoa(JSON.stringify({ sub: 'u1', tenant_id: tenant, n }))}.ass`

const naEmpresaA = { accessToken: jwt('A'), expiraEm: daquiA(3_600_000) }
const naEmpresaB = { accessToken: jwt('B'), expiraEm: daquiA(3_600_000) }

/** Cada requisição fica pendente até o teste responder; o refresh responde 401 (o cookie anterior foi revogado). */
function servidorComPendencias() {
    const chamadas: { metodo: string; caminho: string; autorizacao: string | null }[] = []
    const pendentes = new Map<string, (resposta: Response) => void>()
    vi.stubGlobal(
        'fetch',
        vi.fn((requisicao: Request) => {
            const caminho = new URL(requisicao.url).pathname
            chamadas.push({ metodo: requisicao.method, caminho, autorizacao: requisicao.headers.get('Authorization') })
            if (caminho === '/api/v1/auth/refresh') return Promise.resolve(new Response(null, { status: 401 }))
            return new Promise<Response>((resolver) => pendentes.set(`${requisicao.method} ${caminho}`, resolver))
        }),
    )
    const esperar = async (chave: string) => {
        await vi.waitFor(() => expect(pendentes.has(chave)).toBe(true))
        const responder = pendentes.get(chave)!
        pendentes.delete(chave)
        return responder
    }
    return { chamadas, esperar }
}

describe('cliente HTTP: troca de empresa com requisições em voo', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    it('TrocaDeEmpresa_LeituraEmVooLeva401AntesDaResposta_SessaoContinuaSemApresentarORefreshAnterior', async () => {
        abrirSessao(naEmpresaA)
        const { chamadas, esperar } = servidorComPendencias()

        const leitura = api.GET('/api/v1/auth/eu')
        const respostaDaLeitura = await esperar('GET /api/v1/auth/eu')
        const troca = trocarEmpresa('B')
        const respostaDaTroca = await esperar('POST /api/v1/auth/tenant-ativo')

        // O servidor já gravou a troca: a leitura em voo leva 401 antes de a resposta da troca chegar.
        respostaDaLeitura(json({ status: 401 }, 401))
        await Promise.resolve()
        respostaDaTroca(json(naEmpresaB))
        await troca

        const erro = await leitura.catch((e: unknown) => e)
        expect(erro).toBeInstanceOf(ErroApi)
        expect(erro).toMatchObject({ status: 409, tipo: 'empresa-trocada' })
        expect(estadoSessao().situacao).toBe('ativa')
        expect(tokenAtual()).toBe(naEmpresaB.accessToken)
        expect(chamadas.map((c) => c.caminho)).not.toContain('/api/v1/auth/refresh')
        expect(chamadas.filter((c) => c.caminho === '/api/v1/auth/eu')).toHaveLength(1)
    })

    it('TrocaDeEmpresa_EscritaEmVooLeva401DepoisDaTroca_NaoRepeteNaEmpresaNovaESessaoContinua', async () => {
        abrirSessao(naEmpresaA)
        const { chamadas, esperar } = servidorComPendencias()

        const escrita = api.POST('/api/v1/clientes', { body: { nome: 'Padaria' } as never })
        const respostaDaEscrita = await esperar('POST /api/v1/clientes')
        const troca = trocarEmpresa('B')
        ;(await esperar('POST /api/v1/auth/tenant-ativo'))(json(naEmpresaB))
        await troca
        respostaDaEscrita(json({ status: 401 }, 401))

        await expect(escrita).rejects.toMatchObject({ status: 409, tipo: 'empresa-trocada' })
        expect(estadoSessao().situacao).toBe('ativa')
        expect(tokenAtual()).toBe(naEmpresaB.accessToken)
        const escritas = chamadas.filter((c) => c.caminho === '/api/v1/clientes')
        expect(escritas).toEqual([
            { metodo: 'POST', caminho: '/api/v1/clientes', autorizacao: `Bearer ${naEmpresaA.accessToken}` },
        ])
        expect(chamadas.map((c) => c.caminho)).not.toContain('/api/v1/auth/refresh')
    })

    it('TrocaDeEmpresaNoutraAba_RenovacaoVoltaComAEmpresaNova_NaoRepeteARequisicaoDaAnterior', async () => {
        abrirSessao(naEmpresaA)
        // A outra aba trocou e o cookie já é o da empresa nova; o aviso dela ainda não chegou a esta.
        const naEmpresaBRenovado = { accessToken: jwt('B', 2), expiraEm: daquiA(3_600_000) }
        const chamadas: string[] = []
        vi.stubGlobal(
            'fetch',
            vi.fn(async (requisicao: Request) => {
                const caminho = new URL(requisicao.url).pathname
                chamadas.push(caminho)
                if (caminho === '/api/v1/auth/refresh') return json(naEmpresaBRenovado)
                return json({ status: 401 }, 401)
            }),
        )

        const escrita = api.POST('/api/v1/clientes', { body: { nome: 'Padaria' } as never })

        await expect(escrita).rejects.toMatchObject({ status: 409, tipo: 'empresa-trocada' })
        expect(estadoSessao().situacao).toBe('ativa')
        expect(tokenAtual()).toBe(naEmpresaBRenovado.accessToken)
        expect(chamadas).toEqual(['/api/v1/clientes', '/api/v1/auth/refresh'])
    })

    // #403
    it.each([
        ['B', []],
        ['A', ['/api/v1/clientes']],
    ])('Escrita_RenovacaoAntesDoEnvioVoltaCom%s_SoSaiParaAMesmaEmpresa', async (empresa, enviadas) => {
        abrirSessao({ accessToken: jwt('A'), expiraEm: daquiA(30_000) })
        const chamadas: string[] = []
        vi.stubGlobal(
            'fetch',
            vi.fn(async (requisicao: Request) => {
                const caminho = new URL(requisicao.url).pathname
                chamadas.push(caminho)
                if (caminho !== '/api/v1/auth/refresh') return json({ id: 'c9' }, 201)
                return json({ accessToken: jwt(empresa, 2), expiraEm: daquiA(3_600_000) })
            }),
        )
        const resultado = await api
            .POST('/api/v1/clientes', { body: { nome: 'Padaria' } as never })
            .then(() => 'gravou')
            .catch((erro: ErroApi) => erro.tipo)
        expect(resultado).toBe(empresa === 'A' ? 'gravou' : 'empresa-trocada')
        expect(chamadas).toEqual(['/api/v1/auth/refresh', ...enviadas])
        expect(estadoSessao().motivo).toBe(empresa === 'A' ? 'renovacao' : 'troca')
    })

    it('TrocaDeEmpresa_TokenVencendo_RenovaAntesESoDepoisTroca', async () => {
        abrirSessao({ accessToken: jwt('A'), expiraEm: daquiA(5_000) })
        const chamadas: { caminho: string; autorizacao: string | null }[] = []
        const renovadoA = { accessToken: jwt('A', 2), expiraEm: daquiA(3_600_000) }
        vi.stubGlobal(
            'fetch',
            vi.fn(async (requisicao: Request) => {
                const caminho = new URL(requisicao.url).pathname
                chamadas.push({ caminho, autorizacao: requisicao.headers.get('Authorization') })
                return json(caminho === '/api/v1/auth/refresh' ? renovadoA : naEmpresaB)
            }),
        )

        await trocarEmpresa('B')

        expect(chamadas).toEqual([
            { caminho: '/api/v1/auth/refresh', autorizacao: null },
            { caminho: '/api/v1/auth/tenant-ativo', autorizacao: `Bearer ${renovadoA.accessToken}` },
        ])
        expect(tokenAtual()).toBe(naEmpresaB.accessToken)
    })
})

/** Web Locks em fila, como no navegador (o jsdom não os tem: os casos acima rodam sem eles). */
function comWebLocks() {
    let fila: Promise<unknown> = Promise.resolve()
    const pedidos: string[] = []
    const request = (nome: string, tarefa: () => Promise<unknown>) => {
        pedidos.push(nome)
        const vez = fila.then(tarefa)
        fila = vez.catch(() => undefined)
        return vez
    }
    Object.defineProperty(navigator, 'locks', { configurable: true, value: { request } })
    return pedidos
}

describe.each([
    ['sem Web Locks', false],
    ['com Web Locks', true],
])('cliente HTTP: troca de empresa %s', (_, locks) => {
    beforeEach(() => {
        reiniciarParaTestes()
        if (locks) comWebLocks()
        expect('locks' in navigator).toBe(locks)
    })
    afterEach(() => {
        vi.unstubAllGlobals()
        Reflect.deleteProperty(navigator, 'locks')
    })

    it('TrocaDeEmpresa_401DuranteATroca_EsperaAEmpresaNovaEMostraOMotivo', async () => {
        abrirSessao(naEmpresaA)
        const { chamadas, esperar } = servidorComPendencias()

        const leitura = api.GET('/api/v1/auth/eu').catch((e: unknown) => e)
        const respostaDaLeitura = await esperar('GET /api/v1/auth/eu')
        const troca = trocarEmpresa('B')
        const respostaDaTroca = await esperar('POST /api/v1/auth/tenant-ativo')
        respostaDaLeitura(json({ status: 401 }, 401))
        await new Promise((resolver) => setTimeout(resolver, 20))
        respostaDaTroca(json(naEmpresaB))
        await troca

        expect(mensagemDeErro(await leitura)).toBe(
            'A empresa ativa mudou antes de esta ação terminar. Confira os dados e, se precisar, faça de novo.',
        )
        expect(tokenAtual()).toBe(naEmpresaB.accessToken)
        expect(chamadas.map((c) => c.caminho)).not.toContain('/api/v1/auth/refresh')
    })

    it('TrocaDeEmpresa_TrocaFalha_SessaoAnteriorSegueERenovaERepete', async () => {
        abrirSessao(naEmpresaA)
        const renovadoA = { accessToken: jwt('A', 2), expiraEm: daquiA(3_600_000) }
        const chamadas: string[] = []
        let responderTroca: ((resposta: Response) => void) | undefined
        let responderLeitura: ((resposta: Response) => void) | undefined
        vi.stubGlobal(
            'fetch',
            vi.fn((requisicao: Request) => {
                const caminho = new URL(requisicao.url).pathname
                chamadas.push(caminho)
                if (caminho === '/api/v1/auth/refresh') return Promise.resolve(json(renovadoA))
                if (caminho === '/api/v1/auth/tenant-ativo')
                    return new Promise<Response>((resolver) => (responderTroca = resolver))
                if (requisicao.headers.get('Authorization') === `Bearer ${renovadoA.accessToken}`)
                    return Promise.resolve(json({}))
                return new Promise<Response>((resolver) => (responderLeitura = resolver))
            }),
        )

        const leitura = api.GET('/api/v1/auth/eu')
        await vi.waitFor(() => expect(responderLeitura).toBeDefined())
        const troca = trocarEmpresa('B').catch((e: unknown) => e)
        await vi.waitFor(() => expect(responderTroca).toBeDefined())
        responderLeitura!(json({ status: 401 }, 401))
        await new Promise((resolver) => setTimeout(resolver, 20))
        expect(chamadas).not.toContain('/api/v1/auth/refresh')
        responderTroca!(json({ status: 500 }, 500))

        expect(await troca).toMatchObject({ status: 500 })
        expect((await leitura).response.status).toBe(200)
        expect(estadoSessao().situacao).toBe('ativa')
        expect(tokenAtual()).toBe(renovadoA.accessToken)
    })

    it('TrocaDeEmpresa_DuasSeguidasDepoisDeUmaFalha_CadaUmaParteDaSessaoAtual', async () => {
        abrirSessao(naEmpresaA)
        const naEmpresaC = { accessToken: jwt('C'), expiraEm: daquiA(3_600_000) }
        const respostas = [json({ status: 500 }, 500), json(naEmpresaB), json(naEmpresaC)]
        const autorizacoes: (string | null)[] = []
        vi.stubGlobal(
            'fetch',
            vi.fn(async (requisicao: Request) => {
                autorizacoes.push(requisicao.headers.get('Authorization'))
                return respostas.shift()!
            }),
        )

        await expect(trocarEmpresa('B')).rejects.toMatchObject({ status: 500 })
        await trocarEmpresa('B')
        await trocarEmpresa('C')

        expect(autorizacoes).toEqual([naEmpresaA, naEmpresaA, naEmpresaB].map((t) => `Bearer ${t.accessToken}`))
        expect(tokenAtual()).toBe(naEmpresaC.accessToken)
    })
})

describe('cliente HTTP: segunda troca pedida antes de a primeira responder (Web Locks)', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => {
        vi.unstubAllGlobals()
        Reflect.deleteProperty(navigator, 'locks')
    })

    it('TrocaDeEmpresa_DuasAoMesmoTempo_ASegundaEsperaEVaiComOTokenDaPrimeira', async () => {
        comWebLocks()
        abrirSessao(naEmpresaA)
        const naEmpresaC = { accessToken: jwt('C'), expiraEm: daquiA(3_600_000) }
        const { chamadas, esperar } = servidorComPendencias()

        const primeira = trocarEmpresa('B')
        const segunda = trocarEmpresa('C')
        const responderPrimeira = await esperar('POST /api/v1/auth/tenant-ativo')
        expect(chamadas).toHaveLength(1)
        responderPrimeira(json(naEmpresaB))
        ;(await esperar('POST /api/v1/auth/tenant-ativo'))(json(naEmpresaC))
        await Promise.all([primeira, segunda])

        expect(chamadas.map((c) => c.autorizacao)).toEqual([
            `Bearer ${naEmpresaA.accessToken}`,
            `Bearer ${naEmpresaB.accessToken}`,
        ])
        expect(tokenAtual()).toBe(naEmpresaC.accessToken)
    })
})
