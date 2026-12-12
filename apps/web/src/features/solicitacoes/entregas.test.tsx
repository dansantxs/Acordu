import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { ErroApi } from '@/shared/api/problema'
import { filaDeAvisos } from '@/shared/avisos/avisos'
import { reiniciarParaTestes } from '@/shared/sessao/sessao'
import { abrir, comPerfil, daquiA, json, perfil, type Rotas } from '@/testes/app'
import { mensagemDaEntrega } from './EntregasDaConversa'

// Spec do F17 (entrega formal), F17g: o que a equipe vê e faz na conversa. F17-29, F17-30 e F17-33 fecham aqui.

const ID = '0199f0a0-0000-7000-8000-0000000000a1'
const ANA = { id: perfil.usuarioId, nome: 'Ana Prado' }
const MARTA = { id: 'k1', nome: 'Marta Souza' }
const JOAO = { id: 'k2', nome: 'João Lima' }
/** Fuso da empresa diferente do de São Paulo e do UTC: as datas só batem se a tela usar o da empresa (RNF-LOC-01). */
const FUSO = 'America/Manaus'

const solicitacao = {
    id: ID,
    numero: 1042,
    versao: '7',
    titulo: 'Laudo do forno',
    descricao: null,
    cliente: { id: 'c1', nome: 'Padaria Bom Grão' },
    contato: MARTA,
    contratoId: null,
    categoriaId: null,
    prioridade: 'MEDIA',
    status: 'EM_ANDAMENTO',
    statusExterno: 'EM_ANDAMENTO',
    origem: 'PORTAL',
    responsavel: null,
    abertaEm: daquiA(-3_600_000),
    sla: null,
    situacaoSla: 'SEM_SLA',
    tempoApontadoMinutos: 0,
    tarefas: [],
    solucao: null,
    resolvidaEm: null,
    fechadaEm: null,
    canceladaEm: null,
    motivoCancelamento: null,
}

const anexo = (id: string, nomeArquivo: string, entrega: unknown = null) => ({
    id,
    nomeArquivo,
    tipoConteudo: 'application/pdf',
    tamanhoBytes: 2048,
    entrega,
})

// 05/12 02:30 UTC = 04/12 22:30 em Manaus (UTC−4).
const ENVIADA = '2026-12-05T02:30:00Z'
const entregaNaoLida = { enviadaEm: ENVIADA, marcadaEm: ENVIADA, marcadaPor: ANA, primeiraLeitura: null }
const entregaLida = {
    ...entregaNaoLida,
    // 05/12 03:10 UTC = 04/12 23:10 em Manaus.
    primeiraLeitura: { em: '2026-12-05T03:10:00Z', contato: MARTA, via: 'PORTAL' },
}

const resposta = (anexos: unknown[], mudancas: Record<string, unknown> = {}) => ({
    id: crypto.randomUUID(),
    autor: ANA,
    autorEhCliente: false,
    autorSistema: false,
    texto: 'Segue o laudo.',
    visibilidade: 'EXTERNA',
    canal: 'ACORDU',
    registradaEm: ENVIADA,
    anexos,
    ...mudancas,
})

const app = (permissoes: string[], rotas: Rotas = {}) =>
    comPerfil(permissoes, {
        '/api/v1/auth/eu': () => json({ ...perfil, permissoes, tenant: { ...perfil.tenant, fusoHorario: FUSO } }),
        'GET /api/v1/solicitacoes': () => json({ itens: [], pagina: 1, tamanhoPagina: 50, total: 0 }),
        [`GET /api/v1/solicitacoes/${ID}`]: () => json(solicitacao),
        'GET /api/v1/equipe': () => json([ANA]),
        'GET /api/v1/categorias': () => json([]),
        [`GET /api/v1/solicitacoes/${ID}/seguidores`]: () => json([]),
        [`GET /api/v1/solicitacoes/${ID}/semelhantes`]: () => json([]),
        'GET /api/v1/atividades': () => json({ itens: [], proximo: null }),
        [`GET /api/v1/solicitacoes/${ID}/interacoes`]: () => json([]),
        ...rotas,
    })

