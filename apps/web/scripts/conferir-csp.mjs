// Confere a CSP do Pages (dist/_headers) contra o build (spec do F8, F8-22). Roda depois do build na CI: um script ou
// estilo inline que muda sem o hash mudar junto quebraria o SPA só em produção.
// - script-src: cada <script> inline do dist/index.html, pelo hash;
// - style-src: os <style> que o React Aria e o PrimeReact (ADR 0019) criam em tempo de execução. O texto deles está no
//   bundle; aqui ficam os textos (ou o hash) esperados e conferimos que continuam iguais no bundle (atualização de
//   biblioteca que mude o texto, ou passe a criar outro <style>, falha aqui e diz qual: F19-81, F19-82);
// - connect-src: a lista exata de origens, sem curinga (spec do F10, F10-21).
// Uso: `node scripts/conferir-csp.mjs [pasta]` (padrão `dist`; o `pnpm csp:conferir` confere também a `dist-bancada`, onde
// a tabela já é usada antes de qualquer tela).
import { createHash } from 'node:crypto'
import { existsSync, readdirSync, readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { fileURLToPath, pathToFileURL } from 'node:url'
import { runInNewContext } from 'node:vm'

const dist = pathToFileURL(`${resolve(fileURLToPath(new URL('..', import.meta.url)), process.argv[2] ?? 'dist')}/`)
const pagina = ['index.html', 'bancada.html'].find((f) => existsSync(new URL(f, dist))) ?? 'index.html'
const html = readFileSync(new URL(pagina, dist), 'utf8')
const cabecalhos = readFileSync(new URL('_headers', dist), 'utf8')
const csp = cabecalhos.split('\n').find((l) => l.trim().startsWith('Content-Security-Policy:')) ?? ''
const diretiva = (nome) => csp.split(';').find((d) => d.trim().startsWith(`${nome} `)) ?? ''
const hash = (texto) => `'sha256-${createHash('sha256').update(texto, 'utf8').digest('base64')}'`

const erros = []

const scripts = [...html.matchAll(/<script(?![^>]*\bsrc=)[^>]*>([\s\S]*?)<\/script>/g)].map((m) => m[1])
for (const codigo of scripts)
    if (!diretiva('script-src').includes(hash(codigo)))
        erros.push(`script-src sem ${hash(codigo)} (script do ${pagina})`)

const bundle = readdirSync(new URL('assets/', dist))
    .filter((f) => f.endsWith('.js'))
    .map((f) => readFileSync(new URL(`assets/${f}`, dist), 'utf8'))
    .join('\n')

// Texto aplicado (o que o navegador hasheia) e trecho que precisa existir igual no bundle minificado.
const estilos = [
    {
        nome: 'React Aria usePress',
        aplicado: '@layer {\n  [data-react-aria-pressable] {\n    touch-action: pan-x pan-y pinch-zoom;\n  }\n}',
        noBundle: '\n@layer {\n  [${',
        resto: '] {\n    touch-action: pan-x pan-y pinch-zoom;\n  }\n}\n',
    },
    {
        nome: 'React Aria usePreventScroll',
        aplicado: '@layer {\n  * {\n    overscroll-behavior: contain;\n  }\n}',
        noBundle: '`@layer {\n  * {\n    overscroll-behavior: contain;\n  }\n}`',
    },
]
// PrimeReact sem estilo (ADR 0019; prova do F19a): o `DataTable` carrega o estilo `base` e, pelo `VirtualScroller` que
// ele monta mesmo desligado, o `virtualscroller`; textos fixos da biblioteca, longos demais para ficarem aqui, então o
// script acha o literal no bundle pela marca e confere o hash. Todo <style> do PrimeReact entra no documento vazio e só
// depois recebe o texto (e o `global` fica vazio sem `pt.global.css`): o hash do texto vazio também vai na política.
// Build sem o PrimeReact (nenhuma tela usa a tabela ainda): os hashes continuam exigidos na política.
const temPrimeReact = bundle.includes('data-primereact-style-id')
const estilosPorHash = [
    {
        nome: 'PrimeReact base',
        marca: '\n.p-hidden-accessible {',
        hash: "'sha256-JE1tcvlXH6qavyMOZvuChCPlHOJ0eVdh7xKpJhkbzww='",
    },
    {
        nome: 'PrimeReact virtualscroller',
        marca: '\n.p-virtualscroller {',
        hash: "'sha256-1fFFcb4ZF24nQzkqQbsVdu2s4Wnl//C7TpkEI8SRH5k='",
    },
    { nome: 'PrimeReact vazio (antes do texto, e o global)', aplicado: '' },
]

/** Texto do literal de modelo (`...`) do bundle que contém a marca; `null` se não achou ou se tem `${}` (não é fixo). */
function literalComMarca(marca) {
    const i = bundle.indexOf(marca)
    if (i < 0) return null
    const inicio = bundle.lastIndexOf('`', i)
    let fim = i
    while ((fim = bundle.indexOf('`', fim + 1)) > 0 && bundle[fim - 1] === '\\');
    const literal = bundle.slice(inicio, fim + 1)
    return inicio < 0 || fim < 0 || literal.includes('${') ? null : runInNewContext(literal)
}

for (const e of estilos) {
    if (!bundle.includes(e.noBundle) || (e.resto && !bundle.includes(e.resto)))
        erros.push(
            `${e.nome}: o texto do <style> mudou no bundle; recalcule o hash e atualize este script e o _headers`,
        )
    if (!diretiva('style-src').includes(hash(e.aplicado))) erros.push(`style-src sem ${hash(e.aplicado)} (${e.nome})`)
}
for (const e of estilosPorHash) {
    const esperado = e.hash ?? hash(e.aplicado)
    if (e.marca && temPrimeReact) {
        const texto = literalComMarca(e.marca)
        if (texto === null) erros.push(`${e.nome}: o texto do <style> sumiu do bundle ou deixou de ser fixo; confira`)
        else if (hash(texto) !== esperado)
            erros.push(
                `${e.nome}: o texto do <style> mudou no bundle (hash novo ${hash(texto)}); atualize este script e o _headers`,
            )
    }
    if (!diretiva('style-src').includes(esperado)) erros.push(`style-src sem ${esperado} (${e.nome})`)
}
// O Turnstile do cadastro (RNF-SEG-10, F9-45): script e iframe vêm do Cloudflare; o resto da política segue fechado.
const TURNSTILE = 'https://challenges.cloudflare.com'
for (const nome of ['script-src', 'frame-src'])
    if (!diretiva(nome).split(/\s+/).includes(TURNSTILE)) erros.push(`${nome} sem ${TURNSTILE} (Turnstile do cadastro)`)
// connect-src (spec do F10, F10-21): a API e os serviços públicos que o navegador consulta direto (CEP e CNPJ), nada
// além disso e sem curinga. Serviço novo entra aqui e na segurança §9 no mesmo PR.
const CONEXOES = ["'self'", 'https://api.acordu.app.br', 'https://viacep.com.br', 'https://brasilapi.com.br']
const conexoes = diretiva('connect-src').trim().split(/\s+/).slice(1)
for (const origem of CONEXOES) if (!conexoes.includes(origem)) erros.push(`connect-src sem ${origem}`)
for (const origem of conexoes)
    if (origem.includes('*')) erros.push(`connect-src não pode ter curinga (${origem})`)
    else if (!CONEXOES.includes(origem)) erros.push(`connect-src com ${origem}, que não está na lista conferida`)
for (const proibido of ["'unsafe-inline'", "'unsafe-eval'"])
    if (csp.includes(proibido)) erros.push(`a política não pode ter ${proibido}`)
if (diretiva('script-src').split(/\s+/).includes('*')) erros.push('script-src não pode ter o curinga *')

// Onde o bundle cria <style>: os dois do React Aria e os dois do PrimeReact (`useStyle`, que cria os do PrimeReact acima,
// e `DomHandler.createInlineStyle`, só dos recursos de seletor gerado que o ADR 0019 proíbe: pilha responsiva,
// redimensionar e reordenar colunas). O react-dom também cria <style>, mas só para `<style precedence>`, que o app não
// usa: fica fora da conta. Lugar novo que cria <style> falha aqui.
const CRIADORES = [
    'React Aria usePress',
    'React Aria usePreventScroll',
    ...(temPrimeReact ? ['PrimeReact useStyle', 'PrimeReact DomHandler.createInlineStyle'] : []),
]
const criados = [...bundle.matchAll(/createElement\(`style`\)/g)].filter(
    (m) => !bundle.slice(Math.max(0, m.index - 300), m.index).includes('precedence'),
).length
if (criados !== CRIADORES.length)
    erros.push(`o bundle cria <style> em ${criados} lugares, e a CSP conhece ${CRIADORES.length}: confira o que mudou`)

if (erros.length > 0) {
    for (const erro of erros) console.error(`::error::CSP do Pages: ${erro}`)
    process.exit(1)
}
console.log(
    `CSP ok (${pagina}): ${scripts.length} script(s) e ${estilos.length + estilosPorHash.length} estilo(s) inline com hash na política.`,
)
