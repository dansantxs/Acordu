import { useQueryClient } from '@tanstack/react-query'
import { mensagemDeErro } from '@/shared/api/mensagens'
import { ErroApi } from '@/shared/api/problema'
import { avisarErro, avisarFalha } from '@/shared/avisos/avisos'
import { consultaCliente } from './consultas'

const MUDOU =
    'Este cadastro mudou desde que você abriu a tela, que já mostra os dados de agora. Confira e tente de novo.'
const MUDOU_NO_FORMULARIO =
    'Este cadastro mudou desde que você abriu a janela. O formulário continua como você deixou: se salvar de novo, todos os campos dele substituem o que foi gravado.'

export const ehConflito = (erro: unknown) =>
    erro instanceof ErroApi && erro.status === 409 && erro.tipo === 'conflito-versao'

/**
 * Relê a ficha quando a versão do cliente divergiu, para tentar de novo com a de agora. No `onError`, a mutação espera a
 * promessa: o erro só aparece, e o botão só volta, com a versão nova na tela.
 */
export function useReleituraNoConflito(clienteId: string | undefined) {
    const consultas = useQueryClient()
    return async (erro: unknown) => {
        if (clienteId && ehConflito(erro))
            await consultas.invalidateQueries({ queryKey: consultaCliente(clienteId).queryKey })
    }
}

/** A mensagem da API manda recarregar; aqui a tela já releu. */
export function mensagemNaFicha(erro: unknown, formulario = false): string | null {
    if (!ehConflito(erro)) return mensagemDeErro(erro)
    return formulario ? MUDOU_NO_FORMULARIO : MUDOU
}

/** Como o `avisarErro`, para as ações da ficha sem janela. */
export function avisarErroNaFicha(erro: unknown): void {
    if (ehConflito(erro)) avisarFalha(MUDOU)
    else avisarErro(erro)
}
