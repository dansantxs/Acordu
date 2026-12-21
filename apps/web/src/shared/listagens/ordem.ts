/**
 * Ordem das listagens no endereço (`?ordem=campo` ou `?ordem=-campo`, convenções §4; design do F19, §1.2). Fica fora de
 * `shared/tabela` porque o `validateSearch` das rotas a usa, e a rota não pode puxar o arquivo da tabela para a
 * entrada (ADR 0019, item 6). O valor é o nome do campo da API (`OrdensDasListagens`); a coluna da tabela pode ter
 * outro id (`cliente` → `clienteNome`), por isso cada listagem dá o mapa coluna → campo.
 */

export type Direcao = 'asc' | 'desc'
export type Ordem = { coluna: string; direcao: Direcao }

/** Campos que a listagem ordena, por id da coluna da tabela. */
export type CamposDaOrdem = Readonly<Record<string, string>>

/**
 * Valor do endereço, se a listagem o aceita; senão, `undefined` (a ordem padrão, fora do endereço, e o valor desconhecido
 * não vai à API: F19-07).
 */
export function lerOrdem(valor: unknown, campos: CamposDaOrdem): string | undefined {
    if (typeof valor !== 'string') return undefined
    const campo = valor.startsWith('-') ? valor.slice(1) : valor
    return Object.values(campos).includes(campo) ? valor : undefined
}

/** Ordem do endereço para a tabela (a coluna marcada); sem ordem, nenhuma coluna marcada (a padrão). */
export function ordemDaTabela(valor: string | undefined, campos: CamposDaOrdem): Ordem | null {
    if (!valor) return null
    const desc = valor.startsWith('-')
    const campo = desc ? valor.slice(1) : valor
    const coluna = Object.keys(campos).find((c) => campos[c] === campo)
    return coluna ? { coluna, direcao: desc ? 'desc' : 'asc' } : null
}

/** Ordem da tabela para o endereço; a padrão (`null`) sai do endereço. */
export function ordemDoEndereco(ordem: Ordem | null, campos: CamposDaOrdem): string | undefined {
    const campo = ordem ? campos[ordem.coluna] : undefined
    if (!ordem || !campo) return undefined
    return ordem.direcao === 'desc' ? `-${campo}` : campo
}
