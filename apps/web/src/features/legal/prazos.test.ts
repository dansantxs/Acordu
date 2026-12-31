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

    // F22-64: o que a anonimização de um contato apaga, a conta do portal, o que permanece e por quanto tempo, sem confundir
    // com inativar.
    it('Privacidade_Versao3_InformaOQueAAnonimizacaoApagaEOQuePermanece', () => {
        const texto = corpo('privacidade')
        expect(texto).toMatch(/Contato inativado pelo prestador:.*os dados dele continuam guardados/)
        expect(texto).toMatch(/A anonimização não tem volta/)
        expect(texto).toMatch(/O que é apagado na hora: o nome, o e-mail, o telefone e o cargo/)
        // A conta pode seguir no mesmo prestador, pela equipe ou por outro cadastro (F22-26).
        expect(texto).toMatch(/o acesso ao portal por esse cadastro, os convites e os links dele deixam de funcionar/)
        expect(texto).toMatch(/Se tiver, ela continua, sem o acesso ao portal por esse cadastro\./)
        expect(texto).not.toMatch(/acesso a esse prestador|portal desse prestador/)
        expect(texto).toMatch(/A conta que você usava para entrar também é apagada.*se não tiver outro uso no Acordu/)
        expect(texto).toMatch(/O que permanece.*títulos, descrições, mensagens.*os anexos/)
        expect(texto).toMatch(/triagem ficam até a equipe do prestador tratá-los ou por até 30 dias/)
        expect(texto).toMatch(/trilha de auditoria, com o IP.*por até 12 meses, sem mostrar o seu nome/)
        expect(texto).toMatch(/cópias de segurança, por até 14 dias/)
        expect(texto).toMatch(/registro de entrada de cada e-mail recebido, por 7 dias/)
        expect(texto).toMatch(/trilha de auditoria guarda, por 12 meses, quem a fez e quando/)
        expect(texto).toMatch(/por 30 dias, um registro só com identificadores internos/)
        expect(texto).not.toMatch(/Contato excluído/)
    })

    it('Termos_Prazos_InformaTesteExpurgoEBackup', () => {
        const texto = corpo('termos')
        expect(texto).toMatch(/período de teste de 30 dias/)
        expect(texto).toMatch(/Passados 30 dias desde o início do só leitura/)
        expect(texto).toMatch(/guardadas por 14 dias/)
        expect(texto).toContain('contato@acordu.app.br')
    })
})
