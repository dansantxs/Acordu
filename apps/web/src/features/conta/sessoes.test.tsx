import { cleanup, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { reiniciarParaTestes } from '@/shared/sessao/sessao'
import { abrir, comContato, comPerfil, json, perfil, type Chamada, type Rotas } from '@/testes/app'

type Sessao = {
    id: string
    navegador: string
    sistema: string
    superficie: 'EQUIPE' | 'PORTAL'
    empresa: string
    abertaEm: string
    ultimoUsoEm: string
    atual: boolean
}

const sessao = (id: string, campos: Partial<Sessao>): Sessao => ({
    id,
    navegador: 'Firefox 133',
    sistema: 'Windows',
    superficie: 'EQUIPE',
    empresa: 'Prado Consultoria',
    abertaEm: '2026-12-01T12:00:00Z',
    ultimoUsoEm: '2026-12-22T13:05:00Z',
    atual: false,
    ...campos,
})

// Fora de ordem de propósito: a tela mostra a de último uso mais recente primeiro.
const daAna = (): Sessao[] => [
    sessao('s-celular', {
        navegador: 'Chrome 131',
        sistema: 'Android 14',
        empresa: 'Agência Ponto',
        abertaEm: '2026-12-10T11:00:00Z',
        ultimoUsoEm: '2026-12-20T18:30:00Z',
    }),
    sessao('s-atual', { atual: true, abertaEm: '2026-12-22T12:00:00Z', ultimoUsoEm: '2026-12-23T14:00:00Z' }),
    sessao('s-portal', {
        navegador: 'Safari 17',
        sistema: 'macOS',
        superficie: 'PORTAL',
        empresa: 'Estúdio Traço',
        abertaEm: '2026-11-30T09:00:00Z',
        ultimoUsoEm: '2026-12-22T13:05:00Z',
    }),
]

/** API das sessões com estado: encerrar tira a linha, como o servidor (F20-27, F20-28). */
function sessoesNoServidor(iniciais: Sessao[]): Rotas {
    let sessoes = iniciais
    return {
        'GET /api/v1/auth/conta/sessoes': () => json(sessoes),
        'POST /api/v1/auth/conta/sessoes/encerramento': () => {
            sessoes = sessoes.filter((s) => s.atual)
            return new Response(null, { status: 204 })
        },
        '/api/v1/auth/conta/sessoes/s-celular/encerramento': () => {
            sessoes = sessoes.filter((s) => s.id !== 's-celular')
            return new Response(null, { status: 204 })
        },
        '/api/v1/auth/conta/sessoes/s-portal/encerramento': () => {
            sessoes = sessoes.filter((s) => s.id !== 's-portal')
            return new Response(null, { status: 204 })
        },
    }
}

const daEquipe = (rotas: Rotas = {}) =>
    comPerfil(['tarefa.ver'], {
        'GET /api/v1/notificacoes/preferencias': () => json({ categorias: [] }),
        'GET /api/v1/agenda/assinatura': () => json({ ativa: false, discreta: false, criadaEm: null }),
        ...sessoesNoServidor(daAna()),
        ...rotas,
    })

/** Os POST de encerramento, sem a renovação da sessão que o cliente faz sozinho. */
const encerramentos = (chamadas: Chamada[]) =>
    chamadas.filter((c) => c.metodo === 'POST' && c.caminho.includes('/conta/sessoes')).map((c) => c.caminho)

const secao = async () => screen.findByRole('list', { name: 'Sessões abertas' })
const linhas = async () => within(await secao()).findAllByRole('listitem')

describe('minha conta: sessões abertas (F20b)', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    // F20-25
    it('SessoesAbertas_ContaComDoisNavegadoresEOutraEmpresa_UmaLinhaPorSessaoMaisRecentePrimeiroEEstaMarcada', async () => {
        daEquipe()
        await abrir('/conta')

        const [primeira, segunda, terceira] = await linhas()
        expect((await linhas()).length).toBe(3)
        // A deste navegador (último uso mais recente) primeiro, marcada.
        expect(within(primeira!).getByText('Firefox 133 no Windows')).toBeInTheDocument()
        expect(within(primeira!).getByText('esta sessão')).toBeInTheDocument()
        expect(within(primeira!).getByText('Prado Consultoria')).toBeInTheDocument()
        expect(
            within(primeira!).getByText('Aberta em 22/12/2026 09:00 · último uso em 23/12/2026 11:00'),
        ).toBeInTheDocument()
        // Depois a do portal (último uso 22/12) e a do celular na outra empresa (20/12), no fuso da empresa.
        expect(within(segunda!).getByText('Safari 17 no macOS')).toBeInTheDocument()
        expect(within(segunda!).getByText('Portal de Estúdio Traço')).toBeInTheDocument()
        expect(
            within(segunda!).getByText('Aberta em 30/11/2026 06:00 · último uso em 22/12/2026 10:05'),
        ).toBeInTheDocument()
        expect(within(terceira!).getByText('Chrome 131 no Android 14')).toBeInTheDocument()
        expect(within(terceira!).getByText('Agência Ponto')).toBeInTheDocument()
        expect(
            within(terceira!).getByText('Aberta em 10/12/2026 08:00 · último uso em 20/12/2026 15:30'),
        ).toBeInTheDocument()
        expect(within(segunda!).queryByText('esta sessão')).not.toBeInTheDocument()
        expect(within(terceira!).queryByText('esta sessão')).not.toBeInTheDocument()
    })

    it('SessoesAbertas_NavegadorNaoReconhecido_MostraSoONavegador', async () => {
        daEquipe({
            'GET /api/v1/auth/conta/sessoes': () =>
                json([
                    sessao('s-atual', { atual: true }),
                    sessao('s-velha', { navegador: 'Navegador desconhecido', sistema: '' }),
                ]),
        })
        await abrir('/conta')
        const [, velha] = await linhas()
        expect(within(velha!).getByText('Navegador desconhecido')).toBeInTheDocument()
        expect(within(velha!).queryByText(/ no $/)).not.toBeInTheDocument()
    })

    // F20-29
    it('SessoesAbertas_LinhaDestaSessao_SemEncerrarESairPeloMenu', async () => {
        daEquipe()
        await abrir('/conta')

        const [atual, ...outras] = await linhas()
        expect(within(atual!).queryByRole('button')).not.toBeInTheDocument()
        for (const linha of outras)
            expect(within(linha).getByRole('button', { name: /^Encerrar a sessão do / })).toBeEnabled()
        expect(screen.getByText(/Para sair desta, use Sair no menu\./)).toBeInTheDocument()
        // Sair continua no menu, como antes.
        await userEvent.setup().click(screen.getByRole('button', { name: /Ana Prado/ }))
        expect(await screen.findByRole('menuitem', { name: 'Sair' })).toBeInTheDocument()
    })

    // F20-27
    it('Encerrar_OutraSessaoConfirmada_ChamaARotaTiraALinhaAnunciaEFocaOTitulo', async () => {
        const chamadas = daEquipe()
        await abrir('/conta')
        const usuario = userEvent.setup()

        await usuario.click(
            await screen.findByRole('button', {
                name: 'Encerrar a sessão do Chrome 131 no Android 14, Agência Ponto, aberta em 10/12/2026 08:00, último uso em 20/12/2026 15:30',
            }),
        )
        const janela = await screen.findByRole('dialog', { name: 'Encerrar a sessão do Chrome 131 no Android 14?' })
        expect(within(janela).getByText(/\(Agência Ponto\) sai na próxima ação e precisa da senha/)).toBeInTheDocument()
        await usuario.click(within(janela).getByRole('button', { name: 'Encerrar sessão' }))

        expect(await screen.findByText('Sessão encerrada: Chrome 131 no Android 14.')).toBeInTheDocument()
        await vi.waitFor(async () => expect(await linhas()).toHaveLength(2))
        expect(screen.queryByText('Chrome 131 no Android 14')).not.toBeInTheDocument()
        expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
        expect(encerramentos(chamadas)).toEqual(['/api/v1/auth/conta/sessoes/s-celular/encerramento'])
        await vi.waitFor(() => expect(screen.getByRole('heading', { name: 'Sessões abertas' })).toHaveFocus())
    })

    // F20-28
    it('EncerrarOutras_Confirmado_SoEstaFicaNaListaESemOBotao', async () => {
        const chamadas = daEquipe()
        await abrir('/conta')
        const usuario = userEvent.setup()

        await usuario.click(await screen.findByRole('button', { name: 'Encerrar todas as outras' }))
        const janela = await screen.findByRole('dialog', { name: 'Encerrar todas as outras sessões?' })
        expect(within(janela).getByText(/menos esta, saem na próxima ação/)).toBeInTheDocument()
        await usuario.click(within(janela).getByRole('button', { name: 'Encerrar as outras' }))

        expect(
            await screen.findByText('As outras sessões foram encerradas. Só esta continua aberta.'),
        ).toBeInTheDocument()
        await vi.waitFor(async () => expect(await linhas()).toHaveLength(1))
        expect(within((await linhas())[0]!).getByText('esta sessão')).toBeInTheDocument()
        expect(screen.queryByRole('button', { name: 'Encerrar todas as outras' })).not.toBeInTheDocument()
        expect(encerramentos(chamadas)).toEqual(['/api/v1/auth/conta/sessoes/encerramento'])
        await vi.waitFor(() => expect(screen.getByRole('heading', { name: 'Sessões abertas' })).toHaveFocus())
    })

    // F20-28, "e confirma"
    it('EncerrarOutras_Voltar_NaoEncerraNada', async () => {
        const chamadas = daEquipe()
        await abrir('/conta')
        const usuario = userEvent.setup()

        await usuario.click(await screen.findByRole('button', { name: 'Encerrar todas as outras' }))
        await usuario.click(
            within(await screen.findByRole('dialog', { name: 'Encerrar todas as outras sessões?' })).getByRole(
                'button',
                { name: 'Voltar' },
            ),
        )
        await vi.waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
        expect(await linhas()).toHaveLength(3)
        expect(encerramentos(chamadas)).toEqual([])
    })

    it('EncerrarOutras_SoEstaAberta_SemOBotao', async () => {
        daEquipe({ 'GET /api/v1/auth/conta/sessoes': () => json([sessao('s-atual', { atual: true })]) })
        await abrir('/conta')
        expect(await linhas()).toHaveLength(1)
        expect(screen.queryByRole('button', { name: 'Encerrar todas as outras' })).not.toBeInTheDocument()
    })

    it('Encerrar_SessaoQueJaTerminou_AvisaNaJanelaEAtualizaALista', async () => {
        let terminou = false
        daEquipe({
            'GET /api/v1/auth/conta/sessoes': () =>
                json(terminou ? daAna().filter((s) => s.id !== 's-celular') : daAna()),
            '/api/v1/auth/conta/sessoes/s-celular/encerramento': () => {
                terminou = true
                return json({ type: 'https://acordu.app.br/erros/nao-encontrado', status: 404, title: 'x' }, 404)
            },
        })
        await abrir('/conta')
        const usuario = userEvent.setup()

        await usuario.click(await screen.findByRole('button', { name: /^Encerrar a sessão do Chrome 131/ }))
        const janela = await screen.findByRole('dialog')
        await usuario.click(within(janela).getByRole('button', { name: 'Encerrar sessão' }))
        expect(
            await within(janela).findByText('Essa sessão já não está aberta. A lista foi atualizada.'),
        ).toBeInTheDocument()
        await vi.waitFor(() => expect(screen.queryByText('Chrome 131 no Android 14')).not.toBeInTheDocument())
    })

    // Acessibilidade (convenções §6): a confirmação é um diálogo que recebe o foco e o devolve a quem o abriu.
    it('Encerrar_Janela_RecebeOFocoEDevolveAoBotaoAoFecharPorEsc', async () => {
        const chamadas = daEquipe()
        await abrir('/conta')
        const usuario = userEvent.setup()

        for (const nome of [/^Encerrar a sessão do Chrome 131/, 'Encerrar todas as outras']) {
            const botao = await screen.findByRole('button', { name: nome })
            await usuario.click(botao)
            const janela = await screen.findByRole('dialog')
            expect(janela).toContainElement(document.activeElement as HTMLElement)
            await usuario.keyboard('{Escape}')
            await vi.waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
            await vi.waitFor(() => expect(botao).toHaveFocus())
        }
        expect(encerramentos(chamadas)).toEqual([])
    })

    // O aviso do que aconteceu sai na região de avisos, que o leitor de tela anuncia.
    it('Encerrar_Concluido_AvisoNaRegiaoDeAvisos', async () => {
        daEquipe()
        await abrir('/conta')
        const usuario = userEvent.setup()
        await usuario.click(await screen.findByRole('button', { name: 'Encerrar todas as outras' }))
        await usuario.click(
            within(await screen.findByRole('dialog')).getByRole('button', { name: 'Encerrar as outras' }),
        )
        const texto = await screen.findByText('As outras sessões foram encerradas. Só esta continua aberta.')
        expect(texto.closest('[role="alert"]')).not.toBeNull()
        expect(texto.closest('[role="region"]')).not.toBeNull()
    })

    // 404: a sessão terminou antes da confirmação. A mensagem é anunciada, e o foco não se perde quando a pessoa volta
    // (o botão que abriu a janela saiu junto com a linha).
    it('Encerrar_SessaoQueJaTerminou_FechaSemPerderOFoco', async () => {
        let terminou = false
        daEquipe({
            'GET /api/v1/auth/conta/sessoes': () =>
                json(terminou ? daAna().filter((s) => s.id !== 's-celular') : daAna()),
            '/api/v1/auth/conta/sessoes/s-celular/encerramento': () => {
                terminou = true
                return json({ type: 'https://acordu.app.br/erros/nao-encontrado', status: 404, title: 'x' }, 404)
            },
        })
        await abrir('/conta')
        const usuario = userEvent.setup()

        await usuario.click(await screen.findByRole('button', { name: /^Encerrar a sessão do Chrome 131/ }))
        const janela = await screen.findByRole('dialog')
        await usuario.click(within(janela).getByRole('button', { name: 'Encerrar sessão' }))
        expect(await within(janela).findByRole('alert')).toHaveTextContent('Essa sessão já não está aberta.')
        await vi.waitFor(() => expect(screen.queryByText('Chrome 131 no Android 14')).not.toBeInTheDocument())
        await usuario.click(within(janela).getByRole('button', { name: 'Voltar' }))
        await vi.waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
        await vi.waitFor(() => expect(document.activeElement).not.toBe(document.body))
    })

    // F20-32
    it('SessoesAbertas_EmpresaSoLeitura_ListaEEncerraComoSempre', async () => {
        const chamadas = daEquipe({
            '/api/v1/auth/eu': () =>
                json({
                    ...perfil,
                    permissoes: ['tarefa.ver'],
                    tenant: { ...perfil.tenant, situacao: 'VENCIDA', somenteLeituraDesde: '2026-12-14T12:00:00Z' },
                }),
        })
        await abrir('/conta')
        const usuario = userEvent.setup()

        expect(await linhas()).toHaveLength(3)
        const encerrar = screen.getByRole('button', { name: /^Encerrar a sessão do Chrome 131/ })
        expect(encerrar).toBeEnabled()
        expect(encerrar).not.toHaveAttribute('aria-describedby')
        await usuario.click(encerrar)
        await usuario.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Encerrar sessão' }))
        await vi.waitFor(async () => expect(await linhas()).toHaveLength(2))

        await usuario.click(screen.getByRole('button', { name: 'Encerrar todas as outras' }))
        await usuario.click(
            within(await screen.findByRole('dialog')).getByRole('button', { name: 'Encerrar as outras' }),
        )
        await vi.waitFor(async () => expect(await linhas()).toHaveLength(1))
        expect(encerramentos(chamadas)).toEqual([
            '/api/v1/auth/conta/sessoes/s-celular/encerramento',
            '/api/v1/auth/conta/sessoes/encerramento',
        ])
    })
})

