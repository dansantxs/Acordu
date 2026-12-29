import { act, screen, waitFor, within } from '@testing-library/react'
import userEvent, { type UserEvent } from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { filaDeAvisos } from '@/shared/avisos/avisos'
import { sair, trocarEmpresa } from '@/shared/sessao/acoes'
import { abrirSessao, reiniciarParaTestes, tokenAtual } from '@/shared/sessao/sessao'
import { abrir, abrirComoNaProducao, comPerfil, daquiA, json, perfil, semSessao, type Rotas } from '@/testes/app'
import type { LinhaDoArquivo } from './consultas'

const GERENCIAR = ['cliente.ver', 'cliente.gerenciar']
const PREVIA = '/api/v1/importacoes/clientes/previa'
const CONFIRMAR = '/api/v1/importacoes/clientes'
const PREVIA_CONTATOS = '/api/v1/importacoes/contatos/previa'
const CONFIRMAR_CONTATOS = '/api/v1/importacoes/contatos'

const linha = (numero: number, mudanca: Partial<LinhaDoArquivo> = {}): LinhaDoArquivo => ({
    numero,
    nome: `Cliente ${numero}`,
    situacao: 'NOVA',
    motivo: null,
    erros: [],
    clienteExistente: null,
    ...mudanca,
})
const existente = (numero: number) =>
    linha(numero, {
        nome: 'Oficina',
        situacao: 'JA_EXISTE',
        motivo: 'Já existe um cliente com este documento.',
        clienteExistente: { id: 'c9', nome: 'Oficina Central', ativo: false },
    })
const comErro = (numero: number) =>
    linha(numero, {
        nome: null,
        situacao: 'COM_ERRO',
        erros: [
            { coluna: 'Nome', mensagem: 'O texto é obrigatório.' },
            { coluna: null, mensagem: 'A linha tem mais campos do que o cabeçalho.' },
        ],
    })

const quantas = (linhas: LinhaDoArquivo[], s: string) => linhas.filter((l) => l.situacao === s).length
/** UTF-8 com BOM, como a API manda. */
const RECUSADAS = '77u/Tm9tZTtMaW5oYQ0KOzUNCg=='
const previaDe = (linhas: LinhaDoArquivo[], colunasIgnoradas: string[] = []) =>
    json({
        linhasDoArquivo: linhas.length,
        novas: quantas(linhas, 'NOVA'),
        jaExistem: quantas(linhas, 'JA_EXISTE'),
        comErro: quantas(linhas, 'COM_ERRO'),
        colunasIgnoradas,
        linhas,
        arquivoRecusadas: quantas(linhas, 'COM_ERRO') ? RECUSADAS : null,
    })
const resultadoDe = (linhas: LinhaDoArquivo[]) =>
    json({
        gravadas: quantas(linhas, 'NOVA'),
        puladas: quantas(linhas, 'JA_EXISTE'),
        recusadas: quantas(linhas, 'COM_ERRO'),
        linhas: linhas.map((l) => (l.situacao === 'NOVA' ? { ...l, situacao: 'GRAVADA' } : l)),
        arquivoRecusadas: quantas(linhas, 'COM_ERRO') ? RECUSADAS : null,
    })
const MISTAS = [linha(2), linha(3), existente(4), comErro(5)]

const problema = (status: number, tipo: string, detail?: string, errors?: Record<string, string[]>) =>
    new Response(JSON.stringify({ type: `https://acordu.app.br/erros/${tipo}`, status, detail, errors }), {
        status,
        headers: { 'content-type': 'application/problem+json' },
    })
const semRede = () => Promise.reject(new TypeError('Failed to fetch'))

/** Uma resposta que só chega quando o teste manda. */
function presa() {
    let soltar!: (r: Response) => void
    const resposta = new Promise<Response>((r) => (soltar = r))
    return { rota: () => resposta, soltar: (r: Response) => act(async () => soltar(r)) }
}

const csv = (nome = 'clientes.csv', conteudo = 'Nome\nPadaria\n') => new File([conteudo], nome, { type: 'text/csv' })
const entrada = () => document.querySelector<HTMLInputElement>('input[type="file"]')!
const escolher = (usuario: UserEvent, arquivo: File = csv()) => usuario.upload(entrada(), arquivo)
const botao = (name: string | RegExp) => screen.findByRole('button', { name })
const grade = () => screen.findByRole('grid', { name: 'Linhas do arquivo' })
const numeros = async () =>
    within(await grade())
        .getAllByRole('row')
        .slice(1)
        .map((l) => within(l).getAllByRole('rowheader')[0]!.textContent)
/** Fechar a aba: `defaultPrevented` diz se o navegador perguntaria antes. */
function fecharAAba() {
    const evento = new Event('beforeunload', { cancelable: true })
    window.dispatchEvent(evento)
    return evento
}
const avisos = () => filaDeAvisos.visibleToasts.map((t) => t.content.texto)

async function abrirTela(rotas: Rotas = {}) {
    const chamadas = comPerfil(GERENCIAR, rotas)
    const roteador = await abrir('/clientes/importar')
    await screen.findByRole('heading', { level: 1, name: 'Importar clientes e contatos' })
    const usuario = userEvent.setup()
    return { chamadas, roteador, usuario, enviados: (c: string) => chamadas.filter((x) => x.caminho === c).length }
}

/** Guarda o que o navegador baixaria. */
function vigiarDownloads() {
    const baixados: { nome: string; arquivo: Blob }[] = []
    let ultimo: Blob
    vi.spyOn(URL, 'createObjectURL').mockImplementation((b) => {
        ultimo = b as Blob
        return 'blob:teste'
    })
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
        baixados.push({ nome: this.download, arquivo: ultimo })
    })
    return baixados
}

