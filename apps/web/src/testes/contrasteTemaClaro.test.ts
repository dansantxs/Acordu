/// <reference types="node" />
import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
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
