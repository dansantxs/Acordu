import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import type { Consumo, Contrato } from './consultas'
import { Regua } from './Regua'

const contrato = { tipo: 'MENSAL_FIXO' } as Contrato
const consumo = (consumidoMinutos: number) =>
    ({ consumidoMinutos, franquiaMinutos: 1000, ajustesMinutos: 0 }) as unknown as Consumo
const preenchido = () => screen.getByRole('meter', { name: 'Franquia do mês' }).firstElementChild!

describe('Regua (#359)', () => {
    it('Barra_AcimaDeOitentaPorCento_AmbarComContornoAmbarTexto', () => {
        render(<Regua contrato={contrato} consumo={consumo(860)} />)
        expect(preenchido()).toHaveClass('bg-ambar', 'ring-1', 'ring-inset', 'ring-ambar-texto')
    })

    it('Barra_AbaixoDeOitentaPorCento_AcentoSemContorno', () => {
        render(<Regua contrato={contrato} consumo={consumo(500)} />)
        expect(preenchido()).toHaveClass('bg-acento')
        expect(preenchido()).not.toHaveClass('ring-1')
    })

    it('Barra_PassouDaFranquia_VermelhoSemContorno', () => {
        render(<Regua contrato={contrato} consumo={consumo(1100)} />)
        expect(preenchido()).toHaveClass('bg-vermelho')
        expect(preenchido()).not.toHaveClass('ring-1')
    })

    it.each([
        [790, 'bg-acento', false],
        [800, 'bg-ambar', true],
        [1000, 'bg-ambar', true],
        [1001, 'bg-vermelho', false],
    ])('Barra_Limite_%d_CorEContornoCertos', (minutos, cor, contorno) => {
        render(<Regua contrato={contrato} consumo={consumo(minutos)} />)
        expect(preenchido()).toHaveClass(cor)
        expect(preenchido().classList.contains('ring-ambar-texto')).toBe(contorno)
    })

    it('Barra_BancoDeHorasAcimaDeOitentaPorCento_AmbarComContorno', () => {
        const banco = { tipo: 'BANCO_HORAS' } as Contrato
        const k = { ...consumo(100), ajustesMinutos: 0, consumidoAcumuladoMinutos: 900 } as Consumo
        render(<Regua contrato={banco} consumo={k} />)
        expect(screen.getByRole('meter', { name: 'Banco de horas' }).firstElementChild).toHaveClass(
            'bg-ambar',
            'ring-1',
            'ring-inset',
            'ring-ambar-texto',
        )
    })
})