const lista = (itens: unknown[]) => () => json({ itens, pagina: 1, tamanhoPagina: 50, total: itens.length })
const naLista = (id: string, nome: string) => ({
    id,
    nome,
    documento: null,
    ativo: true,
    razaoSocial: null,
    responsavel: null,
    etiquetas: [],
})
const rotasDaLista = (itens: () => unknown[]): Rotas => ({
    'GET /api/v1/equipe': () => json([]),
    'GET /api/v1/clientes/etiquetas': () => json([]),
    'GET /api/v1/clientes': () => lista(itens())(),
})

describe('importação de clientes e contatos', () => {
    beforeEach(() => {
        reiniciarParaTestes()
        URL.createObjectURL ??= () => ''
        URL.revokeObjectURL ??= () => {}
    })
    afterEach(() => {
        for (const t of [...filaDeAvisos.visibleToasts]) filaDeAvisos.close(t.key)
        vi.restoreAllMocks()
        vi.unstubAllGlobals()
    })

    // F21-59
    it.each([
        ['com clientes', [naLista('c1', 'Padaria')], 'Importar'],
        ['sem clientes', [], 'Importar de uma planilha'],
    ])('Lista_%s_ImportarLevaAEscolhaAoModeloEAoEnvio', async (_, itens, rotulo) => {
        comPerfil(
            GERENCIAR,
            rotasDaLista(() => itens),
        )
        const roteador = await abrir('/clientes')
        await userEvent.setup().click(await screen.findByRole('link', { name: rotulo }))
        expect(await screen.findByRole('radiogroup', { name: 'O que importar' })).toBeInTheDocument()
        expect(roteador.state.location.pathname).toBe('/clientes/importar')
        expect(screen.getByRole('radio', { name: 'Clientes' })).toBeChecked()
        expect(await botao('Baixar o modelo de clientes')).toBeEnabled()
        expect(await botao('Escolher o arquivo')).toBeEnabled()
    })

    // F21-60
    it('Lista_SemClienteGerenciar_SemImportar', async () => {
        comPerfil(
            ['cliente.ver'],
            rotasDaLista(() => []),
        )
        await abrir('/clientes')
        await screen.findByText('Nenhum cliente ainda')
        expect(screen.queryByRole('link', { name: /Importar/ })).not.toBeInTheDocument()
    })

    it('Endereco_SemClienteGerenciar_NaoAbreAImportacao', async () => {
        const chamadas = comPerfil(['cliente.ver'])
        await abrir('/clientes/importar')
        expect(await screen.findByText('Sem acesso à importação')).toBeInTheDocument()
        expect(entrada()).toBeNull()
        expect(screen.queryByRole('button', { name: /modelo|arquivo/ })).not.toBeInTheDocument()
        expect(chamadas.some((c) => c.caminho.includes('importacoes'))).toBe(false)
    })

    it('Modelo_ClientesEContatos_BaixaODoTipoEscolhido', async () => {
        const baixados = vigiarDownloads()
        const { usuario } = await abrirTela({
            'GET /api/v1/importacoes/clientes/modelo.csv': () => new Response('Nome'),
            'GET /api/v1/importacoes/contatos/modelo.csv': () => new Response('Nome do contato'),
        })
        await usuario.click(await botao('Baixar o modelo de clientes'))
        await waitFor(() => expect(baixados.map((b) => b.nome)).toEqual(['modelo-clientes.csv']))
        await usuario.click(screen.getByRole('radio', { name: 'Contatos' }))
        await usuario.click(await botao('Baixar o modelo de contatos'))
        await waitFor(() => expect(baixados.map((b) => b.nome)).toEqual(['modelo-clientes.csv', 'modelo-contatos.csv']))
        expect(await baixados[1]!.arquivo.text()).toBe('Nome do contato')
    })

    // F21-61, F21-67
    it('Previa_FiltroDeSituacao_SoAsLinhasDelaEOsTotaisContinuamOsDoArquivo', async () => {
        const { usuario } = await abrirTela({ [PREVIA]: () => previaDe(MISTAS, ['Inativo']) })
        await escolher(usuario)
        const totais = await screen.findByText('4 linhas no arquivo: 2 clientes novos, 1 já existe e 1 com erro.')
        expect(await numeros()).toEqual(['2', '3', '4', '5'])
        expect(screen.getByText(/Colunas que não entram na importação: Inativo/)).toBeInTheDocument()
        for (const [filtro, linhas, rotulo] of [
            ['Com erro (1)', ['5'], 'Com erro'],
            ['Já existem (1)', ['4'], 'Já existe'],
            ['Novos (2)', ['2', '3'], 'Novo'],
        ] as const) {
            await usuario.click(screen.getByRole('radio', { name: filtro }))
            expect(await numeros()).toEqual(linhas)
            // A situação está em texto em cada linha, não só na cor.
            for (const l of within(await grade())
                .getAllByRole('row')
                .slice(1))
                expect(within(l).getByText(rotulo)).toBeInTheDocument()
            expect(totais).toBeInTheDocument()
        }
        await usuario.click(screen.getByRole('radio', { name: 'Já existem (1)' }))
        expect(await grade()).toHaveTextContent('Cadastrado como Oficina Central (inativo)')
        await usuario.click(screen.getByRole('radio', { name: 'Com erro (1)' }))
        expect(await grade()).toHaveTextContent('Nome: O texto é obrigatório.')
        expect(await grade()).toHaveTextContent('A linha tem mais campos do que o cabeçalho.')
    })

    it('Previa_MilLinhas_APaginacaoEscreveOMilharComoOResto', async () => {
        const { usuario } = await abrirTela({
            [PREVIA]: () => previaDe(Array.from({ length: 1000 }, (_, i) => linha(i + 2))),
        })
        await escolher(usuario)
        expect(await screen.findByText('Página 1 de 20 · 1.000 no total')).toBeInTheDocument()
    })

    it('Previa_MaisDe50Linhas_PaginaSemMudarOEnderecoEOFiltroVoltaAPrimeira', async () => {
        const linhas = [...Array.from({ length: 119 }, (_, i) => linha(i + 2)), comErro(121)]
        const { usuario, roteador } = await abrirTela({ [PREVIA]: () => previaDe(linhas) })
        await escolher(usuario)
        expect(await numeros()).toHaveLength(50)
        const anterior = await botao('Anterior')
        const proxima = await botao('Próxima')
        expect(anterior).toHaveAttribute('aria-disabled', 'true')
        await usuario.click(proxima)
        await usuario.click(proxima)
        expect(await numeros()).toHaveLength(20)
        expect(screen.getByText('Página 3 de 3 · 120 no total')).toBeInTheDocument()
        // Na última página o botão fica com o foco e não passa dela.
        expect(proxima).toHaveFocus()
        await usuario.keyboard('{Enter}')
        expect(screen.getByText('Página 3 de 3 · 120 no total')).toBeInTheDocument()
        expect(roteador.state.location.search).toEqual({})
        await usuario.click(screen.getByRole('radio', { name: 'Novos (119)' }))
        expect((await numeros())[0]).toBe('2')
        await usuario.click(screen.getByRole('radio', { name: 'Com erro (1)' }))
        expect(screen.queryByRole('navigation', { name: 'Páginas' })).not.toBeInTheDocument()
    })

    // F21-62
    it.each([
        ['clientes', PREVIA, 2, 'Importar 2 clientes'],
        ['clientes', PREVIA, 1, 'Importar 1 cliente'],
        ['contatos', PREVIA_CONTATOS, 3, 'Importar 3 contatos'],
        ['contatos', PREVIA_CONTATOS, 1, 'Importar 1 contato'],
    ])('Previa_De_%s_BotaoDizQuantosEntram %#', async (tipo, rota, novas, rotulo) => {
        const linhas = Array.from({ length: novas }, (_, i) => linha(i + 2, { cliente: 'Padaria' }))
        const { usuario } = await abrirTela({ [rota]: () => previaDe(linhas) })
        if (tipo === 'contatos') await usuario.click(screen.getByRole('radio', { name: 'Contatos' }))
        await escolher(usuario)
        expect(await botao(rotulo)).toBeEnabled()
    })

    // F21-63
    it.each([
        ['já existem', [existente(2), existente(3)], /todos os clientes do arquivo já estão cadastrados/],
        ['uma que já existe', [existente(2)], /: o cliente do arquivo já está cadastrado\.$/],
        ['com erro', [comErro(2), comErro(3)], /todas as linhas têm erro/],
        ['uma com erro', [comErro(2)], /a única linha do arquivo tem erro\. Corrija a linha e envie/],
        ['misturadas', [existente(2), comErro(3)], /ou têm erro ou são de clientes que já estão cadastrados/],
    ])('Previa_SemLinhaNova_%s_NaoDaParaConfirmarEDizPorQue', async (_, linhas, motivo) => {
        const { usuario } = await abrirTela({ [PREVIA]: () => previaDe(linhas) })
        await escolher(usuario)
        expect(await screen.findByText(motivo)).toBeInTheDocument()
        expect(screen.queryByRole('button', { name: /^Importar/ })).not.toBeInTheDocument()
    })

    // F21-64
    it('Previa_TrocaDeArquivo_PreviaNovaENadaGravado', async () => {
        let vez = 0
        const { usuario, chamadas, enviados } = await abrirTela({
            [PREVIA]: () => previaDe(vez++ === 0 ? [linha(2, { nome: 'Do primeiro' })] : [linha(2), linha(3)]),
        })
        await escolher(usuario)
        expect(await screen.findByText('Do primeiro')).toBeInTheDocument()
        await escolher(usuario, csv('outro.csv', 'Nome\nA\nB\n'))
        expect(await botao('Importar 2 clientes')).toBeInTheDocument()
        expect(screen.queryByText('Do primeiro')).not.toBeInTheDocument()
        expect(screen.getByText('outro.csv')).toBeInTheDocument()
        const corpo = chamadas.filter((c) => c.caminho === PREVIA).at(-1)!.corpo as FormData
        expect(await (corpo.get('arquivo') as File).text()).toBe('Nome\nA\nB\n')
        expect(enviados(CONFIRMAR)).toBe(0)
    })

    it('Previa_RespostaAtrasadaDoArquivoAnterior_Descartada', async () => {
        const [primeira, segunda] = [presa(), presa()]
        let vez = 0
        const { usuario } = await abrirTela({ [PREVIA]: () => (vez++ === 0 ? primeira : segunda).rota() })
        await escolher(usuario)
        await waitFor(() => expect(vez).toBe(1))
        await escolher(usuario, csv('outro.csv'))
        await waitFor(() => expect(vez).toBe(2))
        await segunda.soltar(previaDe([linha(2, { nome: 'Do segundo' })]))
        expect(await screen.findByText('Do segundo')).toBeInTheDocument()
        await primeira.soltar(previaDe([linha(2, { nome: 'Do primeiro' }), linha(3)]))
        expect(screen.getByText('Do segundo')).toBeInTheDocument()
        expect(screen.queryByText('Do primeiro')).not.toBeInTheDocument()
    })

    it('Previa_TrocaDoTipoComARespostaNoAr_DescartaOArquivoEAPrevia', async () => {
        const previa = presa()
        const { usuario, enviados } = await abrirTela({ [PREVIA]: previa.rota })
        await escolher(usuario)
        expect(await screen.findByText('Conferindo o arquivo…')).toBeInTheDocument()
        await usuario.click(screen.getByRole('radio', { name: 'Contatos' }))
        await previa.soltar(previaDe([linha(2)]))
        expect(screen.queryByText('clientes.csv')).not.toBeInTheDocument()
        expect(screen.queryByRole('button', { name: /^Importar/ })).not.toBeInTheDocument()
        expect(screen.queryByText('Conferindo o arquivo…')).not.toBeInTheDocument()
        expect(enviados(PREVIA)).toBe(1)
    })

    it('Previa_SairSemConfirmar_NadaGravado', async () => {
        const { usuario, roteador, enviados } = await abrirTela({
            ...rotasDaLista(() => []),
            [PREVIA]: () => previaDe([linha(2)]),
        })
        await escolher(usuario)
        await botao('Importar 1 cliente')
        await act(() => roteador.navigate({ to: '/clientes' }))
        await screen.findByText('Nenhum cliente ainda')
        expect(enviados(CONFIRMAR)).toBe(0)
        expect(avisos()).toEqual([])
    })

    // F21-65
    it('Confirmacao_Terminada_ALeituraDeClientesTrazOsNovosSemRecarregar', async () => {
        const cadastrados = [naLista('c1', 'Padaria')]
        const chamadas = comPerfil(GERENCIAR, {
            ...rotasDaLista(() => [...cadastrados]),
            [PREVIA]: () => previaDe(MISTAS),
            [CONFIRMAR]: () => {
                cadastrados.push(naLista('c2', 'Oficina Nova'))
                return resultadoDe(MISTAS)
            },
        })
        const { roteador, consultas } = abrirComoNaProducao('/clientes')
        consultas.setDefaultOptions({ queries: { retry: false, staleTime: 30_000 } })
        consultas.setQueryData(['clientes', 'c1'], { contatos: [] })
        await screen.findByRole('link', { name: 'Padaria' })
        const usuario = userEvent.setup()
        await usuario.click(screen.getByRole('link', { name: 'Importar' }))
        await screen.findByRole('radiogroup', { name: 'O que importar' })
        await escolher(usuario)
        await usuario.click(await botao('Importar 2 clientes'))
        await usuario.click(await screen.findByRole('link', { name: 'Ver os clientes' }))
        expect(await screen.findByRole('link', { name: 'Oficina Nova' })).toBeInTheDocument()
        expect(roteador.state.location.pathname).toBe('/clientes')
        // A ficha, com os contatos, fica sob a mesma chave.
        expect(consultas.getQueryState(['clientes', 'c1'])?.isInvalidated).toBe(true)
        expect(chamadas.filter((c) => c.caminho === CONFIRMAR)).toHaveLength(1)
    })

    // F21-66, F21-67
    it('Confirmacao_MandaOMesmoArquivoEMostraOResultadoComOFocoNoTitulo', async () => {
        const { usuario, chamadas } = await abrirTela({
            [PREVIA]: () => previaDe(MISTAS),
            [CONFIRMAR]: () => resultadoDe(MISTAS),
        })
        await escolher(usuario, csv('clientes.csv', '\uFEFFNome\nPadaria Pão\n'))
        await usuario.click(await botao('Importar 2 clientes'))
        const titulo = await screen.findByRole('heading', { name: 'Importação terminada' })
        expect(titulo).toHaveFocus()
        expect(titulo).toHaveAccessibleDescription('2 clientes importados, 1 já existia e 1 linha recusada.')
        expect(within(await grade()).getAllByText('Importado')).toHaveLength(2)
        const enviado = (c: string) =>
            ((chamadas.find((x) => x.caminho === c)!.corpo as FormData).get('arquivo') as File).arrayBuffer()
        expect(new Uint8Array(await enviado(CONFIRMAR))).toEqual(new Uint8Array(await enviado(PREVIA)))
        expect((await enviado(CONFIRMAR)).byteLength).toBe(21)

        await usuario.click(await botao('Importar outro arquivo'))
        expect(await screen.findByRole('heading', { name: 'Arquivo' })).toHaveFocus()
        expect(screen.queryByText('clientes.csv')).not.toBeInTheDocument()
    })

    it('Confirmacao_DoisEnter_UmPedidoSo', async () => {
        const confirmacao = presa()
        const { usuario, enviados } = await abrirTela({
            [PREVIA]: () => previaDe([linha(2)]),
            [CONFIRMAR]: confirmacao.rota,
        })
        await escolher(usuario)
        const confirmar = await botao('Importar 1 cliente')
        confirmar.focus()
        await usuario.keyboard('{Enter}{Enter}')
        await usuario.dblClick(confirmar)
        await waitFor(() => expect(enviados(CONFIRMAR)).toBe(1))
        // Com o pedido no ar, não dá para trocar o arquivo nem o tipo.
        expect(await botao('Escolher outro arquivo')).toBeDisabled()
        expect(screen.getByRole('radio', { name: 'Contatos' })).toBeDisabled()
        expect(screen.getByText(/Se você sair desta tela, a importação continua/)).toBeInTheDocument()
        expect(fecharAAba().defaultPrevented).toBe(true)
        await confirmacao.soltar(resultadoDe([linha(2)]))
        await screen.findByRole('heading', { name: 'Importação terminada' })
        expect(enviados(CONFIRMAR)).toBe(1)
        expect(fecharAAba().defaultPrevented).toBe(false)
    })

    it('Confirmacao_SairComElaNoAr_OAvisoDizComoTerminouEBaixaAsRecusadas', async () => {
        const baixados = vigiarDownloads()
        const confirmacao = presa()
        const { usuario, roteador } = await abrirTela({
            ...rotasDaLista(() => []),
            [PREVIA]: () => previaDe(MISTAS),
            [CONFIRMAR]: confirmacao.rota,
        })
        await escolher(usuario)
        await usuario.click(await botao('Importar 2 clientes'))
        await act(() => roteador.navigate({ to: '/clientes' }))
        await screen.findByText('Nenhum cliente ainda')
        // Fora da tela, fechar a aba ainda pergunta.
        expect(fecharAAba().defaultPrevented).toBe(true)
        await confirmacao.soltar(resultadoDe(MISTAS))
        expect(fecharAAba().defaultPrevented).toBe(false)
        expect(
            await screen.findByText('Importação terminada: 2 clientes importados, 1 já existia e 1 linha recusada.'),
        ).toBeInTheDocument()
        // É o único caminho para o arquivo: fica até a pessoa fechar.
        expect(filaDeAvisos.visibleToasts[0]!.timeout).toBeUndefined()
        await usuario.click(await botao('Baixar recusadas'))
        expect(baixados.map((b) => b.nome)).toEqual(['clientes-recusados.csv'])
    })

    it('Confirmacao_SairEElaFalhar_OAvisoDiz', async () => {
        const confirmacao = presa()
        const { usuario, roteador } = await abrirTela({
            ...rotasDaLista(() => []),
            [PREVIA]: () => previaDe([linha(2)]),
            [CONFIRMAR]: confirmacao.rota,
        })
        await escolher(usuario)
        await usuario.click(await botao('Importar 1 cliente'))
        await act(() => roteador.navigate({ to: '/clientes' }))
        await screen.findByText('Nenhum cliente ainda')
        await confirmacao.soltar(problema(500, 'interno'))
        expect(await screen.findByText(/não dá para saber se a importação terminou/)).toBeInTheDocument()
    })

    // F21-44
    it('Recusadas_NaPreviaENoResultado_BaixaOArquivoComoAApiMandou', async () => {
        const baixados = vigiarDownloads()
        const { usuario } = await abrirTela({
            [PREVIA_CONTATOS]: () => previaDe([linha(2, { cliente: 'Padaria' }), comErro(3)]),
            [CONFIRMAR_CONTATOS]: () => resultadoDe([linha(2, { cliente: 'Padaria' }), comErro(3)]),
        })
        await usuario.click(screen.getByRole('radio', { name: 'Contatos' }))
        await escolher(usuario)
        await usuario.click(await botao('Baixar as linhas com erro'))
        await usuario.click(await botao('Importar 1 contato'))
        await screen.findByRole('heading', { name: 'Importação terminada' })
        await usuario.click(await botao('Baixar as linhas com erro'))
        expect(baixados.map((b) => b.nome)).toEqual(['contatos-recusados.csv', 'contatos-recusados.csv'])
        for (const b of baixados)
            expect([...new Uint8Array(await b.arquivo.arrayBuffer())]).toEqual([
                ...new TextEncoder().encode('\uFEFFNome;Linha\r\n;5\r\n'),
            ])
    })

    it('Recusadas_SemLinhaComErro_SemBotao', async () => {
        const { usuario } = await abrirTela({ [PREVIA]: () => previaDe([linha(2)]) })
        await escolher(usuario)
        await botao('Importar 1 cliente')
        expect(screen.queryByRole('button', { name: 'Baixar as linhas com erro' })).not.toBeInTheDocument()
    })

    // F21-56
    it('Valores_ComHtmlEScript_ApareceComoTextoNaPreviaENoResultado', async () => {
        const nome = '<img src=x onerror="window.invadiu=1"><script>window.invadiu=1</script>'
        const linhas = [linha(2, { nome }), { ...existente(3), clienteExistente: { id: 'x', nome, ativo: true } }]
        const { usuario } = await abrirTela({
            [PREVIA]: () => previaDe(linhas, ['<b>Coluna</b>']),
            [CONFIRMAR]: () => resultadoDe(linhas),
        })
        const conferir = async () => {
            expect(within(await grade()).getAllByText(nome)).toHaveLength(2)
            expect((await grade()).querySelector('img, script, b')).toBeNull()
        }
        await escolher(usuario)
        await conferir()
        expect(screen.getByText(/<b>Coluna<\/b>/)).toBeInTheDocument()
        await usuario.click(await botao('Importar 1 cliente'))
        await screen.findByRole('heading', { name: 'Importação terminada' })
        await conferir()
        expect(window).not.toHaveProperty('invadiu')
    })

    it.each([
        [
            'recusa do arquivo',
            () => problema(400, 'validacao', undefined, { arquivo: ['Falta a coluna Nome.'] }),
            'Falta a coluna Nome.',
            false,
        ],
        [
            '413 da API',
            () => problema(413, 'arquivo-grande-demais', 'O arquivo passa do limite.'),
            'O arquivo passa do limite.',
            false,
        ],
        ['413 da borda', () => new Response(null, { status: 413 }), /passa do limite de 2 MB/, false],
        ['429', () => new Response(null, { status: 429 }), /Aguarde um minuto/, true],
        ['500', () => problema(500, 'interno'), /O servidor não conseguiu concluir agora/, true],
        ['sem rede', semRede, /Sem conexão com o servidor/, true],
        [
            '403',
            () => problema(403, 'sem-permissao', 'Seu papel não permite isso.'),
            'Seu papel não permite isso.',
            false,
        ],
    ])('Previa_Erro_%s_AnunciadoEComCaminhoParaTentarDeNovo', async (_, falha, texto, repete) => {
        let falhar = true
        const { usuario, enviados } = await abrirTela({
            [PREVIA]: () => (falhar ? falha() : previaDe([linha(2)])),
        })
        await escolher(usuario)
        expect(await screen.findByRole('alert')).toHaveTextContent(texto)
        expect(screen.queryByRole('button', { name: /^Importar/ })).not.toBeInTheDocument()
        falhar = false
        if (repete) {
            await usuario.click(await botao('Tentar de novo'))
            expect(screen.getByRole('heading', { name: 'Arquivo' })).toHaveFocus()
        } else {
            expect(screen.queryByRole('button', { name: 'Tentar de novo' })).not.toBeInTheDocument()
            await escolher(usuario)
        }
        expect(await botao('Importar 1 cliente')).toBeInTheDocument()
        expect(screen.queryByRole('alert')).not.toBeInTheDocument()
        expect(enviados(PREVIA)).toBe(2)
    })

    it('Previa_ArquivoAcimaDe2MB_RecusadoSemEnviar', async () => {
        const { usuario, enviados } = await abrirTela()
        await escolher(usuario, csv('grande.csv', 'x'.repeat(2 * 1024 * 1024 + 1)))
        expect(await screen.findByRole('alert')).toHaveTextContent(/passa do limite de 2 MB/)
        expect(enviados(PREVIA)).toBe(0)
    })

    it('Previa_ArquivoMudouNoDisco_MensagemClaraSemEnviar', async () => {
        const { usuario, enviados } = await abrirTela()
        const arquivo = csv()
        arquivo.arrayBuffer = () => Promise.reject(new DOMException('mudou', 'NotReadableError'))
        await escolher(usuario, arquivo)
        expect(await screen.findByRole('alert')).toHaveTextContent(/não conseguiu ler o arquivo/)
        expect(enviados(PREVIA)).toBe(0)
    })

    it('Confirmacao_ArquivoMudouNoDiscoDepoisDaPrevia_MandaOQueFoiConferido', async () => {
        const { usuario, chamadas } = await abrirTela({
            [PREVIA]: () => previaDe([linha(2)]),
            [CONFIRMAR]: () => resultadoDe([linha(2)]),
        })
        const arquivo = csv('clientes.csv', 'Nome\nConferido\n')
        await escolher(usuario, arquivo)
        const confirmar = await botao('Importar 1 cliente')
        arquivo.arrayBuffer = () => Promise.reject(new DOMException('mudou', 'NotReadableError'))
        await usuario.click(confirmar)
        await screen.findByRole('heading', { name: 'Importação terminada' })
        const corpo = chamadas.find((c) => c.caminho === CONFIRMAR)!.corpo as FormData
        expect(await (corpo.get('arquivo') as File).text()).toBe('Nome\nConferido\n')
    })

    it.each([
        [
            '409',
            () =>
                problema(
                    409,
                    'conflito-versao',
                    'Os dados mudaram durante a importação. Nada foi gravado; tente de novo.',
                ),
            'Os dados mudaram durante a importação. Nada foi gravado; tente de novo.',
        ],
        ['sem rede', semRede, /não dá para saber se a importação terminou.*o que já entrou é pulado/],
        ['500', () => problema(500, 'interno'), /não dá para saber se a importação terminou/],
        ['429', () => new Response(null, { status: 429 }), /Aguarde um minuto/],
    ])('Confirmacao_Erro_%s_AnunciadoEConfirmaDeNovoComOMesmoArquivo', async (_, falha, texto) => {
        let falhar = true
        const { usuario, enviados } = await abrirTela({
            [PREVIA]: () => previaDe([linha(2)]),
            [CONFIRMAR]: () => (falhar ? falha() : resultadoDe([linha(2)])),
        })
        await escolher(usuario)
        await usuario.click(await botao('Importar 1 cliente'))
        expect(await screen.findByRole('alert')).toHaveTextContent(texto)
        falhar = false
        await usuario.click(await botao('Importar 1 cliente'))
        expect(await screen.findByRole('heading', { name: 'Importação terminada' })).toBeInTheDocument()
        expect(enviados(CONFIRMAR)).toBe(2)
    })

    it.each([
        ['na prévia', PREVIA],
        ['na confirmação', CONFIRMAR],
    ])('SessaoVencida_%s_VaiAoLoginEOAvisoDizQueNadaFoiImportado', async (_, rota) => {
        let vencida = false
        const base: Rotas = {
            [PREVIA]: () => previaDe([linha(2)]),
            [CONFIRMAR]: () => resultadoDe([linha(2)]),
        }
        const sessao = json({ accessToken: 'a', expiraEm: new Date(Date.now() + 3_600_000).toISOString() })
        comPerfil(GERENCIAR, {
            ...base,
            '/api/v1/auth/refresh': () => (vencida ? semSessao() : sessao.clone()),
            [rota]: () => {
                vencida = true
                return semSessao()
            },
        })
        const { roteador } = abrirComoNaProducao('/clientes/importar')
        await screen.findByRole('radiogroup', { name: 'O que importar' })
        const usuario = userEvent.setup()
        await escolher(usuario)
        if (rota === CONFIRMAR) await usuario.click(await botao('Importar 1 cliente'))
        await waitFor(() => expect(roteador.state.location.pathname).toBe('/entrar'))
        expect(roteador.state.location.search).toEqual({ voltar: '/clientes/importar' })
        expect(await screen.findByText(/Sua sessão acabou e nada foi importado/)).toBeInTheDocument()
    })

    it('EmpresaSoLeitura_ModeloEPreviaFuncionamESoOConfirmarFicaIndisponivel', async () => {
        const { usuario } = await abrirTela({
            '/api/v1/auth/eu': () =>
                json({ ...perfil, permissoes: GERENCIAR, tenant: { ...perfil.tenant, situacao: 'VENCIDA' } }),
            [PREVIA]: () => previaDe([linha(2), comErro(3)]),
        })
        expect(await botao('Baixar o modelo de clientes')).toBeEnabled()
        await escolher(usuario)
        const confirmar = await botao('Importar 1 cliente')
        expect(confirmar).toBeDisabled()
        expect(confirmar).toHaveAccessibleDescription(/./)
        expect(await botao('Baixar as linhas com erro')).toBeEnabled()
    })

    // F21-67: o leitor só anuncia o que muda numa região viva que já estava na tela.
    it('Previa_TotaisNumaRegiaoVivaQueJaExistia', async () => {
        const { usuario } = await abrirTela({ [PREVIA]: () => previaDe(MISTAS) })
        const viva = [...document.querySelectorAll('main [aria-live="polite"]')].find((e) => e.textContent === '')!
        expect(viva).toBeInTheDocument()
        await escolher(usuario)
        await waitFor(() => expect(viva).toHaveTextContent(/^4 linhas no arquivo/))
    })

    // F21-66: a ordem do Tab, da escolha ao filtro, com a grade numa parada só.
    it('Teclado_DaEscolhaAPrevia_OrdemLogica', async () => {
        const { usuario } = await abrirTela({ [PREVIA]: () => previaDe(MISTAS) })
        await escolher(usuario)
        await botao('Importar 2 clientes')
        screen.getByRole('radio', { name: 'Clientes' }).focus()
        for (const alvo of [
            await botao('Baixar o modelo de clientes'),
            await botao('Escolher outro arquivo'),
            await botao('Importar 2 clientes'),
            await botao('Baixar as linhas com erro'),
            screen.getByRole('radio', { name: 'Todas (4)' }),
        ]) {
            await usuario.tab()
            expect(alvo).toHaveFocus()
        }
        await usuario.tab()
        expect(await grade()).toContainElement(document.activeElement as HTMLElement)
    })
})

