import { useSyncExternalStore } from 'react'
import type { Perfil } from './perfil'
import { assinar, identidadeDoToken, tokenAtual } from './sessao'

/** `null` sem sessão; `''` se o token não diz de quem é. */
const sessaoDeAgora = () => {
    const token = tokenAtual()
    return token && (identidadeDoToken(token) ?? '')
}

/**
 * O perfil carregado é o da sessão de agora? Entre a troca de empresa e a chegada do perfil novo, não: a tela da empresa
 * anterior sai na hora, com tudo o que foi digitado nela, porque dali um "Salvar" iria com a sessão da nova (#403). Sem
 * sessão, idem, no caminho para o login. Token que não se lê não diz de quem é, e a tela fica.
 */
export function useEhDaSessao(perfil: Perfil): boolean {
    const atual = useSyncExternalStore(assinar, sessaoDeAgora)
    return atual === '' || atual === identidadeDoPerfil(perfil)
}

/** Conta e empresa do perfil, no formato da `identidadeDoToken`. É a `key` das cascas: outra empresa, outra tela. */
export const identidadeDoPerfil = (perfil: Perfil) => `${perfil.usuarioId}|${perfil.tenant.id}`
