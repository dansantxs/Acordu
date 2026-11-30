import { describe, expect, it } from 'vitest'
import { faleComOFornecedor, fornecedorDe, textoDoFornecedor } from './fornecedor'

const MODELO =
    '{{A fornecedor}} convidou; fale com {{a fornecedor}}, peça {{à fornecedor}}, área {{da fornecedor}}, ' +
    '{{na fornecedor}}, {{pela fornecedor}}; {{fornecedor}}.'

// ADR 0017: o nome do fornecedor nos textos vem do build, com o artigo configurado, como na API (OpcoesFornecedor).
describe('fornecedor nos textos', () => {
    it('Texto_SemConfiguracao_AcorduNoMasculino', () => {
        expect(textoDoFornecedor(MODELO, fornecedorDe())).toBe(
            'O Acordu convidou; fale com o Acordu, peça ao Acordu, área do Acordu, no Acordu, pelo Acordu; Acordu.',
        )
    })

    it('Texto_ArtigoFeminino_FormasDoModelo', () => {
        expect(textoDoFornecedor(MODELO, fornecedorDe('Exemplo', 'a'))).toBe(
            'A Exemplo convidou; fale com a Exemplo, peça à Exemplo, área da Exemplo, na Exemplo, pela Exemplo; Exemplo.',
        )
    })

    it('Texto_ArtigoMasculino_TrocaAsContracoes', () => {
        expect(textoDoFornecedor(MODELO, fornecedorDe(' Grupo Exemplo ', 'O'))).toBe(
            'O Grupo Exemplo convidou; fale com o Grupo Exemplo, peça ao Grupo Exemplo, área do Grupo Exemplo, ' +
                'no Grupo Exemplo, pelo Grupo Exemplo; Grupo Exemplo.',
        )
    })

    it('Texto_SemArtigo_SoAPreposicao', () => {
        expect(textoDoFornecedor(MODELO, fornecedorDe('Exemplo Ltda', 'nenhum'))).toBe(
            'Exemplo Ltda convidou; fale com Exemplo Ltda, peça a Exemplo Ltda, área de Exemplo Ltda, em Exemplo Ltda, ' +
                'por Exemplo Ltda; Exemplo Ltda.',
        )
    })

    it('Texto_ArtigoInvalido_ONoPadrao', () => {
        expect(fornecedorDe('Exemplo', 'os').artigo).toBe('o')
    })

    it('Texto_MarcadorDesconhecido_Falha', () => {
        expect(() => textoDoFornecedor('fale {{com fornecedor}}')).toThrow('{{com fornecedor}}')
    })

    it('FaleComOFornecedor_ComESemCanal', () => {
        expect(faleComOFornecedor(fornecedorDe('Exemplo', 'o', ' contato@exemplo.com '))).toBe(
            'fale com o Exemplo: contato@exemplo.com',
        )
        expect(faleComOFornecedor(fornecedorDe('Exemplo', 'o', '  '))).toBe('fale com o Exemplo')
    })
})
