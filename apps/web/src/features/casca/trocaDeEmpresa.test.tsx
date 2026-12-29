import { act, screen, waitFor, within } from '@testing-library/react'
import userEvent, { type UserEvent } from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { avisar } from '@/shared/avisos/avisos'
import { trocarEmpresa } from '@/shared/sessao/acoes'
import { abrirSessao, encerrarSessao, reiniciarParaTestes, renovar } from '@/shared/sessao/sessao'
import { abrirComoNaProducao, comContato, comPerfil, json, perfil, type Rotas } from '@/testes/app'
import {
    euDoToken,
    fecharAvisos,
    OUTRA,
    outraAbaManda,
    outraAbaTrocaPara,
    textosDosAvisos,
    tokenDe,
} from '@/testes/trocaDeEmpresa'

/** #403: o que foi digitado ou aberto numa empresa não passa para a outra quando a sessão troca. */
const PERMISSOES = [
    'cliente.ver',
    'cliente.gerenciar',
    'tarefa.ver',
    'tarefa.criar',
    'solicitacao.ver',
    'solicitacao.criar',
    'contrato.ver',
    'contrato.gerenciar',
    'recorrencia.gerenciar',
]
const DIGITADO = 'Segredo da Prado'
const lista = () => json({ itens: [], pagina: 1, tamanhoPagina: 50, total: 0 })
const PASSOU = `Você passou para a empresa ${OUTRA} em outra aba. O que não foi salvo nesta se perdeu.`

function app(rotas: Rotas = {}) {
    return comPerfil(PERMISSOES, {
        '/api/v1/auth/refresh': () => json(tokenDe('t1')),
        '/api/v1/auth/eu': euDoToken({ permissoes: PERMISSOES }),
        'POST /api/v1/auth/tenant-ativo': () => json(tokenDe('t2')),
        'GET /api/v1/equipe': () => json([{ id: perfil.usuarioId, nome: 'Ana Prado' }]),
        'GET /api/v1/categorias': () => json([]),
        'GET /api/v1/clientes/etiquetas': () => json([]),
        'GET /api/v1/clientes': lista,
        'GET /api/v1/tarefas': lista,
        'GET /api/v1/solicitacoes': lista,
        'GET /api/v1/contratos': lista,
        'GET /api/v1/recorrencias': lista,
        ...rotas,
    })
}

/** Abre a tela e a janela, e digita nela. */
async function digitarNaJanela(usuario: UserEvent, caminho: string, janela: string, campo: RegExp, valor = DIGITADO) {
    abrirComoNaProducao(caminho)
    await usuario.click(await screen.findByRole('button', { name: janela }))
    const dialogo = await screen.findByRole('dialog', { name: janela })
    await usuario.type(await within(dialogo).findByLabelText(campo), valor)
    expect(screen.getByDisplayValue(valor)).toBeInTheDocument()
    return dialogo
}

const naOutraEmpresa = () => waitFor(() => expect(screen.queryAllByText(new RegExp(OUTRA)).length).toBeGreaterThan(0))

