import type { MutateOptions, UseMutationResult } from '@tanstack/react-query'
import { useRef } from 'react'

/**
 * Um envio por vez: enquanto um pedido da mutação está no ar, `enviar` não faz nada. O `isPending` do botão não basta: ele
 * só vale depois de o React renderizar, e com ele o `Button` do React Aria vira `type="button"`; sem botão de envio, o Enter
 * de um formulário de um campo só envia de novo. `limpar` é o `reset` da mutação, que também espera o pedido terminar (no
 * meio dele, soltaria o `isPending`). Todo formulário envia por aqui (convenções §4; #384).
 */
export function useEnvioUnico<Resposta, Erro, Dados>(envio: UseMutationResult<Resposta, Erro, Dados>) {
    const enviando = useRef(false)
    return {
        enviar: (dados: Dados, opcoes?: MutateOptions<Resposta, Erro, Dados>) => {
            if (enviando.current) return
            enviando.current = true
            const terminar = () => {
                enviando.current = false
            }
            // O erro fica na mutação, como no `mutate`.
            envio.mutateAsync(dados, opcoes).then(terminar, terminar)
        },
        limpar: () => {
            if (!enviando.current) envio.reset()
        },
    }
}
