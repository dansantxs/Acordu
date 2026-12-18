// @vitest-environment node
// Testes do conferir-csp.mjs (F19-81 e F19-82): um build de mentira com os <style> conhecidos (os dois do React Aria)
// passa; texto de estilo mudado, <style> novo, `'unsafe-inline'` na política ou hash que falta falham e dizem o quê.
import { execFileSync } from 'node:child_process'
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { afterEach, describe, expect, it } from 'vitest'

const web = fileURLToPath(new URL('..', import.meta.url))
const script = join(web, 'scripts', 'conferir-csp.mjs')
const politica = readFileSync(join(web, 'public', '_headers'), 'utf8')

const PRESS = 'x(`\n@layer {\n  [${a}] {\n    touch-action: pan-x pan-y pinch-zoom;\n  }\n}\n`)'
const SCROLL = 'y(`@layer {\n  * {\n    overscroll-behavior: contain;\n  }\n}`)'

function bundle({ press = PRESS, criadores = 2 } = {}) {
    return [press, SCROLL, ...Array.from({ length: criadores }, () => 'document.createElement(`style`);')].join('\n')
}

let pasta
function conferir({ js = bundle(), cabecalhos = politica } = {}) {
    pasta = mkdtempSync(join(tmpdir(), 'conferir-csp-'))
    mkdirSync(join(pasta, 'assets'))
    writeFileSync(join(pasta, 'bancada.html'), '<!doctype html><script type="module" src="/a.js"></script>')
    writeFileSync(join(pasta, '_headers'), cabecalhos)
    writeFileSync(join(pasta, 'assets', 'a.js'), js)
    try {
        return { saida: 0, texto: execFileSync('node', [script, pasta], { encoding: 'utf8', stdio: 'pipe' }) }
    } catch (e) {
        return { saida: e.status, texto: `${e.stdout}${e.stderr}` }
    }
}

afterEach(() => rmSync(pasta, { recursive: true, force: true }))

describe('conferir-csp', () => {
    it('ConferirCsp_BuildComOsDoisStyleDoReactAria_Passa', () => {
        const { saida, texto } = conferir()
        expect(texto).toContain('CSP ok (bancada.html)')
        expect(saida).toBe(0)
    })

    it('ConferirCsp_BibliotecaMudaOTextoDeUmStyle_FalhaEDizQualMudou', () => {
        const { saida, texto } = conferir({ js: bundle({ press: PRESS.replace('pinch-zoom', 'manipulation') }) })
        expect(saida).toBe(1)
        expect(texto).toContain('React Aria usePress: o texto do <style> mudou no bundle')
    })

    it('ConferirCsp_BibliotecaPassaACriarOutroStyle_FalhaPelaContagem', () => {
        const { saida, texto } = conferir({ js: bundle({ criadores: 3 }) })
        expect(saida).toBe(1)
        expect(texto).toContain('o bundle cria <style> em 3 lugares, e a CSP conhece 2')
    })

    it('ConferirCsp_UnsafeInlineOuHashQueFalta_Falha', () => {
        const inseguro = conferir({
            cabecalhos: politica.replace("style-src 'self'", "style-src 'self' 'unsafe-inline'"),
        })
        expect(inseguro.saida).toBe(1)
        expect(inseguro.texto).toContain("a política não pode ter 'unsafe-inline'")
        rmSync(pasta, { recursive: true, force: true })

        const semHash = conferir({
            cabecalhos: politica.replace(" 'sha256-gYiS/BvZvRcK27JIXTuwhZ3hs2+VJ1X+2gUlE+farlg='", ''),
        })
        expect(semHash.saida).toBe(1)
        expect(semHash.texto).toMatch(/style-src sem 'sha256-[^']+' \(React Aria/)
    })
})
