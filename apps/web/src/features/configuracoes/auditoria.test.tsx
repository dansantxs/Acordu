import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { Registro } from '@/features/auditoria/acoes'
import { filaDeAvisos } from '@/shared/avisos/avisos'
import { reiniciarParaTestes } from '@/shared/sessao/sessao'
import { abrir, comPerfil, json, type Rotas } from '@/testes/app'

/**
 * A auditoria na `Tabela` (F19j; design do F19, §1.2 e "Auditoria"). Os cenários comuns às listagens trocadas (ordem,
 * filtro, colunas, exportação, teclado) valem também aqui, em `src/testes/listagensTrocadas.test.tsx`.
 */

const K = '0199f0a0-0000-7000-8000-0000000000e1'
const S = '0199f0a0-0000-7000-8000-0000000000e2'
const C = '0199f0a0-0000-7000-8000-0000000000c1'
const U2 = '0199f0a0-0000-7000-8000-0000000000a2'
const FIM_ANTES_DO_INICIO = 'O fim do período não pode ser anterior ao início.'

let sequencia = 0
const registro = (mudancas: Partial<Registro>): Registro => ({
    id: `0199f0a0-0000-7000-8000-${String(++sequencia).padStart(12, '0')}`,
    ocorridoEm: '2026-10-21T17:02:00Z',
    acao: 'login.sucesso',
    frase: 'entrou no Acordu',
    usuario: { id: 'u1', nome: 'Ana Prado' },
    alvoTipo: null,
    alvoId: null,
    dados: null,
    ip: null,
    ...mudancas,
})

const edicaoDeContrato = () =>
    registro({
        acao: 'contrato.edicao',
        frase: 'editou os termos do contrato',
        alvoTipo: 'contrato',
        alvoId: K,
        dados: {
            antes: { franquiaMinutos: 1200, fim: null },
            depois: { franquiaMinutos: 1800, fim: null },
        },
        ip: '177.10.2.3',
    })

const pagina = (itens: Registro[]) => json({ itens, pagina: 1, tamanhoPagina: 50, total: itens.length })
const validacao = (campo: string, mensagem: string) =>
    json(
        {
            type: 'https://acordu.app.br/erros/validacao',
            title: 'Dados inválidos',
            status: 400,
            errors: { [campo]: [mensagem] },
        },
        400,
    )

function app(itens: Registro[], rotas: Rotas = {}) {
    return comPerfil(['auditoria.ver'], {
        'GET /api/v1/equipe': () =>
            json([
                { id: 'u1', nome: 'Ana Prado' },
                { id: U2, nome: 'Rafael Moura' },
            ]),
        'GET /api/v1/auditoria': () => pagina(itens),
        ...rotas,
    })
}

async function abrirAuditoria(endereco = '/configuracoes/auditoria') {
    const roteador = await abrir(endereco)
    const grade = await screen.findByRole('grid', { name: 'Registros da auditoria' })
    return { roteador, grade, usuario: userEvent.setup() }
}

const chamadasDaLista = (chamadas: ReturnType<typeof app>) =>
    chamadas.filter((c) => c.metodo === 'GET' && c.caminho === '/api/v1/auditoria')
const linhas = (grade: HTMLElement) => within(grade).getAllByRole('row').slice(1)
const cabecalho = (grade: HTMLElement, rotulo: string) =>
    within(grade).getByRole('columnheader', { name: new RegExp(`^${rotulo}`) })

