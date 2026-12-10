import { describe, expect, it } from 'vitest'
import { fraseAuditoria, rotuloAcao, type Registro } from './acoes'

const registro = (acao: string, dados: unknown) =>
    ({
        id: '01',
        ocorridoEm: '2026-11-26T13:00:00Z',
        acao,
        usuario: null,
        alvoTipo: 'empresa',
        alvoId: 't1',
        dados,
        ip: null,
    }) as unknown as Registro

describe('trilha do recebimento por e-mail (F15-93)', () => {
    it('tem rótulo no filtro', () => {
        expect(rotuloAcao('configuracao.recebimento-email')).toBe('Recebimento por e-mail')
    })

    it('diz se ligou ou desligou pelo depois', () => {
        const ligou = registro('configuracao.recebimento-email', {
            antes: { recebimentoEmail: false },
            depois: { recebimentoEmail: true },
        })
        const desligou = registro('configuracao.recebimento-email', {
            antes: { recebimentoEmail: true },
            depois: { recebimentoEmail: false },
        })

        expect(fraseAuditoria(ligou, new Map())).toBe('ligou o recebimento por e-mail')
        expect(fraseAuditoria(desligou, new Map())).toBe('desligou o recebimento por e-mail')
    })
})

describe('trilha do descarte da triagem (F15-76)', () => {
    it('tem rótulo no filtro', () => {
        expect(rotuloAcao('triagem.descarte')).toBe('E-mail descartado da triagem')
    })

    it('diz o motivo do item, sem o remetente', () => {
        const descarte = registro('triagem.descarte', { motivo: 'DESCONHECIDO' })

        expect(fraseAuditoria(descarte, new Map())).toBe('descartou um e-mail da triagem (remetente desconhecido)')
        expect(fraseAuditoria(registro('triagem.descarte', {}), new Map())).toBe('descartou um e-mail da triagem')
    })
})

describe('trilha da conversão da triagem (F15-73, F15-74)', () => {
    it('tem rótulo no filtro', () => {
        expect(rotuloAcao('triagem.conversao')).toBe('E-mail da triagem convertido em solicitação')
    })

    it('diz se o remetente virou contato, sem o remetente', () => {
        const cadastrando = registro('triagem.conversao', { motivo: 'DESCONHECIDO', contatoCadastrado: true })
        const comContato = registro('triagem.conversao', { motivo: 'DESCONHECIDO', contatoCadastrado: false })

        expect(fraseAuditoria(cadastrando, new Map())).toBe(
            'converteu um e-mail da triagem em solicitação, cadastrando o remetente como contato',
        )
        expect(fraseAuditoria(comContato, new Map())).toBe('converteu um e-mail da triagem em solicitação')
    })
})

describe('trilha da junção da triagem (F15-75, F15-104)', () => {
    it('tem rótulo no filtro', () => {
        expect(rotuloAcao('triagem.juncao')).toBe('E-mail da triagem juntado a uma solicitação')
    })

    it('diz o que foi feito, sem o remetente nem o texto', () => {
        const juncao = registro('triagem.juncao', {
            motivo: 'DESCONHECIDO',
            solicitacaoId: 's1',
            interacaoId: 'i1',
            contatoId: 'k1',
        })

        expect(fraseAuditoria(juncao, new Map())).toBe('juntou um e-mail da triagem a uma solicitação')
    })
})

describe('trilha da entrega formal (F17-13)', () => {
    it('tem rótulo no filtro', () => {
        expect(rotuloAcao('entrega.marcacao')).toBe('Arquivo marcado como entrega formal')
        expect(rotuloAcao('entrega.desmarcacao')).toBe('Entrega formal desmarcada')
    })

    it('diz o que mudou, sem o nome do arquivo', () => {
        const dados = { anexoId: 'a1', interacaoId: 'i1' }

        expect(fraseAuditoria(registro('entrega.marcacao', dados), new Map())).toBe(
            'marcou um arquivo da conversa como entrega formal',
        )
        expect(fraseAuditoria(registro('entrega.desmarcacao', dados), new Map())).toBe(
            'desmarcou a entrega formal de um arquivo da conversa',
        )
    })
})
