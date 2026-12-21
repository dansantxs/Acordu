import { useState } from 'react'

/**
 * Colunas que a pessoa escolhe em cada listagem (design do F19, §1.2 "Colunas escolhidas"; convenções §4, "tabela de
 * listagem"). A escolha fica no navegador, por listagem e por pessoa (`acordu.colunas.<listagem>.<usuarioId>`), e nunca
 * no endereço (F19-19, F19-20, F19-23, F19-24). Guarda o que foi escondido e o que foi mostrado, não a lista final: id
 * que deixou de existir é ignorado e coluna nova segue o padrão (F19-25). "Mostradas" são as secundárias que a pessoa
 * marcou: aparecem também em tela estreita (F19-26).
 */

export type EscolhaColunas = { ocultas: string[]; mostradas: string[] }

/** Versão do formato guardado; outra versão vale como "nunca escolheu". */
const VERSAO = 1

const PADRAO: EscolhaColunas = { ocultas: [], mostradas: [] }

export function chaveDasColunas(listagem: string, usuarioId: string): string {
    return `acordu.colunas.${listagem}.${usuarioId}`
}

/** Só os ids que a listagem tem e que podem se esconder (a fixa nunca). */
type ColunaDoCatalogo = { id: string; fixa?: boolean }

const ids = (valor: unknown, validos: Set<string>): string[] =>
    Array.isArray(valor) ? [...new Set(valor.filter((v): v is string => typeof v === 'string' && validos.has(v)))] : []

/** Escolha guardada, limpa pelo catálogo de hoje; sem escolha, formato estranho ou outra versão, o padrão. */
export function lerEscolha(chave: string, colunas: ColunaDoCatalogo[]): EscolhaColunas {
    let guardada: unknown
    try {
        guardada = JSON.parse(localStorage.getItem(chave) ?? 'null')
    } catch {
        return PADRAO
    }
    if (!guardada || typeof guardada !== 'object') return PADRAO
    const { versao, ocultas, mostradas } = guardada as Record<string, unknown>
    if (versao !== VERSAO) return PADRAO
    const validos = new Set(colunas.filter((c) => !c.fixa).map((c) => c.id))
    return { ocultas: ids(ocultas, validos), mostradas: ids(mostradas, validos) }
}

function gravar(chave: string, escolha: EscolhaColunas) {
    try {
        if (!escolha.ocultas.length && !escolha.mostradas.length) localStorage.removeItem(chave)
        else localStorage.setItem(chave, JSON.stringify({ versao: VERSAO, ...escolha }))
    } catch {
        // Navegador sem armazenamento (modo privado cheio): a escolha vale só enquanto a tela está aberta.
    }
}

/**
 * Escolha de colunas da listagem para a pessoa: o que a `Tabela` recebe (`ocultas`, `mostradas`, `aoMudarOcultas`,
 * `restaurarColunas`) e as colunas que vão para a exportação (`noArquivo`: as que a pessoa não escondeu, na ordem do
 * catálogo; a que só some por largura vai, porque a escolha é dela e não da tela).
 */
export function useColunasEscolhidas(listagem: string, usuarioId: string, colunas: ColunaDoCatalogo[]) {
    const chave = chaveDasColunas(listagem, usuarioId)
    const [atual, setAtual] = useState(() => ({ chave, escolha: lerEscolha(chave, colunas) }))
    // Outra pessoa no mesmo navegador (troca de sessão sem recarregar): relê a escolha dela (F19-23).
    const escolha = atual.chave === chave ? atual.escolha : lerEscolha(chave, colunas)
    if (atual.chave !== chave) setAtual({ chave, escolha })

    const mudar = (nova: EscolhaColunas) => {
        gravar(chave, nova)
        setAtual({ chave, escolha: nova })
    }
    return {
        ocultas: escolha.ocultas,
        mostradas: escolha.mostradas,
        aoMudarOcultas: (ocultas: string[], mostradas: string[]) => mudar({ ocultas, mostradas }),
        /** Volta às colunas padrão da listagem: apaga a escolha guardada (F19-22). */
        restaurarColunas: () => mudar(PADRAO),
        noArquivo: colunas.filter((c) => c.fixa || !escolha.ocultas.includes(c.id)).map((c) => c.id),
    }
}
