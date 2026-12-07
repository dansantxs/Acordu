import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { reiniciarParaTestes } from '@/shared/sessao/sessao'
import { abrir, comSessao, json, perfil, servidor, type Rotas } from '@/testes/app'

/** Detalhe e ações da triagem na tela (F15o; design do F15, D10), pelas rotas do F15k ao F15m. */

const PADARIA = '0199f0a0-0000-7000-8000-0000000000c1'
const ITEM = '0199f0a0-0000-7000-8000-0000000000e1'
const SOLICITACAO = '0199f0a0-0000-7000-8000-0000000000a1'

const item = (extras: Record<string, unknown> = {}) => ({
    id: ITEM,
    remetenteEmail: 'pedro@outro.com.br',
    remetenteNome: 'Pedro Araújo',
    assunto: 'Orçamento do forno',
    texto: 'Bom dia,\nO forno parou de novo.',
    recebidoEm: '2026-12-04T13:05:00Z',
    motivo: 'DESCONHECIDO',
    clientesPossiveis: [],
    solicitacaoRespondida: null,
    anexos: [{ id: 'a1', nomeArquivo: 'foto.jpg', tipoConteudo: 'image/jpeg', tamanhoBytes: 2048 }],
    recusados: [{ nomeArquivo: 'programa.exe', motivo: 'TIPO_NAO_PERMITIDO' }],
    ...extras,
})

const resumo = (i: ReturnType<typeof item>) => ({
    id: i.id,
    remetenteEmail: i.remetenteEmail,
    remetenteNome: i.remetenteNome,
    assunto: i.assunto,
    recebidoEm: i.recebidoEm,
    motivo: i.motivo,
    quantidadeAnexos: i.anexos.length,
})

const contato = (id: string, nome: string, email: string, ativo = true) => ({
    id,
    nome,
    email,
    telefone: null,
    cargo: null,
    ativo,
    temConta: false,
    acessoPortal: null,
})

const padaria = (contatos = [contato('k1', 'Marta Souza', 'marta@bomgrao.com')]) => ({
    id: PADARIA,
    nome: 'Padaria Bom Grão',
    documento: null,
    observacoes: null,
    ativo: true,
    versao: '1',
    razaoSocial: null,
    inscricaoEstadual: null,
    email: null,
    telefone: null,
    endereco: null,
    responsavel: null,
    etiquetas: [],
    contatos,
})

const problema = (status: number, tipo: string, detail: string, errors?: Record<string, string[]>) => () =>
    json({ type: `https://acordu.app.br/erros/${tipo}`, title: tipo, status, detail, errors }, status)

const pagina = (itens: unknown[]) => json({ itens, pagina: 1, tamanhoPagina: 50, total: itens.length })

/** Quem trata a triagem por inteiro: cria, comenta, vê solicitações e clientes e cadastra contatos. */
const TODAS = ['solicitacao.ver', 'solicitacao.criar', 'solicitacao.comentar', 'cliente.ver', 'cliente.gerenciar']

function app(permissoes: string[], rotas: Rotas = {}, dado = item(), situacao = 'TESTE') {
    return servidor({
        '/api/v1/auth/refresh': comSessao,
        '/api/v1/auth/eu': () => json({ ...perfil, permissoes, tenant: { ...perfil.tenant, situacao } }),
        '/api/v1/notificacoes': () => json({ itens: [], pagina: 1, tamanhoPagina: 10, total: 0, naoLidas: 0 }),
        '/api/v1/triagem-email/resumo': () => json({ pendentes: 1 }),
        'GET /api/v1/triagem-email': () => pagina([resumo(dado)]),
        [`GET /api/v1/triagem-email/${ITEM}`]: () => json(dado),
        // Como no `nova.test.tsx`: a busca acha a padaria, e a lista sem busca vem vazia.
        'GET /api/v1/clientes': (_, url) =>
            pagina(url.searchParams.get('busca') === 'pada' ? [{ ...padaria(), contatos: undefined }] : []),
        [`GET /api/v1/clientes/${PADARIA}`]: () => json(padaria()),
        ...rotas,
    })
}

async function painel() {
    return screen.findByRole('complementary', { name: 'Orçamento do forno' })
}

async function escolher(usuario: ReturnType<typeof userEvent.setup>, campo: HTMLElement, opcao: RegExp | string) {
    await usuario.click(campo)
    await usuario.click(await screen.findByRole('option', { name: opcao }))
}

/** O campo de cliente busca na API enquanto se digita (`CampoCliente`). */
async function escolherCliente(usuario: ReturnType<typeof userEvent.setup>, janela: HTMLElement) {
    await usuario.type(within(janela).getByRole('combobox', { name: 'Cliente' }), 'pada')
    await usuario.click(await screen.findByRole('option', { name: 'Padaria Bom Grão' }))
    // A lista do cliente fecha depois da escolha; até lá, o resto da janela fica fora da árvore acessível.
    await vi.waitFor(() =>
        expect(within(janela).getByRole('combobox', { name: 'Cliente' })).toHaveAttribute('aria-expanded', 'false'),
    )
}