const problema = (status: number, tipo: string, detail: string) =>
    json({ type: `https://acordu.app.br/erros/${tipo}`, title: tipo, status, detail }, status)

const LEITOR = ['solicitacao.ver']
const COMENTAR = ['solicitacao.ver', 'solicitacao.comentar']
const conversa = async () => within(await screen.findByRole('region', { name: 'Conversa' }))
const anexoNaLista = async (c: Awaited<ReturnType<typeof conversa>>, nome: string) =>
    (await c.findByRole('button', { name: new RegExp(`^${nome.replace('.', '\\.')}`) })).closest('li')!

describe('entrega formal na conversa da equipe (F17g)', () => {
    beforeEach(() => {
        reiniciarParaTestes()
        // Os avisos são globais: o "Desfazer" de um teste não pode sobrar para o seguinte.
        for (const aviso of filaDeAvisos.visibleToasts) filaDeAvisos.close(aviso.key)
    })
    afterEach(() => vi.unstubAllGlobals())

    it('Conversa_LeitorComEntregasLidaENaoLida_SeloEnviadaQuemMarcouESituacaoNoFusoDaEmpresa (F17-29)', async () => {
        app(LEITOR, {
            [`GET /api/v1/solicitacoes/${ID}/interacoes`]: () =>
                json([
                    resposta([
                        anexo('a1', 'laudo.pdf', entregaLida),
                        anexo('a2', 'orcamento.pdf', entregaNaoLida),
                        anexo('a3', 'contrato.pdf', {
                            ...entregaNaoLida,
                            primeiraLeitura: { em: '2026-12-05T03:10:00Z', contato: JOAO, via: 'LINK' },
                        }),
                    ]),
                ]),
        })
        await abrir(`/solicitacoes/${ID}`)
        const c = await conversa()

        const lida = await anexoNaLista(c, 'laudo.pdf')
        expect(within(lida).getByText('Entrega')).toBeInTheDocument()
        expect(lida).toHaveTextContent('enviada em 04/12 22:30')
        expect(lida).toHaveTextContent('marcada por Ana Prado')
        expect(lida).toHaveTextContent('lida em 04/12 23:10 por Marta Souza')
        expect(lida).not.toHaveTextContent('não lida')
        expect(lida).not.toHaveTextContent('pelo link')

        const naoLida = await anexoNaLista(c, 'orcamento.pdf')
        expect(within(naoLida).getByText('Entrega')).toBeInTheDocument()
        expect(naoLida).toHaveTextContent('enviada em 04/12 22:30')
        expect(naoLida).toHaveTextContent('marcada por Ana Prado')
        expect(within(naoLida).getByText('· não lida')).toBeInTheDocument()

        // A leitura pelo link sai em nome do contato do link, com a marca (pergunta 3 do F17).
        expect(await anexoNaLista(c, 'contrato.pdf')).toHaveTextContent('lida em 04/12 23:10 por João Lima, pelo link')

        // O Leitor vê a situação, mas não marca nem desmarca (F17-11).
        expect(c.queryByRole('button', { name: /^Marcar / })).not.toBeInTheDocument()
        expect(c.queryByRole('button', { name: /^Desmarcar / })).not.toBeInTheDocument()
    })

    it('Detalhe_LidaPorDoisContatosPeloPortalEPeloLink_CadaLeituraComViaEDatasDaPrimeiraParaAUltima (F17-30)', async () => {
        app(LEITOR, {
            [`GET /api/v1/solicitacoes/${ID}/interacoes`]: () =>
                json([resposta([anexo('a1', 'laudo.pdf', entregaLida)])]),
            'GET /api/v1/anexos/a1/entrega': () =>
                json({
                    anexoId: 'a1',
                    nomeArquivo: 'laudo.pdf',
                    solicitacaoId: ID,
                    enviadaEm: ENVIADA,
                    marcadaEm: '2026-12-05T02:40:00Z',
                    marcadaPor: ANA,
                    primeiraLeitura: entregaLida.primeiraLeitura,
                    // Fora de ordem de propósito: a tela mostra da primeira leitura para a última.
                    leituras: [
                        {
                            contato: JOAO,
                            via: 'PORTAL',
                            primeiraEm: '2026-12-06T13:00:00Z',
                            ultimaEm: '2026-12-06T13:00:00Z',
                        },
                        {
                            contato: MARTA,
                            via: 'PORTAL',
                            primeiraEm: '2026-12-05T03:10:00Z',
                            ultimaEm: '2026-12-08T12:00:00Z',
                        },
                        {
                            contato: MARTA,
                            via: 'LINK',
                            primeiraEm: '2026-12-05T20:00:00Z',
                            ultimaEm: '2026-12-05T20:05:00Z',
                        },
                    ],
                }),
        })
        await abrir(`/solicitacoes/${ID}`)
        const c = await conversa()
        await userEvent.setup().click(await c.findByRole('button', { name: 'Leituras da entrega laudo.pdf' }))

        const janela = within(await screen.findByRole('dialog', { name: 'Entrega formal' }))
        const tabela = await janela.findByRole('table', { name: 'Leituras, da primeira para a última' })
        const linhas = within(tabela)
            .getAllByRole('row')
            .slice(1)
            .map((l) =>
                within(l)
                    .getAllByRole('cell')
                    .map((celula) => celula.textContent),
            )
        expect(linhas).toEqual([
            ['Marta Souza', 'Portal', '04/12/2026 23:10', '08/12/2026 08:00'],
            ['Marta Souza', 'Link da solicitação', '05/12/2026 16:00', '05/12/2026 16:05'],
            ['João Lima', 'Portal', '06/12/2026 09:00', '06/12/2026 09:00'],
        ])
        expect(
            within(tabela)
                .getAllByRole('columnheader')
                .map((h) => h.textContent),
        ).toEqual(['Contato', 'Por onde', 'Primeira leitura', 'Última leitura'])
        expect(janela.getByText('laudo.pdf')).toBeInTheDocument()
        expect(janela.getByText('04/12/2026 22:30')).toBeInTheDocument()
        expect(janela.getByText(/04\/12\/2026 22:40/).closest('dd')).toHaveTextContent('por Ana Prado')
        expect(janela.getByText('Lida')).toBeInTheDocument()
        // O que "lida" quer dizer (pergunta 2 do F17).
        expect(janela.getByText(/abriu ou baixou o arquivo pelo portal ou pelo link/)).toBeInTheDocument()
    })

    it('Detalhe_EntregaSemLeitura_NaoLidaSemTabela', async () => {
        app(LEITOR, {
            [`GET /api/v1/solicitacoes/${ID}/interacoes`]: () =>
                json([resposta([anexo('a2', 'orcamento.pdf', entregaNaoLida)])]),
            'GET /api/v1/anexos/a2/entrega': () =>
                json({
                    anexoId: 'a2',
                    nomeArquivo: 'orcamento.pdf',
                    solicitacaoId: ID,
                    ...entregaNaoLida,
                    leituras: [],
                }),
        })
        await abrir(`/solicitacoes/${ID}`)
        const c = await conversa()
        await userEvent.setup().click(await c.findByRole('button', { name: 'Leituras da entrega orcamento.pdf' }))
        const janela = within(await screen.findByRole('dialog', { name: 'Entrega formal' }))
        expect(await janela.findByText('Não lida')).toBeInTheDocument()
        expect(janela.getByText('Nenhum contato abriu este arquivo ainda.')).toBeInTheDocument()
        expect(janela.queryByRole('table')).not.toBeInTheDocument()
    })

    it('Conversa_EntregaDesmarcadaSemLeitura_AnexoComumSemSituacao (F17-33)', async () => {
        app(COMENTAR, {
            [`GET /api/v1/solicitacoes/${ID}/interacoes`]: () =>
                json([resposta([anexo('a1', 'laudo.pdf', null), anexo('a2', 'orcamento.pdf', entregaNaoLida)])]),
        })
        await abrir(`/solicitacoes/${ID}`)
        const c = await conversa()

        const comum = await anexoNaLista(c, 'laudo.pdf')
        expect(within(comum).queryByText('Entrega')).not.toBeInTheDocument()
        expect(comum).not.toHaveTextContent('enviada em')
        expect(comum).not.toHaveTextContent('marcada por')
        expect(comum).not.toHaveTextContent('lida')
        expect(within(comum).queryByRole('button', { name: /Leituras/ })).not.toBeInTheDocument()
        expect(within(comum).queryByRole('button', { name: /Desmarcar/ })).not.toBeInTheDocument()
        // Comum como qualquer anexo: pode ser marcado de novo.
        expect(within(comum).getByRole('button', { name: 'Marcar laudo.pdf como entrega' })).toBeInTheDocument()
        expect(c.getAllByText('Entrega')).toHaveLength(1)
    })

    it('Enviar_RespostaComDoisArquivosMarcandoOSegundo_MandaAPosicaoEmEntregas', async () => {
        const chamadas = app(COMENTAR, {
            [`POST /api/v1/solicitacoes/${ID}/interacoes`]: () => json(resposta([]), 201),
        })
        await abrir(`/solicitacoes/${ID}`)
        const c = await conversa()
        const usuario = userEvent.setup()

        await usuario.upload(document.querySelector<HTMLInputElement>('input[type="file"]')!, [
            new File(['%PDF-1.4'], 'fotos.pdf', { type: 'application/pdf' }),
            new File(['%PDF-1.4'], 'laudo.pdf', { type: 'application/pdf' }),
        ])
        expect(c.getByText(/Entrega formal: você fica sabendo quando o cliente abrir/)).toBeInTheDocument()
        expect(c.getByRole('checkbox', { name: 'Entrega formal: fotos.pdf' })).not.toBeChecked()
        await usuario.click(c.getByRole('checkbox', { name: 'Entrega formal: laudo.pdf' }))
        await usuario.click(c.getByRole('button', { name: 'Enviar ao cliente' }))

        await vi.waitFor(() =>
            expect(chamadas.some((ch) => ch.metodo === 'POST' && ch.caminho.endsWith('/interacoes'))).toBe(true),
        )
        const corpo = chamadas.find((ch) => ch.metodo === 'POST' && ch.caminho.endsWith('/interacoes'))!
            .corpo as FormData
        expect(corpo.get('visibilidade')).toBe('EXTERNA')
        expect(corpo.getAll('anexos')).toHaveLength(2)
        expect(corpo.getAll('entregas')).toEqual(['1'])
        // A caixa limpa: os arquivos e as marcas saem juntos.
        await vi.waitFor(() => expect(c.queryByRole('checkbox', { name: /Entrega formal/ })).not.toBeInTheDocument())
    })

    it('Enviar_TirarOArquivoMarcado_AMarcaNaoPassaParaOOutro', async () => {
        const chamadas = app(COMENTAR, {
            [`POST /api/v1/solicitacoes/${ID}/interacoes`]: () => json(resposta([]), 201),
        })
        await abrir(`/solicitacoes/${ID}`)
        const c = await conversa()
        const usuario = userEvent.setup()
        await usuario.upload(document.querySelector<HTMLInputElement>('input[type="file"]')!, [
            new File(['a'], 'rascunho.pdf', { type: 'application/pdf' }),
            new File(['b'], 'laudo.pdf', { type: 'application/pdf' }),
        ])
        await usuario.click(c.getByRole('checkbox', { name: 'Entrega formal: rascunho.pdf' }))
        await usuario.click(c.getByRole('button', { name: 'Tirar rascunho.pdf' }))
        expect(c.getByRole('checkbox', { name: 'Entrega formal: laudo.pdf' })).not.toBeChecked()
        await usuario.click(c.getByRole('button', { name: 'Enviar ao cliente' }))
        await vi.waitFor(() =>
            expect(chamadas.some((ch) => ch.metodo === 'POST' && ch.caminho.endsWith('/interacoes'))).toBe(true),
        )
        const corpo = chamadas.find((ch) => ch.metodo === 'POST' && ch.caminho.endsWith('/interacoes'))!
            .corpo as FormData
        expect(corpo.getAll('entregas')).toEqual([])
    })

    it('Enviar_NotaInterna_SemCaixaDeEntregaENadaEmEntregas', async () => {
        const chamadas = app(COMENTAR, {
            [`POST /api/v1/solicitacoes/${ID}/interacoes`]: () => json(resposta([], { visibilidade: 'INTERNA' }), 201),
        })
        await abrir(`/solicitacoes/${ID}`)
        const c = await conversa()
        const usuario = userEvent.setup()
        await usuario.upload(
            document.querySelector<HTMLInputElement>('input[type="file"]')!,
            new File(['a'], 'laudo.pdf', { type: 'application/pdf' }),
        )
        // Marca na resposta e troca para nota interna: a caixa some e a marca não vai.
        await usuario.click(c.getByRole('checkbox', { name: 'Entrega formal: laudo.pdf' }))
        await usuario.click(c.getByRole('radio', { name: 'Nota interna' }))
        expect(c.queryByRole('checkbox', { name: /Entrega formal/ })).not.toBeInTheDocument()
        await usuario.click(c.getByRole('button', { name: 'Salvar nota interna' }))
        await vi.waitFor(() =>
            expect(chamadas.some((ch) => ch.metodo === 'POST' && ch.caminho.endsWith('/interacoes'))).toBe(true),
        )
        const corpo = chamadas.find((ch) => ch.metodo === 'POST' && ch.caminho.endsWith('/interacoes'))!
            .corpo as FormData
        expect(corpo.get('visibilidade')).toBe('INTERNA')
        expect(corpo.getAll('entregas')).toEqual([])
    })

    it('Marcar_AnexoJaEnviado_PutEAConversaReleConASituacao', async () => {
        let marcada = false
        const chamadas = app(COMENTAR, {
            [`GET /api/v1/solicitacoes/${ID}/interacoes`]: () =>
                json([resposta([anexo('a1', 'laudo.pdf', marcada ? entregaNaoLida : null)])]),
            'PUT /api/v1/anexos/a1/entrega': () => {
                marcada = true
                return json({
                    anexoId: 'a1',
                    nomeArquivo: 'laudo.pdf',
                    solicitacaoId: ID,
                    ...entregaNaoLida,
                    leituras: [],
                })
            },
        })
        await abrir(`/solicitacoes/${ID}`)
        const c = await conversa()
        await userEvent.setup().click(await c.findByRole('button', { name: 'Marcar laudo.pdf como entrega' }))

        expect(await screen.findByText('laudo.pdf marcado como entrega formal.')).toBeInTheDocument()
        expect(chamadas.filter((ch) => ch.metodo === 'PUT' && ch.caminho === '/api/v1/anexos/a1/entrega')).toHaveLength(
            1,
        )
        const item = await anexoNaLista(c, 'laudo.pdf')
        await vi.waitFor(() => expect(item).toHaveTextContent('não lida'))
        expect(within(item).getByRole('button', { name: 'Desmarcar a entrega laudo.pdf' })).toBeInTheDocument()
    })

    it('Desmarcar_EntregaSemLeitura_DeleteEVoltaAAnexoComum', async () => {
        let marcada = true
        const chamadas = app(COMENTAR, {
            [`GET /api/v1/solicitacoes/${ID}/interacoes`]: () =>
                json([resposta([anexo('a1', 'laudo.pdf', marcada ? entregaNaoLida : null)])]),
            'DELETE /api/v1/anexos/a1/entrega': () => {
                marcada = false
                return new Response(null, { status: 204 })
            },
        })
        await abrir(`/solicitacoes/${ID}`)
        const c = await conversa()
        await userEvent.setup().click(await c.findByRole('button', { name: 'Desmarcar a entrega laudo.pdf' }))

        expect(await screen.findByText('laudo.pdf não é mais entrega formal.')).toBeInTheDocument()
        expect(chamadas.some((ch) => ch.metodo === 'DELETE' && ch.caminho === '/api/v1/anexos/a1/entrega')).toBe(true)
        await vi.waitFor(() => expect(c.queryByText('Entrega')).not.toBeInTheDocument())
        expect(c.getByRole('button', { name: 'Marcar laudo.pdf como entrega' })).toBeInTheDocument()
    })

    it('Desmarcar_DesfazerNoAviso_MarcaDeNovo', async () => {
        let marcada = true
        const chamadas = app(COMENTAR, {
            [`GET /api/v1/solicitacoes/${ID}/interacoes`]: () =>
                json([resposta([anexo('a1', 'laudo.pdf', marcada ? entregaNaoLida : null)])]),
            'DELETE /api/v1/anexos/a1/entrega': () => {
                marcada = false
                return new Response(null, { status: 204 })
            },
            'PUT /api/v1/anexos/a1/entrega': () => {
                marcada = true
                return json({
                    anexoId: 'a1',
                    nomeArquivo: 'laudo.pdf',
                    solicitacaoId: ID,
                    ...entregaNaoLida,
                    leituras: [],
                })
            },
        })
        await abrir(`/solicitacoes/${ID}`)
        const c = await conversa()
        const usuario = userEvent.setup()
        await usuario.click(await c.findByRole('button', { name: 'Desmarcar a entrega laudo.pdf' }))
        await usuario.click(await screen.findByRole('button', { name: 'Desfazer' }))

        await vi.waitFor(() =>
            expect(chamadas.some((ch) => ch.metodo === 'PUT' && ch.caminho === '/api/v1/anexos/a1/entrega')).toBe(true),
        )
        expect(await c.findByRole('button', { name: 'Desmarcar a entrega laudo.pdf' })).toBeInTheDocument()
    })

    it('Desmarcar_EntregaLida_SemBotaoDeDesmarcar', async () => {
        app(COMENTAR, {
            [`GET /api/v1/solicitacoes/${ID}/interacoes`]: () =>
                json([resposta([anexo('a1', 'laudo.pdf', entregaLida)])]),
        })
        await abrir(`/solicitacoes/${ID}`)
        const c = await conversa()
        expect(await c.findByRole('button', { name: 'Leituras da entrega laudo.pdf' })).toBeInTheDocument()
        expect(c.queryByRole('button', { name: /Desmarcar/ })).not.toBeInTheDocument()
    })

    it('Desmarcar_LidaEnquantoATelaEstavaAberta_MensagemDoConflitoEReleAConversa', async () => {
        let lida = false
        const chamadas = app(COMENTAR, {
            [`GET /api/v1/solicitacoes/${ID}/interacoes`]: () =>
                json([resposta([anexo('a1', 'laudo.pdf', lida ? entregaLida : entregaNaoLida)])]),
            'DELETE /api/v1/anexos/a1/entrega': () => {
                lida = true
                return problema(
                    409,
                    'entrega-lida',
                    'Esta entrega já foi aberta pelo cliente e não pode ser desmarcada.',
                )
            },
        })
        await abrir(`/solicitacoes/${ID}`)
        const c = await conversa()
        await userEvent.setup().click(await c.findByRole('button', { name: 'Desmarcar a entrega laudo.pdf' }))

        expect(
            await screen.findByText('O cliente já abriu este arquivo: a entrega não pode mais ser desmarcada.'),
        ).toBeInTheDocument()
        const item = await anexoNaLista(c, 'laudo.pdf')
        await vi.waitFor(() => expect(item).toHaveTextContent('lida em 04/12 23:10 por Marta Souza'))
        expect(c.queryByRole('button', { name: /Desmarcar/ })).not.toBeInTheDocument()
        expect(
            chamadas.filter((ch) => ch.metodo === 'GET' && ch.caminho === `/api/v1/solicitacoes/${ID}/interacoes`)
                .length,
        ).toBeGreaterThan(1)
    })

    it('Marcar_EmpresaSomenteLeituraNaResposta_MostraOTextoDaApi', async () => {
        app(COMENTAR, {
            [`GET /api/v1/solicitacoes/${ID}/interacoes`]: () => json([resposta([anexo('a1', 'laudo.pdf')])]),
            'PUT /api/v1/anexos/a1/entrega': () =>
                problema(
                    422,
                    'empresa-somente-leitura',
                    'A empresa está só leitura. Para voltar a usar, fale conosco.',
                ),
        })
        await abrir(`/solicitacoes/${ID}`)
        const c = await conversa()
        await userEvent.setup().click(await c.findByRole('button', { name: 'Marcar laudo.pdf como entrega' }))
        expect(
            await screen.findByText('A empresa está só leitura. Para voltar a usar, fale conosco.'),
        ).toBeInTheDocument()
    })

    it('Conversa_NotaInternaOuMensagemDoCliente_SemMarcarComoEntrega', async () => {
        app(COMENTAR, {
            [`GET /api/v1/solicitacoes/${ID}`]: () => json(solicitacao),
            [`GET /api/v1/solicitacoes/${ID}/interacoes`]: () =>
                json([
                    resposta([anexo('a1', 'interno.pdf')], { visibilidade: 'INTERNA' }),
                    resposta([anexo('a2', 'foto.jpg')], { autor: MARTA, autorEhCliente: true, canal: 'PORTAL' }),
                ]),
        })
        await abrir(`/solicitacoes/${ID}`)
        const c = await conversa()
        await anexoNaLista(c, 'interno.pdf')
        expect(c.queryByRole('button', { name: /como entrega/ })).not.toBeInTheDocument()
    })

    it('Conversa_SolicitacaoEncerrada_SituacaoSemMarcarNemDesmarcar', async () => {
        app(COMENTAR, {
            [`GET /api/v1/solicitacoes/${ID}`]: () => json({ ...solicitacao, status: 'FECHADA' }),
            [`GET /api/v1/solicitacoes/${ID}/interacoes`]: () =>
                json([resposta([anexo('a1', 'laudo.pdf', entregaNaoLida), anexo('a2', 'fotos.pdf')])]),
        })
        await abrir(`/solicitacoes/${ID}`)
        const c = await conversa()
        expect(await anexoNaLista(c, 'laudo.pdf')).toHaveTextContent('não lida')
        expect(c.queryByRole('button', { name: /Desmarcar/ })).not.toBeInTheDocument()
        expect(c.queryByRole('button', { name: /como entrega/ })).not.toBeInTheDocument()
    })
})

