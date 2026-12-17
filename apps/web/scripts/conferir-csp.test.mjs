// @vitest-environment node
// Testes do conferir-csp.mjs (F19-81 e F19-82): um build de mentira com os <style> conhecidos passa; texto de estilo
// mudado, <style> novo ou `'unsafe-inline'` na política falham e dizem o quê.
import { execFileSync } from 'node:child_process'
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { afterEach, describe, expect, it } from 'vitest'

const web = fileURLToPath(new URL('..', import.meta.url))
const script = join(web, 'scripts', 'conferir-csp.mjs')

/** Literal de texto (`var nome = "..."`) de um módulo do PrimeReact instalado, já como texto. */
function textoDoPrimeReact(modulo, variavel) {
    const codigo = readFileSync(join(web, 'node_modules', 'primereact', modulo), 'utf8')
    return JSON.parse(codigo.match(new RegExp(`var ${variavel} = ("(?:[^"\\\\]|\\\\.)*");`))[1])
}

const base = textoDoPrimeReact('componentbase/componentbase.esm.js', 'baseStyle')
const virtualscroller = textoDoPrimeReact('virtualscroller/virtualscroller.esm.js', 'styles')

function bundle({ base: textoBase = base, criadores = 4 } = {}) {
    return [
        'x(`\n@layer {\n  [${a}] {\n    touch-action: pan-x pan-y pinch-zoom;\n  }\n}\n`)',
        'y(`@layer {\n  * {\n    overscroll-behavior: contain;\n  }\n}`)',
        "z('data-primereact-style-id')",
        `var lt=\`${textoBase}\`;`,
        `var vs={css:{styles:\`${virtualscroller}\`}};`,
        ...Array.from({ length: criadores }, () => 'document.createElement(`style`);'),
    ].join('\n')
}

let pasta
function conferir({ js = bundle(), cabecalhos = readFileSync(join(web, 'public', '_headers'), 'utf8') } = {}) {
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
    it('F19-81: passa com os <style> do React Aria e do PrimeReact com hash na política', () => {
        const { saida, texto } = conferir()
        expect(texto).toContain('CSP ok (bancada.html)')
        expect(saida).toBe(0)
    })

    it('F19-82: falha e diz qual estilo mudou quando a biblioteca muda o texto de um <style>', () => {
        const { saida, texto } = conferir({ js: bundle({ base: base.replace('border: 0;', 'border: 1px;') }) })
        expect(saida).toBe(1)
        expect(texto).toContain('PrimeReact base: o texto do <style> mudou no bundle')
    })

    it('F19-82: falha quando a biblioteca passa a criar outro <style>', () => {
        const { saida, texto } = conferir({ js: bundle({ criadores: 5 }) })
        expect(saida).toBe(1)
        expect(texto).toContain('o bundle cria <style> em 5 lugares, e a CSP conhece 4')
    })

    it("F19-81: falha com 'unsafe-inline' no style-src ou sem o hash de um <style>", () => {
        const cabecalhos = readFileSync(join(web, 'public', '_headers'), 'utf8')
        const inseguro = conferir({
            cabecalhos: cabecalhos.replace("style-src 'self'", "style-src 'self' 'unsafe-inline'"),
        })
        expect(inseguro.saida).toBe(1)
        expect(inseguro.texto).toContain("a política não pode ter 'unsafe-inline'")
        rmSync(pasta, { recursive: true, force: true })

        const semHash = conferir({
            cabecalhos: cabecalhos.replace(" 'sha256-1fFFcb4ZF24nQzkqQbsVdu2s4Wnl//C7TpkEI8SRH5k='", ''),
        })
        expect(semHash.saida).toBe(1)
        expect(semHash.texto).toContain('(PrimeReact virtualscroller)')
    })
})
