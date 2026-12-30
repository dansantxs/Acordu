import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { fecharAvisos } from '@/shared/avisos/avisos'
import { reiniciarParaTestes } from '@/shared/sessao/sessao'
import { abrir, comPerfil, json, type Rotas } from '@/testes/app'

const problema = (status: number, tipo: string, detail: string) =>
    json({ status, type: `https://acordu.app.br/erros/${tipo}`, title: 'Recusado', detail }, status)

const contato = (id: string, nome: string, ativo = true) => ({
    id,
    nome,
    email: `${id}@bomgrao.com`,
    telefone: null,
    cargo: 'Gerente',
    ativo,
    temConta: false,
    acessoPortal: null,
    anonimizadoEm: null,
})

const padaria = {
    id: 'c1',
    nome: 'Padaria Bom Grão',
    documento: null,
    observacoes: 'Atende de manhã.',
    ativo: true,
    versao: '1',
    razaoSocial: null,
    inscricaoEstadual: null,
    email: null,
    telefone: null,
    endereco: null,
    responsavel: null,
    etiquetas: [],
    contatos: [contato('k1', 'Marta Souza'), contato('k2', 'Pedro Lima', false)],
}

/**
 * A ficha foi lida na versão 1 e o cliente mudou para `agora` (versão 2) no meio: gravar com a 1 dá `409`, e com a 2, a
 * resposta dada.
 */
async function fichaVelha(
    gravacao: string,
    { aba = 'contatos', antes = {}, agora = {}, resposta = () => json({}) as Response } = {},
) {
    let mudou = false
    const rotas: Rotas = {
        'GET /api/v1/equipe': () => json([]),
        'GET /api/v1/clientes/etiquetas': () => json([]),
        'GET /api/v1/clientes': () => json({ itens: [], pagina: 1, tamanhoPagina: 50, total: 0 }),
        'GET /api/v1/clientes/c1': () =>
            json(mudou ? { ...padaria, ...antes, versao: '2', ...agora } : { ...padaria, ...antes }),
        [gravacao]: () => {
            if (mudou) return resposta()
            mudou = true
            return problema(
                409,
                'conflito-versao',
                'O recurso foi alterado por outra requisição. Recarregue e tente de novo.',
            )
        },
    }
    const chamadas = comPerfil(['cliente.ver', 'cliente.gerenciar'], rotas)
    await abrir(`/clientes/c1?secao=${aba}`)
    const [metodo, caminho] = gravacao.split(' ')
    const gravacoes = () => chamadas.filter((c) => c.metodo === metodo && c.caminho === caminho)
    return { usuario: userEvent.setup(), gravacoes }
}

const MUDOU = /mudou desde que você abriu a tela, que já mostra os dados de agora/
const MUDOU_NA_JANELA =
    /mudou desde que você abriu a janela\. O formulário continua como você deixou: se salvar de novo, todos os campos/

