/**
 * Sessão do SPA (ADR 0007): o access token fica só nesta memória; o refresh mora no cookie HttpOnly e só a API o lê.
 *
 * Renovar entre abas é serializado: duas abas que apresentam o mesmo refresh ao mesmo tempo seriam tratadas como reuso,
 * e a API derrubaria todas as sessões. Por isso:
 * - na aba, chamadas simultâneas a `renovar` compartilham a mesma promessa;
 * - entre abas, a renovação roda sob o Web Lock `acordu-refresh`. Quem espera o lock encontra o cookie já rotacionado
 *   pela aba anterior, e, se ela anunciou um token novo no `BroadcastChannel` durante a espera, usa esse token sem
 *   chamar a API;
 * - falha de rede não é repetida automaticamente (só um 401 encerra a sessão);
 * - a troca de empresa (`trocarSessao`) roda sob o mesmo lock: o servidor revoga o refresh anterior e passa a recusar o
 *   access token anterior (ADR 0020, item 2), então quem recebe esse 401 durante a troca espera por ela e usa o token
 *   novo, em vez de apresentar o refresh já revogado (o que encerraria a sessão).
 */
export interface TokenDeAcesso {
    accessToken: string
    expiraEm: string
}

/**
 * `indisponivel`: a primeira renovação não teve resposta conclusiva (sem rede, 429, erro do servidor). A sessão pode
 * continuar valendo, então o app oferece tentar de novo em vez de mandar para o login.
 */
export type Situacao = 'carregando' | 'anonima' | 'ativa' | 'indisponivel'

/**
 * Por que a sessão mudou: `troca` é outra empresa ou outro usuário, e `encerramento` é o fim de uma sessão que existia
 * (nos dois, o cache inteiro deixa de valer). A primeira carga sai de `carregando` com `inicio`, com ou sem sessão: o
 * app que abre sem sessão não encerrou nada, e as consultas que as telas públicas já fizeram continuam valendo (#222).
 */
export type Motivo = 'inicio' | 'renovacao' | 'troca' | 'encerramento'

export interface EstadoSessao {
    situacao: Situacao
    motivo: Motivo
    /** A mudança chegou de outra aba: quem está nesta não a fez. */
    deOutraAba?: boolean
}

type Mensagem = { tipo: 'token'; token: TokenDeAcesso; troca: boolean } | { tipo: 'encerrada' }

const CANAL = 'acordu-sessao'
const LOCK = 'acordu-refresh'
/** Renova um pouco antes de expirar, e trata como vencido o token a menos disso do fim. */
const ANTECEDENCIA_MS = 60_000

let token: TokenDeAcesso | null = null
let estado: EstadoSessao = { situacao: 'carregando', motivo: 'inicio' }
let emAndamento: Promise<boolean> | null = null
let trocaEmAndamento: Promise<void> | null = null
let temporizador: ReturnType<typeof setTimeout> | undefined
const ouvintes = new Set<() => void>()
const canal: BroadcastChannel | null = typeof BroadcastChannel === 'undefined' ? null : new BroadcastChannel(CANAL)

/** Chamada à API que troca o cookie por um token novo; `null` quando a API responde 401. Definida pelo cliente HTTP. */
export type Renovador = () => Promise<TokenDeAcesso | null>

let renovador: Renovador = async () => null

export function definirRenovador(funcao: Renovador): void {
    renovador = funcao
}

export function tokenAtual(): string | null {
    return token?.accessToken ?? null
}

export function estadoSessao(): EstadoSessao {
    return estado
}

export function assinar(ouvinte: () => void): () => void {
    ouvintes.add(ouvinte)
    return () => ouvintes.delete(ouvinte)
}

function mudar(novo: EstadoSessao): void {
    estado = novo
    ouvintes.forEach((ouvinte) => ouvinte())
}

function expiraEmMs(t: TokenDeAcesso): number {
    return new Date(t.expiraEm).getTime()
}

/** O token acaba em menos de um minuto (ou já acabou), e a próxima requisição deve renovar antes. */
export function tokenVencendo(agora = Date.now()): boolean {
    return token !== null && expiraEmMs(token) - agora < ANTECEDENCIA_MS
}

function agendarRenovacao(): void {
    clearTimeout(temporizador)
    if (!token) return
    const espera = Math.max(expiraEmMs(token) - Date.now() - ANTECEDENCIA_MS, 0)
    // Falha aqui não encerra nada além do que `renovar` já encerra; a próxima requisição tenta de novo.
    temporizador = setTimeout(() => void renovar().catch(() => undefined), espera)
}

/** Conta e empresa do token (`sub` e `tenant_id`), ou `null` se ele não é um JWT legível. */
export function identidadeDoToken(jwt: string | null): string | null {
    const carga = jwt?.split('.')[1]
    if (!carga) return null
    try {
        const base64 = carga.replace(/-/g, '+').replace(/_/g, '/')
        const claims = JSON.parse(atob(base64.padEnd(Math.ceil(base64.length / 4) * 4, '='))) as Record<string, unknown>
        return `${String(claims.sub)}|${String(claims.tenant_id)}`
    } catch {
        return null
    }
}

function guardar(novo: TokenDeAcesso, motivo: Motivo, deOutraAba = false): void {
    const antes = identidadeDoToken(tokenAtual())
    const depois = identidadeDoToken(novo.accessToken)
    token = novo
    agendarRenovacao()
    // O cookie é de todas as abas: uma renovação pode voltar com a empresa que outra aba escolheu, sem que a mensagem
    // dela tenha chegado aqui. É uma troca, feita fora desta aba (#403).
    const trocou = motivo === 'renovacao' && antes !== null && depois !== null && antes !== depois
    mudar({ situacao: 'ativa', motivo: trocou ? 'troca' : motivo, ...((deOutraAba || trocou) && { deOutraAba: true }) })
}

