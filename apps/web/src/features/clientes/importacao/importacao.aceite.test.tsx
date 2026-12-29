import { act, screen, waitFor, within } from '@testing-library/react'
import userEvent, { type UserEvent } from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { filaDeAvisos } from '@/shared/avisos/avisos'
import { trocarEmpresa } from '@/shared/sessao/acoes'
import { reiniciarParaTestes } from '@/shared/sessao/sessao'
import { abrir, abrirComoNaProducao, comPerfil, json, perfil, type Rotas } from '@/testes/app'
import type { LinhaDoArquivo, Previa, Resultado } from './consultas'
import { motivoSemNovas, resumoDaPrevia, resumoDoResultado } from './textos'

/** Testes de aceite da tela (etapa 5 do F21f): as bordas dos cenários F21-56, F21-59 a F21-69 e do botão do F21-44. */
const GERENCIAR = ['cliente.ver', 'cliente.gerenciar']
const PREVIA = '/api/v1/importacoes/clientes/previa'
const CONFIRMAR = '/api/v1/importacoes/clientes'
const PREVIA_CONTATOS = '/api/v1/importacoes/contatos/previa'

const linha = (numero: number, mudanca: Partial<LinhaDoArquivo> = {}): LinhaDoArquivo => ({
    numero,
    nome: `Cliente ${numero}`,
    situacao: 'NOVA',
    motivo: null,
    erros: [],
    clienteExistente: null,
    ...mudanca,
})
const comErro = (numero: number, mensagem = 'O texto é obrigatório.') =>
    linha(numero, { nome: null, situacao: 'COM_ERRO', erros: [{ coluna: 'Nome', mensagem }] })
const existente = (numero: number) =>
    linha(numero, {
        situacao: 'JA_EXISTE',
        motivo: 'Já existe.',
        clienteExistente: { id: 'c9', nome: 'Da Empresa A', ativo: true },
    })

const quantas = (linhas: LinhaDoArquivo[], s: string) => linhas.filter((l) => l.situacao === s).length
const base64 = (bytes: Uint8Array) => btoa(String.fromCharCode(...bytes))
const RECUSADAS = base64(new TextEncoder().encode('\uFEFFNome;Linha\r\n;5\r\n'))
const previaDe = (linhas: LinhaDoArquivo[], arquivoRecusadas: string | null = null) =>
    json({
        linhasDoArquivo: linhas.length,
        novas: quantas(linhas, 'NOVA'),
        jaExistem: quantas(linhas, 'JA_EXISTE'),
        comErro: quantas(linhas, 'COM_ERRO'),
        colunasIgnoradas: [],
        linhas,
        arquivoRecusadas: arquivoRecusadas ?? (quantas(linhas, 'COM_ERRO') ? RECUSADAS : null),
    })
const resultadoDe = (linhas: LinhaDoArquivo[]) =>
    json({
        gravadas: quantas(linhas, 'NOVA'),
        puladas: quantas(linhas, 'JA_EXISTE'),
        recusadas: quantas(linhas, 'COM_ERRO'),
        linhas: linhas.map((l) => (l.situacao === 'NOVA' ? { ...l, situacao: 'GRAVADA' } : l)),
        arquivoRecusadas: quantas(linhas, 'COM_ERRO') ? RECUSADAS : null,
    })

const problema = (status: number, tipo: string, detail?: string, errors?: Record<string, string[]>) =>
    new Response(JSON.stringify({ type: `https://acordu.app.br/erros/${tipo}`, status, detail, errors }), {
        status,
        headers: { 'content-type': 'application/problem+json' },
    })

