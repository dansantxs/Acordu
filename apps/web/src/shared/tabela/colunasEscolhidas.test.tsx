import { act, renderHook } from '@testing-library/react'
import { beforeEach, describe, expect, it } from 'vitest'
import { chaveDasColunas, lerEscolha, useColunasEscolhidas } from './colunasEscolhidas'

const COLUNAS = [{ id: 'nome', fixa: true }, { id: 'status' }, { id: 'prazo' }, { id: 'estimativa' }]
const CHAVE = chaveDasColunas('projetos', 'u1')
const guardar = (valor: unknown) => localStorage.setItem(CHAVE, JSON.stringify(valor))

describe('colunas escolhidas (no navegador, por listagem e pessoa)', () => {
    beforeEach(() => localStorage.clear())

    it('LerEscolha_SemNadaGuardado_Padrao', () => {
        expect(lerEscolha(CHAVE, COLUNAS)).toEqual({ ocultas: [], mostradas: [] })
    })

    // F19-25
    it('LerEscolha_ColunaQueDeixouDeExistirOuFixa_IgnoradaEAsValidasFicam', () => {
        guardar({ versao: 1, ocultas: ['saiu', 'status', 'nome', 'status', 3], mostradas: ['estimativa', 'outra'] })
        expect(lerEscolha(CHAVE, COLUNAS)).toEqual({ ocultas: ['status'], mostradas: ['estimativa'] })
    })

    it.each([
        ['outra versão', { versao: 2, ocultas: ['status'], mostradas: [] }],
        ['sem versão', { ocultas: ['status'] }],
        ['lista que não é lista', { versao: 1, ocultas: 'status', mostradas: null }],
    ])('LerEscolha_FormatoEstranho_Padrao (%s)', (_caso, valor) => {
        guardar(valor)
        const escolha = lerEscolha(CHAVE, COLUNAS)
        expect(escolha.ocultas.length + escolha.mostradas.length).toBe(0)
    })

    it('LerEscolha_TextoQueNaoEJson_Padrao', () => {
        localStorage.setItem(CHAVE, '{quebrado')
        expect(lerEscolha(CHAVE, COLUNAS)).toEqual({ ocultas: [], mostradas: [] })
    })

    // F19-20, F19-22
    it('UseColunasEscolhidas_EsconderERestaurar_GuardaNaChaveDaPessoaEApagaAoRestaurar', () => {
        const { result } = renderHook(() => useColunasEscolhidas('projetos', 'u1', COLUNAS))
        expect(result.current.noArquivo).toEqual(['nome', 'status', 'prazo', 'estimativa'])
        act(() => result.current.aoMudarOcultas(['status'], ['estimativa']))
        expect(JSON.parse(localStorage.getItem(CHAVE)!)).toEqual({
            versao: 1,
            ocultas: ['status'],
            mostradas: ['estimativa'],
        })
        // O arquivo leva as colunas que a pessoa não escondeu, na ordem do catálogo.
        expect(result.current.noArquivo).toEqual(['nome', 'prazo', 'estimativa'])
        act(() => result.current.restaurarColunas())
        expect(localStorage.getItem(CHAVE)).toBeNull()
        expect(result.current.ocultas).toEqual([])
    })

    // F19-23
    it('UseColunasEscolhidas_OutraPessoaNoMesmoNavegador_LeAEscolhaDelaEAPrimeiraNaoMuda', () => {
        guardar({ versao: 1, ocultas: ['status'], mostradas: [] })
        const { result, rerender } = renderHook(({ usuario }) => useColunasEscolhidas('projetos', usuario, COLUNAS), {
            initialProps: { usuario: 'u1' },
        })
        expect(result.current.ocultas).toEqual(['status'])
        rerender({ usuario: 'u2' })
        expect(result.current.ocultas).toEqual([])
        act(() => result.current.aoMudarOcultas(['prazo'], []))
        expect(JSON.parse(localStorage.getItem(chaveDasColunas('projetos', 'u2'))!).ocultas).toEqual(['prazo'])
        expect(JSON.parse(localStorage.getItem(CHAVE)!).ocultas).toEqual(['status'])
    })
})