describe('detalhe da triagem (F15o)', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    it('TelaTriagem_ClicarNoAssunto_AbrePainelComRemetenteTextoAnexosERecusados', async () => {
        const chamadas = app(TODAS, {
            [`GET /api/v1/triagem-email/${ITEM}/anexos/a1`]: () => json({ url: 'http://localhost/arquivo' }),
        })
        const roteador = await abrir('/triagem')
        const usuario = userEvent.setup()
        await usuario.click(await screen.findByRole('link', { name: 'Orçamento do forno' }))
        await vi.waitFor(() => expect(roteador.state.location.pathname).toBe(`/triagem/${ITEM}`))

        const aberto = await painel()
        expect(within(aberto).getByRole('heading', { name: 'Orçamento do forno' })).toBeInTheDocument()
        expect(within(aberto).getByText('Pedro Araújo')).toBeInTheDocument()
        expect(within(aberto).getByText('pedro@outro.com.br')).toBeInTheDocument()
        expect(within(aberto).getByText('04/12 10:05')).toBeInTheDocument()
        expect(within(aberto).getAllByText('Remetente desconhecido').length).toBeGreaterThan(0)
        expect(within(aberto).getByText(/O forno parou de novo/)).toBeInTheDocument()
        expect(
            within(within(aberto).getByRole('list', { name: 'Anexos recusados' })).getByText(/programa\.exe/),
        ).toHaveTextContent('programa.exe (tipo de arquivo não permitido)')

        // O anexo sai pela rota do item, não pela das solicitações.
        const atribuir = vi.fn()
        vi.stubGlobal('location', { ...globalThis.location, assign: atribuir })
        await usuario.click(within(within(aberto).getByRole('list', { name: 'Anexos' })).getByRole('button'))
        await vi.waitFor(() => expect(atribuir).toHaveBeenCalledWith('http://localhost/arquivo'))
        expect(chamadas.some((c) => c.caminho === `/api/v1/triagem-email/${ITEM}/anexos/a1`)).toBe(true)
    })

    it('PainelTriagem_RespostaDeQuemNaoEContato_MostraASolicitacaoRespondidaEOsClientesPossiveis', async () => {
        app(
            TODAS,
            {},
            item({
                motivo: 'NAO_CONTATO_DA_SOLICITACAO',
                solicitacaoRespondida: { id: SOLICITACAO, numero: 42, titulo: 'Forno não liga' },
                clientesPossiveis: [
                    { id: PADARIA, nome: 'Padaria Bom Grão' },
                    { id: 'c2', nome: 'Café Central' },
                ],
            }),
        )
        await abrir(`/triagem/${ITEM}`)
        const aberto = await painel()
        expect(within(aberto).getByRole('link', { name: '#42 · Forno não liga' })).toHaveAttribute(
            'href',
            `/solicitacoes/${SOLICITACAO}`,
        )
        expect(within(aberto).getByText('Padaria Bom Grão, Café Central')).toBeInTheDocument()
    })

    it('PainelTriagem_ItemQueJaSaiu_DizQueJaFoiTratado', async () => {
        app(TODAS, { [`GET /api/v1/triagem-email/${ITEM}`]: problema(404, 'nao-encontrado', 'Não encontrado.') })
        await abrir(`/triagem/${ITEM}`)
        expect(await screen.findByText(/já foi tratado/)).toBeInTheDocument()
        expect(screen.queryByRole('button', { name: 'Descartar' })).not.toBeInTheDocument()
    })

    it('PainelTriagem_SoComSolicitacaoCriar_SoDescartar', async () => {
        app(['solicitacao.criar'])
        await abrir(`/triagem/${ITEM}`)
        const aberto = await painel()
        expect(within(aberto).getByRole('button', { name: 'Descartar' })).toBeEnabled()
        expect(within(aberto).queryByRole('button', { name: 'Converter em solicitação' })).not.toBeInTheDocument()
        expect(within(aberto).queryByRole('button', { name: 'Juntar a uma solicitação' })).not.toBeInTheDocument()
    })

    it('PainelTriagem_SemSolicitacaoComentar_NaoOfereceJuntar', async () => {
        app(['solicitacao.ver', 'solicitacao.criar', 'cliente.ver'])
        await abrir(`/triagem/${ITEM}`)
        const aberto = await painel()
        expect(within(aberto).getByRole('button', { name: 'Converter em solicitação' })).toBeInTheDocument()
        expect(within(aberto).queryByRole('button', { name: 'Juntar a uma solicitação' })).not.toBeInTheDocument()
    })

    it('PainelTriagem_EmpresaSoLeitura_AsTresAcoesIndisponiveis', async () => {
        app(TODAS, {}, item(), 'VENCIDA')
        await abrir(`/triagem/${ITEM}`)
        const aberto = await painel()
        for (const nome of ['Converter em solicitação', 'Juntar a uma solicitação', 'Descartar'])
            expect(within(aberto).getByRole('button', { name: nome })).toBeDisabled()
    })
})

