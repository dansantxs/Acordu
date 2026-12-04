import { act, screen, waitFor, within } from '@testing-library/react'
import { beforeEach, describe, expect, it } from 'vitest'
import { reiniciarParaTestes } from '@/shared/sessao/sessao'
import { abrir, comPerfil, json, type Rotas } from '@/testes/app'

const item = (id: string, extras: Record<string, unknown> = {}) => ({
    id,
    remetenteEmail: 'pedro@outro.com.br',
    remetenteNome: 'Pedro Araújo',
    assunto: 'Orçamento do forno',
    recebidoEm: '2026-12-04T13:05:00Z',
    motivo: 'DESCONHECIDO',
    quantidadeAnexos: 0,
    ...extras,
})

const lista = (itens: unknown[]) => () => json({ itens, pagina: 1, tamanhoPagina: 50, total: itens.length })

function comTriagem(pendentes: number, rotas: Rotas = {}, permissoes = ['solicitacao.ver', 'solicitacao.criar']) {
    return comPerfil(permissoes, {
        '/api/v1/triagem-email/resumo': () => json({ pendentes }),
        '/api/v1/triagem-email': lista([]),
        ...rotas,
    })
}

describe('triagem dos e-mails (F15k)', () => {
    beforeEach(() => reiniciarParaTestes())

    it('quem cria solicitação vê "Triagem" na capa, com quantos aguardam (F15-71)', async () => {
        comTriagem(3)
        await abrir('/')

        const capa = await screen.findByRole('navigation', { name: 'Principal' })
        const link = within(within(capa).getByRole('list', { name: 'Atendimento' })).getByRole('link', {
            name: /Triagem/,
        })
        expect(link).toHaveAttribute('href', '/triagem')
        expect(await within(link).findByText('3')).toBeInTheDocument()
        expect(link).toHaveAccessibleName('Triagem, 3 e-mails aguardando')
    })

    it('sem nada aguardando, a capa não mostra número', async () => {
        const chamadas = comTriagem(0)
        await abrir('/')

        const capa = await screen.findByRole('navigation', { name: 'Principal' })
        await esperarChamada(chamadas, '/api/v1/triagem-email/resumo')
        expect(within(capa).getByRole('link', { name: 'Triagem' })).toBeInTheDocument()
    })

    it('a contagem é lida de novo quando a janela volta ao foco, sem polling', async () => {
        const chamadas = comTriagem(1)
        await abrir('/')
        await screen.findByRole('navigation', { name: 'Principal' })
        await esperarChamada(chamadas, '/api/v1/triagem-email/resumo')
        const antes = chamadas.filter((c) => c.caminho === '/api/v1/triagem-email/resumo').length

        act(() => {
            window.dispatchEvent(new Event('visibilitychange'))
        })

        await esperarChamada(chamadas, '/api/v1/triagem-email/resumo', antes + 1)
    })

    it('sem solicitacao.criar (Leitor), o menu não mostra a triagem e a contagem não é pedida (F15-72)', async () => {
        const chamadas = comPerfil(['solicitacao.ver', 'tarefa.ver'])
        await abrir('/')

        const capa = await screen.findByRole('navigation', { name: 'Principal' })
        expect(within(capa).queryByRole('link', { name: /Triagem/ })).not.toBeInTheDocument()
        expect(chamadas.some((c) => c.caminho.startsWith('/api/v1/triagem-email'))).toBe(false)
    })

    it('a lista mostra os e-mails do mais novo, com o motivo de cada um (F15-71)', async () => {
        comTriagem(2, {
            '/api/v1/triagem-email': lista([
                item('i1', { motivo: 'MAIS_DE_UM_CLIENTE', quantidadeAnexos: 2 }),
                item('i2', {
                    remetenteNome: null,
                    remetenteEmail: 'sem-nome@exemplo.com',
                    assunto: null,
                    motivo: 'REMETENTE_NAO_CONFIRMADO',
                    recebidoEm: '2026-12-03T18:30:00Z',
                }),
            ]),
        })
        await abrir('/triagem')

        expect(await screen.findByRole('heading', { name: 'Triagem' })).toBeInTheDocument()
        const [, primeira, segunda] = await screen.findAllByRole('row')
        expect(screen.getAllByRole('row')).toHaveLength(3)
        if (!primeira || !segunda) throw new Error('a lista precisa de duas linhas')
        expect(within(primeira).getByText('Pedro Araújo')).toBeInTheDocument()
        expect(within(primeira).getByText('pedro@outro.com.br')).toBeInTheDocument()
        expect(within(primeira).getByText('2 anexos')).toBeInTheDocument()
        expect(within(primeira).getAllByText('Contato em mais de um cliente').length).toBeGreaterThan(0)
        expect(within(primeira).getByText('04/12 10:05')).toBeInTheDocument()
        expect(within(segunda).getByText('sem-nome@exemplo.com')).toBeInTheDocument()
        expect(within(segunda).getByText('(sem assunto)')).toBeInTheDocument()
        expect(within(segunda).getAllByText('Remetente não confirmado').length).toBeGreaterThan(0)
        // Só leitura no F15k: nenhuma ação na lista.
        expect(screen.queryByRole('button', { name: /Descartar|Converter|Juntar/ })).not.toBeInTheDocument()
    })

    it('sem e-mails, explica o que aparece ali', async () => {
        comTriagem(0)
        await abrir('/triagem')

        expect(await screen.findByText('Nenhum e-mail na triagem')).toBeInTheDocument()
    })

    it('a resposta 403 vira a mensagem de erro, sem lista', async () => {
        comTriagem(0, {
            '/api/v1/triagem-email': () =>
                json(
                    {
                        type: 'https://acordu.app.br/erros/sem-permissao',
                        title: 'Sem permissão',
                        status: 403,
                        detail: 'Você não tem permissão para esta ação.',
                    },
                    403,
                ),
        })
        await abrir('/triagem')

        expect(await screen.findByRole('alert')).toBeInTheDocument()
        expect(screen.queryByRole('table')).not.toBeInTheDocument()
    })
})

/** Espera até a rota ter sido chamada ao menos `vezes` vezes. */
async function esperarChamada(chamadas: { caminho: string }[], caminho: string, vezes = 1) {
    await waitFor(() => expect(chamadas.filter((c) => c.caminho === caminho).length).toBeGreaterThanOrEqual(vezes))
}
