/// <reference types="node" />
import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { describe, expect, it } from 'vitest'
import { PAPEIS, type Papel } from '@/shared/graficos/cores'
import { FOCO_DO_PAINEL } from '@/testes/abas'

/**
 * Conferência pelos tokens (design do F19, D7, "Pelos tokens"; convenções §4, "Tabela de listagem" e "Gráficos"): o
 * visual das tabelas e dos gráficos vem só de `shared/tema/tokens.css` (F19-85), e cada cor do gráfico tem contraste
 * contra o fundo do cartão nas seis combinações de tema e couro (F19-86). A comparação lado a lado, a olho, fica como
 * conferência manual (notas do desenvolvedor do F19n).
 */

const CODIGO: Record<string, string> = import.meta.glob<string>(
    ['/src/shared/**/*.{ts,tsx}', '/src/features/tarefas/TelaTarefas.tsx'],
    { query: '?raw', import: 'default', eager: true },
)
// O Vitest não lê CSS (`css: false`), nem com `?raw`: as duas folhas vêm do disco (o Vitest roda em apps/web).
const FOLHAS = Object.fromEntries(
    ['/src/shared/tema/tokens.css', '/src/app/estilos.css'].map((f) => [
        f,
        readFileSync(resolve(process.cwd(), `.${f}`), 'utf8'),
    ]),
)
const FONTES: Record<string, string> = { ...CODIGO, ...FOLHAS }
const fonte = (caminho: string) => {
    const texto = FONTES[caminho]
    if (texto === undefined) throw new Error(`${caminho} não foi lido`)
    return texto
}
/** Os arquivos dos dois invólucros, sem os testes: onde ficam as classes da `Tabela` e do `Grafico` e o `cores.ts`. */
const DOS_INVOLUCROS = Object.keys(FONTES).filter(
    (f) => /^\/src\/shared\/(tabela|graficos)\//.test(f) && !/\.test\.tsx?$/.test(f),
)

/** Os nomes de cor dos tokens que o Tailwind expõe (`--color-<nome>: var(--<nome>)` em `app/estilos.css`). */
const CORES_DOS_TOKENS = new Set(
    [...fonte('/src/app/estilos.css').matchAll(/--color-([\w-]+):\s*var\(--([\w-]+)\)/g)].map((m) => m[1]!),
)

/** Sufixos que não são cor nos utilitários de cor do Tailwind (tamanho, alinhamento, largura, lado). */
const NAO_COR =
    /^(xs|sm|base|lg|xl|\dxl|left|right|center|justify|wrap|nowrap|ellipsis|clip|0|1|2|4|8|b|t|l|r|x|y|s|e|inset|none|offset-\d|dashed|dotted|solid|current|transparent|inherit)$/