describe('ficha do cliente aberta de antes de outra gravação (F22b)', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => {
        fecharAvisos()
        vi.unstubAllGlobals()
    })

    it('EditarContato_409_JanelaFicaComOTextoESalvarDeNovoPassa', async () => {
        const { usuario, gravacoes } = await fichaVelha('PATCH /api/v1/clientes/c1/contatos/k1', {
            agora: { contatos: [{ ...contato('k1', 'Marta S. Prado'), cargo: 'Sócia' }] },
        })
        await usuario.click(await screen.findByRole('button', { name: 'Editar Marta Souza' }))
        const janela = await screen.findByRole('dialog', { name: 'Editar contato' })
        const nome = within(janela).getByLabelText('Nome')
        await usuario.clear(nome)
        await usuario.type(nome, 'Marta Prado')
        await usuario.click(within(janela).getByRole('button', { name: 'Salvar' }))

        expect(await within(janela).findByText(MUDOU_NA_JANELA)).toBeInTheDocument()
        expect(within(janela).getByLabelText('Nome')).toBe(nome)
        expect(nome).toHaveValue('Marta Prado')
        expect(within(janela).getByLabelText('Cargo')).toHaveValue('Gerente')

        await usuario.click(within(janela).getByRole('button', { name: 'Salvar' }))
        await vi.waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
        expect(gravacoes().map((c) => c.ifMatch)).toEqual(['"1"', '"2"'])
        expect(gravacoes()[1]!.corpo).toMatchObject({ nome: 'Marta Prado', cargo: 'Gerente' })
    })

    it('EditarContato_AnonimizadoNoMeio_SegundaTentativaMostraARecusa', async () => {
        const recusa = 'Contato anonimizado não pode ser editado.'
        const { usuario, gravacoes } = await fichaVelha('PATCH /api/v1/clientes/c1/contatos/k1', {
            agora: {
                contatos: [
                    {
                        ...contato('k1', 'Contato removido 1', false),
                        email: '',
                        cargo: null,
                        anonimizadoEm: '2026-12-30T12:00:00Z',
                    },
                ],
            },
            resposta: () => problema(422, 'transicao-invalida', recusa),
        })
        await usuario.click(await screen.findByRole('button', { name: 'Editar Marta Souza' }))
        const janela = await screen.findByRole('dialog', { name: 'Editar contato' })
        await usuario.type(within(janela).getByLabelText('Cargo'), ' geral')
        await usuario.click(within(janela).getByRole('button', { name: 'Salvar' }))
        await within(janela).findByText(MUDOU_NA_JANELA)

        await usuario.click(within(janela).getByRole('button', { name: 'Salvar' }))
        expect(await within(janela).findByText(recusa)).toBeInTheDocument()
        expect(within(janela).getByLabelText('Cargo')).toHaveValue('Gerente geral')
        expect(gravacoes()).toHaveLength(2)

        await usuario.click(within(janela).getByRole('button', { name: 'Cancelar' }))
        await vi.waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
        expect(screen.queryByText('Marta Souza')).not.toBeInTheDocument()
    })

    it('EditarCliente_409_JanelaFicaComOTextoESalvarDeNovoPassa', async () => {
        const { usuario, gravacoes } = await fichaVelha('PATCH /api/v1/clientes/c1', {
            aba: 'resumo',
            agora: { nome: 'Padaria Nova', observacoes: 'Atende à tarde.', inscricaoEstadual: 'ISENTO' },
        })
        await usuario.click(await screen.findByRole('button', { name: 'Editar' }))
        const janela = await screen.findByRole('dialog', { name: 'Editar cliente' })
        const observacoes = within(janela).getByLabelText('Observações')
        await usuario.type(observacoes, ' Ligar antes.')
        await usuario.click(within(janela).getByRole('button', { name: 'Salvar' }))

        expect(await within(janela).findByText(MUDOU_NA_JANELA)).toBeInTheDocument()
        expect(within(janela).getByLabelText('Observações')).toBe(observacoes)
        expect(observacoes).toHaveValue('Atende de manhã. Ligar antes.')
        expect(within(janela).getByLabelText('Nome')).toHaveValue('Padaria Bom Grão')

        await usuario.click(within(janela).getByRole('button', { name: 'Salvar' }))
        await vi.waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
        expect(gravacoes().map((c) => c.ifMatch)).toEqual(['"1"', '"2"'])
        expect(gravacoes()[1]!.corpo).toMatchObject({
            nome: 'Padaria Bom Grão',
            observacoes: 'Atende de manhã. Ligar antes.',
            inscricaoEstadual: null,
        })
    })

    it.each([
        [
            'contato',
            'DELETE /api/v1/clientes/c1/contatos/k1',
            'Inativar Marta Souza',
            'Inativar contato',
            'Marta Souza',
        ],
        ['cliente', 'DELETE /api/v1/clientes/c1', 'Inativar', 'Inativar cliente', 'Padaria Bom Grão'],
    ])('Inativar_%s409_ConfirmarDeNovoNaMesmaJanelaPassa', async (_, gravacao, botao, acao, nome) => {
        const { usuario, gravacoes } = await fichaVelha(gravacao, {
            resposta: () => new Response(null, { status: 204 }),
        })
        await usuario.click(await screen.findByRole('button', { name: botao }))
        const janela = await screen.findByRole('dialog', { name: `Inativar ${nome}?` })
        await usuario.click(within(janela).getByRole('button', { name: acao }))
        expect(await within(janela).findByText(MUDOU)).toBeInTheDocument()

        await usuario.click(within(janela).getByRole('button', { name: acao }))
        expect(await screen.findByText(`${nome} foi inativado.`)).toBeInTheDocument()
        expect(gravacoes().map((c) => c.ifMatch)).toEqual(['"1"', '"2"'])
    })

    it.each([
        ['contato', 'POST /api/v1/clientes/c1/contatos/k2/reativacao', 'Reativar Pedro Lima', true],
        ['cliente', 'POST /api/v1/clientes/c1/reativacao', 'Reativar cliente', false],
    ])('Reativar_%s409_AvisaEDeNovoPassa', async (_, gravacao, botao, ativo) => {
        const { usuario, gravacoes } = await fichaVelha(gravacao, { antes: { ativo } })
        if (ativo) await usuario.click(await screen.findByRole('button', { name: 'Ver contatos inativos (1)' }))
        await usuario.click(await screen.findByRole('button', { name: botao }))
        expect(await screen.findByText(MUDOU)).toBeInTheDocument()

        await usuario.click(screen.getByRole('button', { name: botao }))
        expect(await screen.findByText(/foi reativado/)).toBeInTheDocument()
        expect(gravacoes().map((c) => c.ifMatch)).toEqual(['"1"', '"2"'])
    })
})

