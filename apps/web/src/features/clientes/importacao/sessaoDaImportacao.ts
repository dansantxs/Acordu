import type { Perfil } from '@/shared/sessao/perfil'
import { identidadeDoToken, tokenAtual } from '@/shared/sessao/sessao'

/** Quem confirmou a importação, e em qual empresa: o fim dela pode chegar já com outra sessão. */
export interface DonoDaImportacao {
    usuarioId: string
    empresaId: string
    empresa: string
}

export const donoDe = (perfil: Perfil): DonoDaImportacao => ({
    usuarioId: perfil.usuarioId,
    empresaId: perfil.tenant.id,
    empresa: perfil.tenant.nome,
})

/** De quem é a sessão agora, para quem começou esta importação. */
export function sessaoDeAgora(dono: DonoDaImportacao): 'a mesma' | 'outra empresa' | 'outra pessoa' {
    const token = tokenAtual()
    // Sem sessão, não se sabe quem está na frente da tela.
    if (!token) return 'outra pessoa'
    const atual = identidadeDoToken(token)
    // Token ilegível não diz de quem é; quem decide é a API.
    if (atual === null || atual === `${dono.usuarioId}|${dono.empresaId}`) return 'a mesma'
    return atual.startsWith(`${dono.usuarioId}|`) ? 'outra empresa' : 'outra pessoa'
}
