import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { encode } from 'uqr'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { filaDeAvisos } from '@/shared/avisos/avisos'
import { FORNECEDOR } from '@/shared/config/fornecedor'
import { reiniciarParaTestes } from '@/shared/sessao/sessao'
import { abrir, comContato, comPerfil, json, perfil, type Chamada, type Rotas } from '@/testes/app'
import { textoDosCodigos } from './rotasSegundoFator'

const CHAVE = 'JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP'
const URI = `otpauth://totp/Acordu:ana%40exemplo.com?secret=${CHAVE}&issuer=Acordu&algorithm=SHA1&digits=6&period=30`
const CODIGOS = Array.from({ length: 10 }, (_, i) => `ABCD-EFGH-JKM${i}`)
const NOVOS = Array.from({ length: 10 }, (_, i) => `NPQR-STVW-XYZ${i}`)
const ROTA = '/api/v1/auth/conta/segundo-fator'

const erroDeCampo = (campo: string, mensagem: string) =>
    json({ type: 'https://acordu.app.br/erros/validacao', status: 400, errors: { [campo]: [mensagem] } }, 400)
const situacaoMudou = (detail: string) =>
    json({ type: 'https://acordu.app.br/erros/transicao-invalida', status: 422, detail }, 422)

/** O servidor do segundo fator com estado: liga, conta os códigos e desliga. */
function fatorNoServidor({ ligado = false, codigosRestantes = 0 } = {}): Rotas {
    const estado = { ligado, codigosRestantes }
    const mudar = (novo: boolean) => Object.assign(estado, { ligado: novo, codigosRestantes: novo ? 10 : 0 })
    return {
        'GET /api/v1/auth/conta': () =>
            json({ email: perfil.email, emailConfirmado: true, trocaEmail: null, segundoFator: { ...estado } }),
        'GET /api/v1/auth/conta/sessoes': () => json([]),
        [`POST ${ROTA}/ativacao`]: () => json({ chave: CHAVE, uri: URI }),
        [`POST ${ROTA}/confirmacao`]: () => {
            mudar(true)
            return json({ codigosRecuperacao: CODIGOS })
        },
        [`POST ${ROTA}/codigos`]: () => {
            mudar(true)
            return json({ codigosRecuperacao: NOVOS })
        },
        [`POST ${ROTA}/desligamento`]: () => {
            mudar(false)
            return new Response(null, { status: 204 })
        },
    }
}

const daEquipe = (rotas: Rotas) =>
    comPerfil(['tarefa.ver'], {
        'GET /api/v1/notificacoes/preferencias': () => json({ categorias: [] }),
        'GET /api/v1/agenda/assinatura': () => json({ ativa: false, discreta: false, criadaEm: null }),
        ...rotas,
    })

const corpos = (chamadas: Chamada[], caminho: string) =>
    chamadas.filter((c) => c.metodo === 'POST' && c.caminho === caminho).map((c) => c.corpo)
const secao = async (nome = 'Segundo fator') => within(await screen.findByRole('region', { name: nome }))
const CAMPO = 'Código do aplicativo autenticador'

async function ateOQrCode() {
    const usuario = userEvent.setup()
    const s = await secao()
    await usuario.click(await s.findByRole('button', { name: 'Ligar o segundo fator' }))
    await usuario.type(s.getByLabelText('Senha da conta'), 'senha-bem-comprida{Enter}')
    await s.findByRole('heading', { name: 'Cadastre a conta no aplicativo' })
    return { usuario, s }
}

async function ateOsCodigos() {
    const { usuario, s } = await ateOQrCode()
    await usuario.type(s.getByLabelText(CAMPO), '123456{Enter}')
    await s.findByRole('list', { name: 'Códigos de recuperação' })
    return { usuario, s }
}

function preparar() {
    reiniciarParaTestes()
    // Os avisos de um teste não podem passar por resultado do seguinte.
    for (const aviso of filaDeAvisos.visibleToasts) filaDeAvisos.close(aviso.key)
}