function limpar(): void {
    token = null
    clearTimeout(temporizador)
    mudar({ situacao: 'anonima', motivo: 'encerramento' })
}

/** Primeira carga sem sessão (refresh recusado antes de haver sessão): nada a encerrar nem a avisar às outras abas. */
function ficarAnonima(): void {
    token = null
    clearTimeout(temporizador)
    mudar({ situacao: 'anonima', motivo: 'inicio' })
}

/** Sessão aberta por login, registro, aceite de convite ou troca de empresa: vale também para as outras abas. */
export function abrirSessao(novo: TokenDeAcesso): void {
    guardar(novo, 'troca')
    canal?.postMessage({ tipo: 'token', token: novo, troca: true } satisfies Mensagem)
}

/** Sessão encerrada aqui (logout ou refresh recusado de uma sessão ativa): as outras abas também saem. */
export function encerrarSessao(): void {
    limpar()
    canal?.postMessage({ tipo: 'encerrada' } satisfies Mensagem)
}

async function comLock<T>(tarefa: () => Promise<T>): Promise<T> {
    if (typeof navigator === 'undefined' || !navigator.locks) return tarefa()
    return navigator.locks.request(LOCK, tarefa)
}

/**
 * Pede um access token novo. `true` se a sessão continua ativa; `false` se a API recusou o refresh: a sessão ativa é
 * encerrada (em todas as abas); sem sessão ainda (primeira carga), a aba só fica anônima. Erro de rede propaga, sem
 * encerrar nem repetir.
 */
export function renovar(): Promise<boolean> {
    if (emAndamento) return emAndamento
    const antes = token?.accessToken
    const troca = trocaEmAndamento
    emAndamento = (async () => {
        // Troca de empresa nesta aba: o refresh do cookie vai ser revogado; espera o token novo dela.
        if (troca) await troca.catch(() => undefined)
        return comLock(async () => {
            // Outra aba (ou a troca) renovou enquanto esperávamos o lock e já deixou o token novo.
            if (token && token.accessToken !== antes && !tokenVencendo()) return true
            const novo = await renovador()
            if (!novo) {
                if (estado.situacao === 'ativa') encerrarSessao()
                else ficarAnonima()
                return false
            }
            guardar(novo, estado.situacao === 'ativa' ? 'renovacao' : 'inicio')
            canal?.postMessage({ tipo: 'token', token: novo, troca: false } satisfies Mensagem)
            return true
        })
    })().finally(() => {
        emAndamento = null
    })
    return emAndamento
}

/**
 * Troca a sessão de empresa (ADR 0020, item 1): `tarefa` chama a API e devolve o token novo. Roda sob o lock da
 * renovação, para nenhuma aba apresentar o refresh que a troca revoga; o token que estava vencendo é renovado antes,
 * fora do lock.
 */
export async function trocarSessao(tarefa: () => Promise<TokenDeAcesso>): Promise<void> {
    if (tokenVencendo()) await renovar()
    const troca = comLock(async () => {
        abrirSessao(await tarefa())
    })
    trocaEmAndamento = troca
    try {
        await troca
    } finally {
        if (trocaEmAndamento === troca) trocaEmAndamento = null
    }
}

/** Na primeira carga: tenta recuperar a sessão pelo cookie. Sem cookie válido, fica anônima. */
export async function iniciarSessao(): Promise<void> {
    if (estado.situacao !== 'carregando') return
    try {
        await renovar()
    } catch {
        // Só um 401 diz que não há sessão; qualquer outra falha deixa a dúvida.
        if (estado.situacao === 'carregando') mudar({ situacao: 'indisponivel', motivo: 'inicio' })
    }
}

/** Nova tentativa depois de `indisponivel` (botão "Tentar de novo"). Resolve com o estado ao fim. */
export async function tentarDeNovo(): Promise<EstadoSessao> {
    if (estado.situacao === 'indisponivel') {
        mudar({ situacao: 'carregando', motivo: 'inicio' })
        await iniciarSessao()
    }
    return estado
}

/** Resolve quando a sessão deixa de estar carregando. */
export function aguardarSessao(): Promise<EstadoSessao> {
    if (estado.situacao !== 'carregando') return Promise.resolve(estado)
    return new Promise((resolver) => {
        const cancelar = assinar(() => {
            if (estado.situacao === 'carregando') return
            cancelar()
            resolver(estado)
        })
    })
}

canal?.addEventListener('message', (evento: MessageEvent<Mensagem>) => {
    const mensagem = evento.data
    if (mensagem.tipo === 'encerrada') {
        // Só uma sessão ativa se encerra; a aba que ainda carregava (ou ficou indisponível) só fica anônima.
        if (estado.situacao === 'ativa') limpar()
        else if (estado.situacao !== 'anonima') ficarAnonima()
        return
    }
    guardar(mensagem.token, mensagem.troca ? 'troca' : estado.situacao === 'ativa' ? 'renovacao' : 'inicio', true)
})

/** Só para testes: volta ao estado inicial. */
export function reiniciarParaTestes(): void {
    token = null
    emAndamento = null
    trocaEmAndamento = null
    clearTimeout(temporizador)
    estado = { situacao: 'carregando', motivo: 'inicio' }
    ouvintes.clear()
}