describe('converter em solicitação (F15o; F15-73, F15-74)', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    it('Converter_ContatoComOEmailDoRemetente_VemEscolhidoEAbreASolicitacao', async () => {
        const chamadas = app(
            TODAS,
            {
                [`GET /api/v1/clientes/${PADARIA}`]: () =>
                    json(
                        padaria([
                            contato('k1', 'Marta Souza', 'marta@bomgrao.com'),
                            contato('k2', 'Pedro', 'PEDRO@outro.com.br'),
                        ]),
                    ),
                [`POST /api/v1/triagem-email/${ITEM}/conversao`]: () => json({ solicitacaoId: 's9' }, 201),
            },
            item({ motivo: 'CONTATO_INATIVO', clientesPossiveis: [{ id: PADARIA, nome: 'Padaria Bom Grão' }] }),
        )
        const roteador = await abrir(`/triagem/${ITEM}`)
        const usuario = userEvent.setup()
        await usuario.click(within(await painel()).getByRole('button', { name: 'Converter em solicitação' }))
        const janela = await screen.findByRole('dialog', { name: 'Converter em solicitação' })

        // Um cliente possível vem escolhido, e o contato com o e-mail do remetente também.
        await vi.waitFor(() =>
            expect(within(janela).getByRole('combobox', { name: 'Cliente' })).toHaveValue('Padaria Bom Grão'),
        )
        await vi.waitFor(() => expect(within(janela).getByRole('combobox', { name: 'Contato' })).toHaveValue('Pedro'))
        await usuario.click(within(janela).getByRole('button', { name: 'Converter' }))

        await vi.waitFor(() => expect(roteador.state.location.pathname).toBe('/solicitacoes/s9'))
        expect(await screen.findByText('E-mail convertido em solicitação.')).toBeInTheDocument()
        expect(
            chamadas.find((c) => c.metodo === 'POST' && c.caminho.startsWith('/api/v1/triagem-email'))?.corpo,
        ).toEqual({
            clienteId: PADARIA,
            contatoId: 'k2',
            cadastrarRemetente: false,
        })
        // A lista e a contagem são relidas.
        expect(chamadas.filter((c) => c.caminho === '/api/v1/triagem-email/resumo').length).toBeGreaterThan(1)
    })

    it('Converter_EscolhendoClienteEContato_PostComOsDoisEVoltaATriagem', async () => {
        const chamadas = app(['solicitacao.criar', 'cliente.ver'], {
            [`POST /api/v1/triagem-email/${ITEM}/conversao`]: () => json({ solicitacaoId: 's9' }, 201),
        })
        const roteador = await abrir(`/triagem/${ITEM}`)
        const usuario = userEvent.setup()
        await usuario.click(within(await painel()).getByRole('button', { name: 'Converter em solicitação' }))
        const janela = await screen.findByRole('dialog', { name: 'Converter em solicitação' })

        await escolherCliente(usuario, janela)
        // Sem cliente.gerenciar, não dá para cadastrar o remetente (F15-82).
        await usuario.click(within(janela).getByRole('combobox', { name: 'Contato' }))
        expect(await screen.findByRole('option', { name: /Marta Souza/ })).toBeInTheDocument()
        expect(screen.queryByRole('option', { name: /Cadastrar/ })).not.toBeInTheDocument()
        await usuario.click(screen.getByRole('option', { name: /Marta Souza/ }))
        await usuario.click(within(janela).getByRole('button', { name: 'Converter' }))

        // Sem solicitacao.ver, volta para a lista em vez de abrir a solicitação.
        expect(await screen.findByText('E-mail convertido em solicitação.')).toBeInTheDocument()
        await vi.waitFor(() => expect(roteador.state.location.pathname).toBe('/triagem'))
        expect(
            chamadas.find((c) => c.metodo === 'POST' && c.caminho.startsWith('/api/v1/triagem-email'))?.corpo,
        ).toEqual({
            clienteId: PADARIA,
            contatoId: 'k1',
            cadastrarRemetente: false,
        })
    })

    it('Converter_CadastrandoORemetente_PostComCadastrarRemetente', async () => {
        const chamadas = app(TODAS, {
            [`POST /api/v1/triagem-email/${ITEM}/conversao`]: () => json({ solicitacaoId: 's9' }, 201),
        })
        await abrir(`/triagem/${ITEM}`)
        const usuario = userEvent.setup()
        await usuario.click(within(await painel()).getByRole('button', { name: 'Converter em solicitação' }))
        const janela = await screen.findByRole('dialog', { name: 'Converter em solicitação' })

        await escolherCliente(usuario, janela)
        await escolher(
            usuario,
            within(janela).getByRole('combobox', { name: 'Contato' }),
            /Cadastrar Pedro Araújo como contato/,
        )
        await usuario.click(within(janela).getByRole('button', { name: 'Converter' }))

        expect(await screen.findByText('E-mail convertido em solicitação.')).toBeInTheDocument()
        expect(
            chamadas.find((c) => c.metodo === 'POST' && c.caminho.startsWith('/api/v1/triagem-email'))?.corpo,
        ).toEqual({
            clienteId: PADARIA,
            contatoId: null,
            cadastrarRemetente: true,
        })
    })

    it.each([
        [
            '403',
            problema(403, 'sem-permissao', 'Você não tem permissão para esta ação.'),
            'Você não tem permissão para esta ação.',
        ],
        [
            '422 cliente inativo',
            problema(422, 'transicao-invalida', 'O cliente está inativo.'),
            'O cliente está inativo.',
        ],
        [
            '409 corrida',
            problema(409, 'triagem-ja-tratada', 'O item já foi tratado.'),
            'Outra pessoa tratou este e-mail agora há pouco. Nada do que você escolheu foi gravado.',
        ],
        [
            '404 cliente de outra empresa',
            problema(404, 'nao-encontrado', 'Não encontrado.'),
            'Não encontramos este e-mail ou o que foi escolhido para ele. Ele pode já ter sido tratado.',
        ],
        [
            '400 no cadastrarRemetente',
            problema(400, 'validacao', 'Dados inválidos.', {
                cadastrarRemetente: ['Escolha um contato ou o cadastro.'],
            }),
            'Escolha um contato ou o cadastro.',
        ],
    ])('Converter_ApiRecusa_MostraOMotivoNaJanela (%s)', async (_, resposta, texto) => {
        app(TODAS, { [`POST /api/v1/triagem-email/${ITEM}/conversao`]: resposta })
        await abrir(`/triagem/${ITEM}`)
        const usuario = userEvent.setup()
        await usuario.click(within(await painel()).getByRole('button', { name: 'Converter em solicitação' }))
        const janela = await screen.findByRole('dialog', { name: 'Converter em solicitação' })
        await escolherCliente(usuario, janela)
        await escolher(usuario, within(janela).getByRole('combobox', { name: 'Contato' }), /Marta Souza/)
        await usuario.click(within(janela).getByRole('button', { name: 'Converter' }))

        expect(await within(janela).findByText(texto)).toBeInTheDocument()
        expect(screen.getByRole('dialog', { name: 'Converter em solicitação' })).toBeInTheDocument()
    })

    it('Converter_ContatoInvalido_ErroNoCampoDoContato', async () => {
        app(TODAS, {
            [`POST /api/v1/triagem-email/${ITEM}/conversao`]: problema(400, 'validacao', 'Dados inválidos.', {
                contatoId: ['O contato precisa ser ativo e do cliente escolhido.'],
            }),
        })
        await abrir(`/triagem/${ITEM}`)
        const usuario = userEvent.setup()
        await usuario.click(within(await painel()).getByRole('button', { name: 'Converter em solicitação' }))
        const janela = await screen.findByRole('dialog', { name: 'Converter em solicitação' })
        await escolherCliente(usuario, janela)
        await escolher(usuario, within(janela).getByRole('combobox', { name: 'Contato' }), /Marta Souza/)
        await usuario.click(within(janela).getByRole('button', { name: 'Converter' }))

        expect(
            await within(janela).findByText('O contato precisa ser ativo e do cliente escolhido.'),
        ).toBeInTheDocument()
        expect(within(janela).getByRole('combobox', { name: 'Contato' })).toHaveAttribute('aria-invalid', 'true')
    })

    it('Converter_OutraPessoaTratouAntes_PainelPassaADizerQueJaFoiTratado', async () => {
        let tratado = false
        app(TODAS, {
            [`GET /api/v1/triagem-email/${ITEM}`]: () =>
                tratado ? problema(404, 'nao-encontrado', 'Não encontrado.')() : json(item()),
            [`POST /api/v1/triagem-email/${ITEM}/conversao`]: () => {
                tratado = true
                return problema(404, 'nao-encontrado', 'Não encontrado.')()
            },
        })
        await abrir(`/triagem/${ITEM}`)
        const usuario = userEvent.setup()
        await usuario.click(within(await painel()).getByRole('button', { name: 'Converter em solicitação' }))
        const janela = await screen.findByRole('dialog', { name: 'Converter em solicitação' })
        await escolherCliente(usuario, janela)
        await escolher(usuario, within(janela).getByRole('combobox', { name: 'Contato' }), /Marta Souza/)
        await usuario.click(within(janela).getByRole('button', { name: 'Converter' }))

        expect(await screen.findByText(/já foi tratado \(convertido, juntado ou descartado\)/)).toBeInTheDocument()
    })
})

