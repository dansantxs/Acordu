import { describe, expect, it } from 'vitest'
import { AREAS_ACAO, rotuloAcao, rotuloAlvo } from './acoes'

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

    it('troca do contato da solicitação (F23a)', () => {
        expect(rotuloAcao('solicitacao.contato')).toBe('Contato da solicitação')
    })

    it('troca de e-mail da conta (F20d)', () => {
        expect(rotuloAcao('conta.email.pedido')).toBe('Troca de e-mail pedida em Minha conta')
        expect(rotuloAcao('conta.email.confirmacao')).toBe('Troca de e-mail confirmada pelo link')
        expect(rotuloAcao('conta.email.cancelamento')).toBe('Troca de e-mail cancelada')
    })

    it('segundo fator da conta (F20e)', () => {
        expect(rotuloAcao('conta.segundo-fator.ativacao')).toBe('Segundo fator ligado em Minha conta')
        expect(rotuloAcao('conta.segundo-fator.desativacao')).toBe('Segundo fator desligado em Minha conta')
        expect(rotuloAcao('conta.segundo-fator.codigos')).toBe('Códigos de recuperação novos em Minha conta')
        expect(rotuloAcao('conta.segundo-fator.recuperacao')).toBe('Código de recuperação usado')
    })

    it('importação de clientes e contatos: área, ação e alvo (F21-53)', () => {
        expect(AREAS_ACAO.find((a) => a.area === 'Clientes')?.acoes).toEqual([
            ['cliente.importacao', 'Clientes ou contatos importados'],
            ['contato.anonimizacao', 'Contato anonimizado'],
        ])
        expect(rotuloAcao('cliente.importacao')).toBe('Clientes ou contatos importados')
        expect(rotuloAlvo('importacao')).toBe('Importação')
    })

    it('ação desconhecida cai no código', () => {
        expect(rotuloAcao('algo.novo')).toBe('algo.novo')
    })
})
