import { act, screen, waitFor, within } from '@testing-library/react'
import userEvent, { type UserEvent } from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { avisar, filaDeAvisos } from '@/shared/avisos/avisos'
import { sair, trocarEmpresa } from '@/shared/sessao/acoes'
import { abrirSessao, reiniciarParaTestes, renovar, tokenAtual } from '@/shared/sessao/sessao'
import { abrirComoNaProducao, comPerfil, daquiA, json, perfil, type Rotas } from '@/testes/app'
import type { LinhaDoArquivo } from './consultas'

/**
 * Reconferência do F21f (rodada 1): a importação quando a sessão muda (empresa, pessoa, fim) e quando ela só se renova.
 * Completa o `describe('importação: troca de empresa')` do `importacao.test.tsx`.
 */
const GERENCIAR = ['cliente.ver', 'cliente.gerenciar']
const PREVIA = '/api/v1/importacoes/clientes/previa'
const CONFIRMAR = '/api/v1/importacoes/clientes'

const linha = (numero: number, mudanca: Partial<LinhaDoArquivo> = {}): LinhaDoArquivo => ({
    numero,
    nome: `Cliente ${numero}`,
    situacao: 'NOVA',
    motivo: null,
    erros: [],
    clienteExistente: null,
    ...mudanca,
})
const LINHAS = [
    linha(2),
    linha(3, {
        situacao: 'JA_EXISTE',
        motivo: 'Já existe.',
        clienteExistente: { id: 'c9', nome: 'Segredo da A', ativo: true },
    }),
    linha(4, { situacao: 'COM_ERRO', erros: [{ coluna: 'Nome', mensagem: 'O texto é obrigatório.' }] }),
]
const previa = () =>
    json({
        linhasDoArquivo: 3,
        novas: 1,
        jaExistem: 1,
        comErro: 1,
        colunasIgnoradas: [],
        linhas: LINHAS,
        arquivoRecusadas: btoa('Nome\r\n'),
    })
const resultado = () =>
    json({
        gravadas: 1,
        puladas: 1,
        recusadas: 1,
        linhas: LINHAS.map((l) => (l.situacao === 'NOVA' ? { ...l, situacao: 'GRAVADA' } : l)),
        arquivoRecusadas: btoa('Nome\r\n'),
    })
const problema = (status: number, tipo: string, detail?: string) =>
    new Response(JSON.stringify({ type: `https://acordu.app.br/erros/${tipo}`, status, detail }), {
        status,
        headers: { 'content-type': 'application/problem+json' },
    })
const CONFLITO = 'Os dados mudaram durante a importação. Nada foi gravado; tente de novo.'

function presa() {
    let soltar!: (r: Response) => void
    let falhar!: (e: Error) => void
    const resposta = new Promise<Response>((r, f) => {
        soltar = r
        falhar = f
    })
    return {
        rota: () => resposta,
        soltar: (r: Response) => act(async () => soltar(r)),
        falhar: (e: Error) => act(async () => falhar(e)),
    }
}

const tokenDe = (empresa: string, validade = 3_600_000, pessoa = 'u1') => ({
    accessToken: `cab.${btoa(JSON.stringify({ sub: pessoa, tenant_id: empresa, validade }))}.ass`,
    expiraEm: daquiA(validade),
})
const empresas: Record<string, typeof perfil.tenant> = {
    t1: perfil.tenant,
    t2: { ...perfil.tenant, id: 't2', nome: 'Outra Empresa' },
}
/** O perfil de quem é o token de agora. */
const euDoToken = () => {
    const { sub, tenant_id } = JSON.parse(atob(tokenAtual()!.split('.')[1]!)) as { sub: string; tenant_id: string }
    return json({ ...perfil, usuarioId: sub, permissoes: GERENCIAR, tenant: empresas[tenant_id] })
}

const csv = () => new File(['Nome\nPadaria\n'], 'da-empresa-a.csv', { type: 'text/csv' })
const entrada = () => document.querySelector<HTMLInputElement>('input[type="file"]')!
const escolher = (usuario: UserEvent) => usuario.upload(entrada(), csv())
const botao = (name: string | RegExp) => screen.findByRole('button', { name })
const avisos = () => filaDeAvisos.visibleToasts.map((t) => t.content.texto)
const PASSOU_PARA_A_OUTRA =
    'Você passou para a empresa Outra Empresa em outra aba. O que não foi salvo nesta se perdeu.'