const inativo = (id: string, nome: string) => ({ contatos: [contato(id, nome, false)] })

describe('o que mudou no meio não é o campo da janela (F22b)', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => {
        fecharAvisos()
        vi.unstubAllGlobals()
    })

    it.each([
        [
            'ContatoInativado',
            'Editar Marta Souza',
            'Editar contato',
            'Cargo',
            '/contatos/k1',
            inativo('k1', 'Marta Souza'),
        ],
        [
            'ClienteInativadoNaJanelaDoContato',
            'Editar Marta Souza',
            'Editar contato',
            'Cargo',
            '/contatos/k1',
            { ativo: false },
        ],
        ['ClienteInativadoNaJanelaDoCliente', 'Editar', 'Editar cliente', 'Observações', '', { ativo: false }],
    ])('Editar_%s_JanelaContinuaESalvarDeNovoPassa', async (_, botao, titulo, rotulo, caminho, agora) => {
        const { usuario, gravacoes } = await fichaVelha(`PATCH /api/v1/clientes/c1${caminho}`, {
            aba: caminho ? 'contatos' : 'resumo',
            agora,
        })
        await usuario.click(await screen.findByRole('button', { name: botao }))
        const janela = await screen.findByRole('dialog', { name: titulo })
        const campo = within(janela).getByLabelText(rotulo)
        await usuario.type(campo, ' X')
        const digitado = (campo as HTMLInputElement).value
        await usuario.click(within(janela).getByRole('button', { name: 'Salvar' }))

        expect(await within(janela).findByText(MUDOU_NA_JANELA)).toBeInTheDocument()
        expect(campo).toHaveValue(digitado)

        await usuario.click(within(janela).getByRole('button', { name: 'Salvar' }))
        await vi.waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
        expect(gravacoes().map((c) => c.ifMatch)).toEqual(['"1"', '"2"'])
    })
})

/** A primeira gravação recebe `recusa`; a releitura da ficha, se houver, espera `soltar` quando `segurar`. */
async function fichaComRecusa(gravacao: string, recusa: () => Response, segurar = false) {
    let soltar = () => {}
    const liberada = new Promise<void>((resolver) => (soltar = resolver))
    let gravou = 0
    const chamadas = comPerfil(['cliente.ver', 'cliente.gerenciar'], {
        'GET /api/v1/equipe': () => json([]),
        'GET /api/v1/clientes/etiquetas': () => json([]),
        'GET /api/v1/clientes/c1': async () => {
            if (gravou && segurar) await liberada
            return json({ ...padaria, versao: gravou ? '2' : '1' })
        },
        [gravacao]: () => (gravou++ ? json({}) : recusa()),
    })
    await abrir('/clientes/c1?secao=contatos')
    const leituras = () => chamadas.filter((c) => c.metodo === 'GET' && c.caminho === '/api/v1/clientes/c1').length
    const [metodo, caminho] = gravacao.split(' ')
    const gravacoes = () => chamadas.filter((c) => c.metodo === metodo && c.caminho === caminho)
    return { usuario: userEvent.setup(), leituras, gravacoes, soltar: () => soltar() }
}

