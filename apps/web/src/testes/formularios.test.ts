import { describe, expect, it } from 'vitest'

/**
 * Todo formulário manda um pedido por vez (#384; convenções §4): o `onSubmit` chega à API pelo `useEnvioUnico`, nunca
 * pelo `mutate`. A chamada direta dentro do `onSubmit` é barrada pelo ESLint (`eslint.config.js`); este teste pega o
 * arquivo que tem formulário e não usa a trava.
 */
const telas = import.meta.glob<string>(['../**/*.tsx', '!../**/*.test.tsx', '!../testes/**', '!../bancada/**'], {
    eager: true,
    query: '?raw',
    import: 'default',
})

describe('formulários', () => {
    it('Formulario_EmQualquerTela_EnviaPeloUseEnvioUnico', () => {
        const comFormulario = Object.entries(telas).filter(([, codigo]) => codigo.includes('onSubmit='))
        expect(comFormulario.length).toBeGreaterThan(30)
        const semTrava = comFormulario
            .filter(([, codigo]) => !codigo.includes('useEnvioUnico('))
            .map(([arquivo]) => arquivo)
        expect(semTrava).toEqual([])
    })
})
