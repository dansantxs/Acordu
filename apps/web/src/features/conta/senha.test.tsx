import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { filaDeAvisos } from '@/shared/avisos/avisos'
import { reiniciarParaTestes } from '@/shared/sessao/sessao'
import { abrir, comContato, comPerfil, json, perfil, type Chamada, type Rotas } from '@/testes/app'

const ERROS = 'https://acordu.app.br/erros/'
const ContatoSenha = 'senha-do-contato-123'

const sessao = (id: string, atual: boolean) => ({
    id,
    navegador: atual ? 'Firefox 133' : 'Chrome 131',
    sistema: atual ? 'Windows' : 'Android 14',
    superficie: 'EQUIPE',
    empresa: 'Prado Consultoria',
    abertaEm: '2026-12-01T12:00:00Z',
    ultimoUsoEm: atual ? '2026-12-23T14:00:00Z' : '2026-12-20T18:30:00Z',
    atual,
})

/** O servidor da troca: a resposta dada e, quando dá certo, as outras sessões saem da lista (F20-02). */
function trocaNoServidor(resposta: () => Response = () => new Response(null, { status: 204 })): Rotas {
    let sessoes = [sessao('s-atual', true), sessao('s-outra', false)]
    return {
        'GET /api/v1/auth/conta/sessoes': () => json(sessoes),
        'POST /api/v1/auth/conta/senha': () => {
            const r = resposta()
            if (r.status === 204) sessoes = sessoes.filter((s) => s.atual)
            return r
        },
    }
}

const daEquipe = (rotas: Rotas = {}) =>
    comPerfil(['tarefa.ver'], {
        'GET /api/v1/notificacoes/preferencias': () => json({ categorias: [] }),
        'GET /api/v1/agenda/assinatura': () => json({ ativa: false, discreta: false, criadaEm: null }),
        ...trocaNoServidor(),
        ...rotas,
    })

const erroDeCampo = (campo: string, mensagem: string) =>
    json(
        {
            type: `${ERROS}validacao`,
            status: 400,
            title: 'Dados inválidos',
            detail: mensagem,
            errors: { [campo]: [mensagem] },
        },
        400,
    )

const trocas = (chamadas: Chamada[]) =>
    chamadas.filter((c) => c.metodo === 'POST' && c.caminho === '/api/v1/auth/conta/senha').map((c) => c.corpo)

const secao = async () => within(await screen.findByRole('region', { name: 'Senha' }))

async function preencher(atual: string, nova: string, repetida = nova) {
    const usuario = userEvent.setup()
    const s = await secao()
    await usuario.type(s.getByLabelText(/^Senha atual/), atual)
    await usuario.type(s.getByLabelText(/^Senha nova/), nova)
    await usuario.type(s.getByLabelText(/^Repita a senha nova/), repetida)
    await usuario.click(s.getByRole('button', { name: 'Trocar senha' }))
    return usuario
}

const linhasDeSessao = async () =>
    within(await screen.findByRole('list', { name: 'Sessões abertas' })).findAllByRole('listitem')

