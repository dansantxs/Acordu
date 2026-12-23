/// <reference types="node" />
import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import ts from 'typescript'
import { describe, expect, it } from 'vitest'

/**
 * Issue #359: três pares do tema claro abaixo do WCAG AA em telas reais. O conserto troca a classe nos componentes, sem
 * mexer em token: o selo cinza passa de `text-suave` para `text-tinta/80` sobre o `bg-trilho` (como as abas do F19n);
 * a barra de consumo a partir de 80% (e a do SLA em risco, no detalhe da solicitação) ganha um contorno
 * `ring-ambar-texto` por dentro (o âmbar de marca fica, e a borda separa a barra do trilho); e a contagem do "Esperando
 * você" no portal fica com `text-superficie` sobre `bg-ambar-texto` (antes branco sobre `bg-ambar`). Este arquivo
 * nasceu à parte do `tokensEContraste.test.ts` enquanto a #204 mexia nele; com a #204 já na main, fica separado por
 * tratar das classes dos componentes (o outro trata dos tokens), com as mesmas funções de contraste de lá.
 */

const COMBINACOES = (['claro', 'escuro'] as const).flatMap((tema) =>
    (['cafe', 'conhaque', 'bordo'] as const).map((couro) => ({ tema, couro })),
)
type Tema = (typeof COMBINACOES)[number]['tema']
type Couro = (typeof COMBINACOES)[number]['couro']

// O Vitest não lê CSS (`css: false`): a folha vem do disco (o Vitest roda em apps/web).
const TOKENS = readFileSync(resolve(process.cwd(), './src/shared/tema/tokens.css'), 'utf8')

