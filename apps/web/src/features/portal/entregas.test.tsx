import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { FORNECEDOR } from '@/shared/config/fornecedor'
import { reiniciarParaTestes } from '@/shared/sessao/sessao'
import { reiniciarSessaoLinkParaTestes } from '@/shared/sessao/sessaoLink'
import { abrir, comContato, json, servidor } from '@/testes/app'

/**
 * Entrega formal no portal (F17h; RF-POR-10): o selo e o aviso no arquivo (F17-44), pela conta e pelo link, e as
 * entregas na tela de aprovação (F17-46). A API manda só `entrega: boolean` no anexo (F17-45).
 */

/** O nome que o portal mostra: o do portal configurado (ou o da empresa, sem ele), vindo do `GET /portal/eu`. */
const PRESTADOR = 'Estúdio Traço'

const solicitacao = (mudancas: Record<string, unknown> = {}) => ({
    id: 's1',
    numero: 1042,
    titulo: 'Cardápio novo',
    descricao: null,
    statusExterno: 'EM_ANDAMENTO',
    abertaEm: '2026-10-20T12:00:00Z',
    responsavel: { nome: 'Clara' },
    sla: null,
    tarefasVisiveis: [],
    tempoVisivelMinutos: 0,
    podeAprovar: false,
    encerrada: false,
    ...mudancas,
})

const anexo = (id: string, nomeArquivo: string, entrega: boolean) => ({
    id,
    nomeArquivo,
    tipoConteudo: 'application/pdf',
    tamanhoBytes: 2048,
    entrega,
})

const interacoes = [
    {
        id: 'i1',
        texto: 'Segue o cardápio e o rascunho.',
        autorNome: 'Clara',
        daEquipe: true,
        canal: 'ACORDU',
        registradaEm: '2026-10-21T13:00:00Z',
        anexos: [anexo('a1', 'cardapio-final.pdf', true), anexo('a2', 'rascunho.pdf', false)],
    },
    {
        id: 'i2',
        texto: 'Mando o logo novo.',
        autorNome: 'Marta Souza',
        daEquipe: false,
        canal: 'PORTAL',
        registradaEm: '2026-10-22T10:00:00Z',
        anexos: [anexo('a3', 'logo.pdf', false)],
    },
    {
        id: 'i3',
        texto: 'E a tabela de preços.',
        autorNome: 'Clara',
        daEquipe: true,
        canal: 'ACORDU',
        registradaEm: '2026-10-23T10:00:00Z',
        anexos: [anexo('a4', 'precos.pdf', true)],
    },
]

const eu = (mudancas: Record<string, unknown> = {}) => ({
    contato: { id: 'k1', nome: 'Marta Souza', email: 'marta@bomgrao.com' },
    cliente: { id: 'c1', nome: 'Padaria Bom Grão' },
    prestador: { nome: PRESTADOR, logoUrl: null },
    escopoPortal: 'TODAS_DO_CLIENTE',
    veContratos: true,
    envioDisponivel: true,
    solicitacaoId: null,
    ...mudancas,
})

const AVISO = `Ao abrir este arquivo, ${PRESTADOR} fica sabendo.`

/** O item da lista com o botão do arquivo. */
const itemDoArquivo = (lista: HTMLElement, nome: RegExp) =>
    within(lista).getByRole('button', { name: nome }).closest('li') as HTMLElement

