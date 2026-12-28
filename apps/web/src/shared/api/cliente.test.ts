import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { abrirSessao, estadoSessao, reiniciarParaTestes, tokenAtual } from '../sessao/sessao'
import { api } from './cliente'
import type { paths } from './interno'
import { ErroApi } from './problema'

const daquiA = (ms: number) => new Date(Date.now() + ms).toISOString()
const json = (corpo: unknown, status = 200) =>
    new Response(JSON.stringify(corpo), { status, headers: { 'content-type': 'application/json' } })

/** Responde por caminho; registra o Authorization de cada chamada. */
function servidor(rotas: Record<string, (() => Response)[]>) {
    const chamadas: {
        caminho: string
        autorizacao: string | null
        credenciais: RequestCredentials
        corpo: string
    }[] = []
    vi.stubGlobal(
        'fetch',
        vi.fn(async (requisicao: Request) => {
            const caminho = new URL(requisicao.url).pathname
            chamadas.push({
                caminho,
                autorizacao: requisicao.headers.get('Authorization'),
                credenciais: requisicao.credentials,
                corpo: await requisicao.clone().text(),
            })
            const fila = rotas[caminho]
            const proxima = fila?.shift()
            if (!proxima) throw new Error(`Sem resposta para ${caminho}`)
            return proxima()
        }),
    )
    return chamadas
}

const perfil = { usuarioId: 'u', nome: 'Ana' }

type RotaDeAuth = Extract<keyof paths, `/api/v1/auth/${string}`>

/**
 * Todas as rotas de `/auth` do contrato: rota nova sem linha aqui não passa no typecheck. Renova a que pede sessão, menos
 * a troca de empresa, que renova por conta própria (`trocarSessao`).
 */
const ROTAS_DE_AUTH: Record<RotaDeAuth, { metodo: 'GET' | 'POST'; renova: boolean }> = {
    '/api/v1/auth/cadastro': { metodo: 'GET', renova: false },
    '/api/v1/auth/registro': { metodo: 'POST', renova: false },
    '/api/v1/auth/registro/convite/consulta': { metodo: 'POST', renova: false },
    '/api/v1/auth/login': { metodo: 'POST', renova: false },
    '/api/v1/auth/login/codigo': { metodo: 'POST', renova: false },
    '/api/v1/auth/refresh': { metodo: 'POST', renova: false },
    '/api/v1/auth/logout': { metodo: 'POST', renova: false },
    '/api/v1/auth/portal/convite/consulta': { metodo: 'POST', renova: false },
    '/api/v1/auth/portal/convite': { metodo: 'POST', renova: false },
    '/api/v1/auth/portal/link': { metodo: 'POST', renova: false },
    '/api/v1/auth/confirmacao-email': { metodo: 'POST', renova: false },
    '/api/v1/auth/senha/esqueci': { metodo: 'POST', renova: false },
    '/api/v1/auth/senha/redefinir': { metodo: 'POST', renova: false },
    '/api/v1/auth/convite/consulta': { metodo: 'POST', renova: false },
    '/api/v1/auth/convite': { metodo: 'POST', renova: false },
    '/api/v1/auth/tenant-ativo': { metodo: 'POST', renova: false },
    '/api/v1/auth/eu': { metodo: 'GET', renova: true },
    '/api/v1/auth/confirmacao-email/reenvio': { metodo: 'POST', renova: true },
    '/api/v1/auth/textos/ciente': { metodo: 'POST', renova: true },
    '/api/v1/auth/conta': { metodo: 'GET', renova: true },
    '/api/v1/auth/conta/senha': { metodo: 'POST', renova: true },
    '/api/v1/auth/conta/email': { metodo: 'POST', renova: true },
    '/api/v1/auth/conta/email/cancelamento': { metodo: 'POST', renova: true },
    '/api/v1/auth/conta/email/confirmacao': { metodo: 'POST', renova: false },
    '/api/v1/auth/conta/email/nao-fui-eu': { metodo: 'POST', renova: false },
    '/api/v1/auth/conta/sessoes': { metodo: 'GET', renova: true },
    '/api/v1/auth/conta/sessoes/{id}/encerramento': { metodo: 'POST', renova: true },
    '/api/v1/auth/conta/sessoes/encerramento': { metodo: 'POST', renova: true },
    '/api/v1/auth/conta/segundo-fator/ativacao': { metodo: 'POST', renova: true },
    '/api/v1/auth/conta/segundo-fator/confirmacao': { metodo: 'POST', renova: true },
    '/api/v1/auth/conta/segundo-fator/desligamento': { metodo: 'POST', renova: true },
    '/api/v1/auth/conta/segundo-fator/codigos': { metodo: 'POST', renova: true },
}
const deAuth = Object.entries(ROTAS_DE_AUTH).map(([rota, { metodo, renova }]) => ({ rota, metodo, renova }))
const comRenovacao = deAuth.filter((r) => r.renova)
const semRenovacao = deAuth.filter((r) => !r.renova)