/** Tokens como os da API: o app compara a conta e a empresa deles. */
const tokenDe = (empresa: string, validade = 3_600_000, pessoa = 'u1') => ({
    accessToken: `cab.${btoa(JSON.stringify({ sub: pessoa, tenant_id: empresa, validade }))}.ass`,
    expiraEm: daquiA(validade),
})
const OUTRA = { ...perfil.tenant, id: 't2', nome: 'Outra Empresa' }

describe('importação: troca de empresa', () => {
    beforeEach(() => {
        reiniciarParaTestes()
        URL.createObjectURL ??= () => ''
        URL.revokeObjectURL ??= () => {}
    })
    afterEach(() => {
        for (const t of [...filaDeAvisos.visibleToasts]) filaDeAvisos.close(t.key)
        vi.restoreAllMocks()
        vi.unstubAllGlobals()
    })

    /** A tela aberta na Prado Consultoria (`t1`), com o perfil respondendo pela empresa do token de agora. */
    async function abrirNaPrimeira(rotas: Rotas = {}) {
        const chamadas = comPerfil(GERENCIAR, {
            ...rotasDaLista(() => []),
            '/api/v1/auth/refresh': () => json(tokenDe('t1')),
            '/api/v1/auth/eu': () => {
                const naOutra = tokenAtual() === tokenDe('t2').accessToken
                return json({ ...perfil, permissoes: GERENCIAR, tenant: naOutra ? OUTRA : perfil.tenant })
            },
            'POST /api/v1/auth/tenant-ativo': () => json(tokenDe('t2')),
            'POST /api/v1/auth/logout': () => new Response(null, { status: 204 }),
            [PREVIA]: () => previaDe(MISTAS),
            ...rotas,
        })
        const { roteador } = abrirComoNaProducao('/clientes/importar')
        await screen.findByRole('radiogroup', { name: 'O que importar' })
        return {
            roteador,
            chamadas,
            usuario: userEvent.setup(),
            enviados: (c: string) => chamadas.filter((x) => x.caminho === c).length,
        }
    }
    const naOutra = async () => expect((await screen.findAllByText('Outra Empresa')).length).toBeGreaterThan(0)
    const telaLimpa = () => {
        expect(screen.getByRole('button', { name: 'Escolher o arquivo' })).toBeInTheDocument()
        expect(screen.queryByText('Oficina Central')).not.toBeInTheDocument()
        expect(screen.queryByRole('heading', { name: /Prévia|Importação terminada/ })).not.toBeInTheDocument()
        expect(screen.queryByRole('button', { name: /^Importar/ })).not.toBeInTheDocument()
    }
    /** O que outra aba manda pelo canal da sessão. */
    async function outraAbaManda(mensagem: unknown) {
        const outraAba = new BroadcastChannel('acordu-sessao')
        outraAba.postMessage(mensagem)
        await waitFor(() =>
            expect(tokenAtual()).toBe((mensagem as { token: { accessToken: string } }).token.accessToken),
        )
        outraAba.close()
    }

    it('Previa_TrocaComOPerfilNovoAindaACaminho_SaiNaHora', async () => {
        const perfilNovo = presa()
        let vez = 0
        const { usuario } = await abrirNaPrimeira({
            '/api/v1/auth/eu': () => (vez++ === 0 ? json({ ...perfil, permissoes: GERENCIAR }) : perfilNovo.rota()),
        })
        await escolher(usuario)
        await botao('Importar 2 clientes')
        await act(() => trocarEmpresa('t2'))
        await waitFor(() => expect(vez).toBe(2))
        // Enquanto o perfil não chega, nada da empresa anterior fica na tela.
        expect(screen.queryByRole('heading', { name: 'Prévia' })).not.toBeInTheDocument()
        expect(screen.queryByRole('button', { name: /^Importar/ })).not.toBeInTheDocument()
        await perfilNovo.soltar(json({ ...perfil, permissoes: GERENCIAR, tenant: OUTRA }))
        await naOutra()
        telaLimpa()
    })

    it('Previa_TrocaEmOutraAba_SaiDestaTambem', async () => {
        const { usuario } = await abrirNaPrimeira()
        await escolher(usuario)
        await botao('Importar 2 clientes')
        await act(() => outraAbaManda({ tipo: 'token', token: tokenDe('t2'), troca: true }))
        await naOutra()
        telaLimpa()
    })

    it('Previa_TrocaComElaNoAr_ARespostaDaAnteriorNaoAparece', async () => {
        const previa = presa()
        const { usuario, enviados } = await abrirNaPrimeira({ [PREVIA]: previa.rota })
        await escolher(usuario)
        await waitFor(() => expect(enviados(PREVIA)).toBe(1))
        await act(() => trocarEmpresa('t2'))
        await naOutra()
        await previa.soltar(previaDe(MISTAS))
        telaLimpa()
        expect(avisos()).toEqual([])
    })

    it('Resultado_TrocaComEleNaTela_SaiDaTela', async () => {
        const { usuario } = await abrirNaPrimeira({ [CONFIRMAR]: () => resultadoDe(MISTAS) })
        await escolher(usuario)
        await usuario.click(await botao('Importar 2 clientes'))
        await screen.findByRole('heading', { name: 'Importação terminada' })
        await act(() => trocarEmpresa('t2'))
        await naOutra()
        telaLimpa()
    })

    it('Confirmacao_TrocaComElaNoAr_OAvisoDizAEmpresaSemOArquivoDela', async () => {
        const confirmacao = presa()
        const { usuario, roteador, enviados } = await abrirNaPrimeira({ [CONFIRMAR]: confirmacao.rota })
        await escolher(usuario)
        await usuario.click(await botao('Importar 2 clientes'))
        await waitFor(() => expect(enviados(CONFIRMAR)).toBe(1))
        await act(() => trocarEmpresa('t2'))
        await naOutra()
        telaLimpa()
        expect(screen.queryByText(/ainda está em andamento/)).not.toBeInTheDocument()
        await act(() => roteador.navigate({ to: '/clientes' }))
        await screen.findByText('Nenhum cliente ainda')
        const leituras = enviados('/api/v1/clientes')
        await confirmacao.soltar(resultadoDe(MISTAS))
        expect(avisos()).toEqual([
            'Importação na empresa Prado Consultoria terminada: 2 clientes importados, 1 já existia e 1 linha recusada.',
        ])
        expect(screen.queryByRole('button', { name: 'Baixar recusadas' })).not.toBeInTheDocument()
        expect(enviados('/api/v1/clientes')).toBe(leituras)
        expect(enviados(CONFIRMAR)).toBe(1)
    })

    it.each([
        ['500', () => problema(500, 'interno'), /^Importação na empresa Prado Consultoria: A resposta não chegou/],
        // O servidor recusa o token da empresa anterior: o pedido não se repete com o da nova.
        [
            '401',
            () => semSessao(),
            /^Importação na empresa Prado Consultoria: A empresa ativa mudou.*nada foi importado/,
        ],
    ])('Confirmacao_TrocaComElaNoArE%s_NaoRepeteEOAvisoDizAEmpresa', async (_, resposta, texto) => {
        const confirmacao = presa()
        const { usuario, enviados } = await abrirNaPrimeira({ [CONFIRMAR]: confirmacao.rota })
        await escolher(usuario)
        await usuario.click(await botao('Importar 2 clientes'))
        await waitFor(() => expect(enviados(CONFIRMAR)).toBe(1))
        await act(() => trocarEmpresa('t2'))
        await naOutra()
        await confirmacao.soltar(resposta())
        await waitFor(() => expect(avisos()).toHaveLength(1))
        expect(avisos()[0]).toMatch(texto)
        expect(avisos()[0]).toMatch(/Volte para essa empresa antes de tentar de novo\.$/)
        expect(enviados(CONFIRMAR)).toBe(1)
        telaLimpa()
    })

    // A renovação esperou a troca feita em outra aba: o token que volta já é o da empresa nova, sem nenhum 401.
    it('Confirmacao_ARenovacaoVoltaComAOutraEmpresa_OArquivoNaoSai', async () => {
        let renovacoes = 0
        const { usuario, enviados } = await abrirNaPrimeira({
            '/api/v1/auth/refresh': () => json(renovacoes++ === 0 ? tokenDe('t1') : tokenDe('t2')),
            [CONFIRMAR]: () => resultadoDe(MISTAS),
        })
        await escolher(usuario)
        const confirmar = await botao('Importar 2 clientes')
        // Vencendo (menos de 1 min), mas sem o temporizador da renovação chegar antes do clique.
        const agora = Date.now()
        vi.spyOn(Date, 'now').mockImplementation(() => agora + 3_590_000)
        await usuario.click(confirmar)
        await waitFor(() => expect(renovacoes).toBe(2))
        // Dois avisos: o da troca e o da importação que não saiu.
        await waitFor(() => expect(avisos()).toHaveLength(2))
        expect(avisos()).toContainEqual(
            expect.stringMatching(/^Importação na empresa Prado Consultoria: .*nada foi importado/),
        )
        expect(enviados(CONFIRMAR)).toBe(0)
    })

    it.each([
        ['ASessaoAcaba', () => sair()],
        ['OutraPessoaEntra', async () => abrirSessao(tokenDe('t1', 3_600_000, 'u2'))],
    ])('Confirmacao_%sComElaNoAr_NenhumAviso', async (_, mudar) => {
        const confirmacao = presa()
        const { usuario, enviados } = await abrirNaPrimeira({ [CONFIRMAR]: confirmacao.rota })
        await escolher(usuario)
        await usuario.click(await botao('Importar 2 clientes'))
        await waitFor(() => expect(enviados(CONFIRMAR)).toBe(1))
        await act(mudar)
        await confirmacao.soltar(resultadoDe(MISTAS))
        expect(avisos()).toEqual([])
    })

    it('Aviso_ComAsRecusadasNaTela_FechaAoTrocarDeEmpresa', async () => {
        const confirmacao = presa()
        const { usuario, roteador } = await abrirNaPrimeira({ [CONFIRMAR]: confirmacao.rota })
        await escolher(usuario)
        await usuario.click(await botao('Importar 2 clientes'))
        await act(() => roteador.navigate({ to: '/clientes' }))
        await screen.findByText('Nenhum cliente ainda')
        await confirmacao.soltar(resultadoDe(MISTAS))
        await botao('Baixar recusadas')
        await act(() => trocarEmpresa('t2'))
        await naOutra()
        expect(avisos()).toEqual([])
    })

    it('Confirmacao_VoltarATelaComElaNoAr_DizQueHaUmaEmAndamento', async () => {
        const confirmacao = presa()
        const { usuario, roteador } = await abrirNaPrimeira({ [CONFIRMAR]: confirmacao.rota })
        await escolher(usuario)
        await usuario.click(await botao('Importar 2 clientes'))
        expect(screen.queryByText(/ainda está em andamento/)).not.toBeInTheDocument()
        await act(() => roteador.navigate({ to: '/clientes' }))
        await screen.findByText('Nenhum cliente ainda')
        await act(() => roteador.navigate({ to: '/clientes/importar' }))
        expect(await screen.findByText(/ainda está em andamento/)).toBeInTheDocument()
        await confirmacao.soltar(resultadoDe(MISTAS))
        await waitFor(() => expect(screen.queryByText(/ainda está em andamento/)).not.toBeInTheDocument())
    })
})
