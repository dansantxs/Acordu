import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { reiniciarParaTestes } from '@/shared/sessao/sessao'
import { conferirFocoVisivelDoPainelVazio, conferirPainelDeCadaAba } from '@/testes/abas'
import { abrir, comContato, comPerfil, json, servidor } from '@/testes/app'

const resumo = (id: string, numero: number, titulo: string, statusExterno: string, podeAprovar = false) => ({
    id,
    numero,
    titulo,
    statusExterno,
    abertaEm: '2026-10-20T12:00:00Z',
    podeAprovar,
})
const pagina = (itens: unknown[]) => json({ itens, pagina: 1, tamanhoPagina: 20, total: itens.length })

describe('portal: base', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    it('o portal não pede permissão nem mostra notificação do navegador (F12-25)', async () => {
        const pedir = vi.fn(async () => 'granted' as NotificationPermission)
        const criar = vi.fn()
        vi.stubGlobal(
            'Notification',
            class {
                static permission = 'granted'
                static requestPermission = pedir
                constructor() {
                    criar()
                }
            },
        )
        comContato({
            'GET /api/v1/portal/solicitacoes': () => pagina([resumo('s1', 12, 'Site fora do ar', 'EM_ANDAMENTO')]),
        })
        await abrir('/portal')
        expect(await screen.findByRole('link', { name: /Site fora do ar/ })).toBeInTheDocument()
        expect(pedir).not.toHaveBeenCalled()
        expect(criar).not.toHaveBeenCalled()
    })

    it('o portal não oferece "Sugerir melhoria" (F13-25)', async () => {
        comContato({
            'GET /api/v1/portal/solicitacoes': () => pagina([resumo('s1', 12, 'Site fora do ar', 'EM_ANDAMENTO')]),
        })
        await abrir('/portal')
        await screen.findByRole('link', { name: /Site fora do ar/ })
        await userEvent.click(screen.getByRole('button', { name: /, menu$/ }))
        const itens = (await screen.findAllByRole('menuitem')).map((i) => i.textContent)
        expect(itens).toEqual(['Minha conta', 'Sair'])
    })

    it('Portal_Lista_SemFalarNoWhatsApp (#208)', async () => {
        comContato({
            'GET /api/v1/portal/solicitacoes': () => pagina([resumo('s1', 12, 'Site fora do ar', 'EM_ANDAMENTO')]),
        })
        await abrir('/portal')
        await screen.findByRole('link', { name: /Site fora do ar/ })
        expect(screen.queryByRole('link', { name: /WhatsApp/ })).not.toBeInTheDocument()
    })

    it('Portal_Telas_NaoUsamOAtalhoDoWhatsApp (#208)', () => {
        const fontes = import.meta.glob(['./*.tsx', '!./*.test.tsx'], { query: '?raw', import: 'default', eager: true })
        expect(Object.keys(fontes).length).toBeGreaterThan(0)
        for (const [arquivo, fonte] of Object.entries(fontes))
            expect(String(fonte), arquivo).not.toMatch(/LinkWhatsApp|linkWhatsApp|wa\.me/)
    })

    it('AbasDaLista_NaoSelecionadas_TextoTintaNuncaSuaveSobreOTrilho (#359)', async () => {
        comContato({ 'GET /api/v1/portal/solicitacoes': () => pagina([]) })
        await abrir('/portal')
        const abas = await screen.findAllByRole('tab')
        const soltas = abas.filter((a) => a.getAttribute('aria-selected') !== 'true')
        expect(soltas.length).toBeGreaterThan(0)
        // As abas ficam dentro da lista `bg-trilho`: `text-suave` ali dá 4,41:1.
        expect(screen.getByRole('tablist')).toHaveClass('bg-trilho')
        for (const aba of soltas) {
            expect(aba).not.toHaveClass('text-suave')
            expect(aba).toHaveClass('text-tinta/80')
        }
    })

    it('AbasDaLista_CadaAbaEscolhida_AriaControlsApontaParaOTabpanelComAriaLabelledbyDeVolta (#353)', async () => {
        comContato({
            'GET /api/v1/portal/solicitacoes': (_, url) =>
                url.searchParams.get('statusExterno') === 'AGUARDANDO_VOCE'
                    ? pagina([resumo('s2', 13, 'Logo nova', 'AGUARDANDO_VOCE', true)])
                    : pagina([]),
        })
        await abrir('/portal')
        await screen.findByRole('tabpanel')
        const usuario = userEvent.setup()
        const nomes = ['Esperando você', 'Concluídas', 'Em andamento']
        // A trava das outras telas (F19n): a aba escolhida aponta para um `tabpanel` que existe.
        await conferirPainelDeCadaAba(
            usuario,
            nomes.map((n) => new RegExp(`^${n}`)),
        )
        for (const nome of nomes) {
            await usuario.click(screen.getByRole('tab', { name: new RegExp(`^${nome}`) }))
            await vi.waitFor(() => {
                const aba = screen.getByRole('tab', { name: new RegExp(`^${nome}`) })
                expect(aba).toHaveAttribute('aria-selected', 'true')
                const painel = document.getElementById(aba.getAttribute('aria-controls') ?? '')
                expect(painel, `painel de ${nome}`).not.toBeNull()
                expect(painel).toHaveAttribute('role', 'tabpanel')
                expect(painel).toHaveAttribute('aria-labelledby', aba.id)
                expect(screen.getAllByRole('tabpanel')).toHaveLength(1)
            })
            // As que não estão escolhidas não apontam para painel nenhum (o React Aria só monta o da escolhida).
            for (const outra of screen.getAllByRole('tab'))
                if (outra.getAttribute('aria-selected') !== 'true') expect(outra).not.toHaveAttribute('aria-controls')
        }
    })

    it('AbasDaLista_PainelVazio_FocoPeloTecladoComAnelVisivelESemAnelNoClique (#353)', async () => {
        comContato({ 'GET /api/v1/portal/solicitacoes': () => pagina([]) })
        await abrir('/portal')
        expect(
            await within(await screen.findByRole('tabpanel')).findByText('Nenhuma solicitação em andamento.'),
        ).toBeInTheDocument()
        await conferirFocoVisivelDoPainelVazio(userEvent.setup())
    })

    it('AbasDaLista_TrocarDeAba_ListaEErroDentroDoPainelDoGrupo (#353)', async () => {
        comContato({
            'GET /api/v1/portal/solicitacoes': (_, url) => {
                const status = url.searchParams.get('statusExterno')
                if (status === 'AGUARDANDO_VOCE')
                    return pagina([resumo('s2', 13, 'Logo nova', 'AGUARDANDO_VOCE', true)])
                if (status === 'CONCLUIDA,CANCELADA') return json({ title: 'Falhou' }, 500)
                return pagina([resumo('s1', 12, 'Site fora do ar', 'EM_ANDAMENTO')])
            },
        })
        const roteador = await abrir('/portal')
        const usuario = userEvent.setup()
        const painel = () => screen.getByRole('tabpanel')

        await screen.findByRole('tabpanel')
        expect(await within(painel()).findByRole('link', { name: /Site fora do ar/ })).toBeInTheDocument()
        expect(painel()).toHaveAttribute('id', expect.stringContaining('andamento'))

        await usuario.click(screen.getByRole('tab', { name: /^Esperando você/ }))
        await vi.waitFor(() => expect(roteador.state.location.search).toEqual({ grupo: 'esperando' }))
        expect(await within(painel()).findByRole('link', { name: /Logo nova/ })).toBeInTheDocument()
        expect(within(painel()).queryByRole('link', { name: /Site fora do ar/ })).not.toBeInTheDocument()
        // A contagem continua na aba, fora do painel.
        expect(within(screen.getByRole('tab', { name: /^Esperando você/ })).getByText('1')).toBeInTheDocument()

        await usuario.click(screen.getByRole('tab', { name: /^Concluídas/ }))
        await vi.waitFor(() => expect(roteador.state.location.search).toEqual({ grupo: 'concluidas' }))
        expect(await within(painel()).findByRole('alert')).toBeInTheDocument()

        await usuario.click(screen.getByRole('tab', { name: /^Em andamento/ }))
        await vi.waitFor(() => expect(roteador.state.location.search).toEqual({}))
        expect(await within(painel()).findByRole('link', { name: /Site fora do ar/ })).toBeInTheDocument()
    })

    it('lista em andamento, conta o que espera o contato e troca de grupo pelo endereço', async () => {
        const chamadas = comContato({
            'GET /api/v1/portal/solicitacoes': (_, url) =>
                url.searchParams.get('statusExterno') === 'AGUARDANDO_VOCE'
                    ? pagina([resumo('s2', 13, 'Logo nova', 'AGUARDANDO_VOCE', true)])
                    : pagina([resumo('s1', 12, 'Site fora do ar', 'EM_ANDAMENTO')]),
        })
        const roteador = await abrir('/portal')
        expect(await screen.findByText('Prado Consultoria')).toBeInTheDocument()
        expect(await screen.findByRole('link', { name: /Site fora do ar/ })).toHaveAttribute(
            'href',
            '/portal/solicitacoes/s1',
        )
        const aba = screen.getByRole('tab', { name: /Esperando você/ })
        const contagem = await within(aba).findByText('1')
        // Texto claro sobre o âmbar escuro (#359; branco sobre bg-ambar dava 3,72:1).
        expect(contagem).toHaveClass('bg-ambar-texto', 'text-superficie')
        expect(contagem).not.toHaveClass('text-white')
        expect(
            chamadas
                .find(
                    (c) =>
                        c.caminho === '/api/v1/portal/solicitacoes' &&
                        c.consulta.get('statusExterno') !== 'AGUARDANDO_VOCE',
                )
                ?.consulta.get('statusExterno'),
        ).toBe('RECEBIDA,EM_ANDAMENTO')

        await userEvent.setup().click(aba)
        await vi.waitFor(() => expect(roteador.state.location.search).toEqual({ grupo: 'esperando' }))
        expect(await screen.findByText(/entrega para você aprovar/)).toBeInTheDocument()
    })

    it('quem é da equipe não entra no portal', async () => {
        comPerfil([])
        const roteador = await abrir('/portal')
        await vi.waitFor(() => expect(roteador.state.location.pathname).toBe('/'))
    })

    it('aceita o convite com conta nova e cai no portal', async () => {
        const chamadas = servidor({
            '/api/v1/auth/refresh': () => json({ status: 401 }, 401),
            'POST /api/v1/auth/portal/convite/consulta': () =>
                json({
                    nomePrestador: 'Prado Consultoria',
                    nomeContato: 'Marta Souza',
                    email: 'marta@bomgrao.com',
                    temConta: false,
                }),
            'POST /api/v1/auth/portal/convite': () =>
                json({ accessToken: 'a', expiraEm: new Date(Date.now() + 3_600_000).toISOString() }, 201),
            '/api/v1/auth/eu': () =>
                json({
                    usuarioId: 'k1',
                    nome: 'Marta Souza',
                    email: 'marta@bomgrao.com',
                    emailConfirmado: true,
                    tenant: {
                        id: 't1',
                        nome: 'Prado Consultoria',
                        fusoHorario: 'America/Sao_Paulo',
                        envioLiberado: true,
                        situacao: 'TESTE',
                        fimDoTeste: '2026-12-13T12:00:00Z',
                        somenteLeituraDesde: null,
                        expurgoPrevistoEm: null,
                        diasFaixaTeste: 7,
                        demonstracao: false,
                    },
                    papel: 'Cliente',
                    permissoes: [],
                    clienteId: 'c1',
                    escopoPortal: 'PROPRIAS',
                    tenants: [],
                }),
            '/api/v1/portal/eu': () =>
                json({
                    contato: { id: 'k1', nome: 'Marta Souza', email: 'marta@bomgrao.com' },
                    cliente: { id: 'c1', nome: 'Padaria Bom Grão' },
                    prestador: { nome: 'Prado Consultoria', logoUrl: null },
                    escopoPortal: 'PROPRIAS',
                    veContratos: false,
                    envioDisponivel: true,
                    solicitacaoId: null,
                }),
            '/api/v1/portal/solicitacoes': () => pagina([]),
        })
        const roteador = await abrir('/portal/convite/tok123')
        await vi.waitFor(() => expect(roteador.state.location.pathname).toBe('/portal/convite'))
        const usuario = userEvent.setup()
        expect(await screen.findByRole('textbox', { name: /Seu nome/ })).toHaveValue('Marta Souza')
        await usuario.type(screen.getByLabelText(/Crie uma senha/), 'senha-bem-longa')
        await usuario.click(screen.getByRole('button', { name: 'Entrar no portal' }))
        await vi.waitFor(() => expect(roteador.state.location.pathname).toBe('/portal'))
        expect(chamadas.find((c) => c.caminho === '/api/v1/auth/portal/convite')?.corpo).toEqual({
            token: 'tok123',
            nome: 'Marta Souza',
            senha: 'senha-bem-longa',
        })
        expect(await screen.findByText('As suas, em Padaria Bom Grão')).toBeInTheDocument()
    })
})