function presa() {
    let soltar!: (r: Response) => void
    let falhar!: (e: Error) => void
    const resposta = new Promise<Response>((r, f) => {
        soltar = r
        falhar = f
    })
    return {
        rota: () => resposta,
        soltar: (r: Response) => act(async () => soltar(r)),
        falhar: (e: Error) => act(async () => falhar(e)),
    }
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
        .map((l) => within(l).queryAllByRole('rowheader')[0]?.textContent)

async function abrirTela(rotas: Rotas = {}) {
    const chamadas = comPerfil(GERENCIAR, rotas)
    const roteador = await abrir('/clientes/importar')
    await screen.findByRole('heading', { level: 1, name: 'Importar clientes e contatos' })
    const usuario = userEvent.setup()
    return { chamadas, roteador, usuario, enviados: (c: string) => chamadas.filter((x) => x.caminho === c).length }
}

/** Guarda o sinal de cada pedido; com `obedecer`, o pedido cancelado falha como no navegador. */
function vigiarSinais(obedecer = false) {
    const sinais: { caminho: string; sinal: AbortSignal }[] = []
    const original = globalThis.fetch
    vi.stubGlobal('fetch', (pedido: Request) => {
        const sinal = pedido.signal
        sinais.push({ caminho: new URL(pedido.url).pathname, sinal })
        const resposta = original(pedido)
        if (!obedecer) return resposta
        const cancelado = new Promise<never>((_, falhar) =>
            sinal.addEventListener('abort', () => falhar(new DOMException('cancelado', 'AbortError'))),
        )
        return Promise.race([resposta, cancelado])
    })
    return (caminho: string) => sinais.filter((s) => s.caminho === caminho).map((s) => s.sinal)
}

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
    'GET /api/v1/clientes': () => json({ itens: itens(), pagina: 1, tamanhoPagina: 50, total: itens().length }),
})

const somenteLeitura = (situacao: 'VENCIDA' | 'CANCELADA'): Rotas => ({
    '/api/v1/auth/eu': () => json({ ...perfil, permissoes: GERENCIAR, tenant: { ...perfil.tenant, situacao } }),
})