describe('auditoria', () => {
    beforeEach(() => {
        reiniciarParaTestes()
        localStorage.clear()
        for (const aviso of filaDeAvisos.visibleToasts) filaDeAvisos.close(aviso.key)
    })
    afterEach(() => {
        vi.unstubAllGlobals()
        vi.restoreAllMocks()
    })

    // F19-59
    it('SecaoAuditoria_ComAuditoriaVer_TabelaQuandoQuemOQueEItemDoMaisRecenteAoMaisAntigo', async () => {
        const chamadas = app([
            edicaoDeContrato(),
            registro({
                ocorridoEm: '2026-10-21T15:00:00Z',
                usuario: null,
                acao: 'solicitacao.status',
                frase: 'mudou a solicitação de resolvida para fechada',
                alvoTipo: 'solicitacao',
                alvoId: S,
                dados: { de: 'RESOLVIDA', para: 'FECHADA' },
            }),
            registro({
                ocorridoEm: '2026-10-20T12:30:00Z',
                acao: 'portal.acesso.concessao',
                frase: 'convidou Marta ao portal',
                alvoTipo: 'contato',
                alvoId: '0199f0a0-0000-7000-8000-0000000000f1',
                dados: { clienteId: C, escopo: 'PROPRIAS' },
            }),
            registro({ ocorridoEm: '2026-10-19T09:00:00Z', alvoTipo: 'usuario', alvoId: U2, frase: 'removeu Rafael' }),
        ])
        const { grade } = await abrirAuditoria()

        expect(
            within(grade)
                .getAllByRole('columnheader')
                .map((c) => c.textContent?.trim()),
        ).toEqual(['Quando', 'Quem', 'O que', 'Item'])
        // A ordem é a padrão da API (o mais recente primeiro): nada vai em `ordem`, e Quando não aparece marcada.
        expect(chamadasDaLista(chamadas).every((c) => !c.consulta.has('ordem'))).toBe(true)
        expect(cabecalho(grade, 'Quando')).toHaveAttribute('aria-sort', 'none')

        const [contrato, sistema, contato, pessoa] = linhas(grade)
        // Quando no fuso da empresa, com o ano (registro guardado 12 meses); Quem; O que (a frase da API) e o Item.
        expect(within(contrato!).getByText('21/10/2026 14:02')).toBeInTheDocument()
        expect(within(contrato!).getByText('Ana Prado')).toBeInTheDocument()
        expect(within(contrato!).getByRole('rowheader')).toHaveTextContent('editou os termos do contrato')
        expect(within(contrato!).getByRole('link', { name: 'Contrato' })).toHaveAttribute('href', `/contratos/${K}`)
        expect(within(sistema!).getByText('Sistema')).toBeInTheDocument()
        expect(within(sistema!).getByRole('link', { name: 'Solicitação' })).toHaveAttribute(
            'href',
            `/solicitacoes/${S}`,
        )
        expect(within(contato!).getByRole('link', { name: 'Contato' })).toHaveAttribute(
            'href',
            `/clientes/${C}?secao=contatos`,
        )
        // Item sem tela própria: o tipo por extenso, sem link.
        expect(within(pessoa!).getByText('Pessoa')).toBeInTheDocument()
        expect(within(pessoa!).queryByRole('link')).toBeNull()
        expect(screen.getByText('4 registros')).toBeInTheDocument()
    })

    // F19-60
    it('SecaoAuditoria_FiltrosNoCabecalho_PeriodoPessoaEAcaoNaApiEHistoricoDoItemAcimaDaTabela', async () => {
        const chamadas = app([edicaoDeContrato()])
        const { roteador, grade, usuario } = await abrirAuditoria()
        const ultima = () => chamadasDaLista(chamadas).at(-1)!.consulta

        // Quando: o período (de, até).
        await usuario.click(within(cabecalho(grade, 'Quando')).getByRole('button', { name: 'Filtrar Período' }))
        const periodo = await screen.findByRole('dialog', { name: 'Filtrar Período' })
        const de = within(periodo).getByLabelText('De')
        await waitFor(() => expect(de).toHaveFocus())
        await usuario.type(de, '2026-10-01')
        await waitFor(() => expect(roteador.state.location.search).toEqual({ de: '2026-10-01' }))
        await usuario.type(
            within(screen.getByRole('dialog', { name: 'Filtrar Período' })).getByLabelText('Até'),
            '2026-10-31',
        )
        await waitFor(() => expect(roteador.state.location.search).toEqual({ de: '2026-10-01', ate: '2026-10-31' }))
        await waitFor(() => expect(ultima().get('ate')).toBe('2026-10-31'))
        expect(ultima().get('de')).toBe('2026-10-01')
        await usuario.keyboard('{Escape}')
        await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Filtrar Período' })).toBeNull())
        expect(screen.getByRole('button', { name: /^Filtrar Período, filtrado: 01\/10.* a 31\/10/ })).toBeVisible()

        // Quem: a pessoa da equipe.
        await usuario.click(screen.getByRole('button', { name: 'Filtrar Quem' }))
        const quem = await screen.findByRole('dialog', { name: 'Filtrar Quem' })
        await usuario.type(within(quem).getByRole('combobox', { name: 'Quem' }), 'rafa')
        await usuario.click(await screen.findByRole('option', { name: 'Rafael Moura' }))
        await waitFor(() => expect(ultima().get('usuarioId')).toBe(U2))
        expect(screen.getByRole('button', { name: 'Filtrar Quem, filtrado: Rafael Moura' })).toBeVisible()

        // O que: a ação, com as áreas de antes.
        await usuario.click(screen.getByRole('button', { name: 'Filtrar Ação' }))
        const acao = await screen.findByRole('dialog', { name: 'Filtrar Ação' })
        await usuario.type(within(acao).getByRole('combobox', { name: 'Ação' }), 'contrato edit')
        await usuario.click(await screen.findByRole('option', { name: /Contrato editado/ }))
        await waitFor(() => expect(ultima().get('acao')).toBe('contrato.edicao'))
        expect(screen.getByRole('button', { name: 'Filtrar Ação, filtrado: Contrato editado' })).toBeVisible()
        expect(roteador.state.location.search).toEqual({
            de: '2026-10-01',
            ate: '2026-10-31',
            quem: U2,
            acao: 'contrato.edicao',
        })

        // "Histórico deste item" continua filtrando pelo item, e o aviso fica acima da tabela.
        await usuario.click(within(grade).getByRole('button', { name: 'Histórico deste item' }))
        await waitFor(() => expect(ultima().get('alvoId')).toBe(K))
        const aviso = await screen.findByText('Só o histórico de um item.')
        expect(aviso.compareDocumentPosition(grade) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
        await usuario.click(screen.getByRole('button', { name: 'Ver tudo' }))
        await waitFor(() => expect(roteador.state.location.search).not.toHaveProperty('alvo'))

        // "Limpar filtros" tira todos.
        await usuario.click(screen.getByRole('button', { name: 'Limpar filtros' }))
        await waitFor(() => expect(roteador.state.location.search).toEqual({}))
    })

    // F19-61
    it('SecaoAuditoria_DetalhesPeloMouseEPeloTeclado_MostraOQueMudouEOIpEFocoVoltaAoBotao', async () => {
        app([edicaoDeContrato(), registro({ frase: 'entrou no Acordu' })])
        const { grade, usuario } = await abrirAuditoria()
        const [comDetalhes, semDetalhes] = linhas(grade)
        // Registro sem campo alterado nem IP não tem "Detalhes".
        expect(within(semDetalhes!).queryByRole('button', { name: 'Detalhes' })).toBeNull()
        const botao = within(comDetalhes!).getByRole('button', { name: 'Detalhes' })
        expect(botao).toHaveAttribute('aria-expanded', 'false')
        expect(botao).not.toHaveAttribute('aria-controls')

        // Pelo mouse: abre logo abaixo, numa linha que ocupa todas as colunas e começa por "Detalhes:" e a frase.
        await usuario.click(botao)
        expect(botao).toHaveAttribute('aria-expanded', 'true')
        const aberta = linhas(grade)[1]!
        const painel = document.getElementById(botao.getAttribute('aria-controls')!)!
        expect(aberta).toContainElement(painel)
        expect(painel.closest('td')).toHaveAttribute('colspan', '4')
        expect(painel).toHaveTextContent(/^Detalhes: editou os termos do contrato/)
        expect(within(painel).getByText('franquiaMinutos')).toBeInTheDocument()
        expect(within(painel).getByText('franquiaMinutos').nextElementSibling).toHaveTextContent('1200 → 1800')
        expect(within(painel).queryByText('fim')).toBeNull()
        expect(within(painel).getByText('177.10.2.3')).toBeInTheDocument()
        // A linha aberta não conta no total.
        expect(screen.getByText('2 registros')).toBeInTheDocument()
        await usuario.click(botao)
        expect(painel).not.toBeInTheDocument()
        expect(linhas(grade)).toHaveLength(2)
        expect(botao).toHaveAttribute('aria-expanded', 'false')
        expect(botao).not.toHaveAttribute('aria-controls')
        expect(botao).toHaveFocus()

        // Pelo teclado: Enter abre e fecha, e o foco fica no botão.
        botao.focus()
        await usuario.keyboard('{Enter}')
        expect(botao).toHaveAttribute('aria-expanded', 'true')
        expect(within(grade).getByText('177.10.2.3')).toBeInTheDocument()
        await usuario.keyboard('{Enter}')
        expect(botao).toHaveAttribute('aria-expanded', 'false')
        expect(within(grade).queryByText('177.10.2.3')).toBeNull()
        expect(botao).toHaveFocus()
    })

    // F19-62
    it('SecaoAuditoria_OrdenarPorQuando_AlternaOMaisAntigoEOMaisRecentePrimeiroNaListaInteira', async () => {
        const chamadas = app([edicaoDeContrato()])
        const { roteador, grade, usuario } = await abrirAuditoria('/configuracoes/auditoria?pagina=2')
        const ultima = () => chamadasDaLista(chamadas).at(-1)!.consulta
        expect(ultima().get('pagina')).toBe('2')

        await usuario.click(cabecalho(grade, 'Quando'))
        await waitFor(() => expect(roteador.state.location.search).toEqual({ ordem: 'ocorridoEm' }))
        // A lista inteira, a partir da página 1: o mais antigo primeiro.
        await waitFor(() => expect(ultima().get('ordem')).toBe('ocorridoEm'))
        expect(ultima().get('pagina')).toBe('1')
        expect(cabecalho(grade, 'Quando')).toHaveAttribute('aria-sort', 'ascending')

        await usuario.click(cabecalho(grade, 'Quando'))
        await waitFor(() => expect(ultima().get('ordem')).toBe('-ocorridoEm'))
        expect(cabecalho(grade, 'Quando')).toHaveAttribute('aria-sort', 'descending')

        // A terceira volta à ordem padrão (o mais recente primeiro), fora do endereço.
        await usuario.click(cabecalho(grade, 'Quando'))
        await waitFor(() => expect(roteador.state.location.search).toEqual({}))
        await waitFor(() => expect(ultima().has('ordem')).toBe(false))
    })

    // F19-64 (a tela: decisão do Daniel em 21/12/2026, `de` depois de `até` → `400` em `errors.ate`)
    it('SecaoAuditoria_DeDepoisDeAte_ErroNoCampoAteSemListaESemArquivo', async () => {
        const criar = vi.fn(() => 'blob:auditoria')
        vi.stubGlobal('URL', Object.assign(URL, { createObjectURL: criar, revokeObjectURL: vi.fn() }))
        const clique = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
        const chamadas = app([], {
            'GET /api/v1/auditoria': () => validacao('ate', FIM_ANTES_DO_INICIO),
            'GET /api/v1/auditoria.csv': () => validacao('ate', FIM_ANTES_DO_INICIO),
        })
        const { grade, usuario } = await abrirAuditoria('/configuracoes/auditoria?de=2026-12-10&ate=2026-12-01')

        // A tabela continua, com o erro no lugar das linhas e o filtro à mão para corrigir.
        expect(await within(grade).findByText(FIM_ANTES_DO_INICIO)).toBeVisible()
        expect(linhas(grade)).toHaveLength(1)
        expect(screen.getByRole('button', { name: 'Limpar filtros' })).toBeVisible()
        await usuario.click(screen.getByRole('button', { name: /^Filtrar Período, filtrado: 10\/12/ }))
        const periodo = await screen.findByRole('dialog', { name: 'Filtrar Período' })
        const ate = within(periodo).getByLabelText('Até')
        expect(ate).toHaveAttribute('aria-invalid', 'true')
        expect(ate).toHaveAccessibleDescription(FIM_ANTES_DO_INICIO)
        expect(within(periodo).getByLabelText('De')).not.toHaveAttribute('aria-invalid')
        await usuario.keyboard('{Escape}')
        await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Filtrar Período' })).toBeNull())

        // A exportação pede o mesmo período, é recusada e não baixa nada; o aviso diz o porquê.
        await usuario.click(screen.getByRole('button', { name: 'Exportar CSV' }))
        expect(
            await screen.findByText(FIM_ANTES_DO_INICIO, { selector: '[role="alert"] *, [role="alert"]' }),
        ).toBeVisible()
        const csv = chamadas.find((c) => c.caminho === '/api/v1/auditoria.csv')!
        expect(csv.consulta.get('de')).toBe('2026-12-10')
        expect(csv.consulta.get('ate')).toBe('2026-12-01')
        expect(criar).not.toHaveBeenCalled()
        expect(clique).not.toHaveBeenCalled()
    })
})