describe('portal: listas fora da tabela das listagens (F19)', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    // F19-46
    it('Portal_ListaEExtrato_SemOrdemPorColunaColunasNemExportacaoESoRotasDoPortal', async () => {
        const K = '0199f0a0-0000-7000-8000-0000000000e1'
        const chamadas = comContato({
            'GET /api/v1/portal/solicitacoes': () => pagina([resumo('s1', 12, 'Site fora do ar', 'EM_ANDAMENTO')]),
            '/api/v1/portal/contratos': () =>
                json([{ id: K, tipo: 'MENSAL_FIXO', inicio: '2026-01-01', fim: null, franquiaMinutos: 1200 }]),
            [`/api/v1/portal/contratos/${K}/extrato`]: (_, url) =>
                json({
                    contrato: { tipo: 'MENSAL_FIXO', franquiaMinutos: 1200 },
                    periodo: url.searchParams.get('periodo'),
                    consumidoMinutos: 90,
                    saldoMinutos: 1110,
                    percentual: 8,
                    itens: [
                        {
                            data: `${url.searchParams.get('periodo')}-14`,
                            solicitacaoNumero: 12,
                            solicitacaoTitulo: 'Site fora do ar',
                            descricao: 'Arte refeita',
                            duracaoMinutos: 90,
                        },
                    ],
                }),
        })
        const semTabelaDasListagens = () => {
            expect(screen.queryByRole('grid')).toBeNull()
            expect(document.querySelector('[aria-sort]')).toBeNull()
            expect(screen.queryByRole('button', { name: 'Colunas' })).toBeNull()
            expect(screen.queryByRole('button', { name: 'Exportar CSV' })).toBeNull()
            expect(screen.queryByRole('button', { name: /^Filtrar / })).toBeNull()
        }

        // A lista de solicitações, como está.
        await abrir('/portal')
        expect(await screen.findByRole('link', { name: /Site fora do ar/ })).toBeInTheDocument()
        semTabelaDasListagens()

        // O extrato do contrato, como está.
        await userEvent.setup().click(await screen.findByRole('link', { name: 'Contratos' }))
        expect(await screen.findByText('Arte refeita')).toBeInTheDocument()
        semTabelaDasListagens()

        // Só as rotas do portal e da sessão: nenhuma lista interna, nenhuma exportação (sem item interno).
        const caminhos = chamadas.map((c) => c.caminho)
        expect(caminhos.filter((c) => !/^\/api\/v1\/(portal|auth|eventos)(\/|$)/.test(c))).toEqual([])
        expect(caminhos.some((c) => c.endsWith('.csv'))).toBe(false)
    })

    // F19-46: as telas do portal não importam a tabela das listagens nem a ordem do endereço (ADR 0019, item 4).
    it('Portal_Telas_NaoUsamATabelaNemAOrdemDasListagens', () => {
        const fontes = import.meta.glob(['./*.tsx', './*.ts', '!./*.test.tsx'], {
            query: '?raw',
            import: 'default',
            eager: true,
        })
        expect(Object.keys(fontes).length).toBeGreaterThan(0)
        for (const [arquivo, fonte] of Object.entries(fontes))
            expect(String(fonte), arquivo).not.toMatch(/shared\/tabela|shared\/listagens|exportacao/)
    })
})
