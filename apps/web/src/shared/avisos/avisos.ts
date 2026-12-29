import { UNSTABLE_ToastQueue as FilaDeAvisos } from 'react-aria-components'
import { mensagemDeErro } from '../api/mensagens'

/**
 * Avisos passageiros no canto da tela (toasts). O desfazer é a resposta padrão a uma ação reversível: em vez de
 * perguntar "tem certeza?", a ação acontece e o aviso oferece desfazer por alguns segundos.
 */
export interface Aviso {
    texto: string
    tom: 'neutro' | 'erro'
    desfazer?: () => unknown
    /** Próximo passo sugerido (ex.: "Resolver" depois da última tarefa, F11-15). */
    acao?: { rotulo: string; executar: () => unknown }
}

export const filaDeAvisos = new FilaDeAvisos<Aviso>({ maxVisibleToasts: 3 })

/** Os avisos à vista ou esperando a vez: a fila só mostra os primeiros. */
const abertos = new Set<string>()

function enfileirar(aviso: Aviso, timeout?: number): string {
    const chave = filaDeAvisos.add(aviso, { timeout, onClose: () => abertos.delete(chave) })
    abertos.add(chave)
    return chave
}

/** Tira todos os avisos: a sessão mudou, eles falam da anterior, e o "Desfazer" iria com a nova (#403). */
export function fecharAvisos(): void {
    for (const chave of [...abertos]) filaDeAvisos.close(chave)
}

const DURACAO = 5_000
/** Com desfazer, mais tempo para a pessoa reagir. */
const DURACAO_DESFAZER = 8_000

export function avisar(
    texto: string,
    opcoes: {
        desfazer?: () => unknown
        acao?: { rotulo: string; executar: () => unknown }
        /** Fica até a pessoa fechar: para a ação que não dá para encontrar em outro lugar. */
        ateFechar?: boolean
    } = {},
): string {
    return enfileirar(
        { texto, tom: 'neutro', desfazer: opcoes.desfazer, acao: opcoes.acao },
        opcoes.ateFechar ? undefined : opcoes.desfazer || opcoes.acao ? DURACAO_DESFAZER : DURACAO,
    )
}

/** Erro de uma ação que não tem formulário onde mostrar (arrastar, marcar, excluir). Fica até ser fechado. */
export function avisarErro(erro: unknown): string {
    return enfileirar({ texto: mensagemDeErro(erro) ?? 'Não deu para concluir.', tom: 'erro' })
}

/** Como o {@link avisarErro}, com o texto que a tela escreveu para o erro (ex.: a entrega que já foi lida, F17). */
export function avisarFalha(texto: string): string {
    return enfileirar({ texto, tom: 'erro' })
}