describe('minha conta: senha (F20c)', () => {
    beforeEach(() => {
        reiniciarParaTestes()
        // Os avisos de um teste não podem passar por resultado do seguinte.
        for (const aviso of filaDeAvisos.visibleToasts) filaDeAvisos.close(aviso.key)
    })
    afterEach(() => vi.unstubAllGlobals())

    // F20-01
    it('TrocaDeSenha_SenhaAtualENovaValidas_ChamaARotaAvisaEEsvaziaOsCampos', async () => {
        const chamadas = daEquipe()
        await abrir('/conta')

        await preencher('senha-bem-comprida', 'uma-senha-nova-comprida')

        expect(
            await screen.findByText(
                'Senha trocada. As outras sessões da sua conta foram encerradas; esta continua aberta.',
            ),
        ).toBeInTheDocument()
        expect(trocas(chamadas)).toEqual([{ senhaAtual: 'senha-bem-comprida', senhaNova: 'uma-senha-nova-comprida' }])
        const s = await secao()
        await vi.waitFor(() => expect(s.getByLabelText(/^Senha atual/)).toHaveValue(''))
        expect(s.getByLabelText(/^Senha nova/)).toHaveValue('')
        expect(s.getByLabelText(/^Repita a senha nova/)).toHaveValue('')
        // Esta sessão continua: a tela segue em Minha conta, sem voltar para entrar.
        expect(screen.getByRole('heading', { level: 1, name: 'Minha conta' })).toBeInTheDocument()
    })

    // F20-02
    it('TrocaDeSenha_Concluida_ListaDeSessoesRelidaSoComEsta', async () => {
        daEquipe()
        await abrir('/conta')
        expect(await linhasDeSessao()).toHaveLength(2)

        await preencher('senha-bem-comprida', 'uma-senha-nova-comprida')

        await vi.waitFor(async () => expect(await linhasDeSessao()).toHaveLength(1))
        expect(within((await linhasDeSessao())[0]!).getByText('esta sessão')).toBeInTheDocument()
    })

    // F20-75 (a senha nova cancela a troca de e-mail pendente: some de Minha conta sem recarregar a página)
    it('TrocaDeSenha_ComTrocaDeEmailPendente_ATrocaSomeDeMinhaContaEOTextoAvisa', async () => {
        let pendente: { email: string; expiraEm: string } | null = {
            email: 'novo@exemplo.com',
            expiraEm: '2026-12-25T15:00:00Z',
        }
        daEquipe({
            'GET /api/v1/auth/conta': () => json({ email: perfil.email, emailConfirmado: true, trocaEmail: pendente }),
            'POST /api/v1/auth/conta/senha': () => {
                pendente = null
                return new Response(null, { status: 204 })
            },
        })
        await abrir('/conta')
        const email = within(await screen.findByRole('region', { name: 'E-mail da conta' }))
        expect(await email.findByText(/Troca pendente para/)).toHaveTextContent('Troca pendente para novo@exemplo.com.')
        expect((await secao()).getByText(/Uma troca de e-mail pendente é cancelada\./)).toBeInTheDocument()

        await preencher('senha-bem-comprida', 'uma-senha-nova-comprida')

        await vi.waitFor(() => expect(email.queryByText(/Troca pendente para/)).not.toBeInTheDocument())
        expect(email.queryByRole('button', { name: 'Cancelar a troca' })).not.toBeInTheDocument()
    })

    // F20-03
    it('TrocaDeSenha_SenhaAtualErrada_ErroNoCampoDaSenhaAtual', async () => {
        daEquipe(trocaNoServidor(() => erroDeCampo('senhaAtual', 'Senha atual incorreta.')))
        await abrir('/conta')

        await preencher('senha-errada', 'uma-senha-nova-comprida')

        const campo = (await secao()).getByLabelText(/^Senha atual/)
        await vi.waitFor(() => expect(campo).toHaveAccessibleDescription('Senha atual incorreta.'))
        expect(campo).toHaveAttribute('aria-invalid', 'true')
        expect(screen.queryByText(/^Senha trocada\. As outras sessões/)).not.toBeInTheDocument()
    })

    // F20-04
    it('TrocaDeSenha_ContaBloqueada_AvisaNoCampoEFicaNaTela', async () => {
        const bloqueada = 'Conta bloqueada por tentativas de senha. Tente de novo em alguns minutos.'
        daEquipe(trocaNoServidor(() => erroDeCampo('senhaAtual', bloqueada)))
        await abrir('/conta')

        await preencher('senha-bem-comprida', 'uma-senha-nova-comprida')

        const campo = (await secao()).getByLabelText(/^Senha atual/)
        await vi.waitFor(() => expect(campo).toHaveAccessibleDescription(bloqueada))
        expect(screen.getByRole('heading', { level: 1, name: 'Minha conta' })).toBeInTheDocument()
    })

    // F20-05
    it('TrocaDeSenha_SenhaNovaCurta_MesmoTextoDoCadastroSemChamarARota', async () => {
        const chamadas = daEquipe()
        await abrir('/conta')

        await preencher('senha-bem-comprida', 'curta')

        const campo = (await secao()).getByLabelText(/^Senha nova/)
        await vi.waitFor(() => expect(campo).toHaveAccessibleDescription(/Use pelo menos 10 caracteres\./))
        expect(trocas(chamadas)).toEqual([])
    })

    it('TrocaDeSenha_RepeticaoDiferente_ErroSemChamarARota', async () => {
        const chamadas = daEquipe()
        await abrir('/conta')

        await preencher('senha-bem-comprida', 'uma-senha-nova-comprida', 'outra-coisa-qualquer')

        const campo = (await secao()).getByLabelText(/^Repita a senha nova/)
        await vi.waitFor(() => expect(campo).toHaveAccessibleDescription('As senhas não são iguais.'))
        expect(trocas(chamadas)).toEqual([])
    })

    // F20-06
    it('TrocaDeSenha_NovaIgualAAtual_ErroNoCampoDaSenhaNova', async () => {
        const igual = 'A senha nova precisa ser diferente da atual.'
        daEquipe(trocaNoServidor(() => erroDeCampo('senhaNova', igual)))
        await abrir('/conta')

        await preencher('senha-bem-comprida', 'senha-bem-comprida')

        const campo = (await secao()).getByLabelText(/^Senha nova/)
        await vi.waitFor(() => expect(campo).toHaveAccessibleDescription(new RegExp(igual)))
    })

    // F20-07 (a tela avisa do e-mail; o e-mail é conferido na API)
    it('TrocaDeSenha_Secao_DizQueAsOutrasSessoesCaemEQueChegaUmEmail', async () => {
        daEquipe()
        await abrir('/conta')

        const s = await secao()
        expect(
            s.getByText(/As outras sessões abertas da sua conta, em qualquer empresa ou portal, são encerradas/),
        ).toBeInTheDocument()
        expect(s.getByText(/Você recebe um e-mail avisando da troca\./)).toBeInTheDocument()
    })

    // F20-08
    it('TrocaDeSenha_LimiteDeTentativas_AlertaComAMensagemDoServidor', async () => {
        const limite = 'Muitas tentativas em pouco tempo. Espere um minuto e tente de novo.'
        daEquipe(
            trocaNoServidor(() =>
                json(
                    { type: `${ERROS}limite-requisicoes`, status: 429, title: 'Muitas requisições', detail: limite },
                    429,
                ),
            ),
        )
        await abrir('/conta')

        await preencher('senha-bem-comprida', 'uma-senha-nova-comprida')

        expect(await (await secao()).findByRole('alert')).toHaveTextContent(limite)
    })

    // F20-09
    it('TrocaDeSenha_EmpresaSoLeitura_TrocaComoSempre', async () => {
        const chamadas = daEquipe({
            '/api/v1/auth/eu': () =>
                json({
                    ...perfil,
                    permissoes: ['tarefa.ver'],
                    tenant: { ...perfil.tenant, situacao: 'CANCELADA', somenteLeituraDesde: '2026-12-14T12:00:00Z' },
                }),
        })
        await abrir('/conta')

        const botao = (await secao()).getByRole('button', { name: 'Trocar senha' })
        expect(botao).toBeEnabled()
        expect(botao).not.toHaveAttribute('aria-describedby')
        await preencher('senha-bem-comprida', 'uma-senha-nova-comprida')

        expect(await screen.findByText(/^Senha trocada\. As outras sessões/)).toBeInTheDocument()
        expect(trocas(chamadas)).toHaveLength(1)
    })

    // Foco (convenções §4, Minha conta: o que sai com a ação não deixa o foco no corpo da página)
    it('TrocaDeSenha_Concluida_FocoNaoSePerdeNoCorpoDaPagina', async () => {
        daEquipe()
        await abrir('/conta')

        await preencher('senha-bem-comprida', 'uma-senha-nova-comprida')
        await screen.findByText(/^Senha trocada\. As outras sessões/)
        const s = await secao()
        await vi.waitFor(() => expect(s.getByLabelText(/^Senha atual/)).toHaveValue(''))

        const regiao = screen.getByRole('region', { name: 'Senha' })
        await vi.waitFor(() => expect(regiao).toContainElement(document.activeElement as HTMLElement))
    })

    // F20-03 (depois da recusa, corrige a senha atual e envia de novo)
    it('TrocaDeSenha_CorrigeASenhaAtualDepoisDaRecusa_EnviaDeNovoETroca', async () => {
        let tentativas = 0
        const chamadas = daEquipe(
            trocaNoServidor(() =>
                tentativas++ === 0
                    ? erroDeCampo('senhaAtual', 'Senha atual incorreta.')
                    : new Response(null, { status: 204 }),
            ),
        )
        await abrir('/conta')

        const usuario = await preencher('senha-errada', 'uma-senha-nova-comprida')
        const s = await secao()
        const campo = s.getByLabelText(/^Senha atual/)
        await vi.waitFor(() => expect(campo).toHaveAttribute('aria-invalid', 'true'))
        await usuario.clear(campo)
        await usuario.type(campo, 'senha-bem-comprida')
        await usuario.click(s.getByRole('button', { name: 'Trocar senha' }))

        expect(await screen.findByText(/^Senha trocada\. As outras sessões/)).toBeInTheDocument()
        expect(trocas(chamadas)).toHaveLength(2)
    })
})