describe('juntar a uma solicitação (F15o; F15-75)', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    const solicitacao = (status = 'EM_ANDAMENTO') => ({
        id: SOLICITACAO,
        numero: 42,
        versao: '1',
        titulo: 'Forno não liga',
        descricao: null,
        cliente: { id: PADARIA, nome: 'Padaria Bom Grão' },
        contato: { id: 'k1', nome: 'Marta Souza' },
        contratoId: null,
        categoriaId: null,
        prioridade: 'MEDIA',
        status,
        statusExterno: 'EM_ATENDIMENTO',
    })
    const respondida = item({
        motivo: 'NAO_CONTATO_DA_SOLICITACAO',
        solicitacaoRespondida: { id: SOLICITACAO, numero: 42, titulo: 'Forno não liga' },
    })

    it('Juntar_SolicitacaoRespondida_VemEscolhidaComOContatoDelaEJunta', async () => {
        const chamadas = app(
            TODAS,
            {
                [`GET /api/v1/solicitacoes/${SOLICITACAO}`]: () => json(solicitacao()),
                'GET /api/v1/solicitacoes': () => pagina([]),
                [`POST /api/v1/triagem-email/${ITEM}/juncao`]: () => json({ interacaoId: 'm1' }, 201),
            },
            respondida,
        )
        const roteador = await abrir(`/triagem/${ITEM}`)
        const usuario = userEvent.setup()
        await usuario.click(within(await painel()).getByRole('button', { name: 'Juntar a uma solicitação' }))
        const janela = await screen.findByRole('dialog', { name: 'Juntar a uma solicitação' })

        expect(within(janela).getByRole('combobox', { name: 'Solicitação' })).toHaveValue('#42 · Forno não liga')
        await vi.waitFor(() =>
            expect(within(janela).getByRole('combobox', { name: 'Contato' })).toHaveValue('Marta Souza'),
        )
        await usuario.click(within(janela).getByRole('button', { name: 'Juntar' }))

        expect(await screen.findByText('E-mail juntado à solicitação #42.')).toBeInTheDocument()
        await vi.waitFor(() => expect(roteador.state.location.pathname).toBe('/triagem'))
        expect(
            chamadas.find((c) => c.metodo === 'POST' && c.caminho.startsWith('/api/v1/triagem-email'))?.corpo,
        ).toEqual({ solicitacaoId: SOLICITACAO, contatoId: 'k1' })
    })

    it('Juntar_BuscandoASolicitacao_SoAsAbertasAConversa', async () => {
        const chamadas = app(TODAS, {
            [`GET /api/v1/solicitacoes/${SOLICITACAO}`]: () => json(solicitacao()),
            'GET /api/v1/solicitacoes': () =>
                pagina([
                    {
                        id: SOLICITACAO,
                        numero: 42,
                        titulo: 'Forno não liga',
                        cliente: { id: PADARIA, nome: 'Padaria Bom Grão' },
                    },
                ]),
            [`POST /api/v1/triagem-email/${ITEM}/juncao`]: () => json({ interacaoId: 'm1' }, 201),
        })
        await abrir(`/triagem/${ITEM}`)
        const usuario = userEvent.setup()
        await usuario.click(within(await painel()).getByRole('button', { name: 'Juntar a uma solicitação' }))
        const janela = await screen.findByRole('dialog', { name: 'Juntar a uma solicitação' })

        await usuario.type(within(janela).getByRole('combobox', { name: 'Solicitação' }), 'forno')
        await usuario.click(await screen.findByRole('option', { name: /#42 · Forno não liga/ }))
        await escolher(usuario, within(janela).getByRole('combobox', { name: 'Contato' }), /Marta Souza/)
        await usuario.click(within(janela).getByRole('button', { name: 'Juntar' }))

        expect(await screen.findByText('E-mail juntado à solicitação #42.')).toBeInTheDocument()
        const busca = chamadas.find((c) => c.metodo === 'GET' && c.caminho === '/api/v1/solicitacoes')
        expect(busca?.consulta.get('status')).toBe(
            'ABERTA,EM_ANDAMENTO,AGUARDANDO_CLIENTE,AGUARDANDO_TERCEIRO,RESOLVIDA',
        )
    })

    it('Juntar_SolicitacaoEncerrada_AvisaAntesEMostraARecusaDaApi', async () => {
        app(
            TODAS,
            {
                [`GET /api/v1/solicitacoes/${SOLICITACAO}`]: () => json(solicitacao('FECHADA')),
                'GET /api/v1/solicitacoes': () => pagina([]),
                [`POST /api/v1/triagem-email/${ITEM}/juncao`]: problema(
                    409,
                    'solicitacao-encerrada',
                    'A solicitação está encerrada.',
                ),
            },
            respondida,
        )
        await abrir(`/triagem/${ITEM}`)
        const usuario = userEvent.setup()
        await usuario.click(within(await painel()).getByRole('button', { name: 'Juntar a uma solicitação' }))
        const janela = await screen.findByRole('dialog', { name: 'Juntar a uma solicitação' })

        expect(await within(janela).findByText(/está fechada e não recebe mensagens/)).toBeInTheDocument()
        await vi.waitFor(() =>
            expect(within(janela).getByRole('combobox', { name: 'Contato' })).toHaveValue('Marta Souza'),
        )
        await usuario.click(within(janela).getByRole('button', { name: 'Juntar' }))
        expect(await within(janela).findByText('A solicitação está encerrada.')).toBeInTheDocument()
    })
})

describe('descartar (F15o; F15-76)', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    it('Descartar_Confirmando_ApagaEVoltaParaALista', async () => {
        const chamadas = app(['solicitacao.criar'], {
            [`DELETE /api/v1/triagem-email/${ITEM}`]: () => new Response(null, { status: 204 }),
        })
        const roteador = await abrir(`/triagem/${ITEM}`)
        const usuario = userEvent.setup()
        await usuario.click(within(await painel()).getByRole('button', { name: 'Descartar' }))
        const janela = await screen.findByRole('dialog', { name: 'Descartar e-mail' })
        expect(within(janela).getByText(/nada é respondido a quem mandou/)).toBeInTheDocument()
        await usuario.click(within(janela).getByRole('button', { name: 'Descartar' }))

        expect(await screen.findByText('E-mail descartado.')).toBeInTheDocument()
        await vi.waitFor(() => expect(roteador.state.location.pathname).toBe('/triagem'))
        expect(chamadas.some((c) => c.metodo === 'DELETE' && c.caminho === `/api/v1/triagem-email/${ITEM}`)).toBe(true)
    })

    it('Descartar_EmpresaFicouSoLeitura_MostraARecusaNaJanela', async () => {
        app(['solicitacao.criar'], {
            [`DELETE /api/v1/triagem-email/${ITEM}`]: problema(
                422,
                'empresa-somente-leitura',
                'A empresa está só leitura.',
            ),
        })
        await abrir(`/triagem/${ITEM}`)
        const usuario = userEvent.setup()
        await usuario.click(within(await painel()).getByRole('button', { name: 'Descartar' }))
        const janela = await screen.findByRole('dialog', { name: 'Descartar e-mail' })
        await usuario.click(within(janela).getByRole('button', { name: 'Descartar' }))
        expect(await within(janela).findByText('A empresa está só leitura.')).toBeInTheDocument()
    })
})

describe('erros e corrida nas ações (F15o; F15-76, F15-80, F15-83, F15-101)', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    const respondida = item({
        motivo: 'NAO_CONTATO_DA_SOLICITACAO',
        solicitacaoRespondida: { id: SOLICITACAO, numero: 42, titulo: 'Forno não liga' },
    })
    const aberta = {
        id: SOLICITACAO,
        numero: 42,
        versao: '1',
        titulo: 'Forno não liga',
        descricao: null,
        cliente: { id: PADARIA, nome: 'Padaria Bom Grão' },
        contato: { id: 'k1', nome: 'Marta Souza' },
        contratoId: null,
        categoriaId: null,
        prioridade: 'MEDIA',
        status: 'EM_ANDAMENTO',
        statusExterno: 'EM_ATENDIMENTO',
    }
    const rotasJuntar = (rotas: Rotas): Rotas => ({
        [`GET /api/v1/solicitacoes/${SOLICITACAO}`]: () => json(aberta),
        'GET /api/v1/solicitacoes': () => pagina([]),
        ...rotas,
    })

    async function juntar() {
        const usuario = userEvent.setup()
        await usuario.click(within(await painel()).getByRole('button', { name: 'Juntar a uma solicitação' }))
        const janela = await screen.findByRole('dialog', { name: 'Juntar a uma solicitação' })
        await vi.waitFor(() =>
            expect(within(janela).getByRole('combobox', { name: 'Contato' })).toHaveValue('Marta Souza'),
        )
        await usuario.click(within(janela).getByRole('button', { name: 'Juntar' }))
        return janela
    }

    it.each([
        [
            '403',
            problema(403, 'sem-permissao', 'Você não tem permissão para esta ação.'),
            'Você não tem permissão para esta ação.',
        ],
        [
            '422 só leitura',
            problema(422, 'empresa-somente-leitura', 'A empresa está só leitura.'),
            'A empresa está só leitura.',
        ],
        [
            '400 no contato',
            problema(400, 'validacao', 'Dados inválidos.', { contatoId: ['O contato não é desta solicitação.'] }),
            'O contato não é desta solicitação.',
        ],
        [
            '409 corrida',
            problema(409, 'triagem-ja-tratada', 'O item já foi tratado.'),
            'Outra pessoa tratou este e-mail agora há pouco. Nada do que você escolheu foi gravado.',
        ],
        [
            '404',
            problema(404, 'nao-encontrado', 'Não encontrado.'),
            'Não encontramos este e-mail ou o que foi escolhido para ele. Ele pode já ter sido tratado.',
        ],
    ])('Juntar_ApiRecusa_MostraOMotivoNaJanela (%s)', async (_, resposta, texto) => {
        app(TODAS, rotasJuntar({ [`POST /api/v1/triagem-email/${ITEM}/juncao`]: resposta }), respondida)
        await abrir(`/triagem/${ITEM}`)
        const janela = await juntar()
        expect(await within(janela).findByText(texto)).toBeInTheDocument()
        // A janela continua aberta (o aviso de sucesso de outro teste pode sobrar na tela, então não se confere por ele).
        expect(screen.getByRole('dialog', { name: 'Juntar a uma solicitação' })).toBeInTheDocument()
    })

    it('Juntar_Sucesso_ListaEContagemSaoRelidas', async () => {
        const chamadas = app(
            TODAS,
            rotasJuntar({ [`POST /api/v1/triagem-email/${ITEM}/juncao`]: () => json({ interacaoId: 'm1' }, 201) }),
            respondida,
        )
        await abrir(`/triagem/${ITEM}`)
        await screen.findByRole('complementary', { name: 'Orçamento do forno' })
        const antesResumo = chamadas.filter((c) => c.caminho === '/api/v1/triagem-email/resumo').length
        const antesLista = chamadas.filter((c) => c.metodo === 'GET' && c.caminho === '/api/v1/triagem-email').length
        await juntar()
        expect(await screen.findByText('E-mail juntado à solicitação #42.')).toBeInTheDocument()
        await vi.waitFor(() => {
            expect(chamadas.filter((c) => c.caminho === '/api/v1/triagem-email/resumo').length).toBeGreaterThan(
                antesResumo,
            )
            expect(
                chamadas.filter((c) => c.metodo === 'GET' && c.caminho === '/api/v1/triagem-email').length,
            ).toBeGreaterThan(antesLista)
        })
    })

    it('Juntar_OutraPessoaTratouAntes_PainelPassaADizerQueJaFoiTratado', async () => {
        let tratado = false
        app(
            TODAS,
            rotasJuntar({
                [`GET /api/v1/triagem-email/${ITEM}`]: () =>
                    tratado ? problema(404, 'nao-encontrado', 'Não encontrado.')() : json(respondida),
                [`POST /api/v1/triagem-email/${ITEM}/juncao`]: () => {
                    tratado = true
                    return problema(409, 'triagem-ja-tratada', 'O item já foi tratado.')()
                },
            }),
            respondida,
        )
        await abrir(`/triagem/${ITEM}`)
        await juntar()
        expect(await screen.findByText(/já foi tratado \(convertido, juntado ou descartado\)/)).toBeInTheDocument()
    })

    it('Converter_409Corrida_ListaEContagemSaoRelidasEPainelDizQueJaFoiTratado', async () => {
        let tratado = false
        const chamadas = app(TODAS, {
            [`GET /api/v1/triagem-email/${ITEM}`]: () =>
                tratado ? problema(404, 'nao-encontrado', 'Não encontrado.')() : json(item()),
            [`POST /api/v1/triagem-email/${ITEM}/conversao`]: () => {
                tratado = true
                return problema(409, 'triagem-ja-tratada', 'O item já foi tratado.')()
            },
        })
        await abrir(`/triagem/${ITEM}`)
        const usuario = userEvent.setup()
        await usuario.click(within(await painel()).getByRole('button', { name: 'Converter em solicitação' }))
        const janela = await screen.findByRole('dialog', { name: 'Converter em solicitação' })
        await escolherCliente(usuario, janela)
        await escolher(usuario, within(janela).getByRole('combobox', { name: 'Contato' }), /Marta Souza/)
        const antes = chamadas.filter((c) => c.caminho === '/api/v1/triagem-email/resumo').length
        await usuario.click(within(janela).getByRole('button', { name: 'Converter' }))

        expect(await screen.findByText(/já foi tratado \(convertido, juntado ou descartado\)/)).toBeInTheDocument()
        expect(chamadas.filter((c) => c.caminho === '/api/v1/triagem-email/resumo').length).toBeGreaterThan(antes)
    })

    it('Converter_CadastrarRemetenteQueJaECadastrado_422MostradoNaJanela', async () => {
        app(TODAS, {
            [`POST /api/v1/triagem-email/${ITEM}/conversao`]: problema(
                422,
                'transicao-invalida',
                'Já existe um contato com este e-mail.',
            ),
        })
        await abrir(`/triagem/${ITEM}`)
        const usuario = userEvent.setup()
        await usuario.click(within(await painel()).getByRole('button', { name: 'Converter em solicitação' }))
        const janela = await screen.findByRole('dialog', { name: 'Converter em solicitação' })
        await escolherCliente(usuario, janela)
        await escolher(
            usuario,
            within(janela).getByRole('combobox', { name: 'Contato' }),
            /Cadastrar Pedro Araújo como contato/,
        )
        await usuario.click(within(janela).getByRole('button', { name: 'Converter' }))
        expect(await within(janela).findByText('Já existe um contato com este e-mail.')).toBeInTheDocument()
    })

    it('Converter_ContatoJaTemOEmailDoRemetente_NaoOfereceCadastrarOMesmo', async () => {
        app(
            TODAS,
            {
                [`GET /api/v1/clientes/${PADARIA}`]: () =>
                    json(padaria([contato('k2', 'Pedro', 'pedro@outro.com.br'), contato('k1', 'Marta', 'm@x.com')])),
            },
            item({ clientesPossiveis: [{ id: PADARIA, nome: 'Padaria Bom Grão' }] }),
        )
        await abrir(`/triagem/${ITEM}`)
        const usuario = userEvent.setup()
        await usuario.click(within(await painel()).getByRole('button', { name: 'Converter em solicitação' }))
        const janela = await screen.findByRole('dialog', { name: 'Converter em solicitação' })
        await vi.waitFor(() => expect(within(janela).getByRole('combobox', { name: 'Contato' })).toHaveValue('Pedro'))
        await usuario.click(within(janela).getByRole('combobox', { name: 'Contato' }))
        expect(await screen.findByRole('option', { name: /Marta/ })).toBeInTheDocument()
        expect(screen.queryByRole('option', { name: /Cadastrar/ })).not.toBeInTheDocument()
    })

    it.each([
        [
            '403',
            problema(403, 'sem-permissao', 'Você não tem permissão para esta ação.'),
            'Você não tem permissão para esta ação.',
        ],
        [
            '404',
            problema(404, 'nao-encontrado', 'Não encontrado.'),
            'Não encontramos este e-mail ou o que foi escolhido para ele. Ele pode já ter sido tratado.',
        ],
        [
            '409 corrida',
            problema(409, 'triagem-ja-tratada', 'O item já foi tratado.'),
            'Outra pessoa tratou este e-mail agora há pouco. Nada do que você escolheu foi gravado.',
        ],
    ])('Descartar_ApiRecusa_MostraOMotivoNaJanela (%s)', async (_, resposta, texto) => {
        app(['solicitacao.criar'], { [`DELETE /api/v1/triagem-email/${ITEM}`]: resposta })
        await abrir(`/triagem/${ITEM}`)
        const usuario = userEvent.setup()
        await usuario.click(within(await painel()).getByRole('button', { name: 'Descartar' }))
        const janela = await screen.findByRole('dialog', { name: 'Descartar e-mail' })
        await usuario.click(within(janela).getByRole('button', { name: 'Descartar' }))
        expect(await within(janela).findByText(texto)).toBeInTheDocument()
        expect(screen.getByRole('dialog', { name: 'Descartar e-mail' })).toBeInTheDocument()
    })

    it('Descartar_Sucesso_ListaEContagemSaoRelidas', async () => {
        const chamadas = app(['solicitacao.criar'], {
            [`DELETE /api/v1/triagem-email/${ITEM}`]: () => new Response(null, { status: 204 }),
        })
        await abrir(`/triagem/${ITEM}`)
        await painel()
        const antes = chamadas.filter((c) => c.caminho === '/api/v1/triagem-email/resumo').length
        const usuario = userEvent.setup()
        await usuario.click(within(await painel()).getByRole('button', { name: 'Descartar' }))
        const janela = await screen.findByRole('dialog', { name: 'Descartar e-mail' })
        await usuario.click(within(janela).getByRole('button', { name: 'Descartar' }))
        expect(await screen.findByText('E-mail descartado.')).toBeInTheDocument()
        await vi.waitFor(() =>
            expect(chamadas.filter((c) => c.caminho === '/api/v1/triagem-email/resumo').length).toBeGreaterThan(antes),
        )
    })
})