describe('importação: aceite da tela', () => {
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

    // F21-60
    it('Lista_SemClienteGerenciarComClientes_SemImportar', async () => {
        comPerfil(
            ['cliente.ver'],
            rotasDaLista(() => [naLista('c1', 'Padaria')]),
        )
        await abrir('/clientes')
        await screen.findByRole('link', { name: 'Padaria' })
        expect(screen.queryByRole('link', { name: /Importar/ })).not.toBeInTheDocument()
    })

    // F21-59: na empresa só leitura o caminho continua aberto (modelo e prévia são leitura).
    it.each(['VENCIDA', 'CANCELADA'] as const)('Lista_Empresa%s_ImportarContinuaNaLista', async (situacao) => {
        comPerfil(GERENCIAR, { ...rotasDaLista(() => [naLista('c1', 'Padaria')]), ...somenteLeitura(situacao) })
        await abrir('/clientes')
        expect(await screen.findByRole('link', { name: 'Importar' })).toHaveAttribute('href', '/clientes/importar')
    })

    it('EmpresaSoLeitura_ConfirmarIndisponivel_ComAExplicacaoDaCasca', async () => {
        const { usuario, enviados } = await abrirTela({
            ...somenteLeitura('CANCELADA'),
            [PREVIA]: () => previaDe([linha(2)]),
        })
        await escolher(usuario)
        const confirmar = await botao('Importar 1 cliente')
        expect(confirmar).toBeDisabled()
        expect(confirmar).toHaveAccessibleDescription(/a empresa está só leitura.*não gravar/)
        await usuario.click(confirmar)
        expect(enviados(CONFIRMAR)).toBe(0)
    })

    // F21-64: a resposta atrasada de um arquivo ou tipo abandonado não vira resposta do novo.
    it.each([
        ['sucesso', (p: ReturnType<typeof presa>) => p.soltar(previaDe([linha(2, { nome: 'Do antigo' })]))],
        ['500', (p: ReturnType<typeof presa>) => p.soltar(problema(500, 'interno'))],
        ['recusa', (p: ReturnType<typeof presa>) => p.soltar(problema(400, 'validacao', 'Arquivo antigo.'))],
        ['rede', (p: ReturnType<typeof presa>) => p.falhar(new TypeError('Failed to fetch'))],
    ])('Previa_%sAtrasadoDoArquivoAnterior_NaoApareceNoNovo', async (_, responderTarde) => {
        const antiga = presa()
        let vez = 0
        const { usuario } = await abrirTela({
            [PREVIA]: () => (vez++ === 0 ? antiga.rota() : previaDe([linha(2, { nome: 'Do novo' })])),
        })
        await escolher(usuario)
        await waitFor(() => expect(vez).toBe(1))
        await escolher(usuario, csv('novo.csv'))
        expect(await screen.findByText('Do novo')).toBeInTheDocument()
        await responderTarde(antiga)
        expect(screen.getByText('Do novo')).toBeInTheDocument()
        expect(screen.queryByText('Do antigo')).not.toBeInTheDocument()
        expect(screen.queryByRole('alert')).not.toBeInTheDocument()
        expect(filaDeAvisos.visibleToasts).toHaveLength(0)
    })

    it.each([
        ['outro arquivo', async (u: UserEvent) => escolher(u, csv('novo.csv'))],
        ['outro tipo', async (u: UserEvent) => u.click(screen.getByRole('radio', { name: 'Contatos' }))],
    ])('Previa_Cancelada_Por%s_SinalAbortadoSemMensagemDeErroNem401', async (_, abandonar) => {
        const antiga = presa()
        let vez = 0
        const { usuario } = await abrirTela({
            [PREVIA]: () => (vez++ === 0 ? antiga.rota() : previaDe([linha(2)])),
        })
        const sinais = vigiarSinais(true)
        await escolher(usuario)
        await waitFor(() => expect(sinais(PREVIA)).toHaveLength(1))
        await abandonar(usuario)
        expect(sinais(PREVIA)[0]!.aborted).toBe(true)
        await antiga.soltar(new Response(null, { status: 401 }))
        expect(screen.queryByRole('alert')).not.toBeInTheDocument()
        expect(filaDeAvisos.visibleToasts).toHaveLength(0)
    })

    it('Previa_SairComElaNoAr_CancelaOPedidoSemAvisoEVoltaLimpa', async () => {
        const previa = presa()
        const { usuario, roteador, enviados } = await abrirTela({ ...rotasDaLista(() => []), [PREVIA]: previa.rota })
        const sinais = vigiarSinais(true)
        await escolher(usuario)
        await waitFor(() => expect(sinais(PREVIA)).toHaveLength(1))
        await act(() => roteador.navigate({ to: '/clientes' }))
        await screen.findByText('Nenhum cliente ainda')
        expect(sinais(PREVIA)[0]!.aborted).toBe(true)
        expect(filaDeAvisos.visibleToasts).toHaveLength(0)
        expect(enviados(CONFIRMAR)).toBe(0)
        await act(() => roteador.navigate({ to: '/clientes/importar' }))
        expect(await botao('Escolher o arquivo')).toBeInTheDocument()
        expect(screen.queryByText('clientes.csv')).not.toBeInTheDocument()
        expect(screen.queryByText('Conferindo o arquivo…')).not.toBeInTheDocument()
    })

    it('Previa_ArquivoNovoDepoisDeFiltrarEPaginar_ComecaNaPrimeiraPaginaSemFiltro', async () => {
        const muitas = Array.from({ length: 120 }, (_, i) => linha(i + 2))
        const { usuario } = await abrirTela({ [PREVIA]: () => previaDe(muitas) })
        await escolher(usuario)
        await usuario.click(await botao('Próxima'))
        await usuario.click(screen.getByRole('radio', { name: 'Novos (120)' }))
        await usuario.click(await botao('Próxima'))
        await escolher(usuario, csv('novo.csv'))
        await waitFor(async () => expect((await numeros())[0]).toBe('2'))
        expect(screen.getByRole('radio', { name: 'Todas (120)' })).toBeChecked()
        expect(screen.getByText('Página 1 de 3 · 120 no total')).toBeInTheDocument()
    })

    it('Previa_MesmoArquivoCorrigidoEscolhidoDeNovo_GeraPreviaNova', async () => {
        const enviados: string[] = []
        const { usuario } = await abrirTela({
            [PREVIA]: async (corpo) => {
                enviados.push(await ((corpo as FormData).get('arquivo') as File).text())
                return previaDe(enviados.length === 1 ? [comErro(2)] : [linha(2)])
            },
        })
        await escolher(usuario, csv('clientes.csv', 'Nome\n\n'))
        await screen.findByText(/a única linha do arquivo tem erro/)
        // O FileTrigger esvazia o campo ao ser acionado, e o navegador dispara `change` mesmo com o nome igual.
        await usuario.click(await botao('Escolher outro arquivo'))
        expect(entrada().value).toBe('')
        await escolher(usuario, csv('clientes.csv', 'Nome\nCorrigida\n'))
        expect(await botao('Importar 1 cliente')).toBeInTheDocument()
        expect(enviados).toEqual(['Nome\n\n', 'Nome\nCorrigida\n'])
    })

    it('Confirmacao_TrocaDeArquivoDepoisDoErro_OErroSaiEEntraOArquivoNovo', async () => {
        let vez = 0
        const corpos: string[] = []
        const { usuario } = await abrirTela({
            [PREVIA]: () => previaDe(vez++ === 0 ? [linha(2)] : [linha(2), linha(3)]),
            [CONFIRMAR]: async (corpo) => {
                corpos.push(await ((corpo as FormData).get('arquivo') as File).text())
                return corpos.length === 1 ? problema(500, 'interno') : resultadoDe([linha(2), linha(3)])
            },
        })
        await escolher(usuario)
        const confirmar = await botao('Importar 1 cliente')
        await usuario.click(confirmar)
        expect(await screen.findByRole('alert')).toHaveTextContent(/não dá para saber/)
        expect(confirmar).toHaveFocus()
        await escolher(usuario, csv('novo.csv', 'Nome\nA\nB\n'))
        const novo = await botao('Importar 2 clientes')
        expect(screen.queryByRole('alert')).not.toBeInTheDocument()
        await usuario.click(novo)
        await screen.findByRole('heading', { name: 'Importação terminada' })
        expect(corpos.at(-1)).toBe('Nome\nA\nB\n')
    })

    it.each([
        ['400', () => problema(400, 'validacao', undefined, { arquivo: ['Falta a coluna Nome.'] }), 'Falta a coluna'],
        ['403', () => problema(403, 'sem-permissao', 'Seu papel não permite isso.'), 'Seu papel não permite isso.'],
        ['413 da borda', () => new Response(null, { status: 413 }), 'passa do limite de 2 MB'],
        [
            '422',
            () => problema(422, 'empresa-somente-leitura', 'A empresa está só leitura.'),
            'A empresa está só leitura.',
        ],
        ['502 da borda', () => new Response(null, { status: 502 }), 'não dá para saber se a importação terminou'],
    ])('Confirmacao_%s_MensagemDoCasoSemResultado', async (_, falha, texto) => {
        const { usuario } = await abrirTela({ [PREVIA]: () => previaDe([linha(2)]), [CONFIRMAR]: falha })
        await escolher(usuario)
        await usuario.click(await botao('Importar 1 cliente'))
        expect(await screen.findByRole('alert')).toHaveTextContent(texto)
        expect(screen.queryByRole('heading', { name: 'Importação terminada' })).not.toBeInTheDocument()
    })

    // F21-65: voltar à tela com a confirmação anterior no ar.
    it('Confirmacao_VoltarATelaComElaNoAr_TelaNovaLimpaEOResultadoAntigoSoNoAviso', async () => {
        const confirmacao = presa()
        const { usuario, roteador, enviados } = await abrirTela({
            [PREVIA]: () => previaDe([linha(2)]),
            [CONFIRMAR]: confirmacao.rota,
        })
        await escolher(usuario)
        await usuario.click(await botao('Importar 1 cliente'))
        await act(() => roteador.navigate({ to: '/ajuda' }))
        await act(() => roteador.navigate({ to: '/clientes/importar' }))
        expect(await botao('Escolher o arquivo')).toBeEnabled()
        await escolher(usuario, csv('novo.csv'))
        await botao('Importar 1 cliente')
        await confirmacao.soltar(resultadoDe([linha(2)]))
        expect(await screen.findByText(/^Importação terminada: 1 cliente importado/)).toBeInTheDocument()
        expect(screen.queryByRole('heading', { name: 'Importação terminada' })).not.toBeInTheDocument()
        expect(screen.getByText('novo.csv')).toBeInTheDocument()
        expect(enviados(CONFIRMAR)).toBe(1)
    })

    it('Confirmacao_SairEElaTerminar_AListaAbertaMostraOsNovosSemRecarregar', async () => {
        const cadastrados = [naLista('c1', 'Padaria')]
        const confirmacao = presa()
        const { usuario, roteador } = await abrirTela({
            ...rotasDaLista(() => [...cadastrados]),
            [PREVIA]: () => previaDe([linha(2)]),
            [CONFIRMAR]: confirmacao.rota,
        })
        await escolher(usuario)
        await usuario.click(await botao('Importar 1 cliente'))
        await act(() => roteador.navigate({ to: '/clientes' }))
        await screen.findByRole('link', { name: 'Padaria' })
        cadastrados.push(naLista('c2', 'Oficina Nova'))
        await confirmacao.soltar(resultadoDe([linha(2)]))
        expect(await screen.findByRole('link', { name: 'Oficina Nova' })).toBeInTheDocument()
    })

    // F21-62, F21-63: limites do arquivo conferidos pela API chegam a ela.
    it.each([
        ['2 MB exatos', 'x'.repeat(2 * 1024 * 1024), 2 * 1024 * 1024],
        ['vazio', '', 0],
    ])('Previa_Arquivo%s_EnviadoInteiroParaAApiDecidir', async (_, conteudo, tamanho) => {
        let recebido = -1
        const { usuario } = await abrirTela({
            [PREVIA]: (corpo) => {
                recebido = ((corpo as FormData).get('arquivo') as File).size
                return problema(400, 'validacao', undefined, { arquivo: ['O arquivo está vazio.'] })
            },
        })
        await escolher(usuario, csv('limite.csv', conteudo))
        expect(await screen.findByRole('alert')).toHaveTextContent('O arquivo está vazio.')
        expect(recebido).toBe(tamanho)
    })

    // F21-61
    it('Previa_MilLinhas_PaginaDe50EmCadaFiltroEOTotalEmMilhar', async () => {
        const linhas = Array.from({ length: 1000 }, (_, i) => (i < 990 ? linha(i + 2) : comErro(i + 2)))
        const { usuario } = await abrirTela({ [PREVIA]: () => previaDe(linhas) })
        await escolher(usuario)
        expect(
            await screen.findByText('1.000 linhas no arquivo: 990 clientes novos, 0 já existem e 10 com erro.'),
        ).toBeInTheDocument()
        expect(screen.getByRole('radio', { name: 'Todas (1.000)' })).toBeChecked()
        expect(await numeros()).toHaveLength(50)
        await usuario.click(await botao('Próxima'))
        await usuario.click(await botao('Próxima'))
        expect((await numeros())[0]).toBe('102')
        await usuario.click(screen.getByRole('radio', { name: 'Com erro (10)' }))
        expect(await numeros()).toHaveLength(10)
        await usuario.click(screen.getByRole('radio', { name: 'Todas (1.000)' }))
        expect((await numeros())[0]).toBe('2')
        // Voltar pela paginação também mantém o foco no botão.
        await usuario.click(await botao('Próxima'))
        const anterior = await botao('Anterior')
        await usuario.click(anterior)
        expect(anterior).toHaveFocus()
        expect(anterior).toHaveAttribute('aria-disabled', 'true')
    })

    it('Previa_SituacaoSemLinhas_DizQueNaoHaNenhuma', async () => {
        const { usuario } = await abrirTela({ [PREVIA]: () => previaDe([linha(2)]) })
        await escolher(usuario)
        await usuario.click(await screen.findByRole('radio', { name: 'Com erro (0)' }))
        expect(await grade()).toHaveTextContent('Nenhuma linha nesta situação.')
        expect(screen.getByText('0 linhas')).toBeInTheDocument()
    })

    // F21-56, F21-61, F21-63 em contatos.
    it('Contatos_SemLinhaNova_ClienteIdentificadoOuNaoEValoresComoTexto', async () => {
        const html = '<img src=x onerror=alert(1)>'
        const linhas = [
            linha(2, { nome: html, cliente: html, situacao: 'JA_EXISTE', motivo: 'O cliente já tem um contato.' }),
            { ...comErro(3, html), nome: 'Rui', cliente: null },
        ]
        const { usuario } = await abrirTela({ [PREVIA_CONTATOS]: () => previaDe(linhas) })
        await usuario.click(screen.getByRole('radio', { name: 'Contatos' }))
        await escolher(usuario, csv(`${html}.csv`))
        expect(
            await screen.findByText(/as linhas ou têm erro ou são de contatos que já estão cadastrados nos clientes/),
        ).toBeInTheDocument()
        expect(screen.queryByRole('button', { name: /^Importar/ })).not.toBeInTheDocument()
        const tabela = await grade()
        expect(within(tabela).getByRole('columnheader', { name: 'Cliente' })).toBeInTheDocument()
        expect(tabela).toHaveTextContent('não identificado')
        // Nome e cliente da primeira linha e a mensagem do erro da segunda.
        expect(within(tabela).getAllByText(html)).toHaveLength(3)
        expect(tabela).toHaveTextContent(`Nome: ${html}`)
        expect(screen.getByText(`${html}.csv`)).toBeInTheDocument()
        expect(document.querySelector('main img')).toBeNull()
    })

    // F21-44
    it('Recusadas_ComAcentosEPontoEVirgula_BytesIguaisAosDaApi', async () => {
        const bytes = new TextEncoder().encode('\uFEFFNome;Cidade;Erros\r\n"João; Ação";São Luís;Nome: inválido €\r\n')
        let baixado: Blob | undefined
        vi.spyOn(URL, 'createObjectURL').mockImplementation((b) => {
            baixado = b as Blob
            return 'blob:teste'
        })
        vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
        const { usuario } = await abrirTela({ [PREVIA]: () => previaDe([comErro(2)], base64(bytes)) })
        await escolher(usuario)
        await usuario.click(await botao('Baixar as linhas com erro'))
        expect([...new Uint8Array(await baixado!.arrayBuffer())]).toEqual([...bytes])
    })

    // A prévia é de uma empresa: ao trocar, não pode seguir na tela nem ser confirmada na outra (cacheDaSessao).
    it('Previa_TrocaDeEmpresa_APreviaDaAnteriorSaiDaTela', async () => {
        let empresa = perfil.tenant
        comPerfil(GERENCIAR, {
            '/api/v1/auth/eu': () => json({ ...perfil, permissoes: GERENCIAR, tenant: empresa }),
            'POST /api/v1/auth/tenant-ativo': () => {
                empresa = { ...perfil.tenant, id: 't2', nome: 'Outra Empresa' }
                return json({ accessToken: 'b', expiraEm: new Date(Date.now() + 3_600_000).toISOString() })
            },
            [PREVIA]: () => previaDe([linha(2), existente(3)]),
        })
        abrirComoNaProducao('/clientes/importar')
        await screen.findByRole('radiogroup', { name: 'O que importar' })
        await escolher(userEvent.setup())
        await botao('Importar 1 cliente')
        expect(screen.getByText('Da Empresa A')).toBeInTheDocument()
        await act(() => trocarEmpresa('t2'))
        expect((await screen.findAllByText('Outra Empresa')).length).toBeGreaterThan(0)
        await waitFor(() => expect(screen.queryByText('Da Empresa A')).not.toBeInTheDocument())
        expect(screen.queryByRole('button', { name: /^Importar/ })).not.toBeInTheDocument()
    })
})

