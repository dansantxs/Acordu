import { fireEvent, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { reiniciarParaTestes, tokenAtual } from '@/shared/sessao/sessao'
import { descartarTokenDeLink } from '@/shared/sessao/tokenDaUrl'
import { abrir, comSessao, daquiA, json, perfil, semSessao, servidor, type Chamada, type Rotas } from '@/testes/app'

// Etapa do código no login e código nos aceites de convite (F20g; F20-46 a F20-52 e F20-57 na parte de tela).

const DESAFIO = 'desafio-que-nao-pode-vazar'
const PEDIDO = 'Informe o código do aplicativo autenticador ou um código de recuperação.'
const VENCEU = 'A etapa do código venceu. Entre de novo.'

const erroDeCampo = (campo: string, mensagem: string) =>
    json({ type: 'https://acordu.app.br/erros/validacao', status: 400, errors: { [campo]: [mensagem] } }, 400)

const comDesafio = (rotas: Rotas = {}) =>
    servidor({
        '/api/v1/auth/refresh': semSessao,
        'POST /api/v1/auth/login': () => json({ desafio: DESAFIO, expiraEm: daquiA(300_000) }, 202),
        'POST /api/v1/auth/login/codigo': comSessao,
        '/api/v1/auth/eu': () => json({ ...perfil, permissoes: ['cliente.ver'] }),
        '/api/v1/notificacoes': () => json({ itens: [], pagina: 1, tamanhoPagina: 10, total: 0, naoLidas: 0 }),
        '/api/v1/clientes': () => json({ itens: [], pagina: 1, tamanhoPagina: 20, total: 0 }),
        ...rotas,
    })

const corpos = (chamadas: Chamada[], caminho: string) =>
    chamadas.filter((c) => c.caminho === caminho).map((c) => c.corpo)

/** Passa pela etapa da senha e devolve o campo do código, que já tem o foco. */
async function passarDaSenha() {
    const usuario = userEvent.setup()
    await usuario.type(await screen.findByLabelText('E-mail'), 'ana@exemplo.com')
    await usuario.type(screen.getByLabelText('Senha'), 'senha certa{Enter}')
    const campo = await screen.findByLabelText('Código do aplicativo autenticador')
    return { usuario, campo }
}

const semRastro = () => {
    for (const guardado of [localStorage, sessionStorage])
        expect(JSON.stringify(Object.entries(guardado))).not.toMatch(/desafio|123456|senha certa/)
}

describe('login em duas etapas (F20g)', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    // F20-46
    it('Entrar_SenhaCertaComSegundoFator_PedeOCodigoSemAbrirASessao', async () => {
        const chamadas = comDesafio()
        const roteador = await abrir('/entrar')
        const { campo } = await passarDaSenha()

        await waitFor(() => expect(campo).toHaveFocus())
        expect(campo).toHaveAttribute('autocomplete', 'one-time-code')
        expect(campo).toHaveAttribute('inputmode', 'numeric')
        expect(campo).toHaveAccessibleDescription(/segundo fator ligado/)
        expect(screen.queryByLabelText('Senha')).not.toBeInTheDocument()
        expect(tokenAtual()).toBeNull()
        expect(corpos(chamadas, '/api/v1/auth/login/codigo')).toEqual([])
        expect(roteador.state.location.href).toBe('/entrar')
        semRastro()
    })

    // F20-47
    it('EtapaDoCodigo_CodigoCerto_AbreASessaoNoDestinoPedido', async () => {
        const chamadas = comDesafio()
        const roteador = await abrir('/entrar?voltar=%2Fclientes')
        const { usuario, campo } = await passarDaSenha()

        await usuario.type(campo, '123456{Enter}')

        await waitFor(() => expect(roteador.state.location.pathname).toBe('/clientes'))
        expect(tokenAtual()).toBe('a')
        expect(corpos(chamadas, '/api/v1/auth/login/codigo')).toEqual([{ desafio: DESAFIO, codigo: '123456' }])
        semRastro()
    })

    // F20-49
    it('EtapaDoCodigo_CodigoErrado_ErroNoCampoComFocoEDeixaTentarDeNovo', async () => {
        let tentativas = 0
        const chamadas = comDesafio({
            'POST /api/v1/auth/login/codigo': () =>
                ++tentativas === 1 ? erroDeCampo('codigo', 'Código incorreto.') : comSessao(),
        })
        const roteador = await abrir('/entrar')
        const { usuario, campo } = await passarDaSenha()

        await usuario.type(campo, '000000')
        await usuario.click(screen.getByRole('button', { name: 'Entrar' }))

        await waitFor(() => expect(campo).toHaveAccessibleDescription(/Código incorreto\./))
        expect(campo).toHaveAttribute('aria-invalid', 'true')
        await waitFor(() => expect(campo).toHaveFocus())
        expect(tokenAtual()).toBeNull()

        // O texto recusado está selecionado: digitar por cima troca o código, com o mesmo desafio.
        await usuario.keyboard('123456')
        await usuario.click(screen.getByRole('button', { name: 'Entrar' }))
        await waitFor(() => expect(roteador.state.location.pathname).toBe('/'))
        expect(corpos(chamadas, '/api/v1/auth/login/codigo')).toEqual([
            { desafio: DESAFIO, codigo: '000000' },
            { desafio: DESAFIO, codigo: '123456' },
        ])
    })

    // F20-50
    it('EtapaDoCodigo_DesafioVencido_VoltaAPedirASenhaComAMensagem', async () => {
        comDesafio({ 'POST /api/v1/auth/login/codigo': () => json({ status: 401, detail: VENCEU }, 401) })
        const roteador = await abrir('/entrar?voltar=%2Fclientes')
        const { usuario, campo } = await passarDaSenha()

        await usuario.type(campo, '123456{Enter}')

        expect(await screen.findByRole('alert')).toHaveTextContent(VENCEU)
        expect(screen.getByLabelText('E-mail')).toHaveValue('ana@exemplo.com')
        const senha = screen.getByLabelText('Senha')
        expect(senha).toHaveValue('')
        await waitFor(() => expect(senha).toHaveFocus())
        expect(roteador.state.location.search).toEqual({ voltar: '/clientes' })
        expect(tokenAtual()).toBeNull()
    })

    // F20-52
    it('EtapaDoCodigo_CodigoDeRecuperacao_PeloTecladoAbreASessao', async () => {
        const chamadas = comDesafio()
        const roteador = await abrir('/entrar')
        const { usuario, campo } = await passarDaSenha()
        await usuario.type(campo, '12')

        await usuario.tab()
        expect(screen.getByRole('button', { name: 'Usar um código de recuperação' })).toHaveFocus()
        await usuario.keyboard('{Enter}')

        const recuperacao = screen.getByLabelText('Código de recuperação')
        expect(recuperacao).toHaveFocus()
        expect(recuperacao).toHaveValue('')
        expect(recuperacao).not.toHaveAttribute('inputmode')
        await usuario.keyboard('ABCD-EFGH-JKMN{Enter}')

        await waitFor(() => expect(roteador.state.location.pathname).toBe('/'))
        expect(corpos(chamadas, '/api/v1/auth/login/codigo')).toEqual([{ desafio: DESAFIO, codigo: 'ABCD-EFGH-JKMN' }])
    })

    it('EtapaDoCodigo_TrocaParaRecuperacaoDepoisDaRecusa_OErroAnteriorSome', async () => {
        comDesafio({ 'POST /api/v1/auth/login/codigo': () => erroDeCampo('codigo', 'Código incorreto.') })
        await abrir('/entrar')
        const { usuario, campo } = await passarDaSenha()
        await usuario.type(campo, '000000{Enter}')
        await screen.findByText('Código incorreto.')

        await usuario.click(screen.getByRole('button', { name: 'Usar um código de recuperação' }))

        await waitFor(() => expect(screen.queryByText('Código incorreto.')).not.toBeInTheDocument())
        expect(screen.getByLabelText('Código de recuperação')).toHaveFocus()
    })

    it('EtapaDoCodigo_Voltar_PedeASenhaDeNovoSemMensagem', async () => {
        comDesafio()
        await abrir('/entrar')
        const { usuario } = await passarDaSenha()

        await usuario.click(screen.getByRole('button', { name: 'Voltar' }))

        expect(await screen.findByLabelText('Senha')).toHaveValue('')
        expect(screen.queryByRole('alert')).not.toBeInTheDocument()
    })

    it('EtapaDoCodigo_LimiteDeTentativas429_AvisaEContinuaNaEtapa', async () => {
        const limite = 'Muitas tentativas. Espere um pouco e tente de novo.'
        comDesafio({ 'POST /api/v1/auth/login/codigo': () => json({ status: 429, detail: limite }, 429) })
        await abrir('/entrar')
        const { usuario, campo } = await passarDaSenha()

        await usuario.type(campo, '123456{Enter}')

        expect(await screen.findByRole('alert')).toHaveTextContent(/Muitas tentativas/)
        expect(screen.getByLabelText('Código do aplicativo autenticador')).toHaveValue('123456')
        expect(screen.queryByLabelText('Senha')).not.toBeInTheDocument()
        expect(tokenAtual()).toBeNull()
    })

    it('EtapaDoCodigo_EnterDuasVezes_EnviaUmaVez', async () => {
        let soltar = () => {}
        const espera = new Promise<void>((resolver) => (soltar = resolver))
        const chamadas = comDesafio({
            'POST /api/v1/auth/login/codigo': async () => {
                await espera
                return comSessao()
            },
        })
        const roteador = await abrir('/entrar')
        const { usuario, campo } = await passarDaSenha()

        await usuario.type(campo, '123456{Enter}')
        await usuario.keyboard('{Enter}')
        soltar()

        await waitFor(() => expect(roteador.state.location.pathname).toBe('/'))
        expect(corpos(chamadas, '/api/v1/auth/login/codigo')).toHaveLength(1)
    })

    it('EtapaDoCodigo_DoisEnviosNoMesmoTick_EnviaUmaVez', async () => {
        const chamadas = comDesafio()
        const roteador = await abrir('/entrar')
        const { usuario, campo } = await passarDaSenha()
        await usuario.type(campo, '123456')
        const formulario = campo.closest('form')!
        fireEvent.submit(formulario)
        fireEvent.submit(formulario)

        await waitFor(() => expect(roteador.state.location.pathname).toBe('/'))
        expect(corpos(chamadas, '/api/v1/auth/login/codigo')).toHaveLength(1)
    })

    // Trocar o tipo do código com o pedido no ar não pode soltar a trava.
    it('EtapaDoCodigo_TrocarDeTipoDuranteOEnvio_NaoEnviaDeNovo', async () => {
        let soltar = () => {}
        const espera = new Promise<void>((resolver) => (soltar = resolver))
        const chamadas = comDesafio({
            'POST /api/v1/auth/login/codigo': async () => {
                await espera
                return comSessao()
            },
        })
        const roteador = await abrir('/entrar')
        const { usuario, campo } = await passarDaSenha()
        await usuario.type(campo, '123456{Enter}')
        await usuario.click(screen.getByRole('button', { name: 'Usar um código de recuperação' }))
        await usuario.type(screen.getByLabelText('Código de recuperação'), 'ABCD-EFGH-JKM0{Enter}')
        soltar()

        await waitFor(() => expect(roteador.state.location.pathname).toBe('/'))
        expect(corpos(chamadas, '/api/v1/auth/login/codigo')).toHaveLength(1)
    })

    // Rodada 2: a trava do envio solta depois de cada recusa, inclusive a sem resposta.
    it('EtapaDoCodigo_Depois429FalhaDeRedeEDesafioVencido_EnviaDeNovo', async () => {
        const respostas = [
            () => json({ status: 429, detail: 'Muitas tentativas.' }, 429),
            () => Promise.reject(new TypeError('Failed to fetch')),
            () => json({ status: 401, detail: VENCEU }, 401),
            comSessao,
        ]
        const chamadas = comDesafio({ 'POST /api/v1/auth/login/codigo': () => respostas.shift()!() })
        const roteador = await abrir('/entrar')
        const { usuario, campo } = await passarDaSenha()
        const enviados = () => corpos(chamadas, '/api/v1/auth/login/codigo').length

        await usuario.type(campo, '123456{Enter}')
        expect(await screen.findByRole('alert')).toHaveTextContent('Muitas tentativas.')
        await usuario.keyboard('{Enter}')
        await waitFor(() => expect(screen.getByRole('alert')).not.toHaveTextContent('Muitas tentativas.'))
        expect(enviados()).toBe(2)
        await usuario.keyboard('{Enter}')
        await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent(VENCEU))

        await usuario.type(screen.getByLabelText('Senha'), 'senha certa{Enter}')
        await usuario.type(await screen.findByLabelText('Código do aplicativo autenticador'), '654321{Enter}')
        await waitFor(() => expect(roteador.state.location.pathname).toBe('/'))
        expect(enviados()).toBe(4)
    })

    it('EtapaDoCodigo_VoltarPeloTeclado_FocoNaSenha', async () => {
        comDesafio()
        await abrir('/entrar')
        const { usuario } = await passarDaSenha()

        screen.getByRole('button', { name: 'Voltar' }).focus()
        await usuario.keyboard('{Enter}')

        await waitFor(() => expect(screen.getByLabelText('Senha')).toHaveFocus())
    })
})