describe('portal: Minha conta (F20b)', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    const doContato = (id: string, campos: Partial<Sessao> = {}) =>
        sessao(id, { superficie: 'PORTAL', empresa: 'Prado Consultoria', ...campos })

    // D13
    it('Portal_MenuDoContato_AbreMinhaContaComAsSessoes', async () => {
        comContato(
            sessoesNoServidor([
                doContato('s-atual', { atual: true, ultimoUsoEm: '2026-12-23T14:00:00Z' }),
                doContato('s-celular', { navegador: 'Chrome 131', sistema: 'Android 14' }),
            ]),
        )
        const roteador = await abrir('/portal/ajuda')
        const usuario = userEvent.setup()
        await usuario.click(await screen.findByRole('button', { name: /, menu$/ }))
        await usuario.click(await screen.findByRole('menuitem', { name: 'Minha conta' }))
        await vi.waitFor(() => expect(roteador.state.location.pathname).toBe('/portal/conta'))

        expect(await screen.findByRole('heading', { level: 1, name: 'Minha conta' })).toBeInTheDocument()
        expect(document.title).toBe('Minha conta · Portal')
        const [atual, celular] = await linhas()
        expect(within(atual!).getByText('esta sessão')).toBeInTheDocument()
        expect(within(atual!).getByText('Portal de Prado Consultoria')).toBeInTheDocument()
        expect(within(atual!).queryByRole('button')).not.toBeInTheDocument()
        expect(within(celular!).getByRole('button', { name: /^Encerrar a sessão do Chrome 131/ })).toBeInTheDocument()
        // Sem a troca de e-mail no portal (pergunta 6 da spec).
        expect(screen.queryByRole('heading', { name: 'E-mails' })).not.toBeInTheDocument()
    })

    // F20-27 no portal
    it('Portal_EncerrarOutraSessao_TiraALinhaEChamaARota', async () => {
        const chamadas = comContato(
            sessoesNoServidor([
                doContato('s-atual', { atual: true, ultimoUsoEm: '2026-12-23T14:00:00Z' }),
                doContato('s-celular', { navegador: 'Chrome 131', sistema: 'Android 14' }),
            ]),
        )
        await abrir('/portal/conta')
        const usuario = userEvent.setup()
        await usuario.click(await screen.findByRole('button', { name: /^Encerrar a sessão do Chrome 131/ }))
        await usuario.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Encerrar sessão' }))
        await vi.waitFor(async () => expect(await linhas()).toHaveLength(1))
        expect(encerramentos(chamadas)).toEqual(['/api/v1/auth/conta/sessoes/s-celular/encerramento'])
    })

    // F20-32
    it('Portal_EnvioIndisponivel_ListaEEncerraComoSempre', async () => {
        const chamadas = comContato({
            ...sessoesNoServidor([
                doContato('s-atual', { atual: true, ultimoUsoEm: '2026-12-23T14:00:00Z' }),
                doContato('s-celular', { navegador: 'Chrome 131', sistema: 'Android 14' }),
            ]),
            '/api/v1/portal/eu': () =>
                json({
                    contato: { id: 'k1', nome: 'Marta Souza', email: 'marta@bomgrao.com' },
                    cliente: { id: 'c1', nome: 'Padaria Bom Grão' },
                    prestador: { nome: 'Prado Consultoria', logoUrl: null },
                    escopoPortal: 'TODAS_DO_CLIENTE',
                    veContratos: true,
                    envioDisponivel: false,
                    solicitacaoId: null,
                }),
        })
        await abrir('/portal/conta')
        const usuario = userEvent.setup()

        expect(await screen.findByText(/No momento não é possível enviar por aqui/)).toBeInTheDocument()
        await usuario.click(await screen.findByRole('button', { name: 'Encerrar todas as outras' }))
        await usuario.click(
            within(await screen.findByRole('dialog')).getByRole('button', { name: 'Encerrar as outras' }),
        )
        await vi.waitFor(async () => expect(await linhas()).toHaveLength(1))
        expect(encerramentos(chamadas)).toEqual(['/api/v1/auth/conta/sessoes/encerramento'])
    })

    // F20-41
    it('Portal_ContatosDeClientesDiferentes_CadaUmVeSoAsSessoesDaPropriaConta', async () => {
        const contatos = [
            {
                usuarioId: 'u-marta',
                nome: 'Marta Souza',
                email: 'marta@bomgrao.com',
                contato: 'k1',
                cliente: { id: 'c1', nome: 'Padaria Bom Grão' },
                sessoes: [doContato('s-marta', { atual: true, navegador: 'Firefox 133', sistema: 'Windows' })],
            },
            {
                usuarioId: 'u-joao',
                nome: 'João Lima',
                email: 'joao@ferragista.com',
                contato: 'k2',
                cliente: { id: 'c2', nome: 'Ferragista Lima' },
                sessoes: [
                    doContato('s-joao', { atual: true, navegador: 'Safari 17', sistema: 'iOS 17' }),
                    doContato('s-joao-2', { navegador: 'Edge 131', sistema: 'Windows' }),
                ],
            },
        ]
        for (const [i, c] of contatos.entries()) {
            const outro = contatos[1 - i]!
            const chamadas = comContato({
                '/api/v1/auth/eu': () =>
                    json({
                        ...perfil,
                        usuarioId: c.usuarioId,
                        nome: c.nome,
                        email: c.email,
                        papel: 'Cliente',
                        permissoes: ['portal.solicitacao.ver'],
                        clienteId: c.cliente.id,
                        escopoPortal: 'PROPRIAS',
                    }),
                '/api/v1/portal/eu': () =>
                    json({
                        contato: { id: c.contato, nome: c.nome, email: c.email },
                        cliente: c.cliente,
                        prestador: { nome: 'Prado Consultoria', logoUrl: null },
                        escopoPortal: 'PROPRIAS',
                        veContratos: false,
                        envioDisponivel: true,
                        solicitacaoId: null,
                    }),
                // O servidor responde pela conta do token (F20a); a tela não manda identificador de contato nem de cliente.
                'GET /api/v1/auth/conta/sessoes': () => json(c.sessoes),
            })
            await abrir('/portal/conta')

            expect(await linhas()).toHaveLength(c.sessoes.length)
            expect(screen.getByText(`${c.nome} · ${c.email}`)).toBeInTheDocument()
            for (const s of outro.sessoes)
                expect(screen.queryByText(`${s.navegador} no ${s.sistema}`)).not.toBeInTheDocument()
            expect(screen.queryByText(new RegExp(`${outro.nome}|${outro.email}|${outro.cliente.nome}`))).toBeNull()
            const daLista = chamadas.filter((c) => c.caminho === '/api/v1/auth/conta/sessoes')
            expect(daLista.length).toBeGreaterThan(0)
            for (const chamada of daLista) expect([...chamada.consulta.keys()]).toEqual([])
            // Nenhuma rota do portal com dado de outro contato ou cliente: só o perfil, o /portal/eu, o resumo da
            // conta (segundo fator, F20g) e as sessões.
            expect([...new Set(chamadas.map((c) => c.caminho))].filter((p) => p !== '/api/v1/eventos').sort()).toEqual([
                '/api/v1/auth/conta',
                '/api/v1/auth/conta/sessoes',
                '/api/v1/auth/eu',
                '/api/v1/auth/refresh',
                '/api/v1/portal/eu',
            ])

            cleanup()
            vi.unstubAllGlobals()
            reiniciarParaTestes()
        }
    })
})
