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
const MUDOU_NA_JANELA = /mudou desde que você abriu a janela\. O que você preencheu continua aqui/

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
