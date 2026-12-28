import { afterEach, beforeEach, vi } from 'vitest'

/**
 * Fixa a data dos testes do arquivo (ou do `describe`) em `instante` (#386), para o resultado não depender do dia nem da
 * hora em que a suíte roda: "há 1 h" vira "ontem" depois da meia-noite, e "31/10" ganha o ano quando ele vira. Só o
 * `Date` é simulado, e ele segue andando; os temporizadores são os reais. Dado com hora relativa (`daquiA`) tem de ser
 * montado dentro do teste, e não na carga do arquivo.
 */
export function comRelogioEm(instante: string) {
    beforeEach(() => {
        vi.useFakeTimers({ toFake: ['Date'], shouldAdvanceTime: true, now: new Date(instante) })
    })
    afterEach(() => {
        vi.useRealTimers()
    })
}