const ANDAMENTO = /ainda está em andamento/

/** A aba pergunta antes de fechar? */
function perguntaAoFechar() {
    const e = new Event('beforeunload', { cancelable: true })
    window.dispatchEvent(e)
    return e.defaultPrevented
}

async function abrirNaPrimeira(rotas: Rotas = {}) {
    let destino = 't2'
    const chamadas = comPerfil(GERENCIAR, {
        '/api/v1/auth/refresh': () => json(tokenDe('t1')),
        '/api/v1/auth/eu': euDoToken,
        'POST /api/v1/auth/tenant-ativo': () => json(tokenDe(destino)),
        'POST /api/v1/auth/logout': () => new Response(null, { status: 204 }),
        'GET /api/v1/equipe': () => json([]),
        'GET /api/v1/clientes/etiquetas': () => json([]),
        'GET /api/v1/clientes': () => json({ itens: [], pagina: 1, tamanhoPagina: 50, total: 0 }),
        [PREVIA]: previa,
        ...rotas,
    })
    const { roteador } = abrirComoNaProducao('/clientes/importar')
    await screen.findByRole('radiogroup', { name: 'O que importar' })
    const enviados = (c: string) => chamadas.filter((x) => x.caminho === c).length
    return {
        usuario: userEvent.setup(),
        enviados,
        irPara: (to: '/clientes' | '/clientes/importar') => act(() => roteador.navigate({ to })),
        trocarPara: async (empresa: 't1' | 't2') => {
            destino = empresa
            await act(() => trocarEmpresa(empresa))
            const nome = empresas[empresa]!.nome
            await waitFor(() => expect(screen.queryAllByText(nome).length).toBeGreaterThan(0))
        },
    }
}

async function confirmar(tela: Awaited<ReturnType<typeof abrirNaPrimeira>>, vez = 1) {
    await escolher(tela.usuario)
    await tela.usuario.click(await botao('Importar 1 cliente'))
    await waitFor(() => expect(tela.enviados(CONFIRMAR)).toBe(vez))
}

/** O que outra aba manda pelo canal da sessão. */
async function outraAbaManda(mensagem: { tipo: string; token?: { accessToken: string }; troca?: boolean }) {
    const outraAba = new BroadcastChannel('acordu-sessao')
    outraAba.postMessage(mensagem)
    await waitFor(() => expect(tokenAtual()).toBe(mensagem.token?.accessToken ?? null))
    outraAba.close()
}

function nadaDaA() {
    expect(screen.queryByText('Segredo da A')).not.toBeInTheDocument()
    expect(screen.queryByText('da-empresa-a.csv')).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /linhas com erro|Baixar recusadas|^Importar/ })).not.toBeInTheDocument()
}

