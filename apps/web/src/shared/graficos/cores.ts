/**
 * Cores dos gráficos (ADR 0019; convenções §4, "Gráficos"): cada papel aponta para uma variável de
 * `shared/tema/tokens.css`, nunca para uma cor fixa. O `Grafico` lê os valores do documento e os relê quando o tema ou
 * o couro mudam. O contraste de cada papel contra `--superficie` nas seis combinações é conferido por teste (F19-86).
 */
export const PAPEIS = {
    texto: '--tinta',
    eixo: '--suave',
    grade: '--linha',
    fundo: '--superficie',
    serie1: '--acento',
    serie2: '--verde',
    serie3: '--ambar',
    marca80: '--ambar',
    marca100: '--vermelho',
    destaque: '--vermelho',
    // Tom de uma barra só, pela regra de quem chama (o consumo do contrato: âmbar a partir de 80%, vermelho a partir de 100%).
    atencao: '--ambar',
    passou: '--vermelho',
} as const

export type Papel = keyof typeof PAPEIS
export type Cores = Record<Papel, string>

/** Valor atual de cada papel, lido das variáveis do documento (o tema e o couro ficam no `<html>`). */
export function lerCores(raiz: Element = document.documentElement): Cores {
    const estilo = getComputedStyle(raiz)
    const cores = {} as Cores
    for (const [papel, variavel] of Object.entries(PAPEIS) as [Papel, string][])
        cores[papel] = estilo.getPropertyValue(variavel).trim()
    return cores
}

/**
 * Medidas do gráfico tiradas do tema, como as tabelas (F19-85): o raio das barras e da dica é metade do `--raio` dos
 * tokens, e a fonte é a do documento no tamanho do texto pequeno das tabelas (o `text-xs` do Tailwind, 0,75 rem).
 */
export function lerMedidas(raiz: Element = document.documentElement) {
    const estilo = getComputedStyle(raiz)
    const rem = Number.parseFloat(estilo.fontSize) || 16
    return {
        raio: (Number.parseFloat(estilo.getPropertyValue('--raio')) || 0) / 2,
        fonte: { family: estilo.fontFamily, size: rem * 0.75 },
    }
}