describe('portal: senha em Minha conta (F20c)', () => {
    beforeEach(() => {
        reiniciarParaTestes()
        // Os avisos de um teste não podem passar por resultado do seguinte.
        for (const aviso of filaDeAvisos.visibleToasts) filaDeAvisos.close(aviso.key)
    })
    afterEach(() => vi.unstubAllGlobals())

    // F20-40
    it('Portal_TrocaDeSenha_ChamaAMesmaRotaEAvisaQueAsOutrasCaem', async () => {
        const chamadas = comContato(trocaNoServidor())
        await abrir('/portal/conta')

        await preencher(ContatoSenha, 'uma-senha-nova-comprida')

        expect(
            await screen.findByText(
                'Senha trocada. As outras sessões da sua conta foram encerradas; esta continua aberta.',
            ),
        ).toBeInTheDocument()
        expect(trocas(chamadas)).toEqual([{ senhaAtual: ContatoSenha, senhaNova: 'uma-senha-nova-comprida' }])
        await vi.waitFor(async () => expect(await linhasDeSessao()).toHaveLength(1))
        // No portal não há a seção de e-mail: o texto não fala da troca de e-mail (F20-75).
        expect((await secao()).queryByText(/troca de e-mail/)).not.toBeInTheDocument()
    })
})