describe('portal: entrega formal', () => {
    beforeEach(() => {
        reiniciarParaTestes()
        reiniciarSessaoLinkParaTestes()
    })
    afterEach(() => vi.unstubAllGlobals())

    it('Conversa_EntregaPelaConta_SeloEntregaEAvisoComONomeDoPrestadorSemQuemLeu (F17-44)', async () => {
        const chamadas = comContato({
            '/api/v1/portal/eu': () => json(eu()),
            'GET /api/v1/portal/solicitacoes/s1': () => json(solicitacao()),
            'GET /api/v1/portal/solicitacoes/s1/interacoes': () => json(interacoes),
            '/api/v1/portal/anexos/a1/download': () => json({ url: 'http://localhost:9090/x?assinatura=1' }),
        })
        await abrir('/portal/solicitacoes/s1')
        const conversa = await screen.findByRole('region', { name: 'Conversa' })
        const [daEquipe] = await within(conversa).findAllByRole('list', { name: 'Anexos' })

        const entrega = itemDoArquivo(daEquipe!, /cardapio-final\.pdf/)
        expect(within(entrega).getByText('Entrega')).toBeInTheDocument()
        expect(within(entrega).getByText(AVISO)).toBeInTheDocument()
        // O aviso descreve o botão para o leitor de tela.
        expect(within(entrega).getByRole('button', { name: /cardapio-final\.pdf/ })).toHaveAccessibleDescription(AVISO)
        // Nunca o nome do fornecedor no aviso (ADR 0017), nem quem abriu ou quando (F17-45).
        expect(entrega).not.toHaveTextContent(FORNECEDOR.nome)
        expect(within(conversa).queryByText(/\blida\b|leu|abriu em/i)).not.toBeInTheDocument()

        // O arquivo comum, na mesma mensagem, fica como sempre.
        const comum = itemDoArquivo(daEquipe!, /rascunho\.pdf/)
        expect(within(comum).queryByText('Entrega')).not.toBeInTheDocument()
        expect(within(comum).queryByText(AVISO)).not.toBeInTheDocument()

        // Abrir a entrega é o download de sempre do portal (a API registra a leitura, F17d).
        await userEvent.setup().click(within(entrega).getByRole('button', { name: /cardapio-final\.pdf/ }))
        await vi.waitFor(() =>
            expect(chamadas.some((c) => c.caminho === '/api/v1/portal/anexos/a1/download')).toBe(true),
        )
    })

    it('Conversa_EntregaPeloLink_SeloEntregaEAvisoComONomeDoPrestador (F17-44)', async () => {
        servidor({
            '/api/v1/auth/refresh': () => json({ status: 401 }, 401),
            'POST /api/v1/auth/portal/link': () =>
                json({
                    accessToken: 'l',
                    expiraEm: '2099-01-01T00:00:00Z',
                    solicitacaoId: 's1',
                    tipo: 'LINK_SOLICITACAO',
                }),
            '/api/v1/portal/eu': () => json(eu({ escopoPortal: 'PROPRIAS', veContratos: false, solicitacaoId: 's1' })),
            '/api/v1/portal/solicitacoes/s1': () => json(solicitacao()),
            '/api/v1/portal/solicitacoes/s1/interacoes': () => json(interacoes),
        })
        await abrir('/portal/l/tok-do-email')
        const conversa = await screen.findByRole('region', { name: 'Conversa' })
        const [daEquipe] = await within(conversa).findAllByRole('list', { name: 'Anexos' })

        const entrega = itemDoArquivo(daEquipe!, /cardapio-final\.pdf/)
        expect(within(entrega).getByText('Entrega')).toBeInTheDocument()
        expect(within(entrega).getByText(AVISO)).toBeInTheDocument()
        expect(entrega).not.toHaveTextContent(FORNECEDOR.nome)
        expect(within(itemDoArquivo(daEquipe!, /rascunho\.pdf/)).queryByText('Entrega')).not.toBeInTheDocument()
    })

    it('Conversa_PrestadorComOutroNome_AvisoComONomeQueOPortalMostra (F17-44)', async () => {
        // Sem nome do portal, a API manda o da empresa no mesmo campo: a tela usa o que vier.
        comContato({
            '/api/v1/portal/eu': () => json(eu({ prestador: { nome: 'Prado Consultoria Ltda', logoUrl: null } })),
            'GET /api/v1/portal/solicitacoes/s1': () => json(solicitacao()),
            'GET /api/v1/portal/solicitacoes/s1/interacoes': () => json(interacoes),
        })
        await abrir('/portal/solicitacoes/s1')
        const conversa = await screen.findByRole('region', { name: 'Conversa' })

        expect(
            await within(conversa).findAllByText('Ao abrir este arquivo, Prado Consultoria Ltda fica sabendo.'),
        ).toHaveLength(2)
        expect(within(conversa).queryByText(AVISO)).not.toBeInTheDocument()
    })

    it('Aprovacao_ResolvidaComEntregasNaoLidas_ListaSoAsEntregasComOLinkParaAbrirCada (F17-46)', async () => {
        const chamadas = comContato({
            '/api/v1/portal/eu': () => json(eu()),
            'GET /api/v1/portal/solicitacoes/s1': () =>
                json(solicitacao({ statusExterno: 'AGUARDANDO_VOCE', podeAprovar: true })),
            'GET /api/v1/portal/solicitacoes/s1/interacoes': () => json(interacoes),
            '/api/v1/portal/anexos/a4/download': () => json({ url: 'http://localhost:9090/y?assinatura=1' }),
        })
        await abrir('/portal/solicitacoes/s1')
        const aprovacao = await screen.findByRole('region', { name: /A entrega está pronta/ })
        const lista = await within(aprovacao).findByRole('list', { name: 'Entregas desta solicitação' })

        // As entregas de todas as mensagens, na ordem da conversa; arquivo comum e do contato ficam fora.
        expect(
            within(lista)
                .getAllByRole('button')
                .map((b) => b.textContent),
        ).toEqual([expect.stringContaining('cardapio-final.pdf'), expect.stringContaining('precos.pdf')])
        expect(within(lista).getAllByText(AVISO)).toHaveLength(2)
        expect(
            within(aprovacao).getByText('Abra para conferir. Não é preciso abrir os arquivos para aprovar.'),
        ).toBeInTheDocument()

        await userEvent.setup().click(within(lista).getByRole('button', { name: /precos\.pdf/ }))
        await vi.waitFor(() =>
            expect(chamadas.some((c) => c.caminho === '/api/v1/portal/anexos/a4/download')).toBe(true),
        )
    })

    it('Aprovar_SemAbrirAsEntregas_AprovaSemPedirNenhumArquivo (F17-46)', async () => {
        const chamadas = comContato({
            '/api/v1/portal/eu': () => json(eu()),
            'GET /api/v1/portal/solicitacoes/s1': () =>
                json(solicitacao({ statusExterno: 'AGUARDANDO_VOCE', podeAprovar: true })),
            'GET /api/v1/portal/solicitacoes/s1/interacoes': () => json(interacoes),
            'POST /api/v1/portal/solicitacoes/s1/aprovacao': () =>
                json(solicitacao({ statusExterno: 'CONCLUIDA', encerrada: true })),
        })
        await abrir('/portal/solicitacoes/s1')
        const aprovacao = await screen.findByRole('region', { name: /A entrega está pronta/ })
        await within(aprovacao).findByRole('list', { name: 'Entregas desta solicitação' })

        await userEvent.setup().click(within(aprovacao).getByRole('button', { name: 'Aprovar entrega' }))

        expect(await screen.findByText('Entrega aprovada. Obrigado!')).toBeInTheDocument()
        expect(chamadas.filter((c) => c.caminho.endsWith('/aprovacao'))).toHaveLength(1)
        expect(chamadas.some((c) => c.caminho.includes('/download'))).toBe(false)
    })

    it('Aprovacao_SemEntregas_SemALista', async () => {
        comContato({
            '/api/v1/portal/eu': () => json(eu()),
            'GET /api/v1/portal/solicitacoes/s1': () =>
                json(solicitacao({ statusExterno: 'AGUARDANDO_VOCE', podeAprovar: true })),
            'GET /api/v1/portal/solicitacoes/s1/interacoes': () =>
                json([{ ...interacoes[0], anexos: [anexo('a2', 'rascunho.pdf', false)] }]),
        })
        await abrir('/portal/solicitacoes/s1')
        const aprovacao = await screen.findByRole('region', { name: /A entrega está pronta/ })
        await screen.findByRole('button', { name: /rascunho\.pdf/ })

        expect(within(aprovacao).queryByRole('list', { name: 'Entregas desta solicitação' })).not.toBeInTheDocument()
        expect(within(aprovacao).queryByText(/Não é preciso abrir/)).not.toBeInTheDocument()
    })
})
