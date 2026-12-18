import { describe, expect, it } from 'vitest'
import { rotuloAcao } from './acoes'

// A frase de cada ação vem da API desde o F19d (D5): os casos de frase estão em tests/fixtures/frases-auditoria.json.
describe('rótulos das ações da trilha no filtro', () => {
    it('recebimento por e-mail (F15-93)', () => {
        expect(rotuloAcao('configuracao.recebimento-email')).toBe('Recebimento por e-mail')
    })

    it('triagem (F15-73 a F15-76, F15-104)', () => {
        expect(rotuloAcao('triagem.descarte')).toBe('E-mail descartado da triagem')
        expect(rotuloAcao('triagem.conversao')).toBe('E-mail da triagem convertido em solicitação')
        expect(rotuloAcao('triagem.juncao')).toBe('E-mail da triagem juntado a uma solicitação')
    })

    it('entrega formal (F17-13)', () => {
        expect(rotuloAcao('entrega.marcacao')).toBe('Arquivo marcado como entrega formal')
        expect(rotuloAcao('entrega.desmarcacao')).toBe('Entrega formal desmarcada')
    })

    it('ação desconhecida cai no código', () => {
        expect(rotuloAcao('algo.novo')).toBe('algo.novo')
    })
})