describe('importação: sessão que muda ou se renova', () => {
    beforeEach(() => {
        reiniciarParaTestes()
        URL.createObjectURL ??= () => ''
        URL.revokeObjectURL ??= () => {}
    })
    afterEach(() => {
        for (const t of [...filaDeAvisos.visibleToasts]) filaDeAvisos.close(t.key)
        vi.restoreAllMocks()
        vi.unstubAllGlobals()
    })

    it.each([
        ['409', (p: ReturnType<typeof presa>) => p.soltar(problema(409, 'conflito-versao', CONFLITO)), CONFLITO],
        ['SemRede', (p: ReturnType<typeof presa>) => p.falhar(new TypeError('Failed to fetch')), 'não chegou'],
        ['502', (p: ReturnType<typeof presa>) => p.soltar(new Response(null, { status: 502 })), 'não chegou'],
    ])('Confirmacao_%sDepoisDaTroca_AvisaNomeandoAEmpresaENaoMexeNaOutra', async (_, falhar, texto) => {
        const pendente = presa()
        const tela = await abrirNaPrimeira({ [CONFIRMAR]: pendente.rota })
        await confirmar(tela)
        await tela.trocarPara('t2')
        await falhar(pendente)
        await waitFor(() => expect(avisos()).toHaveLength(1))
        expect(avisos()[0]).toContain('Importação na empresa Prado Consultoria:')
        expect(avisos()[0]).toContain(texto)
        // O alerta que há é o do aviso; na tela nova, nenhum.
        expect(within(document.querySelector('main')!).queryByRole('alert')).not.toBeInTheDocument()
        nadaDaA()
        expect(tela.enviados(CONFIRMAR)).toBe(1)
    })

    it('Confirmacao_OutraAbaTrocaComElaNoAr_AvisoDaEmpresaSemArquivo', async () => {
        const pendente = presa()
        const tela = await abrirNaPrimeira({ [CONFIRMAR]: pendente.rota })
        await confirmar(tela)
        await act(() => outraAbaManda({ tipo: 'token', token: tokenDe('t2'), troca: true }))
        await screen.findAllByText('Outra Empresa')
        nadaDaA()
        await pendente.soltar(resultado())
        expect([...avisos()].sort()).toEqual([
            expect.stringContaining('Importação na empresa Prado Consultoria terminada'),
            PASSOU_PARA_A_OUTRA,
        ])
        nadaDaA()
    })

    it.each([
        [
            'IdaEVolta_AsRecusadasDaAFicamNaA',
            async (tela: Awaited<ReturnType<typeof abrirNaPrimeira>>) => {
                await tela.trocarPara('t2')
                await tela.trocarPara('t1')
            },
        ],
        ['SemTroca_AsRecusadasFicam', async () => {}],
    ])('Confirmacao_%s', async (_, mudar) => {
        const pendente = presa()
        const tela = await abrirNaPrimeira({ [CONFIRMAR]: pendente.rota })
        await confirmar(tela)
        await tela.irPara('/clientes')
        await mudar(tela)
        expect(perguntaAoFechar()).toBe(true)
        await pendente.soltar(resultado())
        expect(await botao('Baixar recusadas')).toBeInTheDocument()
        expect(avisos()).toEqual([expect.stringMatching(/^Importação terminada: 1 cliente importado/)])
        expect(perguntaAoFechar()).toBe(false)
        // Indo para a B, o arquivo da A sai da tela.
        await tela.trocarPara('t2')
        expect(avisos()).toEqual([])
    })

    it.each([
        ['ASessaoAcaba', () => sair(), () => problema(500, 'interno')],
        ['ASessaoAcabaEmOutraAba', () => outraAbaManda({ tipo: 'encerrada' }), resultado],
        ['OutraPessoaEntra', async () => abrirSessao(tokenDe('t1', 3_600_000, 'u2')), () => problema(500, 'interno')],
        [
            'OutraPessoaEntraNaOutraEmpresa',
            async () => abrirSessao(tokenDe('t2', 3_600_000, 'u2')),
            () => problema(409, 'conflito-versao', CONFLITO),
        ],
    ])('Confirmacao_%s_NenhumAvisoNemDadoDaAnterior', async (_, mudar, resposta) => {
        const pendente = presa()
        const tela = await abrirNaPrimeira({ [CONFIRMAR]: pendente.rota })
        await confirmar(tela)
        await act(mudar)
        await pendente.soltar(resposta())
        await waitFor(() => expect(perguntaAoFechar()).toBe(false))
        expect(avisos()).toEqual([])
        nadaDaA()
        expect(screen.queryByText(ANDAMENTO)).not.toBeInTheDocument()
    })

    it.each([
        ['SessaoAcaba', () => sair()],
        ['OutraAbaSai', () => outraAbaManda({ tipo: 'encerrada' })],
        ['OutraPessoaEntra', async () => abrirSessao(tokenDe('t1', 3_600_000, 'u2'))],
        [
            'OutraAbaPoeOutraPessoa',
            () => outraAbaManda({ tipo: 'token', token: tokenDe('t1', 1e6, 'u2'), troca: true }),
        ],
    ])('Previa_%s_SaiDaTela', async (_, mudar) => {
        const tela = await abrirNaPrimeira()
        await escolher(tela.usuario)
        await botao('Importar 1 cliente')
        await act(mudar)
        await waitFor(() => nadaDaA())
    })

    it.each([
        ['SessaoAcaba', () => sair()],
        ['OutraPessoaEntra', async () => abrirSessao(tokenDe('t1', 3_600_000, 'u2'))],
    ])('Aviso_ComRecusadas_Fecha_%s', async (_, mudar) => {
        const pendente = presa()
        const tela = await abrirNaPrimeira({ [CONFIRMAR]: pendente.rota })
        await confirmar(tela)
        await tela.irPara('/clientes')
        await pendente.soltar(resultado())
        await botao('Baixar recusadas')
        await act(mudar)
        expect(avisos()).toEqual([])
    })

    it.each([
        ['NestaAba', async () => void (await act(() => renovar()))],
        [
            'EmOutraAba',
            async () => act(() => outraAbaManda({ tipo: 'token', token: tokenDe('t1', 3_700_000), troca: false })),
        ],
    ])('Renovacao%s_NaoDescartaAPreviaNemFechaOsAvisos', async (_, renovarToken) => {
        let renovacoes = 0
        const tela = await abrirNaPrimeira({
            '/api/v1/auth/refresh': () => json(tokenDe('t1', 3_600_000 + renovacoes++)),
            [CONFIRMAR]: resultado,
        })
        await escolher(tela.usuario)
        await botao('Importar 1 cliente')
        await tela.usuario.click(screen.getByRole('radio', { name: 'Com erro (1)' }))
        const antes = tokenAtual()
        act(() => void avisar('Aviso que já estava'))
        await renovarToken()
        expect(tokenAtual()).not.toBe(antes)
        expect(screen.getByText('da-empresa-a.csv')).toBeInTheDocument()
        expect(screen.getByRole('radio', { name: 'Com erro (1)' })).toBeChecked()
        expect(avisos()).toEqual(['Aviso que já estava'])
        await tela.usuario.click(await botao('Importar 1 cliente'))
        expect(await screen.findByRole('heading', { name: 'Importação terminada' })).toBeInTheDocument()
    })

    it('Renovacao_ComOTokenVencendoNaMesmaEmpresa_EnviaEMostraOResultado', async () => {
        let renovacoes = 0
        const tela = await abrirNaPrimeira({
            '/api/v1/auth/refresh': () => json(tokenDe('t1', 3_600_000 + renovacoes++)),
            [CONFIRMAR]: resultado,
        })
        await escolher(tela.usuario)
        const importar = await botao('Importar 1 cliente')
        const agora = Date.now()
        vi.spyOn(Date, 'now').mockImplementation(() => agora + 3_590_000)
        await tela.usuario.click(importar)
        expect(await screen.findByRole('heading', { name: 'Importação terminada' })).toHaveFocus()
        expect(renovacoes).toBe(2)
        expect(tela.enviados(CONFIRMAR)).toBe(1)
    })

    it('Previa_ARenovacaoVoltaComAOutraEmpresa_OArquivoNaoSaiEDizQueAEmpresaMudou', async () => {
        let renovacoes = 0
        const tela = await abrirNaPrimeira({
            '/api/v1/auth/refresh': () => json(renovacoes++ === 0 ? tokenDe('t1') : tokenDe('t2')),
        })
        const agora = Date.now()
        vi.spyOn(Date, 'now').mockImplementation(() => agora + 3_590_000)
        await escolher(tela.usuario)
        // A tela recomeça na empresa nova, e o aviso diz o que houve (#403).
        await waitFor(() => expect(avisos()).toEqual([PASSOU_PARA_A_OUTRA]))
        nadaDaA()
        expect(tela.enviados(PREVIA)).toBe(0)
        expect(screen.queryByRole('button', { name: /^Importar/ })).not.toBeInTheDocument()
    })

    it('Recomeco_DepoisDaTroca_SemRoubarOFocoEComAnuncioDoisEnterEFocoDeSempre', async () => {
        const pendente = presa()
        const tela = await abrirNaPrimeira({ [CONFIRMAR]: pendente.rota })
        await escolher(tela.usuario)
        await botao('Importar 1 cliente')
        await tela.trocarPara('t2')
        expect(screen.getByRole('heading', { name: 'Arquivo' })).not.toHaveFocus()
        const viva = [...document.querySelectorAll('main [aria-live="polite"]')].find((e) => e.textContent === '')!
        expect(viva).toBeInTheDocument()
        await escolher(tela.usuario)
        await waitFor(() => expect(viva).toHaveTextContent(/^3 linhas no arquivo/))
        const importar = await botao('Importar 1 cliente')
        importar.focus()
        await tela.usuario.keyboard('{Enter}{Enter}')
        await waitFor(() => expect(tela.enviados(CONFIRMAR)).toBe(1))
        await pendente.soltar(resultado())
        expect(await screen.findByRole('heading', { name: 'Importação terminada' })).toHaveFocus()
        await tela.usuario.click(await botao('Importar outro arquivo'))
        expect(await screen.findByRole('heading', { name: 'Arquivo' })).toHaveFocus()
        expect(tela.enviados(CONFIRMAR)).toBe(1)
    })

    it.each([
        ['Sucesso', resultado],
        ['409', () => problema(409, 'conflito-versao', CONFLITO)],
        ['500', () => problema(500, 'interno')],
    ])('EmAndamento_AnteriorTerminaCom%s_OTextoEAPerguntaSomem', async (_, resposta) => {
        const pendente = presa()
        const tela = await abrirNaPrimeira({ [CONFIRMAR]: pendente.rota })
        expect(perguntaAoFechar()).toBe(false)
        await confirmar(tela)
        await tela.irPara('/clientes')
        expect(perguntaAoFechar()).toBe(true)
        await tela.irPara('/clientes/importar')
        expect(await screen.findByText(ANDAMENTO)).toBeInTheDocument()
        await pendente.soltar(resposta())
        await waitFor(() => expect(screen.queryByText(ANDAMENTO)).not.toBeInTheDocument())
        expect(perguntaAoFechar()).toBe(false)
    })

    it('EmAndamento_DuasNoAr_SoSomeQuandoAsDuasTerminam', async () => {
        const [primeira, segunda] = [presa(), presa()]
        let vez = 0
        const tela = await abrirNaPrimeira({ [CONFIRMAR]: () => (vez++ === 0 ? primeira : segunda).rota() })
        await confirmar(tela)
        await tela.irPara('/clientes')
        await tela.irPara('/clientes/importar')
        await confirmar(tela, 2)
        await segunda.soltar(resultado())
        const resultadoNaTela = await screen.findByRole('heading', { name: 'Importação terminada' })
        expect(perguntaAoFechar()).toBe(true)
        await tela.usuario.click(
            within(resultadoNaTela.closest('section')!).getByRole('button', { name: 'Importar outro arquivo' }),
        )
        expect(await screen.findByText(ANDAMENTO)).toBeInTheDocument()
        await primeira.soltar(resultado())
        await waitFor(() => expect(screen.queryByText(ANDAMENTO)).not.toBeInTheDocument())
        expect(perguntaAoFechar()).toBe(false)
    })
})