describe('outros erros e envio único na ficha (F22b)', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => {
        fecharAvisos()
        vi.unstubAllGlobals()
    })

    const outros: [string, number, string, string][] = [
        ['400', 400, 'validacao', 'Pedido inválido.'],
        ['409DeOutroTipo', 409, 'outro-conflito', 'Outro conflito.'],
        ['422', 422, 'transicao-invalida', 'Não dá para fazer isso agora.'],
        ['500', 500, 'erro-interno', 'O servidor não conseguiu concluir agora. Tente de novo em instantes.'],
    ]

    it.each(outros)('EditarContato_%s_NaoReleENaoTrocaAMensagem', async (_, status, tipo, texto) => {
        const { usuario, leituras } = await fichaComRecusa('PATCH /api/v1/clientes/c1/contatos/k1', () =>
            problema(status, tipo, texto),
        )
        await usuario.click(await screen.findByRole('button', { name: 'Editar Marta Souza' }))
        const janela = await screen.findByRole('dialog', { name: 'Editar contato' })
        const antes = leituras()
        await usuario.click(within(janela).getByRole('button', { name: 'Salvar' }))

        expect(await within(janela).findByText(texto)).toBeInTheDocument()
        expect(leituras()).toBe(antes)
    })

    it.each(outros)('Reativar_%s_NaoReleENaoTrocaAMensagem', async (_, status, tipo, texto) => {
        const { usuario, leituras } = await fichaComRecusa('POST /api/v1/clientes/c1/contatos/k2/reativacao', () =>
            problema(status, tipo, texto),
        )
        await usuario.click(await screen.findByRole('button', { name: 'Ver contatos inativos (1)' }))
        const antes = leituras()
        await usuario.click(screen.getByRole('button', { name: 'Reativar Pedro Lima' }))

        expect(await screen.findByText(texto)).toBeInTheDocument()
        expect(leituras()).toBe(antes)
    })

    const conflito = () => problema(409, 'conflito-versao', 'Recarregue.')

    it('EditarContato_DuranteAReleitura_UmEnvioSoEAMensagemEsperaAFicha', async () => {
        const { usuario, leituras, gravacoes, soltar } = await fichaComRecusa(
            'PATCH /api/v1/clientes/c1/contatos/k1',
            conflito,
            true,
        )
        await usuario.click(await screen.findByRole('button', { name: 'Editar Marta Souza' }))
        const janela = await screen.findByRole('dialog', { name: 'Editar contato' })
        const antes = leituras()
        const salvar = within(janela).getByRole('button', { name: 'Salvar' })
        await usuario.click(salvar)
        await vi.waitFor(() => expect(leituras()).toBe(antes + 1))

        await usuario.click(salvar)
        await usuario.type(within(janela).getByLabelText('Nome'), '{Enter}')
        expect(gravacoes()).toHaveLength(1)
        expect(within(janela).queryByText(MUDOU_NA_JANELA)).not.toBeInTheDocument()

        soltar()
        expect(await within(janela).findByText(MUDOU_NA_JANELA)).toBeInTheDocument()
    })

    it('InativarContato_DuranteAReleitura_UmEnvioSo', async () => {
        const { usuario, leituras, gravacoes, soltar } = await fichaComRecusa(
            'DELETE /api/v1/clientes/c1/contatos/k1',
            conflito,
            true,
        )
        await usuario.click(await screen.findByRole('button', { name: 'Inativar Marta Souza' }))
        const janela = await screen.findByRole('dialog', { name: 'Inativar Marta Souza?' })
        const antes = leituras()
        const confirmar = within(janela).getByRole('button', { name: 'Inativar contato' })
        await usuario.click(confirmar)
        await vi.waitFor(() => expect(leituras()).toBe(antes + 1))

        await usuario.click(confirmar)
        expect(gravacoes()).toHaveLength(1)

        soltar()
        expect(await within(janela).findByText(MUDOU)).toBeInTheDocument()
    })

    it('ReativarContato_DuranteAReleitura_UmEnvioSo', async () => {
        const { usuario, leituras, gravacoes, soltar } = await fichaComRecusa(
            'POST /api/v1/clientes/c1/contatos/k2/reativacao',
            conflito,
            true,
        )
        await usuario.click(await screen.findByRole('button', { name: 'Ver contatos inativos (1)' }))
        const botao = screen.getByRole('button', { name: 'Reativar Pedro Lima' })
        const antes = leituras()
        await usuario.click(botao)
        await vi.waitFor(() => expect(leituras()).toBe(antes + 1))

        await usuario.click(botao)
        expect(gravacoes()).toHaveLength(1)

        soltar()
        expect(await screen.findByText(MUDOU)).toBeInTheDocument()
    })
})
