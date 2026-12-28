import { act, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { FORNECEDOR } from '@/shared/config/fornecedor'
import { reiniciarParaTestes } from '@/shared/sessao/sessao'
import { abrirSessaoOperacao, reiniciarSessaoOperacaoParaTestes, sessaoOperacao } from '@/shared/sessao/sessaoOperacao'
import { abrir, daquiA, json, semSessao, servidor, type Rotas } from '@/testes/app'

// Spec do F20, área de operação (F20h): a etapa do código na entrada (F20-62 a F20-64) e o desligamento (F20-65, F20-66).

const TOKEN = 'token-de-operacao'
const SESSAO = '/api/v1/operacao/sessao'
const CODIGO = '/api/v1/operacao/sessao/codigo'
const DESLIGAMENTO = '/api/v1/operacao/contas/segundo-fator/desligamento'
const RECUSA = 'Não deu para entrar. Confira os dados e tente de novo.'

const naoEncontrado = () =>
    new Response(JSON.stringify({ type: 'https://acordu.app.br/erros/nao-encontrado', status: 404, title: 'x' }), {
        status: 404,
        headers: { 'content-type': 'application/problem+json' },
    })

const recusaNoEmail = (mensagem: string) =>
    new Response(
        JSON.stringify({ type: 'https://acordu.app.br/erros/validacao', status: 400, errors: { email: [mensagem] } }),
        { status: 400, headers: { 'content-type': 'application/problem+json' } },
    )

const api = (rotas: Rotas = {}) =>
    servidor({
        '/api/v1/auth/refresh': semSessao,
        [`POST ${SESSAO}`]: () => json({ desafio: 'desafio-1', expiraEm: daquiA(5 * 60_000) }),
        '/api/v1/operacao/empresas': () => json({ itens: [], pagina: 1, tamanhoPagina: 25, total: 0 }),
        ...rotas,
    })

const sessaoAberta = () => json({ accessToken: TOKEN, expiraEm: daquiA(30 * 60_000), tipo: 'OPERACAO' })

/** Uma resposta que só chega quando o teste solta. */
function presa(resposta: () => Response) {
    let soltar = () => {}
    const espera = new Promise<void>((resolver) => {
        soltar = resolver
    })
    return { rota: () => espera.then(resposta), soltar: () => soltar() }
}

async function ateOCodigo() {
    const usuario = userEvent.setup()
    const roteador = await abrir('/operacao')
    await usuario.type(await screen.findByLabelText('E-mail'), 'operacao@fornecedor.com.br')
    await usuario.type(screen.getByLabelText('Senha', { exact: true }), 'umasenhaboa')
    await usuario.click(screen.getByRole('button', { name: 'Entrar' }))
    return { usuario, roteador, codigo: await screen.findByLabelText('Código do aplicativo autenticador') }
}

describe('segundo fator na área de operação', () => {
    beforeEach(() => {
        reiniciarParaTestes()
        reiniciarSessaoOperacaoParaTestes()
    })
    afterEach(() => vi.unstubAllGlobals())

    describe('entrada em duas etapas', () => {
        it('Entrada_SenhaCerta_PedeOCodigoComOFocoSemAbrirASessao', async () => {
            const chamadas = api()
            const { codigo } = await ateOCodigo()
            expect(codigo).toHaveFocus()
            expect(codigo).toHaveAttribute('autocomplete', 'one-time-code')
            expect(screen.queryByLabelText('Senha', { exact: true })).not.toBeInTheDocument()
            expect(sessaoOperacao()).toBeNull()
            expect(chamadas.some((c) => c.caminho === CODIGO)).toBe(false)
        })

        it('Codigo_Certo_MandaODesafioEAbreASessao', async () => {
            const chamadas = api({ [`POST ${CODIGO}`]: sessaoAberta })
            const { usuario, roteador, codigo } = await ateOCodigo()
            await usuario.type(codigo, '123456{Enter}')
            expect(await screen.findByRole('heading', { name: 'Empresas' })).toBeInTheDocument()
            expect(roteador.state.location.pathname).toBe('/operacao/empresas')
            expect(chamadas.find((c) => c.caminho === CODIGO)?.corpo).toEqual({
                desafio: 'desafio-1',
                codigo: '123456',
            })
            expect(sessaoOperacao()?.accessToken).toBe(TOKEN)
        })

        it('Codigo_DeRecuperacao_VaiNoMesmoCampo', async () => {
            const chamadas = api({ [`POST ${CODIGO}`]: sessaoAberta })
            const { usuario } = await ateOCodigo()
            await usuario.click(screen.getByRole('button', { name: 'Usar um código de recuperação' }))
            await usuario.type(screen.getByLabelText('Código de recuperação'), 'ABCD-EFGH-JKMN{Enter}')
            await screen.findByRole('heading', { name: 'Empresas' })
            expect(chamadas.find((c) => c.caminho === CODIGO)?.corpo).toMatchObject({ codigo: 'ABCD-EFGH-JKMN' })
        })

        it('Recusa_NaSenhaENoCodigo_MesmaMensagemEOFocoVoltaAoCodigo', async () => {
            let recusar = true
            api({
                [`POST ${SESSAO}`]: () =>
                    recusar ? naoEncontrado() : json({ desafio: 'desafio-1', expiraEm: daquiA(5 * 60_000) }),
                [`POST ${CODIGO}`]: naoEncontrado,
            })
            const usuario = userEvent.setup()
            await abrir('/operacao')
            await usuario.type(await screen.findByLabelText('E-mail'), 'operacao@fornecedor.com.br')
            await usuario.type(screen.getByLabelText('Senha', { exact: true }), 'umasenhaboa')
            await usuario.click(screen.getByRole('button', { name: 'Entrar' }))
            expect(await screen.findByRole('alert')).toHaveTextContent(RECUSA)

            recusar = false
            await usuario.click(screen.getByRole('button', { name: 'Entrar' }))
            const codigo = await screen.findByLabelText('Código do aplicativo autenticador')
            await usuario.type(codigo, '000000')
            await usuario.click(screen.getByRole('button', { name: 'Entrar' }))
            expect(await screen.findByRole('alert')).toHaveTextContent(RECUSA)
            await waitFor(() => expect(codigo).toHaveFocus())
            expect(sessaoOperacao()).toBeNull()
        })

        // F20-64: a exigência é dita a todos, antes de digitar, e nunca como resposta a uma conta.
        it('Entrada_DizQueOSegundoFatorEObrigatorioAntesDeQualquerConta', async () => {
            api({ [`POST ${SESSAO}`]: naoEncontrado })
            const usuario = userEvent.setup()
            await abrir('/operacao')
            const aviso = /é preciso ter o segundo fator ligado na conta/
            expect(await screen.findByText(aviso)).toBeInTheDocument()
            await usuario.type(screen.getByLabelText('E-mail'), 'ana@exemplo.com')
            await usuario.type(screen.getByLabelText('Senha', { exact: true }), 'qualquercoisa')
            await usuario.click(screen.getByRole('button', { name: 'Entrar' }))
            const recusa = await screen.findByRole('alert')
            expect(recusa).toHaveTextContent(RECUSA)
            expect(recusa).not.toHaveTextContent(/segundo fator/i)
        })

        it('Voltar_TrazOEmailEPedeASenhaDeNovo', async () => {
            api()
            const { usuario } = await ateOCodigo()
            await usuario.click(screen.getByRole('button', { name: 'Voltar' }))
            expect(await screen.findByLabelText('E-mail')).toHaveValue('operacao@fornecedor.com.br')
            const senha = screen.getByLabelText('Senha', { exact: true })
            expect(senha).toHaveValue('')
            expect(senha).toHaveFocus()
        })

        it('Codigo_EnterRepetidoDuranteOEnvio_MandaUmPedidoSo', async () => {
            const resposta = presa(sessaoAberta)
            const chamadas = api({ [`POST ${CODIGO}`]: resposta.rota })
            const { usuario, codigo } = await ateOCodigo()
            await usuario.type(codigo, '123456{Enter}{Enter}')
            await act(async () => resposta.soltar())
            await screen.findByRole('heading', { name: 'Empresas' })
            expect(chamadas.filter((c) => c.caminho === CODIGO)).toHaveLength(1)
        })
    })

    describe('desafio e falha de rede na entrada', () => {
        const semRede = () => {
            throw new TypeError('Failed to fetch')
        }

        it('Desafio_SoNaMemoria_NaoVaiAoArmazenamentoNemAoEndereco', async () => {
            api()
            const { roteador } = await ateOCodigo()
            const guardado = JSON.stringify([{ ...localStorage }, { ...sessionStorage }, document.cookie])
            expect(guardado).not.toContain('desafio-1')
            expect(guardado).not.toContain('umasenhaboa')
            expect(roteador.state.location.href).toBe('/operacao')
            expect(document.body.innerHTML).not.toContain('desafio-1')
        })

        it('Senha_FalhaDeRede_AvisaSemSerRecusaENaoPassaAoCodigo', async () => {
            api({ [`POST ${SESSAO}`]: semRede })
            const usuario = userEvent.setup()
            await abrir('/operacao')
            await usuario.type(await screen.findByLabelText('E-mail'), 'operacao@fornecedor.com.br')
            await usuario.type(screen.getByLabelText('Senha', { exact: true }), 'umasenhaboa{Enter}')
            expect(await screen.findByRole('alert')).toHaveTextContent('Sem conexão com o servidor')
            expect(screen.queryByLabelText('Código do aplicativo autenticador')).not.toBeInTheDocument()
        })

        it('Codigo_FalhaDeRede_FicaNaEtapaEOReenvioUsaOMesmoDesafio', async () => {
            let caiu = true
            const chamadas = api({ [`POST ${CODIGO}`]: () => (caiu ? semRede() : sessaoAberta()) })
            const { usuario, codigo } = await ateOCodigo()
            await usuario.type(codigo, '123456{Enter}')
            expect(await screen.findByRole('alert')).toHaveTextContent('Sem conexão com o servidor')
            expect(sessaoOperacao()).toBeNull()
            caiu = false
            await waitFor(() => expect(codigo).toHaveFocus())
            await usuario.keyboard('654321{Enter}')
            await screen.findByRole('heading', { name: 'Empresas' })
            expect(chamadas.filter((c) => c.caminho === CODIGO).at(-1)?.corpo).toEqual({
                desafio: 'desafio-1',
                codigo: '654321',
            })
        })
    })

    describe('desligar o segundo fator de uma conta', () => {
        async function ateAConfirmacao(email = 'ana@exemplo.com') {
            abrirSessaoOperacao({ accessToken: TOKEN, expiraEm: daquiA(30 * 60_000) })
            const usuario = userEvent.setup()
            const roteador = await abrir('/operacao/segundo-fator')
            await usuario.type(await screen.findByLabelText('E-mail da conta'), email)
            await usuario.click(screen.getByRole('button', { name: 'Desligar o segundo fator' }))
            return { usuario, roteador, janela: await screen.findByRole('dialog') }
        }

        it('Desligar_PedeAConfirmacaoComOAvisoDeConferirForaDoSistema', async () => {
            const chamadas = api({ [`POST ${DESLIGAMENTO}`]: () => new Response(null, { status: 204 }) })
            const { usuario, janela } = await ateAConfirmacao()
            expect(janela).toHaveTextContent('Confira fora do sistema')
            expect(janela).toHaveTextContent('ana@exemplo.com')
            expect(janela).not.toHaveTextContent(FORNECEDOR.nome)
            expect(chamadas.some((c) => c.caminho === DESLIGAMENTO)).toBe(false)
            await usuario.click(within(janela).getByRole('button', { name: 'Voltar' }))
            await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
            expect(screen.getByLabelText('E-mail da conta')).toHaveValue('ana@exemplo.com')
            expect(chamadas.some((c) => c.caminho === DESLIGAMENTO)).toBe(false)
        })

        it('Desligar_204_AvisaEsvaziaOCampoELevaOFocoAEle', async () => {
            const chamadas = api({ [`POST ${DESLIGAMENTO}`]: () => new Response(null, { status: 204 }) })
            const { usuario, roteador, janela } = await ateAConfirmacao()
            await usuario.dblClick(within(janela).getByRole('button', { name: 'Conferi, desligar' }))
            expect(await screen.findByRole('status')).toHaveTextContent('Segundo fator de ana@exemplo.com desligado.')
            const pedidos = chamadas.filter((c) => c.caminho === DESLIGAMENTO)
            expect(pedidos.map((c) => c.corpo)).toEqual([{ email: 'ana@exemplo.com' }])
            const campo = screen.getByLabelText('E-mail da conta')
            expect(campo).toHaveValue('')
            await waitFor(() => expect(campo).toHaveFocus())
            expect(roteador.state.location.href).not.toContain('ana')
        })

        it('Desligar_RecusaDaApi_ErroNoCampoComOFocoEAJanelaFechada', async () => {
            api({ [`POST ${DESLIGAMENTO}`]: () => recusaNoEmail('Esta conta não tem o segundo fator ligado.') })
            const { usuario, janela } = await ateAConfirmacao()
            await usuario.click(within(janela).getByRole('button', { name: 'Conferi, desligar' }))
            await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
            const campo = screen.getByLabelText('E-mail da conta')
            expect(campo).toHaveAccessibleDescription(/Esta conta não tem o segundo fator ligado\./)
            expect(campo).toHaveValue('ana@exemplo.com')
            await waitFor(() => expect(campo).toHaveFocus())
            // Digitar por cima tira a recusa na hora, e o envio seguinte abre a confirmação com o e-mail novo.
            await usuario.keyboard('bia@exemplo.com')
            expect(screen.queryByText('Esta conta não tem o segundo fator ligado.')).not.toBeInTheDocument()
            await usuario.click(screen.getByRole('button', { name: 'Desligar o segundo fator' }))
            expect(await screen.findByRole('dialog')).toHaveTextContent('bia@exemplo.com')
        })

        it('Desligar_FalhaDoServidor_MensagemNaJanelaQueContinuaAberta', async () => {
            api({ [`POST ${DESLIGAMENTO}`]: () => new Response('{}', { status: 500 }) })
            const { usuario, janela } = await ateAConfirmacao()
            await usuario.click(within(janela).getByRole('button', { name: 'Conferi, desligar' }))
            expect(await within(janela).findByRole('alert')).toHaveTextContent('O servidor não conseguiu concluir')
        })

        it('Desligar_404DaBarreira_EncerraASessaoEVoltaParaAEntrada', async () => {
            api({ [`POST ${DESLIGAMENTO}`]: naoEncontrado })
            const { usuario, janela } = await ateAConfirmacao()
            await usuario.click(within(janela).getByRole('button', { name: 'Conferi, desligar' }))
            expect(
                await screen.findByText('A sessão da área acabou. Entre de novo para continuar.'),
            ).toBeInTheDocument()
            expect(sessaoOperacao()).toBeNull()
        })

        it('Desligar_SoPeloTeclado_FocoNaJanelaEEscFechaSemPedir', async () => {
            const chamadas = api({ [`POST ${DESLIGAMENTO}`]: () => new Response(null, { status: 204 }) })
            abrirSessaoOperacao({ accessToken: TOKEN, expiraEm: daquiA(30 * 60_000) })
            const usuario = userEvent.setup()
            await abrir('/operacao/segundo-fator')
            const campo = await screen.findByLabelText('E-mail da conta')
            await usuario.type(campo, 'ana@exemplo.com{Enter}')
            const janela = await screen.findByRole('dialog')
            await waitFor(() => expect(janela.contains(document.activeElement)).toBe(true))
            await usuario.keyboard('{Escape}')
            await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
            expect(campo).toHaveValue('ana@exemplo.com')
            expect(chamadas.some((c) => c.caminho === DESLIGAMENTO)).toBe(false)
        })

        it('Desligar_ConfirmarPeloTecladoRepetidoDuranteOEnvio_MandaUmPedidoSo', async () => {
            const resposta = presa(() => new Response(null, { status: 204 }))
            const chamadas = api({ [`POST ${DESLIGAMENTO}`]: resposta.rota })
            const { usuario, janela } = await ateAConfirmacao()
            within(janela).getByRole('button', { name: 'Conferi, desligar' }).focus()
            await usuario.keyboard('{Enter}{Enter} ')
            await act(async () => resposta.soltar())
            await screen.findByRole('status')
            expect(chamadas.filter((c) => c.caminho === DESLIGAMENTO)).toHaveLength(1)
        })

        it('Desligar_FalhaDeRede_MensagemNaJanelaEOReenvioFunciona', async () => {
            let caiu = true
            api({
                [`POST ${DESLIGAMENTO}`]: () => {
                    if (caiu) throw new TypeError('Failed to fetch')
                    return new Response(null, { status: 204 })
                },
            })
            const { usuario, janela } = await ateAConfirmacao()
            await usuario.click(within(janela).getByRole('button', { name: 'Conferi, desligar' }))
            expect(await within(janela).findByRole('alert')).toHaveTextContent('Sem conexão com o servidor')
            expect(sessaoOperacao()).not.toBeNull()
            caiu = false
            await usuario.click(within(janela).getByRole('button', { name: 'Conferi, desligar' }))
            expect(await screen.findByRole('status')).toHaveTextContent('desligado')
        })

        it('Desligar_SessaoVencidaComAJanelaAberta_NaoPedeEVoltaParaAEntrada', async () => {
            const chamadas = api({ [`POST ${DESLIGAMENTO}`]: () => new Response(null, { status: 204 }) })
            const { usuario, janela } = await ateAConfirmacao()
            // O prazo passou sem o temporizador ter disparado (computador suspenso).
            const depois = Date.now() + 31 * 60_000
            const relogio = vi.spyOn(Date, 'now').mockReturnValue(depois)
            try {
                await usuario.click(within(janela).getByRole('button', { name: 'Conferi, desligar' }))
                expect(
                    await screen.findByText('A sessão da área acabou. Entre de novo para continuar.'),
                ).toBeInTheDocument()
            } finally {
                relogio.mockRestore()
            }
            expect(chamadas.some((c) => c.caminho === DESLIGAMENTO)).toBe(false)
            expect(sessaoOperacao()).toBeNull()
        })
    })
})