describe('avisos: `ateFechar` só muda quem o pede', () => {
    afterEach(() => vi.restoreAllMocks())

    it('Avisar_SemEComAcaoEAteFechar_CadaUmComASuaDuracao', () => {
        const add = vi.spyOn(filaDeAvisos, 'add').mockReturnValue('x')
        const acao = { rotulo: 'Ver', executar: () => {} }
        avisar('a')
        avisar('b', { acao })
        avisar('c', { desfazer: () => {} })
        avisar('d', { acao, ateFechar: true })
        expect(add.mock.calls.map((c) => c[1]?.timeout)).toEqual([5000, 8000, 8000, undefined])
    })
})

describe('paginação das outras listagens', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    it('Clientes_ComMilhares_TextoComMilharELinksComAPaginaSemEle', async () => {
        comPerfil(GERENCIAR, {
            'GET /api/v1/equipe': () => json([]),
            'GET /api/v1/clientes/etiquetas': () => json([]),
            'GET /api/v1/clientes': () =>
                json({
                    itens: [
                        {
                            id: 'c1',
                            nome: 'Padaria',
                            documento: null,
                            ativo: true,
                            razaoSocial: null,
                            responsavel: null,
                            etiquetas: [],
                        },
                    ],
                    pagina: 1001,
                    tamanhoPagina: 50,
                    total: 60000,
                }),
        })
        abrirComoNaProducao('/clientes?pagina=1001')
        const paginas = await screen.findByRole('navigation', { name: 'Páginas' })
        expect(paginas).toHaveTextContent('Página 1.001 de 1.200 · 60.000 no total')
        expect(within(paginas).getByRole('link', { name: 'Próxima' }).getAttribute('href')).toContain('pagina=1002')
        expect(within(paginas).getByRole('link', { name: 'Anterior' }).getAttribute('href')).toContain('pagina=1000')
    })
})
