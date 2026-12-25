import { useEffect, useRef, useState } from 'react'
import { ErroApi } from '../api/problema'

/**
 * Leva o foco ao primeiro campo que o servidor recusou (com o texto selecionado, para digitar por cima), e o leitor de
 * tela lê o campo com o erro (F20-61). Devolve o `ref` do `Form`.
 */
export function useFocoNoErro(erro: unknown) {
    const formulario = useRef<HTMLFormElement>(null)
    useEffect(() => {
        if (!(erro instanceof ErroApi) || Object.keys(erro.campos).length === 0) return
        const espera = setTimeout(() => {
            const campo = formulario.current?.querySelector<HTMLInputElement>('input[aria-invalid="true"]')
            campo?.focus()
            campo?.select()
        }, 0)
        return () => clearTimeout(espera)
    }, [erro])
    return formulario
}

/**
 * Se o formulário mostra o campo do código do segundo fator: com o fator ligado (`ligado`) ou, sem saber disso, depois
 * que a API recusou em `codigo`. Uma vez pedido, o campo fica (o erro some no envio seguinte, e o digitado não).
 */
export function usePedeCodigo(erro: unknown, ligado = false): boolean {
    const [pedido, setPedido] = useState(false)
    const recusado = erro instanceof ErroApi && erro.doCampo('codigo') !== undefined
    if (recusado && !pedido) setPedido(true)
    return ligado || pedido || recusado
}
