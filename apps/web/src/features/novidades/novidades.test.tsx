import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { reiniciarParaTestes } from '@/shared/sessao/sessao'
import { FORNECEDOR, NOME_PADRAO_FORNECEDOR } from '@/shared/config/fornecedor'
import { abrir, comContato, comPerfil, json } from '@/testes/app'
import { NOTAS, notasDo } from './notas'
import { marcarVistas, reiniciarVistasParaTestes } from './vistas'

describe('novidades', () => {
    beforeEach(() => {
        reiniciarParaTestes()
        reiniciarVistasParaTestes()
    })
    afterEach(() => vi.unstubAllGlobals())

    it('o ponto no menu some depois de abrir Novidades, e o "já vi" fica no navegador', async () => {
        comPerfil([])
        await abrir('/ajuda')
        const menu = await screen.findByRole('navigation', { name: 'Principal' })
        const item = within(menu).getByRole('link', { name: 'Novidades, há novidades' })
        await userEvent.setup().click(item)
        expect(await screen.findByRole('heading', { level: 1, name: 'Novidades' })).toBeInTheDocument()
        expect(screen.getByRole('heading', { level: 2, name: notasDo('equipe')[0]!.titulo })).toBeInTheDocument()
        expect(await within(menu).findByRole('link', { name: 'Novidades' })).toBeInTheDocument()
        expect(localStorage.getItem('acordu.novidades.equipe')).toMatch(
            new RegExp(`^${notasDo('equipe')[0]!.data}\\|\\d{3}$`),
        )
    })

    it('nota nova no mesmo dia de uma já vista acende o ponto de novo', async () => {
        comPerfil([])
        marcarVistas('equipe')
        const extra = { ...notasDo('equipe')[0]!, titulo: 'Mais uma do dia' }
        NOTAS.unshift(extra)
        try {
            await abrir('/ajuda')
            const deNovo = await screen.findByRole('navigation', { name: 'Principal' })
            expect(await within(deNovo).findByRole('link', { name: 'Novidades, há novidades' })).toBeInTheDocument()
        } finally {
            NOTAS.splice(NOTAS.indexOf(extra), 1)
        }
    })

    it('"já vi" guardado no formato antigo (só a data) acende o ponto uma vez', async () => {
        localStorage.setItem('acordu.novidades.equipe', notasDo('equipe')[0]!.data)
        comPerfil([])
        await abrir('/ajuda')
        const menu = await screen.findByRole('navigation', { name: 'Principal' })
        expect(within(menu).getByRole('link', { name: 'Novidades, há novidades' })).toBeInTheDocument()
    })

    it('a equipe não vê as notas do cliente', async () => {
        comPerfil([])
        await abrir('/novidades')
        await screen.findByRole('heading', { level: 1, name: 'Novidades' })
        for (const n of notasDo('cliente')) expect(screen.queryByText(n.titulo)).not.toBeInTheDocument()
    })

    it('no portal, as novidades do cliente ficam no alto da Ajuda e apagam o ponto', async () => {
        comContato({
            'GET /api/v1/portal/solicitacoes': () => json({ itens: [], pagina: 1, tamanhoPagina: 20, total: 0 }),
        })
        await abrir('/portal')
        const portal = await screen.findByRole('navigation', { name: 'Portal' })
        await userEvent.setup().click(within(portal).getByRole('link', { name: 'Ajuda, há novidades' }))
        const novidades = await screen.findByRole('region', { name: 'Novidades' })
        expect(within(novidades).getByText(notasDo('cliente')[0]!.titulo)).toBeInTheDocument()
        expect(await within(portal).findByRole('link', { name: 'Ajuda' })).toBeInTheDocument()
    })

    it('o portal fica no Café mesmo com outro couro escolhido neste navegador', async () => {
        localStorage.setItem('acordu.couro', 'bordo')
        document.documentElement.dataset.couro = 'bordo'
        comContato({
            'GET /api/v1/portal/solicitacoes': () => json({ itens: [], pagina: 1, tamanhoPagina: 20, total: 0 }),
        })
        await abrir('/portal')
        await screen.findByRole('navigation', { name: 'Portal' })
        expect(document.documentElement.dataset.couro).toBeUndefined()
        localStorage.removeItem('acordu.couro')
    })

    // F19-101: a equipe vê, em linguagem de quem usa, o que o F19 trouxe (ordenar, filtrar, escolher colunas e exportar
    // as listas, e os gráficos); o portal não ganha item, e o texto não escreve o nome do fornecedor.
    it('Novidades_DepoisDoF19_ItemDaEquipeSobreListasEGraficosESemItemNoPortal', async () => {
        const nota = NOTAS.find((n) => n.titulo === 'Listas em tabela e gráficos')!
        expect(nota.publico).toBe('equipe')
        const texto = nota.itens.join(' ')
        for (const trecho of [
            'ordenar',
            'filtra',
            '"Colunas"',
            'neste navegador',
            '"Exportar CSV"',
            '10.000 linhas',
            'gráficos',
            '"Ver os números"',
            'teclado',
        ])
            expect(texto).toContain(trecho)
        for (const lista of ['Solicitações', 'Clientes', 'Contratos', 'Projetos', 'Recorrências', 'Auditoria'])
            expect(texto).toContain(lista)
        expect(texto).not.toContain(FORNECEDOR.nome)
        expect(texto).not.toContain(NOME_PADRAO_FORNECEDOR)
        expect(texto).not.toMatch(/\{\{.*fornecedor\}\}/)
        expect(notasDo('cliente').some((n) => n.data === nota.data)).toBe(false)

        comPerfil(['solicitacao.ver'])
        await abrir('/novidades')
        expect(await screen.findByRole('heading', { name: 'Listas em tabela e gráficos' })).toBeInTheDocument()
    })

    // F22-65
    it('Novidades_DepoisDoF22_ExplicamInativarEAnonimizarOQuePermaneceEQueNaoTemVolta', async () => {
        const nota = NOTAS.find((n) => n.titulo === 'Anonimize um contato quando ele pedir')!
        expect(nota.publico).toBe('equipe')
        const texto = nota.itens.join(' ')
        for (const trecho of [
            'Não tem volta',
            '"Inativar"',
            'guarda os dados',
            '"Contato removido"',
            'anexos não mudam',
        ])
            expect(texto).toContain(trecho)
        expect(texto).not.toContain(FORNECEDOR.nome)
        expect(texto).not.toContain(NOME_PADRAO_FORNECEDOR)
        expect(texto).not.toMatch(/\{\{.*fornecedor\}\}/)
        expect(notasDo('cliente').some((n) => n.data === nota.data)).toBe(false)

        comPerfil([])
        await abrir('/novidades')
        expect(await screen.findByRole('heading', { name: nota.titulo })).toBeInTheDocument()
    })

    // F20-74
    it('Novidades_DepoisDoF20_AnunciamSenhaEmailSessoesESegundoFator', async () => {
        const nota = notasDo('equipe').find((n) => n.titulo === 'Sua conta mais segura')!
        const texto = nota.itens.join(' ')
        for (const trecho of ['trocar a senha', 'trocar o e-mail', '"Sessões abertas"', 'segundo fator'])
            expect(texto).toContain(trecho)
        for (const { itens } of NOTAS.filter((n) => n.data === nota.data)) {
            expect(itens.join(' ')).not.toContain(FORNECEDOR.nome)
            expect(itens.join(' ')).not.toContain(NOME_PADRAO_FORNECEDOR)
        }

        comPerfil([])
        await abrir('/ajuda')
        const menu = await screen.findByRole('navigation', { name: 'Principal' })
        await userEvent.setup().click(within(menu).getByRole('link', { name: 'Novidades, há novidades' }))
        expect(await screen.findByRole('heading', { name: 'Sua conta mais segura' })).toBeInTheDocument()
    })
})