describe('troca de empresa com a tela aberta', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => {
        fecharAvisos()
        vi.unstubAllGlobals()
    })

    it.each([
        ['/clientes', 'Novo cliente', /^Nome/, DIGITADO],
        ['/tarefas', 'Nova tarefa', /Título/, DIGITADO],
        ['/solicitacoes', 'Nova solicitação', /Título/, DIGITADO],
        ['/contratos', 'Novo contrato', /^Fim/, '2031-05-17'],
        ['/recorrencias', 'Nova recorrência', /Título/, DIGITADO],
    ])('Janela_OutraAbaTrocaDeEmpresa_ODigitadoSai: %s', async (caminho, janela, campo, valor) => {
        app()
        await digitarNaJanela(userEvent.setup(), caminho, janela, campo, valor)
        await act(() => outraAbaTrocaPara('t2'))
        await naOutraEmpresa()
        expect(screen.queryByDisplayValue(valor)).not.toBeInTheDocument()
        await waitFor(() => expect(textosDosAvisos()).toEqual([PASSOU]))
    })

    it('Janela_SalvarDepoisDaTroca_NadaVaiParaAOutraEmpresa', async () => {
        const chamadas = app({ 'POST /api/v1/clientes': () => json({ id: 'c9' }, 201) })
        const usuario = userEvent.setup()
        await digitarNaJanela(usuario, '/clientes', 'Novo cliente', /^Nome/)
        await act(() => outraAbaTrocaPara('t2'))
        await naOutraEmpresa()
        const salvar = screen.queryByRole('button', { name: 'Criar cliente' })
        if (salvar) await usuario.click(salvar)
        expect(chamadas.filter((c) => c.metodo === 'POST' && c.caminho === '/api/v1/clientes')).toEqual([])
    })

    it('Janela_TrocaComOPerfilNovoAindaACaminho_SaiNaHora', async () => {
        let soltar!: (r: Response) => void
        const eu = euDoToken({ permissoes: PERMISSOES })
        let vez = 0
        app({ '/api/v1/auth/eu': () => (vez++ === 0 ? eu() : new Promise<Response>((r) => (soltar = r))) })
        await digitarNaJanela(userEvent.setup(), '/clientes', 'Novo cliente', /^Nome/)
        await act(() => outraAbaTrocaPara('t2'))
        await waitFor(() => expect(vez).toBe(2))
        expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
        expect(screen.queryByText('Prado Consultoria')).not.toBeInTheDocument()
        await act(async () => soltar(eu()))
        await naOutraEmpresa()
    })

    it.each([
        ['nesta aba', () => renovar()],
        ['em outra aba', () => outraAbaManda({ tipo: 'token', token: tokenDe('t1', 3_500_000), troca: false })],
        // Entrar de novo na mesma conta e empresa também não é troca.
        [
            'novo login em outra aba',
            () => outraAbaManda({ tipo: 'token', token: tokenDe('t1', 3_500_000), troca: true }),
        ],
    ])('Janela_MesmaEmpresa_ODigitadoEOsAvisosFicam: %s', async (_, renovarSessao) => {
        app()
        const janela = await digitarNaJanela(userEvent.setup(), '/clientes', 'Novo cliente', /^Nome/)
        avisar('Tarefa concluída.', { desfazer: () => {} })
        await act(async () => void (await renovarSessao()))
        await act(async () => new Promise((r) => setTimeout(r, 50)))
        expect(janela).toBeInTheDocument()
        expect(screen.getByDisplayValue(DIGITADO)).toBeInTheDocument()
        expect(textosDosAvisos()).toEqual(['Tarefa concluída.'])
    })

    it('Renovacao_VoltaComAOutraEmpresaSemOSinalDaOutraAba_ETroca', async () => {
        let renovacoes = 0
        app({ '/api/v1/auth/refresh': () => json(tokenDe(renovacoes++ === 0 ? 't1' : 't2')) })
        await digitarNaJanela(userEvent.setup(), '/clientes', 'Novo cliente', /^Nome/)
        await act(async () => void (await renovar()))
        await naOutraEmpresa()
        expect(screen.queryByDisplayValue(DIGITADO)).not.toBeInTheDocument()
        await waitFor(() => expect(textosDosAvisos()).toEqual([PASSOU]))
    })

    it('Avisos_TrocaNestaAba_OsDaAnteriorSaemInclusiveOsNaEsperaESemAvisarATroca', async () => {
        app()
        abrirComoNaProducao('/clientes')
        await screen.findByRole('button', { name: 'Novo cliente' })
        const desfazer = vi.fn()
        // Mais do que a fila mostra de uma vez.
        act(() => ['a', 'b', 'c', 'd', 'e'].forEach((t) => avisar(`${t} de ${DIGITADO}`, { desfazer })))
        await act(() => trocarEmpresa('t2'))
        await naOutraEmpresa()
        await act(async () => new Promise((r) => setTimeout(r, 50)))
        expect(textosDosAvisos()).toEqual([])
        expect(desfazer).not.toHaveBeenCalled()
    })

    it('Sessao_AcabaEOutraPessoaEntra_NadaDaAnteriorFica', async () => {
        app()
        await digitarNaJanela(userEvent.setup(), '/clientes', 'Novo cliente', /^Nome/)
        act(() => void avisar(`Cliente ${DIGITADO} criado.`))
        act(() => encerrarSessao())
        expect(screen.queryByDisplayValue(DIGITADO)).not.toBeInTheDocument()
        expect(textosDosAvisos()).toEqual([])
        act(() => abrirSessao(tokenDe('t1', 3_600_000, 'u2')))
        await act(async () => new Promise((r) => setTimeout(r, 50)))
        expect(screen.queryByDisplayValue(DIGITADO)).not.toBeInTheDocument()
    })

    it('Sessao_AcabaEOutraContaEntraEmOutraAba_NaoDizQueAlgoSePerdeu', async () => {
        app()
        abrirComoNaProducao('/clientes')
        await screen.findByRole('button', { name: 'Novo cliente' })
        act(() => encerrarSessao())
        await act(() => outraAbaManda({ tipo: 'token', token: tokenDe('t2', 3_600_000, 'u2'), troca: true }))
        await act(async () => new Promise((r) => setTimeout(r, 100)))
        expect(textosDosAvisos()).toEqual([])
    })

    it('Janela_OPerfilNovoFalha_SaiEAvisaSemONomeDaEmpresa', async () => {
        const eu = euDoToken({ permissoes: PERMISSOES })
        let vez = 0
        app({ '/api/v1/auth/eu': () => (vez++ === 0 ? eu() : json({ status: 500 }, 500)) })
        await digitarNaJanela(userEvent.setup(), '/clientes', 'Novo cliente', /^Nome/)
        await act(() => outraAbaTrocaPara('t2'))
        await waitFor(() =>
            expect(textosDosAvisos()).toEqual([
                'Você passou para outra empresa em outra aba. O que não foi salvo nesta se perdeu.',
            ]),
        )
        expect(await screen.findByText('Esta página não carregou')).toBeInTheDocument()
        expect(screen.queryByDisplayValue(DIGITADO)).not.toBeInTheDocument()
    })

    it('Janela_OutraPessoaEntraEmOutraAba_SaiEDizQueAContaMudou', async () => {
        app()
        await digitarNaJanela(userEvent.setup(), '/clientes', 'Novo cliente', /^Nome/)
        await act(() => outraAbaManda({ tipo: 'token', token: tokenDe('t1', 3_600_000, 'u2'), troca: true }))
        await waitFor(() =>
            expect(textosDosAvisos()).toEqual([
                'Outra conta entrou em outra aba. O que não foi salvo nesta se perdeu.',
            ]),
        )
        expect(screen.queryByDisplayValue(DIGITADO)).not.toBeInTheDocument()
    })

    it('Portal_OutraAbaTrocaDeEmpresa_AMensagemDigitadaSai', async () => {
        const chamadas = comContato({
            '/api/v1/auth/refresh': () => json(tokenDe('t1')),
            '/api/v1/auth/eu': euDoToken({ clienteId: 'c1', escopoPortal: 'PROPRIAS', papel: 'Cliente' }),
        })
        abrirComoNaProducao('/portal/nova')
        const usuario = userEvent.setup()
        await usuario.type(await screen.findByRole('textbox', { name: /Assunto/ }), DIGITADO)
        await act(() => outraAbaTrocaPara('t2'))
        await waitFor(() => expect(textosDosAvisos()).toEqual([PASSOU]))
        expect(await screen.findByRole('textbox', { name: /Assunto/ })).toHaveValue('')
        expect(chamadas.some((c) => c.caminho === '/api/v1/portal/solicitacoes' && c.metodo === 'POST')).toBe(false)
    })
})