/** Classes do Tailwind de um texto (as palavras com cara de classe dentro de strings e de `className`). */
function classesDe(texto: string): string[] {
    const strings = [...texto.matchAll(/(['"`])((?:(?!\1)[^\\\n]|\\.)*)\1/g)].map((m) => m[2]!)
    return strings.flatMap((s) => s.split(/\s+/)).filter((c) => /^[\w[\]&>:/.%-]+$/.test(c) && c.length > 1)
}
/** A classe sem as variantes (`data-[focus-visible]:`, `hover:`, `[&>tr:last-child]:`…). */
const utilitario = (classe: string) => classe.replace(/^(?:[^:[\]]+:|\[[^\]]*\]:|[\w-]+-\[[^\]]*\]:)+/, '')

describe('F19-85: tabelas e gráficos só com os tokens', () => {
    it('Involucros_CoresEMedidas_SemValorFixoForaDosTokens', () => {
        expect(DOS_INVOLUCROS).toEqual(
            expect.arrayContaining([
                '/src/shared/tabela/Tabela.tsx',
                '/src/shared/graficos/Grafico.tsx',
                '/src/shared/graficos/cores.ts',
            ]),
        )
        const achados: string[] = []
        for (const arquivo of DOS_INVOLUCROS) {
            // Comentários não contam (podem citar `#` e exemplos).
            const codigo = fonte(arquivo)
                .replace(/\/\*[\s\S]*?\*\//g, '')
                .replace(/^\s*\/\/.*$/gm, '')
                .replace(/\{\/\*[\s\S]*?\*\/\}/g, '')
            for (const [regra, padrao] of [
                ['cor hexadecimal', /['"`]#[0-9a-f]{3,8}\b/gi],
                ['cor rgb/hsl', /\b(?:rgba?|hsla?|oklch)\(/g],
                ['px em style', /style=\{\{[^}]*\d+px/g],
                ['valor arbitrário do Tailwind', /\b[a-z][\w-]*-\[[^\]]+\](?!:)/g],
                ['estilo inline com medida', /\.style\.(?!cursor\b|height\b)\w+\s*=/g],
            ] as const)
                for (const m of codigo.matchAll(padrao)) achados.push(`${arquivo}: ${regra}: ${m[0]}`)
            // A altura do gráfico horizontal vai em rem pelo CSSOM (notas do F19k, premissa 7).
            for (const m of codigo.matchAll(/\.style\.height\s*=\s*([^\n]+)/g))
                if (!/rem/.test(m[1]!)) achados.push(`${arquivo}: altura sem rem: ${m[0]}`)
        }
        expect(achados).toEqual([])
    })

    it('Involucros_ClassesDeCorFonteBordaERaio_SoDosTokens', () => {
        const achados: string[] = []
        for (const arquivo of DOS_INVOLUCROS)
            for (const classe of classesDe(fonte(arquivo))) {
                const u = utilitario(classe)
                const cor =
                    /^(text|bg|border|ring|outline|fill|stroke|divide|decoration|accent|caret|placeholder)-(.+)$/.exec(
                        u,
                    )
                if (cor) {
                    const resto = cor[2]!.replace(/^[btlrxyse]-/, '').replace(/\/\d+$/, '')
                    if (!NAO_COR.test(resto) && !CORES_DOS_TOKENS.has(resto)) achados.push(`${arquivo}: cor ${classe}`)
                }
                if (/^font-/.test(u) && !/^font-(normal|medium|semibold|bold|sans|titulo)$/.test(u))
                    achados.push(`${arquivo}: fonte ${classe}`)
                if (/^rounded/.test(u) && !/^rounded(-[trbl]{1,2})?-(couro|full)$/.test(u))
                    achados.push(`${arquivo}: raio ${classe}`)
                if (/^shadow/.test(u) && !/^shadow-(sm|lg)$/.test(u)) achados.push(`${arquivo}: sombra ${classe}`)
            }
        expect(achados).toEqual([])
    })

    it('Tabela_CabecalhoCelulasEBorda_MesmasClassesDasListasNaoTrocadas', () => {
        const tabela = fonte('/src/shared/tabela/Tabela.tsx')
        const tarefas = fonte('/src/features/tarefas/TelaTarefas.tsx')
        // A caixa, a tabela, o cabeçalho, a célula de cabeçalho e a de dados da lista de tarefas (não trocada) estão
        // também na `Tabela`: o mesmo raio, borda, fundo, fonte, cor e espaçamento.
        for (const classes of [
            'overflow-x-auto rounded-couro border border-linha bg-superficie',
            'w-full text-sm',
            'border-b border-linha text-left text-xs text-suave',
            'px-4 py-2.5 font-semibold',
            'px-4 py-2.5',
            'hover:bg-trilho/50',
            'bg-acento-suave/60',
        ]) {
            expect(tarefas, classes).toContain(classes)
            expect(tabela, classes).toContain(classes)
        }
    })

    it('Tabela_AnelDeFocoEPopover_OsMesmosDosComponentesDeShared', () => {
        const tabela = fonte('/src/shared/tabela/Tabela.tsx')
        const ui = Object.keys(FONTES)
            .filter((f) => f.startsWith('/src/shared/ui/') && !/\.test\.tsx?$/.test(f))
            .map(fonte)
            .join('\n')
        // O anel de foco dos componentes de `shared/ui` (`ring-2 ring-acento` no `data-[focus-visible]`).
        expect(ui).toContain('data-[focus-visible]:ring-2 data-[focus-visible]:ring-acento')
        expect(tabela).toContain(
            "const FOCO = 'data-[focus-visible]:ring-2 data-[focus-visible]:ring-acento data-[focus-visible]:outline-none'",
        )
        // Cabeçalhos, células, linhas, botões e filtros da tabela usam esse anel.
        expect(tabela.match(/\$\{FOCO\}/g)?.length).toBeGreaterThanOrEqual(5)
        // As camadas por cima (filtro de coluna e "Colunas") com a caixa das camadas de `shared/ui`.
        expect(ui).toContain('rounded-couro border border-linha bg-superficie')
        expect(ui).toContain('shadow-lg')
        expect(tabela.match(/rounded-couro border border-linha bg-superficie p-3 [\w\s-]*shadow-lg/g)?.length).toBe(2)
    })

    it('Grafico_CoresFonteERaio_LidosDosTokens', () => {
        const grafico = fonte('/src/shared/graficos/Grafico.tsx')
        // Toda cor do Chart.js vem de `cores` (o `lerCores` do `cores.ts`), inclusive a dica, que no padrão é preta.
        for (const chave of [
            'color',
            'backgroundColor',
            'titleColor',
            'bodyColor',
            'multiKeyBackground',
            'strokeStyle',
        ])
            for (const m of grafico.matchAll(new RegExp(`\\b${chave}\\s*[:=]\\s*([^,\\n}]+)`, 'g')))
                expect(m[1]!.trim(), `${chave}: ${m[1]}`).toMatch(/^(cores(\.\w+|\[[^\]]+\])|cor\b|s\.valores)/)
        expect(grafico).toMatch(/tooltip:\s*\{\s*backgroundColor: cores\.texto/)
        // Fonte e raio pelo `lerMedidas` (o `--raio` dos tokens e a fonte do documento), sem número fixo.
        expect(grafico).toContain('borderRadius: lerMedidas().raio')
        expect(grafico).toContain('const { fonte, raio } = lerMedidas()')
        expect(grafico).not.toMatch(/size:\s*\d/)
        expect(fonte('/src/shared/graficos/cores.ts')).toContain("getPropertyValue('--raio')")
    })
})

// ---- F19-86: contraste calculado pelos tokens -------------------------------------------------------------------------

type Tema = 'claro' | 'escuro'
type Couro = 'cafe' | 'conhaque' | 'bordo'
const COMBINACOES = (['claro', 'escuro'] as const).flatMap((tema) =>
    (['cafe', 'conhaque', 'bordo'] as const).map((couro) => ({ tema, couro })),
)

/**
 * Os valores de cada variável numa combinação, como o navegador resolve: `:root` e cada seletor de `tokens.css` cujo
 * `data-tema` e `data-couro` casam (o Café é o couro sem atributo), na ordem do arquivo (os seletores mais específicos
 * vêm depois).
 */
function variaveis(tema: Tema, couro: Couro): Record<string, string> {
    const css = fonte('/src/shared/tema/tokens.css').replace(/\/\*[\s\S]*?\*\//g, '')
    const valores: Record<string, string> = {}
    for (const [, seletores, corpo] of css.matchAll(/([^{}]+)\{([^}]*)\}/g)) {
        const casa = seletores!.split(',').some((s) => {
            const t = /data-tema='(\w+)'/.exec(s)?.[1]
            const c = /data-couro='(\w+)'/.exec(s)?.[1]
            if (s.trim() === ':root') return true
            return (t !== undefined || c !== undefined) && (t ?? tema) === tema && (c ?? couro) === couro
        })
        if (casa)
            for (const [, nome, valor] of corpo!.matchAll(/(--[\w-]+)\s*:\s*([^;]+);/g)) valores[nome!] = valor!.trim()
    }
    return valores
}

/** Luminância relativa (WCAG 2) de uma cor `#rrggbb`. */
function luminancia(hex: string): number {
    expect(hex, 'cor do token em #rrggbb').toMatch(/^#[0-9a-f]{6}$/i)
    const [r, g, b] = [1, 3, 5].map((i) => {
        const c = Number.parseInt(hex.slice(i, i + 2), 16) / 255
        return c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4
    })
    return 0.2126 * r! + 0.7152 * g! + 0.0722 * b!
}
function contraste(a: string, b: string): number {
    const [maior, menor] = [luminancia(a), luminancia(b)].sort((x, y) => y - x)
    return (maior! + 0.05) / (menor! + 0.05)
}

/** Os pares de selo (`bg-<tom>-suave text-<tom>` ou `text-<tom>-texto`) usados em qualquer arquivo do app. */
const SELOS = [
    ...new Set(
        Object.values(
            import.meta.glob<string>('/src/**/*.{ts,tsx}', { query: '?raw', import: 'default', eager: true }),
        ).flatMap((codigo) =>
            [...codigo.matchAll(/bg-(\w+)-suave text-(\1(?:-texto)?)(?![\w-])/g)].map((m) => `${m[1]}|${m[2]}`),
        ),
    ),
].map((par) => par.split('|') as [string, string])

/** O que cada papel é no gráfico: texto (≥ 4,5:1), marca (barra, eixo, traço, destaque: ≥ 3:1) ou só dos tokens. */
const EXIGENCIA: Record<Papel, 'texto' | 'marca' | 'tokens'> = {
    texto: 'texto',
    // Os rótulos dos eixos são texto, e a linha do eixo é marca: vale o maior.
    eixo: 'texto',
    grade: 'tokens',
    fundo: 'tokens',
    serie1: 'marca',
    serie2: 'marca',
    serie3: 'marca',
    marca80: 'marca',
    marca100: 'marca',
    destaque: 'marca',
    atencao: 'marca',
    passou: 'marca',
}

describe('F19-86: contraste das cores do gráfico em cada tema e couro', () => {
    it('Cores_TodoPapel_ApontaParaUmaVariavelDosTokensEOFundoEOCartao', () => {
        expect(Object.keys(EXIGENCIA).sort()).toEqual(Object.keys(PAPEIS).sort())
        expect(PAPEIS.fundo).toBe('--superficie')
        for (const { tema, couro } of COMBINACOES) {
            const v = variaveis(tema, couro)
            for (const [papel, variavel] of Object.entries(PAPEIS))
                expect(v[variavel], `${papel} (${variavel}) em ${tema}/${couro}`).toMatch(/^#[0-9a-f]{6}$/i)
        }
    })

    it.each(COMBINACOES)('Cores_Combinacao_%o_TextoAoMenos4v5EMarcasAoMenos3ContraOFundo', ({ tema, couro }) => {
        const v = variaveis(tema, couro)
        const fundo = v[PAPEIS.fundo]!
        const abaixo: string[] = []
        for (const [papel, exige] of Object.entries(EXIGENCIA) as [Papel, string][]) {
            if (exige === 'tokens') continue
            const minimo = exige === 'texto' ? 4.5 : 3
            const valor = contraste(v[PAPEIS[papel]]!, fundo)
            if (valor < minimo) abaixo.push(`${papel} ${PAPEIS[papel]}: ${valor.toFixed(2)} < ${minimo}`)
        }
        // A dica do Chart.js: o fundo do cartão sobre a tinta.
        expect(contraste(v[PAPEIS.fundo]!, v[PAPEIS.texto]!)).toBeGreaterThanOrEqual(4.5)
        // A alternativa em texto: "Ver os números" (acento-texto), cabeçalhos (suave) e o "passou" (vermelho).
        for (const variavel of ['--acento-texto', '--suave', '--vermelho', '--tinta']) {
            const valor = contraste(v[variavel]!, fundo)
            if (valor < 4.5) abaixo.push(`alternativa ${variavel}: ${valor.toFixed(2)} < 4.5`)
        }
        expect(abaixo).toEqual([])
    })

    // Os selos de situação ("Ativo", "Resolvida"…) aparecem nas listagens trocadas: o texto do tom sobre o fundo suave
    // do mesmo tom tem de passar de 4,5:1 em cada combinação (o axe da fumaça achou o verde do tema claro em 4,22:1).
    it.each(COMBINACOES)('Selos_Combinacao_%o_TextoDoTomSobreOFundoSuaveAoMenos4v5', ({ tema, couro }) => {
        const v = variaveis(tema, couro)
        const abaixo: string[] = []
        for (const [tom, texto] of SELOS) {
            const valor = contraste(v[`--${texto}`]!, v[`--${tom}-suave`]!)
            if (valor < 4.5) abaixo.push(`--${texto} sobre --${tom}-suave: ${valor.toFixed(2)}`)
        }
        // Hoje: verde, vermelho e acento e âmbar pelo tom "-texto".
        expect(SELOS.length).toBeGreaterThanOrEqual(4)
        expect(abaixo).toEqual([])
    })

    it('Contraste_ParesConhecidos_CalculaComoAWcag', () => {
        expect(contraste('#000000', '#ffffff')).toBeCloseTo(21, 5)
        expect(contraste('#ffffff', '#ffffff')).toBeCloseTo(1, 5)
        // `--ambar` sobre `--superficie` no tema claro (o par do risco R8 do design): passa de 3:1, não de 4,5:1.
        const claro = variaveis('claro', 'cafe')
        const ambar = contraste(claro['--ambar']!, claro['--superficie']!)
        expect(ambar).toBeGreaterThanOrEqual(3)
        expect(ambar).toBeLessThan(4.5)
    })

    it('Variaveis_HerancaDosSeletores_CouroEscuroSobrescreveOClaroEOTemaFica', () => {
        const escuroBordo = variaveis('escuro', 'bordo')
        // Do `[data-tema='escuro'][data-couro='bordo']`, não do `[data-couro='bordo']` claro.
        expect(escuroBordo['--acento']).toBe('#7fa3d9')
        // O papel escuro do Café vem do `[data-tema='escuro']`; o do Bordô, do bloco escuro do couro (#204).
        expect(variaveis('escuro', 'cafe')['--superficie']).toBe('#241d17')
        expect(escuroBordo['--superficie']).toBe('#261c1d')
        // O que o couro não redefine continua vindo do `[data-tema='escuro']`.
        expect(escuroBordo['--tinta']).toBe('#efe6d6')
        expect(variaveis('claro', 'conhaque')['--acento']).toBe('#8a4b22')
        expect(variaveis('claro', 'cafe')['--acento']).toBe('#8a6a1f')
    })
})

// ---- Abas e escolhas fora das listagens, e o verde dos selos (F19n) ------------------------------------------------

/** Cor `#rrggbb` de `frente` com a opacidade dada sobre `fundo` (o `text-tinta/80` do Tailwind, em sRGB). */
function misturar(frente: string, fundo: string, opacidade: number): string {
    const canal = (hex: string, i: number) => Number.parseInt(hex.slice(i, i + 2), 16)
    return `#${[1, 3, 5]
        .map((i) => Math.round(canal(frente, i) * opacidade + canal(fundo, i) * (1 - opacidade)))
        .map((c) => c.toString(16).padStart(2, '0'))
        .join('')}`
}

const TELAS: Record<string, string> = import.meta.glob<string>(['/src/**/*.tsx', '!/src/**/*.test.tsx'], {
    query: '?raw',
    import: 'default',
    eager: true,
})

describe('F19-94: contraste das abas e do verde em cada tema e couro', () => {
    it('AbasEEscolhas_NaoEscolhidas_TextoTintaComOitentaPorCentoEmTodasAsTelas', () => {
        const achados: string[] = []
        let conferidas = 0
        for (const [arquivo, codigo] of Object.entries(TELAS)) {
            // O portal entra também (#353; antes ficava de fora, como no F19).
            for (const [, , classes] of codigo.matchAll(
                /(['"`])([^'"`\n]*data-\[selected\]:bg-superficie[^'"`\n]*)\1/g,
            )) {
                conferidas++
                const lista = classes!.split(/\s+/)
                if (!lista.includes('text-tinta/80') || lista.includes('text-suave')) achados.push(arquivo)
            }
        }
        expect(conferidas).toBeGreaterThanOrEqual(10)
        expect(achados).toEqual([])
    })

    // #353 (WCAG 2.4.7): o painel sem nada focável (carregando, erro, vazio) entra na ordem do Tab; o foco tem de
    // aparecer, com o mesmo anel das abas (`data-focus-visible` do React Aria: só pelo teclado, não no clique).
    it('Paineis_TodasAsTelas_TabPanelComAnelDeFocoVisivel', () => {
        const achados: string[] = []
        let conferidos = 0
        for (const [arquivo, codigo] of Object.entries(TELAS))
            for (const [marca] of codigo.matchAll(/<TabPanel\b[^>]*>/g)) {
                conferidos++
                const classes = /className="([^"]*)"/.exec(marca)?.[1]?.split(/\s+/) ?? []
                for (const classe of FOCO_DO_PAINEL)
                    if (!classes.includes(classe)) achados.push(`${arquivo}: ${classe}`)
            }
        expect(conferidos).toBeGreaterThanOrEqual(16)
        expect(achados).toEqual([])
    })

    // O anel (`--acento`) contra o que fica em volta do painel: o fundo da tela e o cartão (WCAG 1.4.11, 3:1).
    it.each(COMBINACOES)('AnelDeFoco_Combinacao_%o_AcentoSobreOFundoEOCartaoAoMenos3', ({ tema, couro }) => {
        const v = variaveis(tema, couro)
        for (const fundo of ['--fundo', '--superficie'])
            expect(contraste(v['--acento']!, v[fundo]!), fundo).toBeGreaterThanOrEqual(3)
    })

    it.each(COMBINACOES)('Abas_Combinacao_%o_TextoNaoEscolhidoSobreOTrilhoAoMenos4v5', ({ tema, couro }) => {
        const v = variaveis(tema, couro)
        const texto = misturar(v['--tinta']!, v['--trilho']!, 0.8)
        expect(contraste(texto, v['--trilho']!)).toBeGreaterThanOrEqual(4.5)
    })

    // Texto em verde fora do selo ("Resolvida no prazo", "acessa o portal"…): sobre o cartão e sobre o papel.
    it.each(COMBINACOES)('Verde_Combinacao_%o_TextoSobreOCartaoOPapelEOFundoSuaveAoMenos4v5', ({ tema, couro }) => {
        const v = variaveis(tema, couro)
        for (const fundo of ['--superficie', '--fundo', '--verde-suave'])
            expect(contraste(v['--verde']!, v[fundo]!), fundo).toBeGreaterThanOrEqual(4.5)
    })
})

// ---- O papel no tom do couro (#204) ----------------------------------------------------------------------------------

/**
 * O que é papel: o fundo da tela, o cartão, o trilho (abas, hover), a linha e o `--feriado`. Este último nenhuma tela
 * usa: o dia de feriado da agenda é pintado com `bg-trilho` (`features/agenda/LinhaDoTempo.tsx`).
 */
const PAPEL = ['--fundo', '--superficie', '--trilho', '--linha', '--feriado']

describe('#204: o fundo acompanha o couro', () => {
    it('Papel_CadaCouroEmCadaTema_TomProprioEOCafeComoPadrao', () => {
        for (const tema of ['claro', 'escuro'] as const) {
            const cafe = variaveis(tema, 'cafe')
            const conhaque = variaveis(tema, 'conhaque')
            const bordo = variaveis(tema, 'bordo')
            for (const token of PAPEL) {
                expect(conhaque[token], `${token} ${tema}/conhaque`).not.toBe(cafe[token])
                expect(bordo[token], `${token} ${tema}/bordo`).not.toBe(cafe[token])
                expect(bordo[token], `${token} ${tema}/bordo`).not.toBe(conhaque[token])
            }
        }
        // O Café (e o portal, que fica nele) mantém o papel de antes.
        expect(variaveis('claro', 'cafe')['--fundo']).toBe('#efe8da')
        expect(variaveis('claro', 'cafe')['--superficie']).toBe('#fbf8f1')
        expect(variaveis('escuro', 'cafe')['--fundo']).toBe('#1a1511')
        expect(variaveis('escuro', 'cafe')['--superficie']).toBe('#241d17')
    })

    // Sutil, com leitura de papel: o papel do couro fica a menos de 1,05:1 do papel do Café (muda o tom, não o claro e
    // o escuro), e o cartão continua destacado do fundo.
    it.each(COMBINACOES)('Papel_Combinacao_%o_SutilPertoDoCafeECartaoDestacadoDoFundo', ({ tema, couro }) => {
        const v = variaveis(tema, couro)
        const cafe = variaveis(tema, 'cafe')
        for (const token of PAPEL) expect(contraste(v[token]!, cafe[token]!), token).toBeLessThan(1.05)
        // Nos dois temas o cartão é mais claro que o fundo da tela.
        expect(luminancia(v['--superficie']!)).toBeGreaterThan(luminancia(v['--fundo']!))
    })

    // Todo texto do app (tinta, apagado, acento, âmbar, vermelho e verde) sobre o fundo da tela e sobre o cartão.
    it.each(COMBINACOES)('Papel_Combinacao_%o_TextoSobreOFundoEOCartaoAoMenos4v5', ({ tema, couro }) => {
        const v = variaveis(tema, couro)
        const abaixo: string[] = []
        for (const fundo of ['--fundo', '--superficie'])
            for (const texto of ['--tinta', '--suave', '--acento-texto', '--ambar-texto', '--vermelho', '--verde']) {
                const valor = contraste(v[texto]!, v[fundo]!)
                if (valor < 4.5) abaixo.push(`${texto} sobre ${fundo}: ${valor.toFixed(2)}`)
            }
        // O texto do botão principal (`--botao-tinta` sobre `--acento`).
        expect(contraste(v['--botao-tinta']!, v['--acento']!)).toBeGreaterThanOrEqual(4.5)
        expect(abaixo).toEqual([])
    })

    // O trilho (abas, hover, avisos, selo "inativo" e o feriado da agenda, pintado com `bg-trilho`), o fundo da tela e
    // as linhas em destaque das tabelas. No Café claro há pares que já ficam abaixo do mínimo sobre o trilho (apagado
    // 4,41, verde 4,13 e âmbar 2,73): o couro tem de passar do mínimo ou, nesses, não ficar pior que o Café.
    it.each(COMBINACOES)('Papel_Combinacao_%o_TextoEMarcasSobreTrilhoFundoELinhasNaoPioramOCafe', ({ tema, couro }) => {
        const pares = (v: Record<string, string>) => {
            const fundos = {
                trilho: v['--trilho']!,
                fundo: v['--fundo']!,
                'trilho a 50% no cartão (hover)': misturar(v['--trilho']!, v['--superficie']!, 0.5),
                'trilho a 60% no cartão (feriado)': misturar(v['--trilho']!, v['--superficie']!, 0.6),
                'linha atual': misturar(v['--acento-suave']!, v['--superficie']!, 0.6),
            }
            const minimos = {
                '--tinta': 4.5,
                '--suave': 4.5,
                '--acento-texto': 4.5,
                '--vermelho': 4.5,
                '--verde': 4.5,
                '--ambar-texto': 4.5,
                '--acento': 3,
                '--ambar': 3,
            }
            return Object.entries(fundos).flatMap(([onde, fundo]) =>
                Object.entries(minimos).map(([frente, minimo]) => ({
                    par: `${frente} sobre ${onde}`,
                    minimo,
                    valor: contraste(v[frente]!, fundo),
                })),
            )
        }
        const cafe = pares(variaveis(tema, 'cafe'))
        const abaixo = pares(variaveis(tema, couro))
            .filter((p, i) => p.valor < Math.min(p.minimo, cafe[i]!.valor))
            .map((p) => `${p.par}: ${p.valor.toFixed(2)}`)
        expect(abaixo).toEqual([])
    })
})