describe('textos da importação', () => {
    const previa = (p: Partial<Previa>): Previa => ({
        linhasDoArquivo: 0,
        novas: 0,
        jaExistem: 0,
        comErro: 0,
        colunasIgnoradas: [],
        linhas: [],
        arquivoRecusadas: null,
        ...p,
    })
    const resultado = (r: Partial<Resultado>): Resultado => ({
        gravadas: 0,
        puladas: 0,
        recusadas: 0,
        linhas: [],
        arquivoRecusadas: null,
        ...r,
    })

    it('ResumoDaPrevia_SingularPluralZeroEMilhar_ConcordaComONumero', () => {
        expect(resumoDaPrevia('clientes', previa({ linhasDoArquivo: 1, novas: 1 }))).toBe(
            '1 linha no arquivo: 1 cliente novo, 0 já existem e 0 com erro.',
        )
        expect(
            resumoDaPrevia('contatos', previa({ linhasDoArquivo: 2000, novas: 1000, jaExistem: 1, comErro: 999 })),
        ).toBe('2.000 linhas no arquivo: 1.000 contatos novos, 1 já existe e 999 com erro.')
    })

    it('ResumoDoResultado_SingularPluralZeroEMilhar_ConcordaComONumero', () => {
        expect(resumoDoResultado('contatos', resultado({ gravadas: 1, puladas: 1, recusadas: 1 }))).toBe(
            '1 contato importado, 1 já existia e 1 linha recusada.',
        )
        expect(resumoDoResultado('clientes', resultado({ puladas: 1000 }))).toBe(
            '0 clientes importados, 1.000 já existiam e 0 linhas recusadas.',
        )
    })

    it('MotivoSemNovas_SoComErroOfereceACorrecao', () => {
        expect(motivoSemNovas('contatos', previa({ jaExistem: 2 }))).toBe(
            'Não há nada para importar: todos os contatos do arquivo já estão cadastrados nos clientes.',
        )
        expect(motivoSemNovas('clientes', previa({ comErro: 2 }))).toBe(
            'Não há nada para importar: todas as linhas têm erro. Corrija as linhas com erro e envie o arquivo de novo.',
        )
    })
})