/** Os valores de cada variável numa combinação, como o navegador resolve (o Café é o couro sem atributo). */
function variaveis(tema: Tema, couro: Couro): Record<string, string> {
    const css = TOKENS.replace(/\/\*[\s\S]*?\*\//g, '')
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
/** Cor `#rrggbb` de `frente` com a opacidade dada sobre `fundo` (o `text-tinta/80` do Tailwind, em sRGB). */
function misturar(frente: string, fundo: string, opacidade: number): string {
    const canal = (hex: string, i: number) => Number.parseInt(hex.slice(i, i + 2), 16)
    return `#${[1, 3, 5]
        .map((i) => Math.round(canal(frente, i) * opacidade + canal(fundo, i) * (1 - opacidade)))
        .map((c) => c.toString(16).padStart(2, '0'))
        .join('')}`
}

const CODIGO: Record<string, string> = import.meta.glob<string>(
    ['/src/**/*.{ts,tsx}', '!/src/**/*.test.{ts,tsx}', '!/src/shared/api/*.d.ts'],
    { query: '?raw', import: 'default', eager: true },
)
const fonte = (caminho: string) => {
    const texto = CODIGO[caminho]
    if (texto === undefined) throw new Error(`${caminho} não foi lido`)
    return texto
}

describe('#359: contraste do selo cinza, da barra de consumo e da contagem do portal', () => {
    it('SeloCinza_TodasAsTelas_TextoTintaComOitentaPorCentoNuncaSuaveSobreOTrilho', () => {
        const achados: string[] = []
        for (const [arquivo, codigo] of Object.entries(CODIGO))
            for (const [, , classes] of codigo.matchAll(/(['"`])([^'"`\n]*)\1/g)) {
                // Só as classes sem variante (`hover:bg-trilho` e `data-[…]:bg-trilho` são estados de passagem).
                const lista = classes!.split(/\s+/)
                if (lista.includes('bg-trilho') && lista.includes('text-suave')) achados.push(`${arquivo}: ${classes}`)
            }
        // Template literal com `${…}` no meio (aspas dentro dele escapam da busca acima): só a parte fixa.
        for (const [arquivo, codigo] of Object.entries(CODIGO))
            for (const [, modelo] of codigo.matchAll(/className=\{`((?:\$\{[^}]*\}|[^`$])*)`\}/g)) {
                const lista = modelo!.replace(/\$\{[^}]*\}/g, ' ').split(/\s+/)
                if (lista.includes('bg-trilho') && lista.includes('text-suave')) achados.push(`${arquivo}: ${modelo}`)
            }
        expect(achados).toEqual([])
        for (const arquivo of [
            '/src/features/contratos/consultas.ts',
            '/src/features/solicitacoes/rotulos.ts',
            '/src/features/tarefas/rotulos.ts',
            '/src/features/portal/consultas.ts',
        ])
            expect(fonte(arquivo), arquivo).toContain("'bg-trilho text-tinta/80")
        expect(fonte('/src/features/clientes/ListaClientes.tsx')).toContain(
            'bg-trilho px-1.5 py-0.5 text-xs text-tinta/80',
        )
    })

    it('BarraDeConsumo_AcimaDeOitentaPorCento_AmbarComContornoAmbarTextoNaEquipeENoPortal', () => {
        for (const arquivo of ['/src/features/contratos/Regua.tsx', '/src/features/portal/ContratosPortal.tsx'])
            expect(fonte(arquivo), arquivo).toContain("pct >= 80 ? 'bg-ambar ring-1 ring-ambar-texto ring-inset'")
    })

    it('BarraDoSla_EmRiscoSemPausa_AmbarComContornoAmbarTexto', () => {
        // `SITUACAO_SLA.EM_RISCO` é `bg-ambar`: o painel troca pela versão com contorno quando o relógio anda.
        expect(fonte('/src/features/solicitacoes/rotulos.ts')).toContain(
            "EM_RISCO: { rotulo: 'Em risco', estilo: 'bg-ambar' }",
        )
        expect(fonte('/src/features/solicitacoes/PainelSolicitacao.tsx')).toContain(
            "sla.situacao === 'EM_RISCO' ? 'bg-ambar ring-1 ring-ambar-texto ring-inset'",
        )
    })

    it('ContagemDoPortal_EsperandoVoce_TextoSuperficieSobreAmbarTextoSemBranco', () => {
        const lista = fonte('/src/features/portal/ListaPortal.tsx')
        expect(lista).toContain('bg-ambar-texto px-1.5 text-xs font-semibold text-superficie')
        expect(lista).not.toContain('text-white')
    })

    it('MenusDeConfiguracoesEDoPortal_PonteiroSobreOItem_TextoPassaATintaSobreOTrilho', () => {
        // O item solto é `text-suave` e ganha `bg-trilho` sob o ponteiro: sem `hover:text-tinta`, dá 4,41:1.
        for (const arquivo of [
            '/src/features/configuracoes/TelaConfiguracoes.tsx',
            '/src/features/portal/CascaPortal.tsx',
        ])
            expect(fonte(arquivo), arquivo).toMatch(/text-suave[^'\n]* hover:bg-trilho hover:text-tinta /)
    })

    it.each(COMBINACOES)('Pares_Combinacao_%o_TextoAoMenos4v5EBarraAoMenos3', ({ tema, couro }) => {
        const v = variaveis(tema, couro)
        const abaixo: string[] = []
        const medir = (nome: string, a: string, b: string, minimo: number) => {
            const valor = contraste(a, b)
            if (valor < minimo) abaixo.push(`${nome}: ${valor.toFixed(2)} < ${minimo}`)
        }
        // Selo cinza: texto.
        medir('tinta/80 sobre trilho', misturar(v['--tinta']!, v['--trilho']!, 0.8), v['--trilho']!, 4.5)
        // Barra: o contorno contra o trilho ao lado (elemento gráfico, 1.4.11).
        medir('contorno ambar-texto sobre trilho', v['--ambar-texto']!, v['--trilho']!, 3)
        // Contagem do portal: texto.
        medir('superficie sobre ambar-texto', v['--superficie']!, v['--ambar-texto']!, 4.5)
        expect(abaixo).toEqual([])
    })

    it('ParesAntigos_TemaClaroCafe_FicavamAbaixoDoMinimo', () => {
        // O que a issue mediu: confirma que o conserto troca de par, e não só de conta.
        const v = variaveis('claro', 'cafe')
        expect(contraste(v['--suave']!, v['--trilho']!)).toBeLessThan(4.5)
        expect(contraste(v['--ambar']!, v['--trilho']!)).toBeLessThan(3)
        expect(contraste('#ffffff', v['--ambar']!)).toBeLessThan(4.5)
    })
})

/** Estado de passagem que pinta o item de trilho: `hover:bg-trilho` ou `data-[focused]:bg-trilho` (com o `/50`, o `text-suave` passa de 4,5:1). */
const PASSAGEM = /^(hover|data-\[[^\]]+\]):bg-trilho$/

/** O valor da primeira constante do arquivo com esse nome. */
function valorDe(nome: string, arquivo: ts.SourceFile): ts.Expression | undefined {
    let valor: ts.Expression | undefined
    const achar = (n: ts.Node): void => {
        if (valor) return
        if (ts.isVariableDeclaration(n) && ts.isIdentifier(n.name) && n.name.text === nome) valor = n.initializer
        else ts.forEachChild(n, achar)
    }
    achar(arquivo)
    return valor
}

/** As classes que um `className` (ou um `{...props}` com `className`) pode ter, juntando todos os ramos do código. */
function classesDe(no: ts.Node | undefined, arquivo: ts.SourceFile, vistos = new Set<string>()): string[] {
    if (no === undefined) return []
    if (ts.isStringLiteralLike(no)) return no.text.split(/\s+/).filter(Boolean)
    if (ts.isTemplateExpression(no))
        return [no.head.text, ...no.templateSpans.map((s) => s.literal.text)]
            .flatMap((t) => t.split(/\s+/).filter(Boolean))
            .concat(no.templateSpans.flatMap((s) => classesDe(s.expression, arquivo, vistos)))
    if (ts.isIdentifier(no)) {
        // Constante do mesmo arquivo (`estiloItem`, `classe`, `props`…): a primeira declaração com o nome.
        if (vistos.has(no.text)) return []
        vistos.add(no.text)
        return classesDe(valorDe(no.text, arquivo), arquivo, vistos)
    }
    if (ts.isObjectLiteralExpression(no))
        return no.properties.flatMap((p) =>
            ts.isPropertyAssignment(p) && p.name.getText(arquivo) === 'className'
                ? classesDe(p.initializer, arquivo, vistos)
                : ts.isShorthandPropertyAssignment(p) && p.name.text === 'className'
                  ? classesDe(p.name, arquivo, vistos)
                  : [],
        )
    if (ts.isJsxExpression(no) || ts.isParenthesizedExpression(no)) return classesDe(no.expression, arquivo, vistos)
    if (ts.isConditionalExpression(no))
        return [...classesDe(no.whenTrue, arquivo, vistos), ...classesDe(no.whenFalse, arquivo, vistos)]
    if (ts.isBinaryExpression(no))
        return [...classesDe(no.left, arquivo, vistos), ...classesDe(no.right, arquivo, vistos)]
    return []
}

type Elemento = { classes: string[]; linha: number }

/**
 * Varre o JSX atrás de texto `text-suave` que fica sobre o trilho só num estado (ponteiro ou foco), sem passar para a
 * tinta nesse estado: no filho, falta `group` no item ou o `group-<estado>:text-tinta…`; no próprio item com texto
 * direto, falta o `<estado>:text-tinta…`. Ícone (sozinho no item ou ao lado do texto) não entra.
 */
function textoSuaveSemTintaNoEstado(nome: string, codigo: string): string[] {
    const arquivo = ts.createSourceFile(nome, codigo, ts.ScriptTarget.Latest, true, ts.ScriptKind.TSX)
    const achados: string[] = []
    const linha = (n: ts.Node) => arquivo.getLineAndCharacterOfPosition(n.getStart(arquivo)).line + 1
    const classesDoElemento = (abertura: ts.JsxOpeningLikeElement) =>
        abertura.attributes.properties.flatMap((a) =>
            ts.isJsxAttribute(a) && a.name.getText(arquivo) === 'className'
                ? classesDe(a.initializer, arquivo)
                : ts.isJsxSpreadAttribute(a)
                  ? classesDe(a.expression, arquivo)
                  : [],
        )
    const temJsx = (n: ts.Node): boolean =>
        ts.isJsxElement(n) ||
        ts.isJsxSelfClosingElement(n) ||
        ts.isJsxFragment(n) ||
        ts.forEachChild(n, temJsx) === true
    const visitar = (no: ts.Node, acima: Elemento[]): void => {
        if (!ts.isJsxElement(no) && !ts.isJsxSelfClosingElement(no)) {
            ts.forEachChild(no, (filho) => visitar(filho, acima))
            return
        }
        const abertura = ts.isJsxElement(no) ? no.openingElement : no
        const proprio: Elemento = { classes: classesDoElemento(abertura), linha: linha(no) }
        // Ícone (`Icone…`, `svg`) é gráfico: pede 3:1 (1.4.11), e o `text-suave` sobre o trilho já dá 4,41:1.
        const icone = /^(Icone\w*|svg)$/.test(abertura.tagName.getText(arquivo))
        if (proprio.classes.includes('text-suave') && !icone) {
            for (const item of acima)
                for (const estado of item.classes.filter((c) => PASSAGEM.test(c)).map((c) => c.split(':bg-')[0]!)) {
                    const variante = new RegExp(`^group-${estado.replace(/[[\]]/g, '\\$&')}:text-tinta(/\\d+)?$`)
                    if (!item.classes.includes('group') || !proprio.classes.some((c) => variante.test(c)))
                        achados.push(`${nome}:${proprio.linha} (item na linha ${item.linha}, ${estado})`)
                }
            const textoDireto =
                ts.isJsxElement(no) &&
                no.children.some((f) =>
                    ts.isJsxText(f)
                        ? f.text.trim() !== ''
                        : ts.isJsxExpression(f) && f.expression !== undefined && !temJsx(f),
                )
            if (textoDireto)
                for (const estado of proprio.classes.filter((c) => PASSAGEM.test(c)).map((c) => c.split(':bg-')[0]!))
                    if (!proprio.classes.some((c) => c.startsWith(`${estado}:text-tinta`)))
                        achados.push(`${nome}:${proprio.linha} (o próprio item, ${estado})`)
        }
        ts.forEachChild(abertura, (filho) => visitar(filho, acima))
        if (ts.isJsxElement(no))
            for (const filho of no.children) {
                visitar(filho, [...acima, proprio])
                // Conteúdo montado antes numa constante (`{conteudo}` no chip da agenda): entra como filho do item.
                if (ts.isJsxExpression(filho) && filho.expression && ts.isIdentifier(filho.expression)) {
                    const valor = valorDe(filho.expression.text, arquivo)
                    if (valor && temJsx(valor)) visitar(valor, [...acima, proprio])
                }
            }
    }
    visitar(arquivo, [])
    return achados
}

/** Os onze componentes da issue #360 e a variante que cada um leva no texto secundário. */
const ONZE_DA_ISSUE: [string, string][] = [
    ['/src/features/casca/Sino.tsx', 'group-hover:text-tinta/80'],
    ['/src/features/panorama/TelaPanorama.tsx', 'group-hover:text-tinta/80'],
    ['/src/features/agenda/LinhaDoTempo.tsx', 'group-hover:text-tinta/80'],
    ['/src/shared/mensagens/Mensagens.tsx', 'group-hover:text-tinta/80'],
    ['/src/features/solicitacoes/EntregasDaConversa.tsx', 'group-hover:text-tinta/80'],
    ['/src/features/portal/AnexosDoPortal.tsx', 'group-hover:text-tinta/80'],
    ['/src/shared/ui/CampoSelecao.tsx', 'group-data-[focused]:text-tinta/80'],
    ['/src/features/tarefas/CampoTarefa.tsx', 'group-data-[focused]:text-tinta/80'],
    ['/src/features/triagem/CampoSolicitacaoAberta.tsx', 'group-data-[focused]:text-tinta/80'],
    ['/src/features/casca/PaletaComandos.tsx', 'group-data-[focused]:text-tinta/80'],
    ['/src/features/casca/MenuUsuario.tsx', 'group-data-[focused]:text-tinta/80'],
]

describe('#360: texto secundário de item que ganha o trilho no ponteiro ou no foco', () => {
    it('TextoSuave_ItemComTrilhoNoPonteiroOuNoFoco_PassaATintaNoMesmoEstado', () => {
        const achados = Object.entries(CODIGO)
            .filter(([arquivo]) => arquivo.endsWith('.tsx'))
            .flatMap(([arquivo, codigo]) => textoSuaveSemTintaNoEstado(arquivo, codigo))
        expect(achados).toEqual([])
    })

    it('Varredura_ItemSemAVariante_AchaOFilhoEOProprioItem', () => {
        // Confere que a varredura pega o padrão da issue (sem isso, uma busca que não acha nada passaria sempre).
        const codigo = `
            const estilo = 'flex data-[focused]:bg-trilho'
            export const A = () => <a className="rounded hover:bg-trilho"><span className="text-xs text-suave">x</span></a>
            export const B = () => <Item className={estilo}><span className="text-suave group-data-[focused]:text-tinta/80">y</span></Item>
            export const C = () => <button className="text-suave hover:bg-trilho">Abrir</button>
            export const D = () => <a className="group hover:bg-trilho"><span className="text-suave group-hover:text-tinta/80">z</span></a>
            export const E = () => <button className="text-suave hover:bg-trilho"><Icone /></button>
            const conteudo = <span className="text-suave">w</span>
            export const G = () => <a className="hover:bg-trilho">{conteudo}</a>
            export const F = () => <a className="hover:bg-trilho"><Icone nome="seta" className="text-suave" />Ir</a>
        `
        expect(textoSuaveSemTintaNoEstado('x.tsx', codigo)).toEqual([
            'x.tsx:3 (item na linha 3, hover)',
            'x.tsx:4 (item na linha 4, data-[focused])',
            'x.tsx:5 (o próprio item, hover)',
            'x.tsx:8 (item na linha 9, hover)',
        ])
    })

    it('ItensDaIssue_TextoSecundario_TemAVarianteDoEstadoDoReactAria', () => {
        // Botão e link pintam no `:hover` (group-hover); opção de lista e item de menu, no `data-focused` do React Aria.
        const esperado = ONZE_DA_ISSUE
        for (const [arquivo, variante] of esperado) expect(fonte(arquivo), arquivo).toContain(`text-suave ${variante}`)
    })
})

describe('#360: o contraste no estado e a varredura sobre os componentes reais', () => {
    it('TextoSuave_HerdadoDoPaiOuNoBotaoDoMenu_LevaATintaNoPonteiro', () => {
        // A varredura não vê o `text-suave` herdado do `<nav>` da Paginacao nem a classe passada por prop ao MenuAcoes.
        expect(fonte('/src/shared/ui/Paginacao.tsx')).toMatch(
            /const estilo =\s*'[^']* hover:bg-trilho hover:text-tinta /,
        )
        expect(fonte('/src/features/agenda/PlanoDaSemana.tsx')).toContain(
            'classeBotao="rounded-couro px-1 text-suave hover:bg-trilho hover:text-tinta"',
        )
    })

    it.each(COMBINACOES.filter((c) => c.tema === 'claro'))(
        'TextoSecundario_PonteiroOuFocoNoTemaClaro_%o_AoMenos4v5SobreOTrilho',
        ({ tema, couro }) => {
            const v = variaveis(tema, couro)
            const trilho = v['--trilho']!
            expect(contraste(misturar(v['--tinta']!, trilho, 0.8), trilho)).toBeGreaterThanOrEqual(4.5)
        },
    )

    it('Varredura_ComponentesDaIssueSemAVariante_AcusaCadaUmDosOnzeArquivos', () => {
        // Desfaz o conserto na cópia lida: se a varredura não enxergar algum item real, o arquivo falta na lista.
        const variante = / group-(hover|data-\[focused\]):text-tinta\/80/g
        const comVariante = Object.entries(CODIGO).filter(([, codigo]) => codigo.match(variante))
        expect(comVariante.map(([nome]) => nome)).toEqual(expect.arrayContaining(ONZE_DA_ISSUE.map(([nome]) => nome)))
        const naoAcusados = comVariante
            .filter(([nome, codigo]) => textoSuaveSemTintaNoEstado(nome, codigo.replace(variante, '')).length === 0)
            .map(([nome]) => nome)
        expect(naoAcusados).toEqual([])
    })
})

describe('#362: chips da agenda sem opacidade no chip inteiro', () => {
    /** Classes sem variante com `opacity-` (o `data-[dragging]:opacity-50` do arrasto é estado de passagem). */
    const opacidadeFixa = (classes: string) => classes.split(/\s+/).filter((c) => /^opacity-/.test(c))

    it('ChipDaAgenda_ConcluidoOuPausado_SemOpacidadeFixa', () => {
        const achados: string[] = []
        for (const arquivo of ['/src/features/agenda/LinhaDoTempo.tsx', '/src/features/agenda/PlanoDaSemana.tsx'])
            for (const [, , classes] of fonte(arquivo).matchAll(/(['"`])([^'"`\n]*)\1/g))
                if (opacidadeFixa(classes!).length) achados.push(`${arquivo}: ${classes}`)
        expect(achados).toEqual([])
    })

    it('Varredura_OpacidadeFixa_AcusaAClasseAntigaEIgnoraAVariante', () => {
        expect(opacidadeFixa('border-verde opacity-60')).toEqual(['opacity-60'])
        expect(opacidadeFixa('data-[dragging]:opacity-50 border-linha')).toEqual([])
    })

    it.each(COMBINACOES)(
        'ChipDaAgenda_ConcluidoOuPausado_%o_TextoAoMenos4v5EmRepousoESobOPonteiro',
        ({ tema, couro }) => {
            // O chip fica no cartão (`bg-superficie`) e, sob o ponteiro, no trilho; o título é `tinta`, e a marca
            // "pausado ·" e a estimativa são `text-suave` em repouso e `text-tinta/80` sob o ponteiro.
            const v = variaveis(tema, couro)
            const [tinta, suave, superficie, trilho] = [
                v['--tinta']!,
                v['--suave']!,
                v['--superficie']!,
                v['--trilho']!,
            ]
            expect(contraste(tinta, superficie)).toBeGreaterThanOrEqual(4.5)
            expect(contraste(tinta, trilho)).toBeGreaterThanOrEqual(4.5)
            expect(contraste(suave, superficie)).toBeGreaterThanOrEqual(4.5)
            expect(contraste(misturar(tinta, trilho, 0.8), trilho)).toBeGreaterThanOrEqual(4.5)
        },
    )
})
