import createClient, { type Middleware } from 'openapi-fetch'
import { definirRenovador, encerrarSessao, renovar, tokenAtual, tokenVencendo } from '../sessao/sessao'
import type { paths as PathsInterno } from './interno'
import type { paths as PathsPortal } from './portal'
import { BASE_API } from '../config/ambiente'
import { ErroApi, lerProblema } from './problema'
import { encerrarSessaoLink, sessaoLink } from '../sessao/sessaoLink'
import { anunciarRecusaSomenteLeitura, ehRecusaSomenteLeitura } from '../sessao/gravacao'

/**
 * Cliente HTTP central (convenções §4): base `/api/v1`, Bearer do access token em memória (`shared/sessao`) e Problem
 * Details virando `ErroApi`.
 *
 * Rotas com sessão renovam o token antes de enviar, se ele está vencendo, e repetem uma vez depois de um 401 (laptop
 * que dormiu, relógio adiantado). As rotas de `/auth` que abrem ou dispensam sessão ficam fora disso, e também a troca
 * de empresa, que roda sob o lock da renovação e renova antes dele (`trocarSessao`). As demais de `/auth` que pedem
 * sessão (`eu`, o reenvio da confirmação e o "ciente" dos textos legais) renovam. As da conta (`/auth/conta`) pedem
 * sessão e renovam, inclusive as que vierem a existir; as exceções são as duas públicas, dos links da troca de e-mail.
 *
 * Repetir uma escrita é seguro: o 401 de uma rota com sessão sai da conferência do token e da sessão, antes de a ação
 * rodar (ADR 0020, item 2).
 *
 * A repetição só acontece com o token da mesma conta e da mesma empresa com que a requisição saiu: depois de uma troca
 * de empresa (nesta aba ou noutra), o servidor recusa o token anterior (ADR 0020, item 2), e a requisição feita para a
 * empresa anterior falha com `empresa-trocada` em vez de ir para a nova.
 */
const ROTAS_SEM_RENOVACAO =
    /^\/api\/v1\/auth\/(?!eu$|confirmacao-email\/reenvio$|textos\/ciente$|conta(?:$|\/(?!email\/(?:confirmacao|nao-fui-eu)$)))/

// Pela global a cada chamada (e não a capturada na criação), para os testes poderem trocar o fetch.
const buscar = (requisicao: Request) => globalThis.fetch(requisicao)

// Absoluta: o `Request` exige URL completa fora do navegador (testes). Em produção a API fica em outra origem do mesmo
// site (ADR 0010 §3): `VITE_URL_API`.
const base = BASE_API

// Com a API em outra origem, o cookie da sessão (`acordu_refresh`, restrito a `/api/v1/auth`) só vai com `include`; nas
// demais rotas o caminho do cookie já impede que ele seja enviado. Com a mesma origem, `include` equivale a
// `same-origin`.
const credenciais: RequestCredentials = 'include'

const copias = new Map<string, { copia: Request; identidade: string | null }>()

/** Conta e empresa do token (`sub` e `tenant_id`), ou `null` se ele não é um JWT legível. */
export function identidade(token: string | null): string | null {
    const carga = token?.split('.')[1]
    if (!carga) return null
    try {
        const base64 = carga.replace(/-/g, '+').replace(/_/g, '/')
        const claims = JSON.parse(atob(base64.padEnd(Math.ceil(base64.length / 4) * 4, '='))) as Record<string, unknown>
        return `${String(claims.sub)}|${String(claims.tenant_id)}`
    } catch {
        return null
    }
}

/** A requisição saiu para outra empresa (ou outra conta) que não a da sessão de agora: não se repete nesta. */
export function erroEmpresaTrocada() {
    return new ErroApi(409, {
        type: 'https://acordu.app.br/erros/empresa-trocada',
        status: 409,
        detail: 'A empresa ativa mudou antes de esta ação terminar. Confira os dados e, se precisar, faça de novo.',
    })
}

function comToken(requisicao: Request): Request {
    const token = tokenAtual()
    if (token) requisicao.headers.set('Authorization', `Bearer ${token}`)
    return requisicao
}

/** Problem Details da resposta; a recusa por só leitura avisa também a casca, que relê a situação (F14-27). */
async function erroDaResposta(resposta: Response) {
    const erro = await lerProblema(resposta)
    if (ehRecusaSomenteLeitura(erro)) anunciarRecusaSomenteLeitura()
    return erro
}

const autenticacao: Middleware = {
    async onRequest({ request, schemaPath, id }) {
        if (ROTAS_SEM_RENOVACAO.test(schemaPath)) return comToken(request)
        if (tokenVencendo()) await renovar()
        const pronta = comToken(request)
        copias.set(id, { copia: pronta.clone(), identidade: identidade(tokenAtual()) })
        return pronta
    },
    async onResponse({ response, id }) {
        const enviada = copias.get(id)
        copias.delete(id)
        let final = response
        if (response.status === 401 && enviada && tokenAtual()) {
            const { copia, identidade: daRequisicao } = enviada
            // A troca de empresa já terminou: o 401 é do token anterior, e a sessão segue com o novo.
            if (identidade(tokenAtual()) !== daRequisicao) throw erroEmpresaTrocada()
            if (await renovar()) {
                // A renovação esperou uma troca de empresa (nesta aba ou noutra) e voltou com o token da empresa nova.
                if (identidade(tokenAtual()) !== daRequisicao) throw erroEmpresaTrocada()
                final = await buscar(comToken(copia))
                // Recusou o token recém-renovado: o acesso acabou (vínculo revogado, contato inativado).
                if (final.status === 401) encerrarSessao()
            }
        }
        if (!final.ok) throw await erroDaResposta(final)
        return final
    },
    onError({ id }) {
        copias.delete(id)
    },
}

/** Cabeçalho `If-Match` com a versão (`versao` dos DTOs de detalhe), para edições com concorrência otimista. */
export function seVersao(versao: string): { headers: { 'If-Match': string } } {
    return { headers: { 'If-Match': `"${versao}"` } }
}

export const api = createClient<PathsInterno>({ baseUrl: base, fetch: buscar, credentials: credenciais })
api.use(autenticacao)

/** O portal tem cliente próprio, só com as rotas `/api/v1/portal` (estrutura §6). */
export const apiPortal = createClient<PathsPortal>({ baseUrl: base, fetch: buscar, credentials: credenciais })
apiPortal.use(autenticacao)

/**
 * Cliente do portal na sessão por link: o Bearer é o da `sessaoLink`, sem renovar; um 401 encerra a sessão por link
 * (a tela troca para "abra o link de novo").
 */
const autenticacaoLink: Middleware = {
    onRequest({ request }) {
        const atual = sessaoLink()
        if (atual) request.headers.set('Authorization', `Bearer ${atual.accessToken}`)
        return request
    },
    async onResponse({ response }) {
        if (response.status === 401) encerrarSessaoLink('expirado')
        if (!response.ok) throw await erroDaResposta(response)
        return response
    },
}

export const apiLink = createClient<PathsPortal>({ baseUrl: base, fetch: buscar, credentials: credenciais })
apiLink.use(autenticacaoLink)

// O refresh vai sem Bearer (só o cookie) e por fora do middleware: um 401 aqui é a resposta, não motivo para renovar.
definirRenovador(async () => {
    const resposta = await buscar(
        new Request(`${base}api/v1/auth/refresh`, { method: 'POST', credentials: credenciais }),
    )
    if (resposta.status === 401) return null
    if (!resposta.ok) throw await lerProblema(resposta)
    return (await resposta.json()) as { accessToken: string; expiraEm: string }
})
