import { describe, expect, it } from 'vitest'
import { TEXTOS } from './textosLegais'

// Só os fatos objetivos que o produto sustenta (prazos e canal); o conteúdo jurídico é revisão manual (F14-85/86).
const corpo = (tipo: 'termos' | 'privacidade') => TEXTOS[tipo].corpo.replace(/\*\*/g, '')

describe('textos legais: prazos e canal que o produto sustenta', () => {
    it('Privacidade_Retencao_InformaTesteExpurgoBackupETrilha', () => {
        const texto = corpo('privacidade')
        expect(texto).toMatch(/teste dura 30 dias/)
        expect(texto).toMatch(/só leitura por 30 dias/)
        expect(texto).toMatch(/guardada por 14 dias/)
        expect(texto).toMatch(/Trilha de auditoria:\s*12 meses/)
        expect(texto).toContain('contato@acordu.app.br')
    })

    // F20-34: a versão nova diz o que fica de cada sessão (navegador e sistema, abertura, último uso) e por quanto
    // tempo, sem IP, e o que fica do segundo fator.
    it('Privacidade_Versao2_InformaDadosDaSessaoPrazoESegundoFator', () => {
        const texto = corpo('privacidade')
        expect(texto).toMatch(/Sessões abertas:.*o navegador e o sistema do aparelho/)
        expect(texto).toMatch(/quando foi aberta e o último uso/)
        expect(texto).toMatch(/Não guardamos o endereço IP nem o local da sessão/)
        expect(texto).toMatch(/Sessões:.*apagados cerca de 30 dias depois do fim dela/)
        expect(texto).toMatch(/Segundo fator de autenticação:.*o segredo que gera os códigos, guardado cifrado/)
        expect(texto).toMatch(/códigos de recuperação, guardados só em forma cifrada irreversível/)
        expect(texto).toMatch(/Troca de e-mail:.*apagado cerca de 30 dias depois/)
    })

    it('Termos_Prazos_InformaTesteExpurgoEBackup', () => {
        const texto = corpo('termos')
        expect(texto).toMatch(/período de teste de 30 dias/)
        expect(texto).toMatch(/Passados 30 dias desde o início do só leitura/)
        expect(texto).toMatch(/guardadas por 14 dias/)
        expect(texto).toContain('contato@acordu.app.br')
    })
})
