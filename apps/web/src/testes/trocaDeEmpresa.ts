import { waitFor } from '@testing-library/react'
import { filaDeAvisos } from '@/shared/avisos/avisos'
import { tokenAtual } from '@/shared/sessao/sessao'
import { daquiA, json, perfil } from './app'

/** Apoio dos testes de troca de empresa (#403): a Ana está na Prado (t1) e também na Outra Empresa (t2). */
export const OUTRA = 'Outra Empresa'

export const tokenDe = (empresa: string, validade = 3_600_000, pessoa = 'u1') => ({
    accessToken: `cab.${btoa(JSON.stringify({ sub: pessoa, tenant_id: empresa, validade }))}.ass`,
    expiraEm: daquiA(validade),
})

/** `GET /auth/eu` de quem é o token de agora. */
export const euDoToken =
    (mudanca: Partial<Record<keyof typeof perfil, unknown>> = {}) =>
    () => {
        const { sub, tenant_id } = JSON.parse(atob(tokenAtual()!.split('.')[1]!)) as { sub: string; tenant_id: string }
        const tenant = tenant_id === 't1' ? perfil.tenant : { ...perfil.tenant, id: tenant_id, nome: OUTRA }
        return json({ ...perfil, ...mudanca, usuarioId: sub, tenant })
    }

/** O que outra aba manda pelo canal da sessão; volta quando esta aba já recebeu. */
export async function outraAbaManda(
    mensagem:
        { tipo: 'token'; token: { accessToken: string; expiraEm: string }; troca: boolean } | { tipo: 'encerrada' },
) {
    const outraAba = new BroadcastChannel('acordu-sessao')
    outraAba.postMessage(mensagem)
    const esperado = mensagem.tipo === 'token' ? mensagem.token.accessToken : null
    await waitFor(() => {
        if (tokenAtual() !== esperado) throw new Error('A outra aba ainda não foi ouvida.')
    })
    outraAba.close()
}

export const outraAbaTrocaPara = (empresa: string) =>
    outraAbaManda({ tipo: 'token', token: tokenDe(empresa), troca: true })

export const textosDosAvisos = () => filaDeAvisos.visibleToasts.map((t) => t.content.texto)

export function fecharAvisos() {
    for (const t of [...filaDeAvisos.visibleToasts]) filaDeAvisos.close(t.key)
}
