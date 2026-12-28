import { act, fireEvent, waitFor } from '@testing-library/react'
import type { UserEvent } from '@testing-library/user-event'
import { expect } from 'vitest'
import { json, type Chamada } from './app'

/**
 * Uma rota que só responde quando o teste manda, sempre com erro do servidor: o formulário fica aberto e dá para enviar
 * de novo.
 */
export function rotaPresa() {
    const presas: (() => void)[] = []
    return {
        rota: () =>
            new Promise<Response>((responder) => {
                presas.push(() => responder(json({ status: 500, title: 'Erro' }, 500)))
            }),
        responder: () => act(async () => presas.splice(0).forEach((soltar) => soltar())),
    }
}

/**
 * O formulário do `campo`, já preenchido, manda um pedido por vez (#384): o Enter repetido e o envio repetido no mesmo
 * instante não fazem nada com o pedido no ar, e depois da resposta dá para enviar de novo.
 */
export async function conferirEnvioUnico(
    usuario: UserEvent,
    campo: HTMLElement,
    chamadas: Chamada[],
    [metodo, caminho]: [string, string],
    responder: () => Promise<void>,
) {
    const enviados = () => chamadas.filter((c) => c.metodo === metodo && c.caminho === caminho).length
    const formulario = (campo as HTMLInputElement).form!
    // Numa área de texto o Enter quebra a linha: ali o envio repetido só vem pelo próprio formulário.
    const enviar = () =>
        campo instanceof HTMLTextAreaElement
            ? Promise.resolve(fireEvent.submit(formulario))
            : usuario.type(campo, '{Enter}')

    await enviar()
    await waitFor(() => expect(enviados()).toBe(1))
    await enviar()
    expect(enviados(), 'segundo Enter com o pedido no ar').toBe(1)

    await responder()
    await waitFor(() => expect(formulario.querySelector('button[type="submit"]')).toBeEnabled())
    await act(async () => {
        fireEvent.submit(formulario)
        fireEvent.submit(formulario)
    })
    await waitFor(() => expect(enviados()).toBeGreaterThan(1))
    expect(enviados(), 'dois envios no mesmo instante, depois do erro').toBe(2)
    await responder()
}