/** Chama qualquer rota pelo caminho do contrato, sem o tipo de cada corpo. */
const chamar = (metodo: 'GET' | 'POST', rota: string) =>
    (api.request as unknown as (metodo: string, rota: string, opcoes: object) => Promise<{ data?: unknown }>)(
        metodo.toLowerCase(),
        rota,
        { params: { path: { id: 's1' } }, ...(metodo === 'POST' && { body: { codigo: '123456' } }) },
    )
const caminhoDe = (rota: string) => rota.replace('{id}', 's1')

describe('cliente HTTP', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    it('envia o access token em memória', async () => {
        abrirSessao({ accessToken: 't1', expiraEm: daquiA(3_600_000) })
        const chamadas = servidor({ '/api/v1/auth/eu': [() => json(perfil)] })
        await api.GET('/api/v1/auth/eu')
        expect(chamadas[0]?.autorizacao).toBe('Bearer t1')
    })

    it('F8-18: manda o cookie da sessão mesmo com a API em outra origem (credentials include)', async () => {
        abrirSessao({ accessToken: 't1', expiraEm: daquiA(3_600_000) })
        const chamadas = servidor({ '/api/v1/auth/eu': [() => json(perfil)] })
        await api.GET('/api/v1/auth/eu')
        expect(chamadas[0]?.credenciais).toBe('include')
    })

    it('renova antes de enviar quando o token está vencendo', async () => {
        abrirSessao({ accessToken: 'velho', expiraEm: daquiA(5_000) })
        const chamadas = servidor({
            '/api/v1/auth/refresh': [() => json({ accessToken: 'novo', expiraEm: daquiA(3_600_000) })],
            '/api/v1/auth/eu': [() => json(perfil)],
        })
        await api.GET('/api/v1/auth/eu')
        expect(chamadas.map((c) => c.caminho)).toEqual(['/api/v1/auth/refresh', '/api/v1/auth/eu'])
        expect(chamadas[0]?.autorizacao).toBeNull()
        expect(chamadas[1]?.autorizacao).toBe('Bearer novo')
        // F8-17/F8-18: a renovação é a requisição que leva o cookie; vai pela base da API e com credentials include.
        expect(chamadas[0]?.credenciais).toBe('include')
    })

    it('depois de um 401, renova e repete uma vez', async () => {
        abrirSessao({ accessToken: 'recusado', expiraEm: daquiA(3_600_000) })
        const chamadas = servidor({
            '/api/v1/auth/eu': [() => json({ status: 401 }, 401), () => json(perfil)],
            '/api/v1/auth/refresh': [() => json({ accessToken: 'aceito', expiraEm: daquiA(3_600_000) })],
        })
        const { data } = await api.GET('/api/v1/auth/eu')
        expect(data).toMatchObject(perfil)
        expect(chamadas.map((c) => c.autorizacao)).toEqual(['Bearer recusado', null, 'Bearer aceito'])
    })

    it('encerra a sessão quando o refresh também é recusado', async () => {
        abrirSessao({ accessToken: 't2', expiraEm: daquiA(3_600_000) })
        servidor({
            '/api/v1/auth/eu': [() => json({ status: 401 }, 401)],
            '/api/v1/auth/refresh': [() => new Response(null, { status: 401 })],
        })
        await expect(api.GET('/api/v1/auth/eu')).rejects.toBeInstanceOf(ErroApi)
        expect(estadoSessao().situacao).toBe('anonima')
        expect(tokenAtual()).toBeNull()
    })

    it('não renova no 401 do login: é a resposta', async () => {
        const chamadas = servidor({
            '/api/v1/auth/login': [
                () =>
                    json(
                        {
                            type: 'https://acordu.app.br/erros/nao-autenticado',
                            status: 401,
                            detail: 'E-mail ou senha inválidos.',
                        },
                        401,
                    ),
            ],
        })
        const falha = api.POST('/api/v1/auth/login', { body: { email: 'a@b.c', senha: 'x' } })
        await expect(falha).rejects.toMatchObject({ status: 401, message: 'E-mail ou senha inválidos.' })
        expect(chamadas).toHaveLength(1)
    })

    // Devolução do F20g: a sessão vale, só o access token venceu (D2 do design do F20).
    it.each(comRenovacao)('RotaDeAuthComSessao_401ComSessaoValida_RenovaERepete: $rota', async ({ rota, metodo }) => {
        abrirSessao({ accessToken: 'recusado', expiraEm: daquiA(3_600_000) })
        const chamadas = servidor({
            [caminhoDe(rota)]: [() => json({ status: 401 }, 401), () => json({ certo: true })],
            '/api/v1/auth/refresh': [() => json({ accessToken: 'aceito', expiraEm: daquiA(3_600_000) })],
        })
        const { data } = await chamar(metodo, rota)
        expect(data).toEqual({ certo: true })
        expect(chamadas.map((c) => c.autorizacao)).toEqual(['Bearer recusado', null, 'Bearer aceito'])
        // A repetição leva o mesmo corpo.
        expect(chamadas[2]?.corpo).toBe(metodo === 'POST' ? '{"codigo":"123456"}' : '')
    })

    it.each(comRenovacao)('RotaDeAuthComSessao_TokenVencendo_RenovaAntesDeEnviar: $rota', async ({ rota, metodo }) => {
        abrirSessao({ accessToken: 'velho', expiraEm: daquiA(5_000) })
        const chamadas = servidor({
            [caminhoDe(rota)]: [() => json({ certo: true })],
            '/api/v1/auth/refresh': [() => json({ accessToken: 'novo', expiraEm: daquiA(3_600_000) })],
        })
        await chamar(metodo, rota)
        expect(chamadas.map((c) => c.caminho)).toEqual(['/api/v1/auth/refresh', caminhoDe(rota)])
        expect(chamadas[1]?.autorizacao).toBe('Bearer novo')
    })

    it('RotaDaConta_RefreshRecusado_EncerraASessao', async () => {
        abrirSessao({ accessToken: 't3', expiraEm: daquiA(3_600_000) })
        const chamadas = servidor({
            '/api/v1/auth/conta/segundo-fator/confirmacao': [() => json({ status: 401 }, 401)],
            '/api/v1/auth/refresh': [() => new Response(null, { status: 401 })],
        })
        const falha = api.POST('/api/v1/auth/conta/segundo-fator/confirmacao', { body: { codigo: '123456' } })
        await expect(falha).rejects.toMatchObject({ status: 401 })
        expect(chamadas).toHaveLength(2)
        expect(estadoSessao()).toEqual({ situacao: 'anonima', motivo: 'encerramento' })
        expect(tokenAtual()).toBeNull()
    })

    it.each(semRenovacao)(
        'RotaDeAuthSemRenovacao_401ComTokenVencendo_NaoRenovaNemEncerra: $rota',
        async ({ rota, metodo }) => {
            abrirSessao({ accessToken: 'velho', expiraEm: daquiA(5_000) })
            const chamadas = servidor({ [caminhoDe(rota)]: [() => json({ status: 401 }, 401)] })
            await expect(chamar(metodo, rota)).rejects.toMatchObject({ status: 401 })
            expect(chamadas.map((c) => c.caminho)).toEqual([rota])
            expect(estadoSessao().situacao).toBe('ativa')
        },
    )
})
