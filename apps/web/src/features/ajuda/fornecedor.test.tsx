import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { reiniciarParaTestes } from '@/shared/sessao/sessao'
import { abrir, comContato, comPerfil, daquiA, json, semSessao, servidor } from '@/testes/app'

// Outro fornecedor configurado (ADR 0017): o que o F20g escreve segue a configuração, sem nome fixo (F20-73).
vi.mock('@/shared/config/ambiente', async (original) => ({
    ...(await original<typeof import('@/shared/config/ambiente')>()),
    NOME_FORNECEDOR: 'Exemplo Ltda',
    ARTIGO_FORNECEDOR: 'a',
    CONTATO_FORNECEDOR: 'ajuda@exemplo.com',
}))

const SEM_SAIDA = /só a Exemplo Ltda pode desligar o segundo fator/

describe('segundo fator com outro fornecedor (F20g)', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    it('Ajuda_MinhaConta_UsaOFornecedorDaConfiguracao', async () => {
        comPerfil([])
        await abrir('/ajuda')
        const secao = await screen.findByRole('region', { name: 'Minha conta' })
        expect(secao).toHaveTextContent(SEM_SAIDA)
        expect(secao).toHaveTextContent('Se você opera a área da Exemplo Ltda')
        // "o Acordu aberto" (notificações) é o nome do produto, de antes deste marco: só o marcador cru é conferido.
        expect(secao.textContent).not.toContain('{{')
    })

    it('AjudaPortal_MinhaConta_UsaOFornecedorDaConfiguracao', async () => {
        comContato()
        await abrir('/portal/ajuda')
        const secao = await screen.findByRole('region', { name: 'Minha conta' })
        expect(secao).toHaveTextContent(SEM_SAIDA)
        expect(secao.textContent).not.toMatch(/\{\{|Acordu/)
    })

    it('EtapaDoCodigo_SemAplicativoESemCodigos_MandaFalarComOFornecedorDaConfiguracao', async () => {
        servidor({
            '/api/v1/auth/refresh': semSessao,
            'POST /api/v1/auth/login': () => json({ desafio: 'd', expiraEm: daquiA(300_000) }, 202),
        })
        await abrir('/entrar')
        const usuario = userEvent.setup()
        await usuario.type(await screen.findByLabelText('E-mail'), 'ana@exemplo.com')
        await usuario.type(screen.getByLabelText('Senha'), 'senha certa{Enter}')
        const campo = await screen.findByLabelText('Código do aplicativo autenticador')
        const formulario = campo.closest('form')!

        expect(within(formulario).getByText(/^Perdeu o aplicativo e os códigos de recuperação\?/)).toHaveTextContent(
            'fale com a Exemplo Ltda: ajuda@exemplo.com.',
        )
    })
})
