import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { filaDeAvisos } from '@/shared/avisos/avisos'
import { reiniciarParaTestes } from '@/shared/sessao/sessao'
import { abrir, comContato, comPerfil, json, perfil, semSessao, servidor, type Chamada, type Rotas } from '@/testes/app'

const ERROS = 'https://acordu.app.br/erros/'
const NOVO = 'ana.nova@exemplo.com'

/** O servidor da troca: o resumo da conta acompanha o pedido e o cancelamento (F20-10, F20-14). */
function trocaNoServidor(resposta: () => Response = () => new Response(null, { status: 202 })): Rotas {
    let pendente: { email: string; expiraEm: string } | null = null
    return {
        'GET /api/v1/auth/conta': () => json({ email: perfil.email, emailConfirmado: true, trocaEmail: pendente }),
        'POST /api/v1/auth/conta/email': (corpo) => {
            const r = resposta()
            if (r.status === 202)
                pendente = { email: (corpo as { email: string }).email, expiraEm: '2026-12-25T15:00:00Z' }
            return r
        },
        'POST /api/v1/auth/conta/email/cancelamento': () => {
            pendente = null
            return new Response(null, { status: 204 })
        },
    }
}

const daEquipe = (rotas: Rotas = {}, situacao = 'TESTE') =>
    comPerfil(['tarefa.ver'], {
        '/api/v1/auth/eu': () =>
            json({
                ...perfil,
                permissoes: ['tarefa.ver'],
                tenant: {
                    ...perfil.tenant,
                    situacao,
                    somenteLeituraDesde: situacao === 'TESTE' ? null : '2026-12-14T12:00:00Z',
                },
            }),
        'GET /api/v1/notificacoes/preferencias': () => json({ categorias: [] }),
        'GET /api/v1/agenda/assinatura': () => json({ ativa: false, discreta: false, criadaEm: null }),
        'GET /api/v1/auth/conta/sessoes': () => json([]),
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

const pedidos = (chamadas: Chamada[]) =>
    chamadas.filter((c) => c.metodo === 'POST' && c.caminho === '/api/v1/auth/conta/email').map((c) => c.corpo)

const secao = async () => within(await screen.findByRole('region', { name: 'E-mail da conta' }))

async function pedir(email: string, senha: string) {
    const usuario = userEvent.setup()
    const s = await secao()
    await usuario.type(s.getByLabelText(/^E-mail novo/), email)
    await usuario.type(s.getByLabelText(/^Senha/), senha)
    await usuario.click(s.getByRole('button', { name: 'Trocar e-mail' }))
    return usuario
}

describe('minha conta: e-mail da conta (F20d)', () => {
    beforeEach(() => {
        reiniciarParaTestes()
        for (const aviso of filaDeAvisos.visibleToasts) filaDeAvisos.close(aviso.key)
    })
    afterEach(() => vi.unstubAllGlobals())

    // F20-10
    it('TrocaDeEmail_Secao_MostraOEmailAtualEDizQueSoValeDepoisDoLink', async () => {
        daEquipe()
        await abrir('/conta')

        const s = await secao()
        expect(await s.findByText(perfil.email)).toBeInTheDocument()
        expect(s.getByText(/a troca só vale depois que você abrir o link que chega no e-mail novo/)).toBeInTheDocument()
        expect(s.getByText(/As sessões abertas continuam\./)).toBeInTheDocument()
        expect(s.queryByRole('button', { name: 'Cancelar a troca' })).not.toBeInTheDocument()
    })

    // F20-10 (e F20-20: a tela é a mesma tenha o endereço outra conta ou não, porque a resposta é a mesma)
    it('TrocaDeEmail_EmailNovoESenha_ChamaARotaAvisaParaConferirACaixaEMostraAPendente', async () => {
        const chamadas = daEquipe()
        await abrir('/conta')

        await pedir(NOVO, 'senha-bem-comprida')

        expect(
            await screen.findByText(
                `Confira a caixa de ${NOVO}: a troca só vale depois que você abrir o link que enviamos para lá.`,
            ),
        ).toBeInTheDocument()
        expect(pedidos(chamadas)).toEqual([{ email: NOVO, senha: 'senha-bem-comprida' }])
        const s = await secao()
        const pendente = await s.findByText(/Troca pendente para/)
        expect(pendente).toHaveTextContent(`Troca pendente para ${NOVO}. Confira a caixa do novo e-mail`)
        expect(s.getByRole('button', { name: 'Cancelar a troca' })).toBeInTheDocument()
        await vi.waitFor(() => expect(s.getByLabelText(/^E-mail novo/)).toHaveValue(''))
        expect(s.getByLabelText(/^Senha/)).toHaveValue('')
        // Nada muda ainda: o e-mail com que a pessoa entra continua o atual.
        expect(s.getByText(perfil.email)).toBeInTheDocument()
    })

    // Foco (convenções §4): o formulário remonta e leva o botão focado; o foco vai para o título da seção
    it('TrocaDeEmail_Concluida_FocoNoTituloDaSecao', async () => {
        daEquipe()
        await abrir('/conta')

        await pedir(NOVO, 'senha-bem-comprida')
        await screen.findByText(/^Confira a caixa de/)

        const titulo = screen.getByRole('heading', { level: 2, name: 'E-mail da conta' })
        await vi.waitFor(() => expect(document.activeElement).toBe(titulo))
        expect(titulo.className).toMatch(/focus-visible:ring-2/)
        expect(titulo.className).toMatch(/focus-visible:ring-acento/)
    })

    // F20-14
    it('TrocaDeEmail_Cancelar_ChamaARotaTiraAPendenteEFocaOTitulo', async () => {
        const chamadas = daEquipe()
        await abrir('/conta')
        await pedir(NOVO, 'senha-bem-comprida')
        const s = await secao()
        const cancelar = await s.findByRole('button', { name: 'Cancelar a troca' })

        await userEvent.setup().click(cancelar)

        expect(
            await screen.findByText('Troca de e-mail cancelada. O link enviado ao e-mail novo deixou de valer.'),
        ).toBeInTheDocument()
        expect(chamadas.filter((c) => c.caminho === '/api/v1/auth/conta/email/cancelamento')).toHaveLength(1)
        await vi.waitFor(() => expect(s.queryByText(/Troca pendente para/)).not.toBeInTheDocument())
        const titulo = screen.getByRole('heading', { level: 2, name: 'E-mail da conta' })
        await vi.waitFor(() => expect(document.activeElement).toBe(titulo))
    })

    // F20-17
    it('TrocaDeEmail_SenhaErrada_ErroNoCampoDaSenhaSemPendente', async () => {
        daEquipe(trocaNoServidor(() => erroDeCampo('senha', 'Senha incorreta.')))
        await abrir('/conta')

        await pedir(NOVO, 'senha-errada')

        const s = await secao()
        const campo = s.getByLabelText(/^Senha/)
        await vi.waitFor(() => expect(campo).toHaveAccessibleDescription('Senha incorreta.'))
        expect(campo).toHaveAttribute('aria-invalid', 'true')
        expect(s.queryByText(/Troca pendente para/)).not.toBeInTheDocument()
    })

    // F20-18 e F20-19
    it.each([
        ['Este já é o e-mail da sua conta.'],
        ['Use um e-mail que você vai continuar usando: endereços de e-mail temporário (descartável) não são aceitos.'],
    ])('TrocaDeEmail_EmailRecusado_ErroNoCampoDoEmail (%s)', async (mensagem) => {
        daEquipe(trocaNoServidor(() => erroDeCampo('email', mensagem)))
        await abrir('/conta')

        await pedir(NOVO, 'senha-bem-comprida')

        const campo = (await secao()).getByLabelText(/^E-mail novo/)
        await vi.waitFor(() => expect(campo).toHaveAccessibleDescription(mensagem))
        expect(campo).toHaveAttribute('aria-invalid', 'true')
    })

    // F20-18 (formato conferido no navegador, sem chamar a rota)
    it('TrocaDeEmail_EmailSemFormato_ErroSemChamarARota', async () => {
        const chamadas = daEquipe()
        await abrir('/conta')

        await pedir('nao-e-um-email', 'senha-bem-comprida')

        const campo = (await secao()).getByLabelText(/^E-mail novo/)
        await vi.waitFor(() => expect(campo).toHaveAttribute('aria-invalid', 'true'))
        expect(pedidos(chamadas)).toEqual([])
    })

    // F20-24
    it('TrocaDeEmail_EmpresaSoLeitura_PedeComoSempre', async () => {
        const chamadas = daEquipe({}, 'VENCIDA')
        await abrir('/conta')

        const botao = (await secao()).getByRole('button', { name: 'Trocar e-mail' })
        expect(botao).toBeEnabled()
        await pedir(NOVO, 'senha-bem-comprida')

        expect(await screen.findByText(/^Confira a caixa de/)).toBeInTheDocument()
        expect(pedidos(chamadas)).toHaveLength(1)
    })
})

describe('portal: sem troca de e-mail (pergunta 6)', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    it('Portal_MinhaConta_SemASecaoDoEmail', async () => {
        const chamadas = comContato({ 'GET /api/v1/auth/conta/sessoes': () => json([]) })
        await abrir('/portal/conta')

        expect(await screen.findByRole('region', { name: 'Senha' })).toBeInTheDocument()
        expect(screen.queryByRole('region', { name: 'E-mail da conta' })).not.toBeInTheDocument()
        expect(chamadas.filter((c) => c.caminho.startsWith('/api/v1/auth/conta/email'))).toEqual([])
    })
})

describe('links da troca de e-mail (F20d)', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    // F20-12 (D11: a página pede um clique; o token sai da URL)
    it('ConfirmacaoDaTroca_Link_TiraOTokenDaUrlPedeUmCliqueEConfirma', async () => {
        const chamadas = servidor({
            '/api/v1/auth/refresh': semSessao,
            '/api/v1/auth/conta/email/confirmacao': () => new Response(null, { status: 204 }),
        })
        const roteador = await abrir('/conta/email/tok-troca')

        const botao = await screen.findByRole('button', { name: 'Confirmar o novo e-mail' })
        expect(roteador.state.location.pathname).toBe('/conta/email')
        expect(chamadas.filter((c) => c.caminho === '/api/v1/auth/conta/email/confirmacao')).toEqual([])

        await userEvent.setup().click(botao)

        expect(await screen.findByRole('status')).toHaveTextContent(
            'E-mail trocado. A partir de agora, entre no Acordu com este endereço.',
        )
        expect(
            chamadas.filter((c) => c.caminho === '/api/v1/auth/conta/email/confirmacao').map((c) => c.corpo),
        ).toEqual([{ token: 'tok-troca' }])
        await vi.waitFor(() => expect(screen.getByRole('status').parentElement).toBe(document.activeElement))
        expect(screen.getByRole('link', { name: 'Entrar' })).toBeInTheDocument()
    })

    // F20-16
    it('ConfirmacaoDaTroca_LinkQueNaoVale_MesmaMensagemSemOMotivo', async () => {
        servidor({
            '/api/v1/auth/refresh': semSessao,
            '/api/v1/auth/conta/email/confirmacao': () =>
                json({ type: `${ERROS}nao-autenticado`, status: 401, title: 'Não autenticado', detail: 'x' }, 401),
        })
        await abrir('/conta/email/tok-vencido')

        await userEvent.setup().click(await screen.findByRole('button', { name: 'Confirmar o novo e-mail' }))

        expect(await screen.findByRole('alert')).toHaveTextContent(/^Este link de confirmação não vale mais/)
    })

    // F20-14 ("não fui eu" do aviso ao e-mail atual)
    it('NaoFuiEu_Link_PedeUmCliqueECancelaComOCanalDoFornecedor', async () => {
        const chamadas = servidor({
            '/api/v1/auth/refresh': semSessao,
            '/api/v1/auth/conta/email/nao-fui-eu': () => new Response(null, { status: 204 }),
        })
        const roteador = await abrir('/conta/email/nao-fui-eu/tok-aviso')

        const botao = await screen.findByRole('button', { name: 'Cancelar a troca' })
        expect(roteador.state.location.pathname).toBe('/conta/email/nao-fui-eu')
        expect(chamadas.filter((c) => c.caminho === '/api/v1/auth/conta/email/nao-fui-eu')).toEqual([])

        await userEvent.setup().click(botao)

        const resultado = await screen.findByRole('status')
        expect(resultado).toHaveTextContent(/^Troca cancelada: o e-mail da conta continua o mesmo\./)
        expect(resultado).toHaveTextContent(/fale com/)
        expect(resultado.textContent).not.toMatch(/\{\{/)
        expect(chamadas.filter((c) => c.caminho === '/api/v1/auth/conta/email/nao-fui-eu').map((c) => c.corpo)).toEqual(
            [{ token: 'tok-aviso' }],
        )
    })

    // F20-14 (o pedido já acabou)
    it('NaoFuiEu_LinkQueNaoVale_AvisaSemOMotivo', async () => {
        servidor({
            '/api/v1/auth/refresh': semSessao,
            '/api/v1/auth/conta/email/nao-fui-eu': () =>
                json({ type: `${ERROS}nao-autenticado`, status: 401, title: 'Não autenticado', detail: 'x' }, 401),
        })
        await abrir('/conta/email/nao-fui-eu/tok-velho')

        await userEvent.setup().click(await screen.findByRole('button', { name: 'Cancelar a troca' }))

        expect(await screen.findByRole('alert')).toHaveTextContent(/^Este link não vale mais/)
    })
})