describe('mensagens dos erros da entrega', () => {
    const erro = (status: number, tipo: string) =>
        new ErroApi(status, { type: `https://acordu.app.br/erros/${tipo}`, status, detail: 'da API' })

    it('MensagemDaEntrega_ErrosProprios_TextoDaTela', () => {
        expect(mensagemDaEntrega(erro(409, 'entrega-lida'))).toBe(
            'O cliente já abriu este arquivo: a entrega não pode mais ser desmarcada.',
        )
        expect(mensagemDaEntrega(erro(409, 'solicitacao-encerrada'))).toBe(
            'A solicitação foi encerrada: não dá mais para marcar nem desmarcar entregas.',
        )
        expect(mensagemDaEntrega(erro(422, 'entrega-nao-permitida'))).toBe(
            'Só um arquivo enviado pela equipe numa resposta ao cliente pode ser entrega formal.',
        )
        expect(mensagemDaEntrega(erro(404, 'nao-encontrado'))).toBe('Este arquivo não é mais uma entrega formal.')
    })

    it('MensagemDaEntrega_OutrosErros_DeixaParaAMensagemDaApi', () => {
        expect(mensagemDaEntrega(erro(422, 'empresa-somente-leitura'))).toBeNull()
        expect(mensagemDaEntrega(erro(403, 'sem-permissao'))).toBeNull()
        expect(mensagemDaEntrega(new TypeError('Failed to fetch'))).toBeNull()
    })
})
