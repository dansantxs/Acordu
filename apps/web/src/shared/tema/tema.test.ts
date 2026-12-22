/// <reference types="node" />
import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { aplicarCouro, couroAtual, escolherCouro, escolherTema, temaAtual } from './tema'

describe('tema', () => {
    beforeEach(() => {
        localStorage.clear()
        window.matchMedia = vi.fn().mockReturnValue({ matches: true }) as unknown as typeof window.matchMedia
    })

    it('sem escolha, segue o sistema', () => {
        expect(temaAtual()).toBe('escuro')
    })

    it('guarda a escolha e aplica no html', () => {
        escolherTema('claro')

        expect(temaAtual()).toBe('claro')
        expect(document.documentElement.dataset.tema).toBe('claro')
    })

    it('null volta a seguir o sistema', () => {
        escolherTema('claro')
        escolherTema(null)

        expect(temaAtual()).toBe('escuro')
    })
})

describe('couro', () => {
    beforeEach(() => {
        localStorage.clear()
        aplicarCouro(null)
    })

    it('sem escolha, Café, sem atributo no html', () => {
        expect(couroAtual()).toBe('cafe')
        expect(document.documentElement.dataset.couro).toBeUndefined()
    })

    it('guarda Bordô e aplica; voltar ao Café limpa', () => {
        escolherCouro('bordo')
        expect(couroAtual()).toBe('bordo')
        expect(document.documentElement.dataset.couro).toBe('bordo')

        escolherCouro('cafe')
        expect(localStorage.getItem('acordu.couro')).toBeNull()
        expect(document.documentElement.dataset.couro).toBeUndefined()
    })
})

describe('#204: o papel do couro', () => {
    const raiz = document.documentElement
    const token = (nome: string) => getComputedStyle(raiz).getPropertyValue(nome).trim()
    let folha: HTMLStyleElement

    beforeAll(() => {
        folha = document.createElement('style')
        folha.textContent = readFileSync(resolve(process.cwd(), 'src/shared/tema/tokens.css'), 'utf8')
        document.head.append(folha)
    })
    afterAll(() => folha.remove())
    beforeEach(() => {
        localStorage.clear()
        aplicarCouro(null)
    })
    afterEach(() => {
        aplicarCouro(null)
        delete raiz.dataset.tema
    })

    it.each([
        ['claro', '#efe8da', '#f4e7d5', '#f1e7e1'],
        ['escuro', '#1a1511', '#1c1510', '#1b1415'],
    ] as const)('Fundo_TrocaDeCouroNoTema_%s_AplicaNaHoraSemRecarregar', (tema, cafe, conhaque, bordo) => {
        raiz.dataset.tema = tema
        expect(token('--fundo')).toBe(cafe)
        escolherCouro('conhaque')
        expect(token('--fundo')).toBe(conhaque)
        escolherCouro('bordo')
        expect(token('--fundo')).toBe(bordo)
        escolherCouro('cafe')
        expect(token('--fundo')).toBe(cafe)
    })

    // O portal chama `aplicarCouro(null)`: mesmo vindo do app com outro couro, volta todo o papel do Café.
    it('Portal_AplicarCouroNulo_VoltaOPapelDoCafe', () => {
        raiz.dataset.tema = 'claro'
        escolherCouro('bordo')
        aplicarCouro(null)

        expect(raiz.dataset.couro).toBeUndefined()
        expect(['--fundo', '--superficie', '--trilho', '--linha', '--feriado'].map((nome) => token(nome))).toEqual([
            '#efe8da',
            '#fbf8f1',
            '#e5dcc9',
            '#dacfba',
            '#e9e1d1',
        ])
    })

    // Antes da primeira pintura (script do index.html): o convite e o link do portal não têm a `CascaPortal`.
    it.each([
        ['/', 'bordo'],
        ['/portal', undefined],
        ['/portal/acompanhar', undefined],
        ['/portal/convite/abc', undefined],
        ['/portal/l/abc', undefined],
    ])('PrimeiraPintura_Endereco_%s_CouroAplicadoSoNaEquipe', (caminho, esperado) => {
        localStorage.setItem('acordu.couro', 'bordo')
        const html = readFileSync(resolve(process.cwd(), 'index.html'), 'utf8')
        const script = /<script>([\s\S]*?)<\/script>/.exec(html)![1]!
        window.matchMedia = vi.fn().mockReturnValue({ matches: false }) as unknown as typeof window.matchMedia
        new Function('location', script)({ pathname: caminho })

        expect(raiz.dataset.couro).toBe(esperado)
    })
})