describe('minha conta: segundo fator (F20g)', () => {
    beforeEach(preparar)
    afterEach(() => vi.unstubAllGlobals())

    // F20-42
    it('SegundoFator_LigarComASenha_MostraOQrEAChaveEmTextoSemLigarAinda', async () => {
        const chamadas = daEquipe(fatorNoServidor())
        const roteador = await abrir('/conta')
        const { s } = await ateOQrCode()

        const qr = await s.findByRole('img', { name: /^QR code para o aplicativo autenticador/ })
        // O desenho é o do QR da URI da API, um quadrado por módulo escuro.
        const { data, size } = encode(URI, { ecc: 'M', border: 4 })
        expect(qr).toHaveAttribute('viewBox', `0 0 ${size} ${size}`)
        const escuros = qr.querySelectorAll('path')[1]!.getAttribute('d')!.match(/M/g)!
        expect(escuros).toHaveLength(data.flat().filter(Boolean).length)
        expect(s.getByText('JBSW Y3DP EHPK 3PXP JBSW Y3DP EHPK 3PXP')).toBeInTheDocument()
        expect(s.getByText(/Ela aparece como "Acordu", com o seu e-mail/)).toBeInTheDocument()
        expect(corpos(chamadas, `${ROTA}/ativacao`)).toEqual([{ senha: 'senha-bem-comprida' }])
        expect(corpos(chamadas, `${ROTA}/confirmacao`)).toEqual([])
        expect(screen.queryByText('Ligado.')).not.toBeInTheDocument()
        // A chave não vai para o endereço nem para o armazenamento.
        expect(roteador.state.location.href).toBe('/conta')
        expect(JSON.stringify([{ ...localStorage }, { ...sessionStorage }])).not.toContain(CHAVE)
    })

    it('SegundoFator_SenhaErrada_ErroNoCampoComFocoSemMostrarOQr', async () => {
        daEquipe({ ...fatorNoServidor(), [`POST ${ROTA}/ativacao`]: () => erroDeCampo('senha', 'Senha incorreta.') })
        await abrir('/conta')
        const usuario = userEvent.setup()
        const s = await secao()
        await usuario.click(await s.findByRole('button', { name: 'Ligar o segundo fator' }))
        const senha = s.getByLabelText('Senha da conta')
        expect(senha).toHaveFocus()
        await usuario.type(senha, 'errada')
        await usuario.click(s.getByRole('button', { name: 'Continuar' }))

        await waitFor(() => expect(senha).toHaveAccessibleDescription(/Senha incorreta\./))
        await waitFor(() => expect(senha).toHaveFocus())
        expect(s.queryByRole('img')).not.toBeInTheDocument()
    })

    // F20-43
    it('SegundoFator_CodigoCerto_LigaEMostraOsCodigosUmaVezComOAviso', async () => {
        const chamadas = daEquipe(fatorNoServidor())
        await abrir('/conta')
        const { usuario, s } = await ateOsCodigos()

        const lista = within(s.getByRole('list', { name: 'Códigos de recuperação' }))
        expect(lista.getAllByRole('listitem').map((i) => i.textContent)).toEqual(CODIGOS)
        expect(s.getByText(/Estes códigos não serão mostrados de novo/)).toBeInTheDocument()
        expect(corpos(chamadas, `${ROTA}/confirmacao`)).toEqual([{ codigo: '123456' }])

        await usuario.click(s.getByRole('button', { name: 'Já guardei os códigos' }))
        expect(await s.findByText(/Restam 10 códigos de recuperação\./)).toHaveTextContent('Ligado.')
        expect(screen.queryByText(CODIGOS[0]!)).not.toBeInTheDocument()
        expect(JSON.stringify([{ ...localStorage }, { ...sessionStorage }])).not.toContain(CODIGOS[0])
    })

    // F20-43: quem demora no QR confirma com o access token vencido e a sessão valendo.
    it('SegundoFator_ConfirmarComOTokenVencido_RenovaLigaEMostraOsCodigos', async () => {
        const rotas = fatorNoServidor()
        const respostas = [
            () =>
                json(
                    {
                        type: 'https://acordu.app.br/erros/nao-autenticado',
                        status: 401,
                        detail: 'Sua sessão foi encerrada. Entre novamente.',
                    },
                    401,
                ),
            rotas[`POST ${ROTA}/confirmacao`]!,
        ]
        const chamadas = daEquipe({ ...rotas, [`POST ${ROTA}/confirmacao`]: (c, url) => respostas.shift()!(c, url) })
        const roteador = await abrir('/conta')
        const { usuario, s } = await ateOsCodigos()

        expect(corpos(chamadas, `${ROTA}/confirmacao`)).toEqual([{ codigo: '123456' }, { codigo: '123456' }])
        expect(screen.queryByText(/Sua sessão foi encerrada/)).not.toBeInTheDocument()
        expect(roteador.state.location.pathname).toBe('/conta')
        await usuario.click(s.getByRole('button', { name: 'Já guardei os códigos' }))
        expect(await s.findByText(/Restam 10 códigos de recuperação\./)).toHaveTextContent('Ligado.')
    })

    // F20-43 (copiar e baixar)
    it('CodigosDeRecuperacao_CopiarEBaixar_LevamOsDezSemONomeDoFornecedor', async () => {
        const baixados: { arquivo: Blob; nome: string }[] = []
        let arquivo: Blob | undefined
        vi.stubGlobal(
            'URL',
            Object.assign(URL, {
                createObjectURL: (b: Blob) => {
                    arquivo = b
                    return 'blob:x'
                },
                revokeObjectURL: vi.fn(),
            }),
        )
        const clique = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (
            this: HTMLAnchorElement,
        ) {
            baixados.push({ arquivo: arquivo!, nome: this.download })
        })
        daEquipe(fatorNoServidor())
        await abrir('/conta')
        const { usuario, s } = await ateOsCodigos()

        await usuario.click(s.getByRole('button', { name: 'Copiar os códigos' }))
        expect(await navigator.clipboard.readText()).toBe(CODIGOS.join('\n'))
        expect(await screen.findByText('Códigos copiados.')).toBeInTheDocument()

        await usuario.click(s.getByRole('button', { name: 'Baixar .txt' }))
        clique.mockRestore()
        expect(baixados.map((b) => b.nome)).toEqual(['acordu-codigos-de-recuperacao.txt'])
        const texto = await baixados[0]!.arquivo.text()
        for (const codigo of CODIGOS) expect(texto).toContain(codigo)
        expect(texto).not.toContain(CHAVE)
        expect(texto).not.toContain(perfil.email)
    })

    it('TextoDosCodigos_Modelo_SemMarcadorDoFornecedorNemOCanalDele', () => {
        const texto = textoDosCodigos(CODIGOS)
        expect(texto).not.toMatch(/\{\{/)
        if (FORNECEDOR.contato) expect(texto).not.toContain(FORNECEDOR.contato)
    })

    it('CopiarAChave_SemAreaDeTransferencia_AvisaParaCopiarAMao', async () => {
        daEquipe(fatorNoServidor())
        await abrir('/conta')
        const { usuario, s } = await ateOQrCode()
        await usuario.click(s.getByRole('button', { name: 'Copiar a chave' }))
        expect(await navigator.clipboard.readText()).toBe(CHAVE)

        const falha = vi.spyOn(navigator.clipboard, 'writeText').mockRejectedValue(new Error('negado'))
        await usuario.click(s.getByRole('button', { name: 'Copiar a chave' }))
        expect(await screen.findByText(/^Não deu para copiar\./)).toBeInTheDocument()
        falha.mockRestore()
    })

    // F20-44
    it('SegundoFator_CodigoErradoOuCancelar_NaoLiga', async () => {
        daEquipe({
            ...fatorNoServidor(),
            [`POST ${ROTA}/confirmacao`]: () => erroDeCampo('codigo', 'Código incorreto.'),
        })
        await abrir('/conta')
        const { usuario, s } = await ateOQrCode()
        const campo = s.getByLabelText(CAMPO)
        await usuario.type(campo, '000000{Enter}')

        await waitFor(() => expect(campo).toHaveAccessibleDescription(/Código incorreto\./))
        await waitFor(() => expect(campo).toHaveFocus())
        // Na ativação só vale o código do aplicativo.
        expect(s.queryByRole('button', { name: 'Usar um código de recuperação' })).not.toBeInTheDocument()

        await usuario.click(s.getByRole('button', { name: 'Cancelar' }))
        expect(await s.findByRole('button', { name: 'Ligar o segundo fator' })).toBeInTheDocument()
        await waitFor(() => expect(s.getByRole('heading', { level: 2, name: 'Segundo fator' })).toHaveFocus())
        expect(screen.queryByText(/JBSW/)).not.toBeInTheDocument()
    })

    it('SegundoFator_AtivacaoVencida_VoltaAoComecoComOAviso', async () => {
        const venceu = 'A ativação do segundo fator venceu ou não foi pedida. Comece de novo.'
        daEquipe({ ...fatorNoServidor(), [`POST ${ROTA}/confirmacao`]: () => situacaoMudou(venceu) })
        await abrir('/conta')
        const { usuario, s } = await ateOQrCode()
        await usuario.type(s.getByLabelText(CAMPO), '123456{Enter}')

        expect(await screen.findByText(venceu)).toBeInTheDocument()
        expect(s.getByRole('button', { name: 'Ligar o segundo fator' })).toBeInTheDocument()
    })

    // F20-53
    it('SegundoFator_GerarCodigosNovos_PedeSenhaECodigoEMostraOsNovosEAContagem', async () => {
        const chamadas = daEquipe(fatorNoServidor({ ligado: true, codigosRestantes: 3 }))
        await abrir('/conta')
        const usuario = userEvent.setup()
        const s = await secao()
        expect(await s.findByText(/Restam 3 códigos de recuperação\./)).toBeInTheDocument()

        await usuario.click(s.getByRole('button', { name: 'Gerar códigos novos' }))
        expect(s.getByText(/Os códigos de recuperação anteriores deixam de valer/)).toBeInTheDocument()
        await usuario.type(s.getByLabelText('Senha da conta'), 'senha-bem-comprida')
        await usuario.type(s.getByLabelText(CAMPO), '123456{Enter}')

        const lista = within(await s.findByRole('list', { name: 'Códigos de recuperação' }))
        expect(lista.getAllByRole('listitem').map((i) => i.textContent)).toEqual(NOVOS)
        expect(corpos(chamadas, `${ROTA}/codigos`)).toEqual([{ senha: 'senha-bem-comprida', codigo: '123456' }])
        await usuario.click(s.getByRole('button', { name: 'Já guardei os códigos' }))
        expect(await s.findByText(/Restam 10 códigos de recuperação\./)).toBeInTheDocument()
        expect(screen.queryByText(NOVOS[0]!)).not.toBeInTheDocument()
    })

    it.each([
        [1, /Resta 1 código de recuperação\./],
        [0, /Você não tem mais códigos de recuperação\./],
    ])('SegundoFator_%i códigos restantes_DizQuantosAindaValem', async (codigosRestantes, texto) => {
        daEquipe(fatorNoServidor({ ligado: true, codigosRestantes }))
        await abrir('/conta')
        expect(await (await secao()).findByText(texto)).toBeInTheDocument()
    })

    // F20-54
    it('SegundoFator_DesligarComCodigoDeRecuperacao_DesligaAvisaEFocaOTitulo', async () => {
        const chamadas = daEquipe(fatorNoServidor({ ligado: true, codigosRestantes: 10 }))
        await abrir('/conta')
        const usuario = userEvent.setup()
        const s = await secao()
        await usuario.click(await s.findByRole('button', { name: 'Desligar o segundo fator' }))
        await usuario.type(s.getByLabelText('Senha da conta'), 'senha-bem-comprida')
        await usuario.click(s.getByRole('button', { name: 'Usar um código de recuperação' }))
        await usuario.type(s.getByLabelText('Código de recuperação'), 'ABCD-EFGH-JKM0')
        await usuario.click(s.getByRole('button', { name: 'Desligar' }))

        expect(await s.findByText('Desligado: você entra só com a senha.')).toBeInTheDocument()
        expect(corpos(chamadas, `${ROTA}/desligamento`)).toEqual([
            { senha: 'senha-bem-comprida', codigo: 'ABCD-EFGH-JKM0' },
        ])
        expect(await screen.findByText(/^Segundo fator desligado\./)).toBeInTheDocument()
        await waitFor(() => expect(s.getByRole('heading', { level: 2, name: 'Segundo fator' })).toHaveFocus())
    })

    // F20-61: do começo ao fim sem o mouse, com o foco sempre num lugar conhecido.
    it('SegundoFator_SoPeloTeclado_LigaLeOsCodigosCopiaEFecha', async () => {
        daEquipe(fatorNoServidor())
        await abrir('/conta')
        const usuario = userEvent.setup()
        const s = await secao()
        ;(await s.findByRole('button', { name: 'Ligar o segundo fator' })).focus()
        await usuario.keyboard('{Enter}')
        expect(s.getByLabelText('Senha da conta')).toHaveFocus()
        expect(s.getByLabelText('Senha da conta')).toHaveAccessibleDescription(/Confirme com a senha/)
        await usuario.keyboard('senha-bem-comprida{Enter}')

        // O QR tem a chave em texto como alternativa, e o título do passo recebe o foco.
        expect(await s.findByRole('heading', { name: 'Cadastre a conta no aplicativo' })).toHaveFocus()
        expect(await s.findByRole('img', { name: /A chave em texto vem logo abaixo/ })).toBeInTheDocument()
        await usuario.tab()
        expect(s.getByRole('button', { name: 'Copiar a chave' })).toHaveFocus()
        await usuario.keyboard('{Enter}')
        await waitFor(async () => expect(await navigator.clipboard.readText()).toBe(CHAVE))
        await usuario.tab()
        expect(s.getByLabelText(CAMPO)).toHaveFocus()
        await usuario.keyboard('123456{Enter}')

        expect(await s.findByRole('heading', { name: 'Guarde os códigos de recuperação' })).toHaveFocus()
        await usuario.tab()
        expect(s.getByRole('button', { name: 'Copiar os códigos' })).toHaveFocus()
        await usuario.keyboard('{Enter}')
        await waitFor(async () => expect(await navigator.clipboard.readText()).toBe(CODIGOS.join('\n')))
        await usuario.tab()
        expect(s.getByRole('button', { name: 'Baixar .txt' })).toHaveFocus()
        await usuario.tab()
        await usuario.keyboard('{Enter}')
        await waitFor(() => expect(s.getByRole('heading', { level: 2, name: 'Segundo fator' })).toHaveFocus())
    })

    // F20-60 (a tela)
    it('SegundoFator_EmpresaSoLeitura_OsBotoesFuncionam', async () => {
        daEquipe({
            ...fatorNoServidor(),
            '/api/v1/auth/eu': () =>
                json({
                    ...perfil,
                    permissoes: ['tarefa.ver'],
                    tenant: { ...perfil.tenant, situacao: 'CANCELADA', somenteLeituraDesde: '2026-12-14T12:00:00Z' },
                }),
        })
        await abrir('/conta')
        await ateOsCodigos()
    })

    // A API pede o código nas trocas com o fator ligado (F20-59): sem o campo, elas ficariam impossíveis.
    it('TrocaDeSenha_ComSegundoFator_PedeEEnviaOCodigo', async () => {
        const chamadas = daEquipe({
            ...fatorNoServidor({ ligado: true, codigosRestantes: 10 }),
            'POST /api/v1/auth/conta/senha': () => new Response(null, { status: 204 }),
        })
        await abrir('/conta')
        const usuario = userEvent.setup()
        const s = await secao('Senha')
        const codigo = await s.findByLabelText(CAMPO)
        await usuario.type(s.getByLabelText('Senha atual'), 'senha-bem-comprida')
        await usuario.type(s.getByLabelText('Senha nova'), 'uma-senha-nova-comprida')
        await usuario.type(s.getByLabelText('Repita a senha nova'), 'uma-senha-nova-comprida')
        await usuario.type(codigo, '123456{Enter}')

        expect(await screen.findByText(/^Senha trocada\./)).toBeInTheDocument()
        expect(corpos(chamadas, '/api/v1/auth/conta/senha')).toEqual([
            { senhaAtual: 'senha-bem-comprida', senhaNova: 'uma-senha-nova-comprida', codigo: '123456' },
        ])
    })

    it('TrocaDeEmail_FatorLigadoEmOutraAba_MostraOCampoQuandoAApiPede', async () => {
        let tentativas = 0
        const chamadas = daEquipe({
            ...fatorNoServidor(),
            'POST /api/v1/auth/conta/email': () =>
                ++tentativas === 1
                    ? erroDeCampo('codigo', 'Informe o código do aplicativo autenticador ou um código de recuperação.')
                    : new Response(null, { status: 202 }),
        })
        await abrir('/conta')
        const usuario = userEvent.setup()
        const s = await secao('E-mail da conta')
        await usuario.type(await s.findByLabelText('E-mail novo'), 'novo@exemplo.com')
        expect(s.queryByLabelText(CAMPO)).not.toBeInTheDocument()
        await usuario.type(s.getByLabelText('Senha'), 'senha-bem-comprida{Enter}')

        const codigo = await s.findByLabelText(CAMPO)
        await waitFor(() => expect(codigo).toHaveFocus())
        await usuario.keyboard('123456')
        await usuario.click(s.getByRole('button', { name: 'Trocar e-mail' }))
        expect(await screen.findByText(/^Confira a caixa de novo@exemplo\.com/)).toBeInTheDocument()
        expect(corpos(chamadas, '/api/v1/auth/conta/email')).toEqual([
            { email: 'novo@exemplo.com', senha: 'senha-bem-comprida' },
            { email: 'novo@exemplo.com', senha: 'senha-bem-comprida', codigo: '123456' },
        ])
    })
})

describe('minha conta: segundo fator, teclado e bordas (F20g)', () => {
    beforeEach(preparar)
    afterEach(() => vi.unstubAllGlobals())

    const titulo = (s: Awaited<ReturnType<typeof secao>>) => s.getByRole('heading', { level: 2, name: 'Segundo fator' })

    /** Tab até o elemento, como faz quem só tem o teclado. */
    async function tabAte(usuario: ReturnType<typeof userEvent.setup>, alvo: () => HTMLElement) {
        for (let i = 0; i < 20 && document.activeElement !== alvo(); i++) await usuario.tab()
        expect(alvo()).toHaveFocus()
    }

    // F20-61, F20-53, F20-54: gerar, baixar, guardar e desligar, com os erros, sem o mouse.
    it('SegundoFator_SoPeloTeclado_GeraBaixaGuardaEDesligaComOsErrosAnunciados', async () => {
        const rotas = fatorNoServidor({ ligado: true, codigosRestantes: 3 })
        let desligamentos = 0
        const chamadas = daEquipe({
            ...rotas,
            [`POST ${ROTA}/desligamento`]: (c, url) =>
                ++desligamentos === 1
                    ? erroDeCampo('senha', 'Senha incorreta.')
                    : rotas[`POST ${ROTA}/desligamento`]!(c, url),
        })
        const clique = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
        vi.stubGlobal('URL', Object.assign(URL, { createObjectURL: () => 'blob:x', revokeObjectURL: vi.fn() }))
        await abrir('/conta')
        const usuario = userEvent.setup()
        const s = await secao()

        ;(await s.findByRole('button', { name: 'Gerar códigos novos' })).focus()
        await usuario.keyboard('{Enter}')
        expect(s.getByLabelText('Senha da conta')).toHaveFocus()
        await usuario.keyboard('senha-bem-comprida')
        await tabAte(usuario, () => s.getByLabelText(CAMPO))
        await usuario.keyboard('123456{Enter}')

        expect(await s.findByRole('heading', { name: 'Guarde os códigos de recuperação' })).toHaveFocus()
        await tabAte(usuario, () => s.getByRole('button', { name: 'Baixar .txt' }))
        await usuario.keyboard('{Enter}')
        expect(clique).toHaveBeenCalledTimes(1)
        clique.mockRestore()
        expect(s.getByRole('button', { name: 'Baixar .txt' })).toHaveFocus()
        await tabAte(usuario, () => s.getByRole('button', { name: 'Já guardei os códigos' }))
        await usuario.keyboard('{Enter}')
        await waitFor(() => expect(titulo(s)).toHaveFocus())

        await tabAte(usuario, () => s.getByRole('button', { name: 'Desligar o segundo fator' }))
        await usuario.keyboard('{Enter}')
        const senha = s.getByLabelText('Senha da conta')
        expect(senha).toHaveFocus()
        await usuario.keyboard('errada')
        await tabAte(usuario, () => s.getByLabelText(CAMPO))
        await usuario.keyboard('123456{Enter}')
        await waitFor(() => expect(senha).toHaveAccessibleDescription(/Senha incorreta\./))
        expect(senha).toHaveAttribute('aria-invalid', 'true')
        await waitFor(() => expect(senha).toHaveFocus())

        // O texto recusado está selecionado: digitar por cima e Enter manda de novo.
        await usuario.keyboard('senha-bem-comprida')
        // Depois de uma recusa, pelo botão: o `change` que o Enter dispara no navegador o user-event não simula.
        await tabAte(usuario, () => s.getByRole('button', { name: 'Desligar' }))
        await usuario.keyboard('{Enter}')
        expect(await s.findByText('Desligado: você entra só com a senha.')).toBeInTheDocument()
        await waitFor(() => expect(titulo(s)).toHaveFocus())
        expect(corpos(chamadas, `${ROTA}/desligamento`)).toHaveLength(2)
    })

    it.each(['Ligar o segundo fator', 'Gerar códigos novos', 'Desligar o segundo fator'])(
        'SegundoFator_CancelarPeloTeclado_FocoNoTituloDaSecao: %s',
        async (acao) => {
            daEquipe(fatorNoServidor({ ligado: acao !== 'Ligar o segundo fator', codigosRestantes: 10 }))
            await abrir('/conta')
            const usuario = userEvent.setup()
            const s = await secao()
            ;(await s.findByRole('button', { name: acao })).focus()
            await usuario.keyboard('{Enter}')
            await tabAte(usuario, () => s.getByRole('button', { name: 'Cancelar' }))
            await usuario.keyboard('{Enter}')
            await waitFor(() => expect(titulo(s)).toHaveFocus())
        },
    )

    // Ligado ou desligado em outra aba: o 422 volta ao começo, com o resumo relido e o foco no título.
    it.each([
        ['Gerar códigos novos', 'Gerar códigos novos', 'codigos'],
        ['Desligar o segundo fator', 'Desligar', 'desligamento'],
    ])('SegundoFator_%s com o fator já desligado (422)_VoltaComOAvisoERelê', async (abrirPasso, acao, rota) => {
        const aviso = 'O segundo fator não está ligado.'
        let ligado = true
        daEquipe({
            ...fatorNoServidor(),
            'GET /api/v1/auth/conta': () =>
                json({
                    email: perfil.email,
                    emailConfirmado: true,
                    trocaEmail: null,
                    segundoFator: { ligado, codigosRestantes: ligado ? 10 : 0 },
                }),
            [`POST ${ROTA}/${rota}`]: () => {
                ligado = false
                return situacaoMudou(aviso)
            },
        })
        await abrir('/conta')
        const usuario = userEvent.setup()
        const s = await secao()
        await usuario.click(await s.findByRole('button', { name: abrirPasso }))
        await usuario.type(s.getByLabelText('Senha da conta'), 'senha-bem-comprida')
        await usuario.type(s.getByLabelText(CAMPO), '123456')
        await usuario.click(s.getByRole('button', { name: acao }))

        expect(await screen.findByText(aviso)).toBeInTheDocument()
        expect(await s.findByText('Desligado: você entra só com a senha.')).toBeInTheDocument()
        await waitFor(() => expect(titulo(s)).toHaveFocus())
    })

    // Um segundo Enter durante o envio não repete o pedido: o 422 da repetição levaria os códigos embora.
    it('SegundoFator_EnterDuasVezesNoCodigo_EnviaUmaVezEOsCodigosFicam', async () => {
        const rotas = fatorNoServidor()
        let soltar = () => {}
        const espera = new Promise<void>((resolver) => (soltar = resolver))
        let envios = 0
        const chamadas = daEquipe({
            ...rotas,
            [`POST ${ROTA}/confirmacao`]: async (c, url) => {
                if (++envios > 1) {
                    await new Promise((r) => setTimeout(r, 50))
                    return situacaoMudou('O segundo fator já está ligado.')
                }
                await espera
                return rotas[`POST ${ROTA}/confirmacao`]!(c, url)
            },
        })
        await abrir('/conta')
        const { usuario, s } = await ateOQrCode()
        await usuario.type(s.getByLabelText(CAMPO), '123456{Enter}')
        await usuario.keyboard('{Enter}')
        soltar()
        await s.findByRole('list', { name: 'Códigos de recuperação' })
        await new Promise((r) => setTimeout(r, 150))

        expect(s.queryByRole('list', { name: 'Códigos de recuperação' })).toBeInTheDocument()
        expect(corpos(chamadas, `${ROTA}/confirmacao`)).toHaveLength(1)
    })

    // Rodada 2: dois envios antes de o React renderizar de novo (o `isPending` ainda não chegou à tela).
    const formulariosDoPasso = [
        { passo: 'Ligar', abre: 'Ligar o segundo fator', acao: 'Continuar', rota: 'ativacao', ligado: false },
        { passo: 'Gerar', abre: 'Gerar códigos novos', acao: 'Gerar códigos novos', rota: 'codigos', ligado: true },
        { passo: 'Desligar', abre: 'Desligar o segundo fator', acao: 'Desligar', rota: 'desligamento', ligado: true },
    ]
    for (const { passo, abre, acao, rota, ligado } of formulariosDoPasso)
        it(`SegundoFator_${passo}DoisEnviosNoMesmoTick_EnviaUmaVez`, async () => {
            const chamadas = daEquipe(fatorNoServidor({ ligado, codigosRestantes: ligado ? 5 : 0 }))
            await abrir('/conta')
            const usuario = userEvent.setup()
            const s = await secao()
            await usuario.click(await s.findByRole('button', { name: abre }))
            await usuario.type(s.getByLabelText('Senha da conta'), 'senha-bem-comprida')
            if (ligado) await usuario.type(s.getByLabelText(CAMPO), '123456')
            const formulario = s.getByRole('button', { name: acao }).closest('form')!
            fireEvent.submit(formulario)
            fireEvent.submit(formulario)

            await waitFor(() => expect(formulario).not.toBeInTheDocument())
            expect(corpos(chamadas, `${ROTA}/${rota}`)).toHaveLength(1)
        })

    it('SegundoFator_ConfirmarDoisEnviosNoMesmoTick_EnviaUmaVez', async () => {
        const chamadas = daEquipe(fatorNoServidor())
        await abrir('/conta')
        const { usuario, s } = await ateOQrCode()
        await usuario.type(s.getByLabelText(CAMPO), '123456')
        const formulario = s.getByRole('button', { name: 'Ligar' }).closest('form')!
        fireEvent.submit(formulario)
        fireEvent.submit(formulario)

        await s.findByRole('list', { name: 'Códigos de recuperação' })
        expect(corpos(chamadas, `${ROTA}/confirmacao`)).toHaveLength(1)
    })

    it('SegundoFator_CodigoRecusado_DeixaEnviarDeNovo', async () => {
        const rotas = fatorNoServidor()
        const respostas = [() => erroDeCampo('codigo', 'Código incorreto.'), rotas[`POST ${ROTA}/confirmacao`]!]
        const chamadas = daEquipe({ ...rotas, [`POST ${ROTA}/confirmacao`]: (c, url) => respostas.shift()!(c, url) })
        await abrir('/conta')
        const { usuario, s } = await ateOQrCode()
        const campo = s.getByLabelText(CAMPO)
        await usuario.type(campo, '000000{Enter}')
        await waitFor(() => expect(campo).toHaveAccessibleDescription(/Código incorreto\./))
        await usuario.clear(campo)
        await usuario.type(campo, '123456')
        await usuario.click(s.getByRole('button', { name: 'Ligar' }))

        await s.findByRole('list', { name: 'Códigos de recuperação' })
        expect(corpos(chamadas, `${ROTA}/confirmacao`)).toEqual([{ codigo: '000000' }, { codigo: '123456' }])
    })

    // F20-43: a resposta de um pedido antigo (aqui, uma ativação cancelada no mesmo tick do envio) chega com os códigos na tela.
    const atrasadas = [
        { resposta: 'Certa', chega: () => json({ chave: CHAVE, uri: URI }) },
        { resposta: 'SituacaoMudou', chega: () => situacaoMudou('O segundo fator já está ligado.') },
    ]
    for (const { resposta, chega } of atrasadas)
        it(`CodigosDeRecuperacao_RespostaAtrasada${resposta}_ContinuamNaTela`, async () => {
            const rotas = fatorNoServidor()
            let soltar = () => {}
            const espera = new Promise<void>((resolver) => (soltar = resolver))
            let pedidos = 0
            daEquipe({
                ...rotas,
                [`POST ${ROTA}/ativacao`]: async (c, url) => {
                    if (++pedidos > 1) return rotas[`POST ${ROTA}/ativacao`]!(c, url)
                    await espera
                    return chega()
                },
            })
            await abrir('/conta')
            const usuario = userEvent.setup()
            const s = await secao()
            await usuario.click(await s.findByRole('button', { name: 'Ligar o segundo fator' }))
            await usuario.type(s.getByLabelText('Senha da conta'), 'senha-bem-comprida')
            const cancelar = s.getByRole('button', { name: 'Cancelar' })
            fireEvent.submit(cancelar.closest('form')!)
            fireEvent.click(cancelar)
            await ateOsCodigos()
            expect(pedidos).toBe(2)

            soltar()
            await new Promise((r) => setTimeout(r, 100))
            expect(s.getByRole('list', { name: 'Códigos de recuperação' })).toBeInTheDocument()
            await usuario.click(s.getByRole('button', { name: 'Já guardei os códigos' }))
            expect(await s.findByText(/Restam 10 códigos de recuperação\./)).toBeInTheDocument()
        })

    it('TrocasDeSenhaEDeEmail_DoisEnviosNoMesmoTick_EnviamUmaVez', async () => {
        const chamadas = daEquipe({
            ...fatorNoServidor({ ligado: true, codigosRestantes: 10 }),
            'POST /api/v1/auth/conta/senha': () => new Response(null, { status: 204 }),
            'POST /api/v1/auth/conta/email': () => new Response(null, { status: 202 }),
        })
        await abrir('/conta')
        const usuario = userEvent.setup()
        const duasVezes = (formulario: HTMLFormElement) => {
            fireEvent.submit(formulario)
            fireEvent.submit(formulario)
        }

        const senha = await secao('Senha')
        await usuario.type(await senha.findByLabelText(CAMPO), '123456')
        await usuario.type(senha.getByLabelText('Senha atual'), 'senha-bem-comprida')
        await usuario.type(senha.getByLabelText('Senha nova'), 'outra-senha-comprida')
        await usuario.type(senha.getByLabelText('Repita a senha nova'), 'outra-senha-comprida')
        duasVezes(senha.getByRole('button', { name: 'Trocar senha' }).closest('form')!)
        await screen.findByText(/^Senha trocada\./)
        expect(corpos(chamadas, '/api/v1/auth/conta/senha')).toHaveLength(1)

        const email = await secao('E-mail da conta')
        await usuario.type(email.getByLabelText('E-mail novo'), 'nova@exemplo.com')
        await usuario.type(email.getByLabelText('Senha'), 'senha-bem-comprida')
        await usuario.type(email.getByLabelText(CAMPO), '654321')
        duasVezes(email.getByRole('button', { name: 'Trocar e-mail' }).closest('form')!)
        await screen.findByText(/^Confira a caixa de nova@exemplo\.com/)
        expect(corpos(chamadas, '/api/v1/auth/conta/email')).toHaveLength(1)
    })

    it.each([
        ['rede', () => Promise.reject(new TypeError('Failed to fetch'))],
        ['429', () => json({ status: 429, detail: 'Muitas tentativas.' }, 429)],
    ])('GerarCodigosETrocarSenha_DepoisDeFalha_%s_EnviaDeNovo', async (_, falha) => {
        const rotas = fatorNoServidor({ ligado: true, codigosRestantes: 5 })
        const gerar: Rotas[string][] = [falha, rotas[`POST ${ROTA}/codigos`]!]
        const trocar: Rotas[string][] = [falha, () => new Response(null, { status: 204 })]
        const chamadas = daEquipe({
            ...rotas,
            [`POST ${ROTA}/codigos`]: (c, url) => gerar.shift()!(c, url),
            'POST /api/v1/auth/conta/senha': (c, url) => trocar.shift()!(c, url),
        })
        await abrir('/conta')
        const usuario = userEvent.setup()

        const senha = await secao('Senha')
        await usuario.type(await senha.findByLabelText(CAMPO), '123456')
        await usuario.type(senha.getByLabelText('Senha atual'), 'senha-bem-comprida')
        await usuario.type(senha.getByLabelText('Senha nova'), 'outra-senha-comprida')
        await usuario.type(senha.getByLabelText('Repita a senha nova'), 'outra-senha-comprida{Enter}')
        await senha.findByRole('alert')
        await usuario.click(senha.getByRole('button', { name: 'Trocar senha' }))
        expect(await screen.findByText(/^Senha trocada\./)).toBeInTheDocument()

        const s = await secao()
        await usuario.click(await s.findByRole('button', { name: 'Gerar códigos novos' }))
        await usuario.type(s.getByLabelText('Senha da conta'), 'senha-bem-comprida')
        await usuario.type(s.getByLabelText(CAMPO), '123456{Enter}')
        await s.findByRole('alert')
        await usuario.click(s.getByRole('button', { name: 'Gerar códigos novos' }))
        expect(await s.findByRole('list', { name: 'Códigos de recuperação' })).toBeInTheDocument()

        expect(corpos(chamadas, '/api/v1/auth/conta/senha')).toHaveLength(2)
        expect(corpos(chamadas, `${ROTA}/codigos`)).toHaveLength(2)
    })

    it('TextoDosCodigos_Conteudo_SoOProdutoOsCodigosEAsInstrucoes', () => {
        expect(textoDosCodigos(['AAAA', 'BBBB']).split('\r\n')).toEqual([
            'Códigos de recuperação do Acordu',
            '',
            'AAAA',
            'BBBB',
            '',
            'Cada código vale uma vez, no lugar do código do aplicativo autenticador.',
            'Gerar códigos novos ou desligar o segundo fator invalida estes.',
            '',
        ])
    })

    it('TrocaDeSenha_CodigoErrado_ErroNoCodigoComFoco', async () => {
        daEquipe({
            ...fatorNoServidor({ ligado: true, codigosRestantes: 10 }),
            'POST /api/v1/auth/conta/senha': () => erroDeCampo('codigo', 'Código incorreto.'),
        })
        await abrir('/conta')
        const usuario = userEvent.setup()
        const s = await secao('Senha')
        const codigo = await s.findByLabelText(CAMPO)
        await usuario.type(s.getByLabelText('Senha atual'), 'senha-bem-comprida')
        await usuario.type(s.getByLabelText('Senha nova'), 'uma-senha-nova-comprida')
        await usuario.type(s.getByLabelText('Repita a senha nova'), 'uma-senha-nova-comprida')
        await usuario.type(codigo, '000000{Enter}')

        await waitFor(() => expect(codigo).toHaveAccessibleDescription(/Código incorreto\./))
        await waitFor(() => expect(codigo).toHaveFocus())
    })

    it('TrocaDeSenhaEDeEmail_SemSegundoFator_NaoPedemCodigo', async () => {
        const chamadas = daEquipe({
            ...fatorNoServidor(),
            'POST /api/v1/auth/conta/senha': () => new Response(null, { status: 204 }),
        })
        await abrir('/conta')
        const usuario = userEvent.setup()
        await (await secao()).findByText('Desligado: você entra só com a senha.')
        const s = await secao('Senha')
        for (const nome of ['Senha', 'E-mail da conta'])
            expect((await secao(nome)).queryByLabelText(CAMPO)).not.toBeInTheDocument()
        await usuario.type(s.getByLabelText('Senha atual'), 'senha-bem-comprida')
        await usuario.type(s.getByLabelText('Senha nova'), 'uma-senha-nova-comprida')
        await usuario.type(s.getByLabelText('Repita a senha nova'), 'uma-senha-nova-comprida{Enter}')

        expect(await screen.findByText(/^Senha trocada\./)).toBeInTheDocument()
        expect(corpos(chamadas, '/api/v1/auth/conta/senha')).toStrictEqual([
            { senhaAtual: 'senha-bem-comprida', senhaNova: 'uma-senha-nova-comprida' },
        ])
    })
})

describe('portal: segundo fator em Minha conta (F20g)', () => {
    beforeEach(preparar)
    afterEach(() => vi.unstubAllGlobals())

    // F20-39
    it('Portal_MenuDoContato_MinhaContaComSenhaSessoesESegundoFatorSemTrocaDeEmail', async () => {
        comContato({
            ...fatorNoServidor(),
            'GET /api/v1/portal/solicitacoes': () => json({ itens: [], pagina: 1, tamanhoPagina: 20, total: 0 }),
        })
        const roteador = await abrir('/portal')
        const usuario = userEvent.setup()
        await usuario.click(await screen.findByRole('button', { name: /, menu$/ }))
        await usuario.click(await screen.findByRole('menuitem', { name: 'Minha conta' }))

        await waitFor(() => expect(roteador.state.location.pathname).toBe('/portal/conta'))
        for (const nome of ['Senha', 'Segundo fator', 'Sessões abertas'])
            expect(await screen.findByRole('region', { name: nome })).toBeInTheDocument()
        expect(screen.queryByRole('region', { name: /E-mail/ })).not.toBeInTheDocument()
        expect(screen.queryByLabelText('E-mail novo')).not.toBeInTheDocument()

        await ateOsCodigos()
    })
})
