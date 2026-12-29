import { erroEmpresaTrocada, identidade } from '@/shared/api/cliente'
import { filaDeAvisos } from '@/shared/avisos/avisos'
import type { Perfil } from '@/shared/sessao/perfil'
import { assinar, estadoSessao, tokenAtual } from '@/shared/sessao/sessao'

/** Quem conferiu o arquivo, e em qual empresa: a prévia só vale para as duas. */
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

type SessaoDeAgora = 'a mesma' | 'outra empresa' | 'outra pessoa'

function comparar(token: string | null, dono: DonoDaImportacao): SessaoDeAgora {
    // Sem sessão, não se sabe quem está na frente da tela.
    if (!token) return 'outra pessoa'
    const atual = identidade(token)
    // Token ilegível não diz de quem é; quem decide é a API.
    if (atual === null || atual === `${dono.usuarioId}|${dono.empresaId}`) return 'a mesma'
    return atual.startsWith(`${dono.usuarioId}|`) ? 'outra empresa' : 'outra pessoa'
}

/** De quem é a sessão agora, para quem começou esta importação. */
export const sessaoDeAgora = (dono: DonoDaImportacao) => comparar(tokenAtual(), dono)

/**
 * O `fetch` da prévia e da confirmação: o arquivo só sai com o token da empresa em que foi conferido. O cliente HTTP lê o
 * token na hora de enviar, depois de uma renovação que pode esperar a troca de empresa; sem isto, a carteira de uma
 * entraria na outra. A repetição depois de um `401` ele já compara (`shared/api/cliente.ts`).
 */
export const enviarSoPara = (dono: DonoDaImportacao) => (requisicao: Request) => {
    const token = requisicao.headers.get('Authorization')?.replace(/^Bearer /, '') ?? null
    // Sem token, a API responde 401 e o app segue para o login.
    if (token && comparar(token, dono) !== 'a mesma') return Promise.reject(erroEmpresaTrocada())
    return globalThis.fetch(requisicao)
}

/** Chama `aoMudar` na hora em que a sessão muda de empresa ou de pessoa, ou acaba, nesta aba ou em outra. */
export const aoMudarDeSessao = (aoMudar: () => void) =>
    assinar(() => {
        const { motivo } = estadoSessao()
        if (motivo === 'troca' || motivo === 'encerramento') aoMudar()
    })

/** O aviso fala de uma empresa (e pode levar o arquivo dela): sai da tela quando a sessão muda. */
export function fecharAoMudarDeSessao(aviso: string): void {
    const parar = aoMudarDeSessao(() => {
        parar()
        filaDeAvisos.close(aviso)
    })
}