// F20-57
describe('código nos aceites de convite (F20g)', () => {
    beforeEach(() => {
        reiniciarParaTestes()
        sessionStorage.clear()
        descartarTokenDeLink('convite')
        descartarTokenDeLink('convite-portal')
    })
    afterEach(() => vi.unstubAllGlobals())

    const convites = [
        {
            nome: 'Equipe',
            caminho: '/convite/tok',
            rota: '/api/v1/auth/convite',
            consulta: { nomeTenant: 'Prado Consultoria', email: 'ana@exemplo.com', papel: 'Gestor', temConta: true },
            botao: 'Entrar na equipe',
            termos: true,
        },
        {
            nome: 'Portal',
            caminho: '/portal/convite/tok',
            rota: '/api/v1/auth/portal/convite',
            consulta: {
                nomePrestador: 'Prado Consultoria',
                nomeContato: 'Ana',
                email: 'ana@exemplo.com',
                temConta: true,
            },
            botao: 'Entrar no portal',
            termos: false,
        },
    ]

    for (const { nome, caminho, rota, consulta, botao, termos } of convites)
        it(`Convite${nome}_ApiPedeOCodigo_MostraOCampoEReenviaComEle`, async () => {
            const respostas = [
                () => erroDeCampo('codigo', PEDIDO),
                () => erroDeCampo('codigo', 'Código incorreto.'),
                () => json({ accessToken: 'a', expiraEm: daquiA(3_600_000) }, 201),
            ]
            const chamadas = servidor({
                '/api/v1/auth/refresh': semSessao,
                [`POST ${rota}/consulta`]: () => json(consulta),
                [`POST ${rota}`]: () => respostas.shift()!(),
                '/api/v1/auth/eu': () => json(perfil),
            })
            await abrir(caminho)
            const usuario = userEvent.setup()
            await usuario.type(await screen.findByLabelText('Senha da sua conta'), 'senha certa')
            if (termos) await usuario.click(screen.getByRole('checkbox', { name: /Li e aceito/ }))
            // Sem a API pedir, a tela não diz que a conta tem o segundo fator.
            expect(screen.queryByLabelText('Código do aplicativo autenticador')).not.toBeInTheDocument()

            await usuario.click(screen.getByRole('button', { name: botao }))
            const campo = await screen.findByLabelText('Código do aplicativo autenticador')
            await waitFor(() => expect(campo).toHaveFocus())
            expect(campo).toHaveAccessibleDescription(new RegExp(PEDIDO.replace('.', '\\.')))
            expect(tokenAtual()).toBeNull()

            await usuario.type(campo, '000000')
            await usuario.click(screen.getByRole('button', { name: botao }))
            await waitFor(() => expect(campo).toHaveAccessibleDescription(/Código incorreto\./))
            await waitFor(() => expect(campo).toHaveFocus())

            await usuario.keyboard('123456')
            await usuario.click(screen.getByRole('button', { name: botao }))
            await waitFor(() => expect(tokenAtual()).toBe('a'))
            const enviados = corpos(chamadas, rota) as Record<string, unknown>[]
            expect(enviados.map((c) => c.codigo)).toEqual([undefined, '000000', '123456'])
            expect(enviados.every((c) => c.senha === 'senha certa' && c.token === 'tok')).toBe(true)
        })

    // Conta existente: a senha é o único campo de texto, e o Enter não depende do botão.
    for (const { nome, caminho, rota, consulta, botao, termos } of convites)
        it(`Convite${nome}_EnterDuasVezesEDoisEnviosNoMesmoTick_EnviaUmaVezPorPedido`, async () => {
            let soltar = () => {}
            const espera = new Promise<void>((resolver) => (soltar = resolver))
            const respostas = [
                async () => {
                    await espera
                    return erroDeCampo('codigo', PEDIDO)
                },
                () => json({ accessToken: 'a', expiraEm: daquiA(3_600_000) }, 201),
            ]
            const chamadas = servidor({
                '/api/v1/auth/refresh': semSessao,
                [`POST ${rota}/consulta`]: () => json(consulta),
                [`POST ${rota}`]: () => respostas.shift()!(),
                '/api/v1/auth/eu': () => json(perfil),
            })
            await abrir(caminho)
            const usuario = userEvent.setup()
            const senha = await screen.findByLabelText('Senha da sua conta')
            if (termos) await usuario.click(screen.getByRole('checkbox', { name: /Li e aceito/ }))
            await usuario.type(senha, 'senha certa{Enter}')
            await usuario.keyboard('{Enter}')
            soltar()
            const campo = await screen.findByLabelText('Código do aplicativo autenticador')
            expect(corpos(chamadas, rota)).toHaveLength(1)

            await waitFor(() => expect(campo).toHaveFocus())
            await usuario.keyboard('123456')
            const formulario = screen.getByRole('button', { name: botao }).closest('form')!
            fireEvent.submit(formulario)
            fireEvent.submit(formulario)
            await waitFor(() => expect(tokenAtual()).toBe('a'))
            expect(corpos(chamadas, rota)).toHaveLength(2)
        })

    // F20-61: o convite inteiro sem o mouse.
    for (const { nome, caminho, rota, consulta, botao, termos } of convites)
        it(`Convite${nome}_SoPeloTeclado_PedeOCodigoAnunciaOErroEEntra`, async () => {
            const respostas = [
                () => erroDeCampo('codigo', PEDIDO),
                () => erroDeCampo('codigo', 'Código incorreto.'),
                () => json({ accessToken: 'a', expiraEm: daquiA(3_600_000) }, 201),
            ]
            servidor({
                '/api/v1/auth/refresh': semSessao,
                [`POST ${rota}/consulta`]: () => json(consulta),
                [`POST ${rota}`]: () => respostas.shift()!(),
                '/api/v1/auth/eu': () => json(perfil),
            })
            await abrir(caminho)
            const usuario = userEvent.setup()
            const senha = await screen.findByLabelText('Senha da sua conta')
            const tabAte = async (alvo: () => HTMLElement) => {
                for (let i = 0; i < 20 && document.activeElement !== alvo(); i++) await usuario.tab()
                expect(alvo()).toHaveFocus()
            }
            await tabAte(() => senha)
            await usuario.keyboard('senha certa')
            if (termos) {
                await tabAte(() => screen.getByRole('checkbox', { name: /Li e aceito/ }))
                await usuario.keyboard(' ')
            }
            await tabAte(() => screen.getByRole('button', { name: botao }))
            await usuario.keyboard('{Enter}')

            const campo = await screen.findByLabelText('Código do aplicativo autenticador')
            await waitFor(() => expect(campo).toHaveFocus())
            // Depois de uma recusa, envia pelo botão: o `change` que o Enter dispara no navegador o user-event não simula.
            const enviar = async (codigo: string) => {
                await usuario.keyboard(codigo)
                await tabAte(() => screen.getByRole('button', { name: botao }))
                await usuario.keyboard('{Enter}')
            }
            await enviar('000000')
            await waitFor(() => expect(campo).toHaveAccessibleDescription(/Código incorreto\./))
            await waitFor(() => expect(campo).toHaveFocus())
            await enviar('123456')
            await waitFor(() => expect(tokenAtual()).toBe('a'))
        })
})
