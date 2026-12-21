import { cleanup, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { reiniciarParaTestes } from '@/shared/sessao/sessao'
import { abrir, comPerfil, json, perfil, type Rotas } from '@/testes/app'

// Ids no formato real: a rota descarta do endereço o que não é GUID.
const RAFAEL = '0199f0a0-0000-7000-8000-000000000002'
const PADARIA = '0199f0a0-0000-7000-8000-0000000000c1'

const pagina = (itens: unknown[]) => json({ itens, pagina: 1, tamanhoPagina: 50, total: itens.length })
const daquiA = (horas: number) => new Date(Date.now() + horas * 3_600_000).toISOString()

const impressora = {
    id: 's1',
    numero: 42,
    titulo: 'Impressora da recepção',
    cliente: { id: PADARIA, nome: 'Padaria Bom Grão' },
    prioridade: 'URGENTE',
    status: 'EM_ANDAMENTO',
    statusExterno: 'EM_ANDAMENTO',
    responsavel: { id: 'u1', nome: 'Ana Prado' },
    abertaEm: daquiA(-5),
    prazoResolucao: daquiA(-2),
    situacaoSla: 'VIOLADO',
}

const app = (rotas: Rotas = {}) =>
    comPerfil(['solicitacao.ver', 'cliente.ver'], {
        'GET /api/v1/equipe': () =>
            json([
                { id: perfil.usuarioId, nome: 'Ana Prado' },
                { id: RAFAEL, nome: 'Rafael Moura' },
            ]),
        'GET /api/v1/categorias': () => json([]),
        'GET /api/v1/clientes': (_, url) =>
            pagina(
                url.searchParams.get('busca') === 'pada'
                    ? [
                          {
                              id: PADARIA,
                              nome: 'Padaria Bom Grão',
                              documento: null,
                              ativo: true,
                              razaoSocial: null,
                              responsavel: null,
                              etiquetas: [],
                          },
                      ]
                    : [],
            ),
        ...rotas,
    })

const ultimaFila = (chamadas: ReturnType<typeof app>) =>
    chamadas.filter((c) => c.caminho === '/api/v1/solicitacoes').at(-1)

type Usuario = ReturnType<typeof userEvent.setup>

/** Abre o filtro do cabeçalho da coluna, digita e escolhe a opção (F19-50). */
async function filtrarNoCabecalho(usuario: Usuario, coluna: string, digitar: string, opcao: string) {
    await usuario.click(screen.getByRole('button', { name: new RegExp(`^Filtrar ${coluna}`) }))
    const filtro = await screen.findByRole('dialog', { name: `Filtrar ${coluna}` })
    await usuario.type(within(filtro).getByRole('combobox', { name: coluna }), digitar)
    await usuario.click(await screen.findByRole('option', { name: opcao }))
    await waitFor(() => expect(screen.queryByRole('dialog', { name: `Filtrar ${coluna}` })).not.toBeInTheDocument())
}

const cabecalho = (rotulo: string) => screen.getByRole('columnheader', { name: new RegExp(`^${rotulo}`) })

describe('fila de solicitações', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    it('abre em aberto, com o prazo vencido em destaque', async () => {
        const chamadas = app({ 'GET /api/v1/solicitacoes': () => pagina([impressora]) })
        await abrir('/solicitacoes')
        const linha = (await screen.findByRole('link', { name: 'Impressora da recepção' })).closest('tr')!
        expect(within(linha).getByText('Urgente')).toBeInTheDocument()
        expect(within(linha).getByText('Em andamento')).toBeInTheDocument()
        expect(within(linha).getByText('venceu há 2 h')).toHaveClass('text-vermelho')
        expect(within(linha).getByText('Violado:')).toHaveClass('sr-only')
        expect(ultimaFila(chamadas)?.consulta.get('status')).toBe(
            'ABERTA,EM_ANDAMENTO,AGUARDANDO_CLIENTE,AGUARDANDO_TERCEIRO',
        )
    })

    it('mostra "E-mail" na solicitação aberta por e-mail; nada nas do portal e da equipe (F15-29)', async () => {
        app({
            'GET /api/v1/solicitacoes': () =>
                pagina([
                    { ...impressora, id: 's1', titulo: 'Forno parou', origem: 'EMAIL' },
                    { ...impressora, id: 's2', titulo: 'Site fora do ar', origem: 'PORTAL' },
                    { ...impressora, id: 's3', titulo: 'Trocar a logo', origem: 'INTERNA' },
                ]),
        })
        await abrir('/solicitacoes')
        const linha = async (titulo: string) => (await screen.findByRole('link', { name: titulo })).closest('tr')!

        const porEmail = await linha('Forno parou')
        expect(within(porEmail).getByText('E-mail')).toBeInTheDocument()
        expect(within(porEmail).getByText('Origem:')).toHaveClass('sr-only')
        expect(within(porEmail).getByText('Padaria Bom Grão')).toBeInTheDocument()
        expect(within(await linha('Site fora do ar')).queryByText('Origem:')).not.toBeInTheDocument()
        expect(within(await linha('Trocar a logo')).queryByText('Origem:')).not.toBeInTheDocument()
    })

    it('visão, "comigo" e prazo vão para o endereço e para a API', async () => {
        const chamadas = app({ 'GET /api/v1/solicitacoes': () => pagina([]) })
        const roteador = await abrir('/solicitacoes')
        await screen.findByText('Nada em aberto')
        const usuario = userEvent.setup()
        await usuario.click(screen.getByRole('tab', { name: 'Resolvidas' }))
        await vi.waitFor(() => expect(roteador.state.location.search).toEqual({ visao: 'resolvidas' }))
        // Responsável e Prazo filtram pelo cabeçalho da coluna (F19i).
        await filtrarNoCabecalho(usuario, 'Responsável', 'comi', 'Comigo')
        await filtrarNoCabecalho(usuario, 'Prazo', 'viol', 'Violado')
        await vi.waitFor(() =>
            expect(roteador.state.location.search).toEqual({ visao: 'resolvidas', responsavel: 'eu', sla: 'VIOLADO' }),
        )
        await vi.waitFor(() => {
            const consulta = ultimaFila(chamadas)?.consulta
            expect(consulta?.get('status')).toBe('RESOLVIDA,FECHADA')
            expect(consulta?.get('responsavelId')).toBe(perfil.usuarioId)
            expect(consulta?.get('situacaoSla')).toBe('VIOLADO')
        })
    })

    it('"sem responsável" pede à API só as de ninguém', async () => {
        const chamadas = app({ 'GET /api/v1/solicitacoes': () => pagina([]) })
        const roteador = await abrir('/solicitacoes')
        await screen.findByText('Nada em aberto')
        await filtrarNoCabecalho(userEvent.setup(), 'Responsável', 'sem', 'Sem responsável')
        await vi.waitFor(() => expect(roteador.state.location.search).toEqual({ responsavel: 'ninguem' }))
        await vi.waitFor(() => expect(ultimaFila(chamadas)?.consulta.get('semResponsavel')).toBe('true'))
        expect(ultimaFila(chamadas)?.consulta.has('responsavelId')).toBe(false)
    })

    it('o filtro de cliente busca na API enquanto se digita', async () => {
        const chamadas = app({ 'GET /api/v1/solicitacoes': () => pagina([]) })
        const roteador = await abrir('/solicitacoes')
        await screen.findByText('Nada em aberto')
        const usuario = userEvent.setup()
        await usuario.type(screen.getByRole('combobox', { name: 'Cliente' }), 'pada')
        await usuario.click(await screen.findByRole('option', { name: 'Padaria Bom Grão' }))
        await vi.waitFor(() => expect(roteador.state.location.search).toEqual({ cliente: PADARIA }))
        expect(ultimaFila(chamadas)?.consulta.get('clienteId')).toBe(PADARIA)
        expect(chamadas.some((c) => c.caminho === '/api/v1/clientes' && c.consulta.get('ativo') === 'true')).toBe(true)
    })

    it('a busca vai para o endereço e para a API', async () => {
        const chamadas = app({ 'GET /api/v1/solicitacoes': () => pagina([]) })
        const roteador = await abrir('/solicitacoes')
        await screen.findByText('Nada em aberto')
        await userEvent.setup().type(screen.getByRole('searchbox', { name: 'Buscar solicitações' }), '#42')
        await vi.waitFor(() => expect(roteador.state.location.search).toEqual({ busca: '#42' }))
        await vi.waitFor(() => expect(ultimaFila(chamadas)?.consulta.get('busca')).toBe('#42'))
    })

    it('filtros desconhecidos no endereço são ignorados', async () => {
        const chamadas = app({ 'GET /api/v1/solicitacoes': () => pagina([]) })
        const roteador = await abrir('/solicitacoes?visao=xyz&prioridade=MAXIMA&sla=OK&ordem=titulo&responsavel=abc')
        await screen.findByText('Nada em aberto')
        expect(roteador.state.location.search).toEqual({})
        expect(ultimaFila(chamadas)?.consulta.get('prioridade')).toBeNull()
    })

    // F19g: `FiltrosFila.ordem` virou texto; a fila não muda de comportamento.
    it('Fila_OrdemValidaNoEndereco_VaiAApiEFicaNoEnderecoEAPadraoFicaFora', async () => {
        const chamadas = app({ 'GET /api/v1/solicitacoes': () => pagina([impressora]) })
        const roteador = await abrir('/solicitacoes?ordem=prazoResolucao')
        await screen.findByText('Impressora da recepção')
        expect(ultimaFila(chamadas)?.consulta.get('ordem')).toBe('prazoResolucao')
        expect(roteador.state.location.search).toEqual({ ordem: 'prazoResolucao' })
    })

    it('Fila_OrdemPadraoNoEndereco_NaoVaiAApi', async () => {
        const chamadas = app({ 'GET /api/v1/solicitacoes': () => pagina([impressora]) })
        await abrir('/solicitacoes')
        await screen.findByText('Impressora da recepção')
        expect(ultimaFila(chamadas)?.consulta.has('ordem')).toBe(false)
    })

    it('com filtro e sem resultado, oferece limpar', async () => {
        app({ 'GET /api/v1/solicitacoes': () => pagina([]) })
        const roteador = await abrir('/solicitacoes?visao=todas&prioridade=ALTA')
        expect(await screen.findByText('Nenhuma solicitação com esses filtros')).toBeInTheDocument()
        await userEvent.setup().click(screen.getByRole('button', { name: 'Limpar filtros' }))
        await vi.waitFor(() => expect(roteador.state.location.search).toEqual({ visao: 'todas' }))
    })

    it('"Entrega não lida" vai para o endereço e para a API, e desmarcar tira dos dois (F17g)', async () => {
        const chamadas = app({ 'GET /api/v1/solicitacoes': () => pagina([]) })
        const roteador = await abrir('/solicitacoes')
        await screen.findByText('Nada em aberto')
        expect(ultimaFila(chamadas)?.consulta.has('entregaNaoLida')).toBe(false)
        const usuario = userEvent.setup()
        const filtro = screen.getByRole('checkbox', { name: 'Entrega não lida' })
        expect(filtro).not.toBeChecked()

        await usuario.click(filtro)
        await vi.waitFor(() => expect(roteador.state.location.search).toEqual({ entregaNaoLida: true }))
        await vi.waitFor(() => expect(ultimaFila(chamadas)?.consulta.get('entregaNaoLida')).toBe('true'))
        // Combina com a visão: a API recebe os dois.
        expect(ultimaFila(chamadas)?.consulta.get('status')).toBe(
            'ABERTA,EM_ANDAMENTO,AGUARDANDO_CLIENTE,AGUARDANDO_TERCEIRO',
        )
        expect(await screen.findByText('Nenhuma solicitação com esses filtros')).toBeInTheDocument()

        await usuario.click(screen.getByRole('checkbox', { name: 'Entrega não lida' }))
        await vi.waitFor(() => expect(roteador.state.location.search).toEqual({}))
        await vi.waitFor(() => expect(ultimaFila(chamadas)?.consulta.has('entregaNaoLida')).toBe(false))
    })

    it('"Entrega não lida" no endereço chega marcado (F17g)', async () => {
        const chamadas = app({ 'GET /api/v1/solicitacoes': () => pagina([]) })
        await abrir('/solicitacoes?entregaNaoLida=true')
        expect(await screen.findByRole('checkbox', { name: 'Entrega não lida' })).toBeChecked()
        await vi.waitFor(() => expect(ultimaFila(chamadas)?.consulta.get('entregaNaoLida')).toBe('true'))
    })

    it('"Entrega não lida" com valor estranho no endereço não filtra', async () => {
        const chamadas = app({ 'GET /api/v1/solicitacoes': () => pagina([]) })
        const roteador = await abrir('/solicitacoes?entregaNaoLida=talvez')
        await screen.findByText('Nada em aberto')
        expect(roteador.state.location.search).toEqual({})
        expect(screen.getByRole('checkbox', { name: 'Entrega não lida' })).not.toBeChecked()
        expect(ultimaFila(chamadas)?.consulta.has('entregaNaoLida')).toBe(false)
    })
})

/** Linha da fila com o prazo dado (F19-53). */
const comPrazo = (id: string, titulo: string, mudancas: Record<string, unknown>) => ({
    ...impressora,
    id,
    titulo,
    ...mudancas,
})

const DETALHE_ID = '0199f0a0-0000-7000-8000-0000000000d1'
const CATEGORIA = '0199f0a0-0000-7000-8000-0000000000e1'

/** O detalhe que o painel lateral lê (F19-51). */
const rotasDoDetalhe: Rotas = {
    [`GET /api/v1/solicitacoes/${DETALHE_ID}`]: () =>
        json({
            id: DETALHE_ID,
            numero: 42,
            versao: '1',
            titulo: 'Impressora da recepção',
            descricao: 'Não liga.',
            cliente: { id: PADARIA, nome: 'Padaria Bom Grão' },
            contato: null,
            contratoId: null,
            categoriaId: null,
            prioridade: 'URGENTE',
            status: 'EM_ANDAMENTO',
            statusExterno: 'EM_ANDAMENTO',
            origem: 'INTERNA',
            responsavel: null,
            abertaEm: daquiA(-5),
            sla: null,
            situacaoSla: 'SEM_SLA',
            tempoApontadoMinutos: 0,
            tarefas: [],
            solucao: null,
            resolvidaEm: null,
            fechadaEm: null,
            canceladaEm: null,
            motivoCancelamento: null,
        }),
    [`GET /api/v1/solicitacoes/${DETALHE_ID}/seguidores`]: () => json([]),
    [`GET /api/v1/solicitacoes/${DETALHE_ID}/semelhantes`]: () => json([]),
    [`GET /api/v1/solicitacoes/${DETALHE_ID}/interacoes`]: () => json([]),
    'GET /api/v1/atividades': () => json({ itens: [], proximo: null }),
}

/** Esconde a coluna em "Colunas" e fecha o *popover*. */
async function esconderColuna(usuario: Usuario, rotulo: string) {
    await usuario.click(screen.getByRole('button', { name: 'Colunas' }))
    const menu = await screen.findByRole('dialog', { name: 'Colunas' })
    await usuario.click(within(menu).getByRole('checkbox', { name: rotulo }))
    await usuario.keyboard('{Escape}')
    await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Colunas' })).not.toBeInTheDocument())
}

describe('fila de solicitações na tabela (F19i)', () => {
    beforeEach(() => {
        reiniciarParaTestes()
        localStorage.clear()
    })
    afterEach(() => {
        vi.unstubAllGlobals()
        Reflect.deleteProperty(window, 'matchMedia')
    })

    // F19-49
    it('TelaFila_Tabela_OrdenaPorNumeroPrioridadePrazoEAbertaEAPadraoEAMaisRecente', async () => {
        const chamadas = app({ 'GET /api/v1/solicitacoes': () => pagina([impressora]) })
        const roteador = await abrir('/solicitacoes')
        await screen.findByRole('link', { name: 'Impressora da recepção' })
        // A ordem padrão (aberta mais recente primeiro) não marca coluna e não vai à API.
        expect(ultimaFila(chamadas)?.consulta.has('ordem')).toBe(false)
        for (const rotulo of ['#', 'Prioridade', 'Prazo', 'Aberta'])
            expect(cabecalho(rotulo)).toHaveAttribute('aria-sort', 'none')
        for (const rotulo of ['Solicitação', 'Status', 'Responsável'])
            expect(cabecalho(rotulo)).not.toHaveAttribute('aria-sort')

        const usuario = userEvent.setup()
        for (const [rotulo, campo] of [
            ['#', 'numero'],
            ['Prioridade', 'prioridade'],
            ['Prazo', 'prazoResolucao'],
            ['Aberta', 'abertaEm'],
        ] as const) {
            await usuario.click(cabecalho(rotulo))
            await vi.waitFor(() => expect(roteador.state.location.search).toEqual({ ordem: campo }))
            await vi.waitFor(() => expect(ultimaFila(chamadas)?.consulta.get('ordem')).toBe(campo))
            expect(cabecalho(rotulo)).toHaveAttribute('aria-sort', 'ascending')
        }
        // Aberta decrescente é a mesma ordem da padrão; o terceiro clique volta à padrão, fora do endereço.
        await usuario.click(cabecalho('Aberta'))
        await vi.waitFor(() => expect(roteador.state.location.search).toEqual({ ordem: '-abertaEm' }))
        await usuario.click(cabecalho('Aberta'))
        await vi.waitFor(() => expect(roteador.state.location.search).toEqual({}))
        await vi.waitFor(() => expect(ultimaFila(chamadas)?.consulta.has('ordem')).toBe(false))
    })

    // F19-05. A ordem por prioridade é a que a API devolve (issue #300: hoje segue o nome do enum, não a gravidade);
    // a tela só repassa o valor salvo, como antes.
    it.each([
        ['-abertaEm', 'Aberta', 'descending'],
        ['abertaEm', 'Aberta', 'ascending'],
        ['prazoResolucao', 'Prazo', 'ascending'],
        ['-prioridade', 'Prioridade', 'descending'],
        // O exemplo do cenário: antes o `validateSearch` o descartava; agora é a Prioridade crescente, enviada à API.
        ['prioridade', 'Prioridade', 'ascending'],
        ['-numero', '#', 'descending'],
    ])(
        'TelaFila_EnderecoComOrdemSalvaAntesDoF19_MesmaOrdemNaApiECabecalhoMarcado (%s)',
        async (ordem, coluna, direcao) => {
            const chamadas = app({ 'GET /api/v1/solicitacoes': () => pagina([impressora]) })
            const roteador = await abrir(`/solicitacoes?ordem=${ordem}`)
            await screen.findByRole('link', { name: 'Impressora da recepção' })
            expect(roteador.state.location.search).toEqual({ ordem })
            expect(ultimaFila(chamadas)?.consulta.get('ordem')).toBe(ordem)
            expect(cabecalho(coluna)).toHaveAttribute('aria-sort', direcao)
        },
    )

    // F19-50
    it('TelaFila_Filtros_ResponsavelPrioridadeEPrazoNoCabecalhoEOsOutrosAcimaDaTabela', async () => {
        const chamadas = app({
            'GET /api/v1/solicitacoes': () => pagina([impressora]),
            'GET /api/v1/categorias': () => json([{ id: CATEGORIA, nome: 'Hardware', ativa: true }]),
        })
        const roteador = await abrir('/solicitacoes')
        const grade = await screen.findByRole('grid', { name: 'Solicitações' })
        await screen.findByRole('link', { name: 'Impressora da recepção' })
        // Acima da tabela: as visões, a busca, o cliente, a categoria e "Entrega não lida".
        for (const controle of [
            screen.getByRole('tab', { name: 'Em aberto' }),
            screen.getByRole('searchbox', { name: 'Buscar solicitações' }),
            screen.getByRole('combobox', { name: 'Cliente' }),
            await screen.findByRole('combobox', { name: 'Categoria' }),
            screen.getByRole('checkbox', { name: 'Entrega não lida' }),
        ])
            expect(grade).not.toContainElement(controle)
        expect(screen.queryByRole('combobox', { name: 'Ordem' })).not.toBeInTheDocument()
        // No cabeçalho: Responsável, Prioridade e Prazo, cada um na sua coluna; as outras colunas não filtram.
        for (const coluna of ['Responsável', 'Prioridade', 'Prazo'])
            expect(cabecalho(coluna)).toContainElement(screen.getByRole('button', { name: `Filtrar ${coluna}` }))
        for (const coluna of ['#', 'Solicitação', 'Status', 'Aberta'])
            expect(within(cabecalho(coluna)).queryByRole('button')).not.toBeInTheDocument()

        const usuario = userEvent.setup()
        await filtrarNoCabecalho(usuario, 'Responsável', 'comi', 'Comigo')
        await filtrarNoCabecalho(usuario, 'Prioridade', 'alt', 'Alta')
        await filtrarNoCabecalho(usuario, 'Prazo', 'risco', 'Em risco')
        await vi.waitFor(() =>
            expect(roteador.state.location.search).toEqual({ responsavel: 'eu', prioridade: 'ALTA', sla: 'EM_RISCO' }),
        )
        // Os mesmos parâmetros dos filtros de antes.
        await vi.waitFor(() => {
            const consulta = ultimaFila(chamadas)!.consulta
            expect(consulta.get('responsavelId')).toBe(perfil.usuarioId)
            expect(consulta.get('prioridade')).toBe('ALTA')
            expect(consulta.get('situacaoSla')).toBe('EM_RISCO')
        })
        expect(screen.getByRole('button', { name: 'Filtrar Responsável, filtrado: Comigo' })).toBeVisible()
        expect(screen.getByRole('button', { name: 'Filtrar Prioridade, filtrado: Alta' })).toBeVisible()
        expect(screen.getByRole('button', { name: 'Filtrar Prazo, filtrado: Em risco' })).toBeVisible()
    })

    // F19-12
    it('TelaFila_EnderecoComFiltrosSalvoAntesDoF19_AbreFiltradaComOsMesmosFiltrosEAoRecarregar', async () => {
        const rotas: Rotas = {
            'GET /api/v1/solicitacoes': () => pagina([impressora]),
            'GET /api/v1/categorias': () => json([{ id: CATEGORIA, nome: 'Hardware', ativa: true }]),
            [`GET /api/v1/clientes/${PADARIA}`]: () => json({ id: PADARIA, nome: 'Padaria Bom Grão', contatos: [] }),
        }
        const endereco =
            `/solicitacoes?visao=todas&responsavel=ninguem&prioridade=ALTA&sla=EM_RISCO&cliente=${PADARIA}` +
            `&categoria=${CATEGORIA}&busca=impressora&entregaNaoLida=true`
        const chamadas = app(rotas)
        const roteador = await abrir(endereco)
        await screen.findByRole('link', { name: 'Impressora da recepção' })
        const esperado = {
            busca: 'impressora',
            clienteId: PADARIA,
            semResponsavel: 'true',
            prioridade: 'ALTA',
            categoriaId: CATEGORIA,
            situacaoSla: 'EM_RISCO',
            entregaNaoLida: 'true',
        }
        const consultaSemPagina = () =>
            Object.fromEntries(
                [...ultimaFila(chamadas)!.consulta.entries()].filter(([n]) => !['pagina', 'tamanhoPagina'].includes(n)),
            )
        expect(consultaSemPagina()).toEqual(esperado)
        const conferirTela = async () => {
            expect(
                await screen.findByRole('button', { name: 'Filtrar Responsável, filtrado: Sem responsável' }),
            ).toBeVisible()
            expect(screen.getByRole('button', { name: 'Filtrar Prioridade, filtrado: Alta' })).toBeVisible()
            expect(screen.getByRole('button', { name: 'Filtrar Prazo, filtrado: Em risco' })).toBeVisible()
            expect(screen.getByRole('tab', { name: 'Todas' })).toHaveAttribute('aria-selected', 'true')
            expect(screen.getByRole('searchbox', { name: 'Buscar solicitações' })).toHaveValue('impressora')
            expect(screen.getByRole('checkbox', { name: 'Entrega não lida' })).toBeChecked()
            expect(screen.getByRole('button', { name: 'Limpar filtros' })).toBeVisible()
        }
        await conferirTela()

        // Recarregar (ou abrir o mesmo endereço em outra aba) traz os mesmos filtros e o mesmo pedido.
        const href = roteador.state.location.href
        cleanup()
        chamadas.length = 0
        await abrir(href)
        await screen.findByRole('link', { name: 'Impressora da recepção' })
        expect(consultaSemPagina()).toEqual(esperado)
        await conferirTela()

        // "Comigo" salvo também abre filtrado.
        cleanup()
        chamadas.length = 0
        await abrir('/solicitacoes?responsavel=eu')
        expect(await screen.findByRole('button', { name: 'Filtrar Responsável, filtrado: Comigo' })).toBeVisible()
        expect(ultimaFila(chamadas)?.consulta.get('responsavelId')).toBe(perfil.usuarioId)
    })

    // F19-17
    it('TelaFila_EnderecoComFiltroDeValorDesconhecido_ValorViraOPadraoENaoChegaAApi', async () => {
        const chamadas = app({ 'GET /api/v1/solicitacoes': () => pagina([impressora]) })
        const roteador = await abrir(
            '/solicitacoes?prioridade=xyz&sla=nada&responsavel=abc&visao=xyz&cliente=c1&categoria=x&entregaNaoLida=talvez&ordem=xyz&pagina=-3',
        )
        await screen.findByRole('link', { name: 'Impressora da recepção' })
        expect(roteador.state.location.search).toEqual({})
        const consulta = ultimaFila(chamadas)!.consulta
        expect([...consulta.keys()].sort()).toEqual(['pagina', 'status', 'tamanhoPagina'])
        expect(consulta.get('pagina')).toBe('1')
        expect(screen.getByRole('tab', { name: 'Em aberto' })).toHaveAttribute('aria-selected', 'true')
        for (const coluna of ['Responsável', 'Prioridade', 'Prazo'])
            expect(screen.getByRole('button', { name: `Filtrar ${coluna}` })).toBeVisible()
        expect(screen.queryByRole('button', { name: 'Limpar filtros' })).not.toBeInTheDocument()
    })

    // F19-16
    it('TelaFila_SemClienteVer_SemFiltroDeClienteEORestoFiltra', async () => {
        const chamadas = comPerfil(['solicitacao.ver'], {
            'GET /api/v1/equipe': () =>
                json([
                    { id: perfil.usuarioId, nome: 'Ana Prado' },
                    { id: RAFAEL, nome: 'Rafael Moura' },
                ]),
            'GET /api/v1/categorias': () => json([]),
            'GET /api/v1/solicitacoes': () => pagina([impressora]),
        })
        const roteador = await abrir('/solicitacoes')
        await screen.findByRole('link', { name: 'Impressora da recepção' })
        expect(screen.queryByRole('combobox', { name: 'Cliente' })).not.toBeInTheDocument()
        expect(screen.queryByRole('button', { name: /^Filtrar .*cliente/i })).not.toBeInTheDocument()
        await filtrarNoCabecalho(userEvent.setup(), 'Responsável', 'raf', 'Rafael Moura')
        await vi.waitFor(() => expect(roteador.state.location.search).toEqual({ responsavel: RAFAEL }))
        await vi.waitFor(() => expect(ultimaFila(chamadas)?.consulta.get('responsavelId')).toBe(RAFAEL))
        expect(chamadas.some((c) => c.caminho === '/api/v1/clientes')).toBe(false)
    })

    // F19-13 na tela: o filtro de Responsável fica numa coluna que a pessoa pode esconder e que some por largura.
    it('TelaFila_FiltroEmColunaEscondida_AvisaAcimaDaTabelaELimparFiltrosTira', async () => {
        const chamadas = app({ 'GET /api/v1/solicitacoes': () => pagina([impressora]) })
        const roteador = await abrir(`/solicitacoes?responsavel=${RAFAEL}`)
        await screen.findByRole('link', { name: 'Impressora da recepção' })
        await screen.findByRole('button', { name: 'Filtrar Responsável, filtrado: Rafael Moura' })
        expect(screen.queryByText(/Filtros em colunas escondidas/)).not.toBeInTheDocument()

        const usuario = userEvent.setup()
        await esconderColuna(usuario, 'Responsável')
        expect(screen.queryByRole('columnheader', { name: /^Responsável/ })).not.toBeInTheDocument()
        // O filtro continua valendo, e a tela diz onde ele está.
        expect(screen.getByText('Filtros em colunas escondidas: Responsável (Rafael Moura)')).toBeVisible()
        expect(roteador.state.location.search).toEqual({ responsavel: RAFAEL })
        expect(ultimaFila(chamadas)?.consulta.get('responsavelId')).toBe(RAFAEL)

        await usuario.click(screen.getByRole('button', { name: 'Limpar filtros' }))
        await vi.waitFor(() => expect(roteador.state.location.search).toEqual({}))
        await vi.waitFor(() => expect(ultimaFila(chamadas)?.consulta.has('responsavelId')).toBe(false))
        expect(screen.queryByText(/Filtros em colunas escondidas/)).not.toBeInTheDocument()
    })

    it('TelaFila_FiltroEmColunaQueNaoCabeNaLargura_AvisaAcimaDaTabela', async () => {
        // Celular: Responsável (a partir de 64rem) não cabe.
        window.matchMedia = vi.fn((consulta: string) => ({
            matches: false,
            media: consulta,
            addEventListener: () => {},
            removeEventListener: () => {},
        })) as unknown as typeof window.matchMedia
        app({ 'GET /api/v1/solicitacoes': () => pagina([impressora]) })
        await abrir('/solicitacoes?prioridade=URGENTE')
        await screen.findByRole('link', { name: 'Impressora da recepção' })
        expect(await screen.findByText('Filtros em colunas escondidas: Prioridade (Urgente)')).toBeVisible()
    })

    // F19-51
    it('TelaFila_PainelAbertoAoOrdenarFiltrarEEsconderColunas_PainelFicaLinhaEmDestaqueEEscDevolveOFoco', async () => {
        const linha = { ...impressora, id: DETALHE_ID }
        app({ 'GET /api/v1/solicitacoes': () => pagina([linha]), ...rotasDoDetalhe })
        const roteador = await abrir(`/solicitacoes/${DETALHE_ID}`)
        const usuario = userEvent.setup()
        const painel = () => screen.queryByRole('complementary', { name: 'Impressora da recepção' })
        const linhaAberta = () => screen.getByRole('link', { name: 'Impressora da recepção' }).closest('[role="row"]')!
        await vi.waitFor(() => expect(painel()).toBeInTheDocument())
        await screen.findByRole('link', { name: 'Impressora da recepção' })
        expect(linhaAberta()).toHaveAttribute('data-atual', 'true')

        await usuario.click(cabecalho('Prazo'))
        await vi.waitFor(() => expect(roteador.state.location.search).toEqual({ ordem: 'prazoResolucao' }))
        await filtrarNoCabecalho(usuario, 'Prioridade', 'urg', 'Urgente')
        await vi.waitFor(() =>
            expect(roteador.state.location.search).toEqual({ ordem: 'prazoResolucao', prioridade: 'URGENTE' }),
        )
        await esconderColuna(usuario, 'Status')

        // O painel continua aberto, e a linha dele em destaque.
        expect(roteador.state.location.pathname).toBe(`/solicitacoes/${DETALHE_ID}`)
        expect(painel()).toBeInTheDocument()
        expect(linhaAberta()).toHaveAttribute('data-atual', 'true')

        // Esc fecha o painel e devolve o foco à linha, dentro da grade.
        await usuario.keyboard('{Escape}')
        await vi.waitFor(() => expect(roteador.state.location.pathname).toBe('/solicitacoes'))
        expect(roteador.state.location.search).toEqual({ ordem: 'prazoResolucao', prioridade: 'URGENTE' })
        expect(painel()).not.toBeInTheDocument()
        await vi.waitFor(() => expect(linhaAberta()).toHaveFocus())
        expect(screen.getByRole('grid', { name: 'Solicitações' })).toContainElement(
            document.activeElement as HTMLElement,
        )
        expect(linhaAberta()).not.toHaveAttribute('data-atual')
    })

    // F19-52
    it('TelaFila_SinalDeTempoReal_AtualizaAListaMantendoOrdemFiltrosColunasEPagina', async () => {
        let sinais: ReadableStreamDefaultController<Uint8Array> | undefined
        let mudou = false
        const nova = { ...impressora, id: 's9', numero: 99, titulo: 'Servidor fora do ar' }
        const chamadas = app({
            'GET /api/v1/solicitacoes': () =>
                json({ itens: mudou ? [nova, impressora] : [impressora], pagina: 2, tamanhoPagina: 50, total: 80 }),
            // A conexão do tempo real fica aberta, e o teste manda o sinal quando quer (ADR 0009).
            'GET /api/v1/eventos': () =>
                new Response(
                    new ReadableStream<Uint8Array>({
                        start(controle) {
                            sinais = controle
                        },
                    }),
                    { status: 200, headers: { 'content-type': 'text/event-stream' } },
                ),
        })
        const roteador = await abrir('/solicitacoes?visao=todas&prioridade=URGENTE&ordem=-prioridade&pagina=2')
        await screen.findByRole('link', { name: 'Impressora da recepção' })
        const usuario = userEvent.setup()
        await esconderColuna(usuario, 'Status')
        const antes = roteador.state.location.href
        await vi.waitFor(() => expect(sinais).toBeDefined())

        mudou = true
        sinais!.enqueue(new TextEncoder().encode('event: mudanca\ndata: {"tipo":"solicitacao","id":"s9"}\n\n'))

        expect(await screen.findByRole('link', { name: 'Servidor fora do ar' })).toBeVisible()
        expect(roteador.state.location.href).toBe(antes)
        const consulta = ultimaFila(chamadas)!.consulta
        expect(consulta.get('ordem')).toBe('-prioridade')
        expect(consulta.get('prioridade')).toBe('URGENTE')
        expect(consulta.get('pagina')).toBe('2')
        expect(consulta.has('status')).toBe(false)
        expect(cabecalho('Prioridade')).toHaveAttribute('aria-sort', 'descending')
        expect(screen.getByRole('button', { name: 'Filtrar Prioridade, filtrado: Urgente' })).toBeVisible()
        expect(screen.queryByRole('columnheader', { name: /^Status/ })).not.toBeInTheDocument()
        expect(screen.getByText('Página 2 de 2 · 80 no total')).toBeInTheDocument()
    })

    // F19-53
    it('TelaFila_ColunaPrazo_SituacaoDeHojeComOTextoParaOLeitorDeTela', async () => {
        app({
            'GET /api/v1/solicitacoes': () =>
                pagina([
                    comPrazo('p1', 'Violada', { prazoResolucao: daquiA(-2), situacaoSla: 'VIOLADO' }),
                    comPrazo('p2', 'Em risco', { prazoResolucao: daquiA(3), situacaoSla: 'EM_RISCO' }),
                    comPrazo('p3', 'Pausada', {
                        status: 'AGUARDANDO_CLIENTE',
                        prazoResolucao: daquiA(10),
                        situacaoSla: 'NO_PRAZO',
                    }),
                    comPrazo('p4', 'Cumprida', {
                        status: 'RESOLVIDA',
                        prazoResolucao: daquiA(-1),
                        situacaoSla: 'CUMPRIDO',
                    }),
                    comPrazo('p5', 'No prazo', { prazoResolucao: daquiA(30), situacaoSla: 'NO_PRAZO' }),
                    comPrazo('p6', 'Sem SLA', { prazoResolucao: null, situacaoSla: 'SEM_SLA' }),
                ]),
        })
        await abrir('/solicitacoes')
        await screen.findByRole('link', { name: 'Violada' })
        const colunaPrazo = cabecalho('Prazo')
        const indice = within(screen.getByRole('grid', { name: 'Solicitações' }))
            .getAllByRole('columnheader')
            .indexOf(colunaPrazo)
        const prazoDe = (titulo: string) =>
            screen
                .getByRole('link', { name: titulo })
                .closest('[role="row"]')!
                .querySelectorAll<HTMLElement>('[role="gridcell"], [role="rowheader"]')[indice]!

        const violada = prazoDe('Violada')
        expect(within(violada).getByText('Violado:')).toHaveClass('sr-only')
        expect(within(violada).getByText('venceu há 2 h')).toHaveClass('text-vermelho')
        expect(violada.querySelector('[aria-hidden="true"]')).toHaveClass('bg-vermelho')

        const emRisco = prazoDe('Em risco')
        expect(within(emRisco).getByText('Em risco:')).toHaveClass('sr-only')
        expect(within(emRisco).getByText(/^vence em/)).toHaveClass('text-ambar-texto')
        expect(emRisco.querySelector('[aria-hidden="true"]')).toHaveClass('bg-ambar')

        const pausada = prazoDe('Pausada')
        expect(within(pausada).getByText('Pausado:')).toHaveClass('sr-only')
        expect(within(pausada).getByText('pausado')).toBeVisible()
        expect(pausada.querySelector('[aria-hidden="true"]')).toHaveClass('bg-suave')

        const cumprida = prazoDe('Cumprida')
        expect(within(cumprida).getByText('Cumprido:')).toHaveClass('sr-only')
        expect(within(cumprida).getByText('cumprido')).toBeVisible()

        expect(within(prazoDe('No prazo')).getByText('No prazo:')).toHaveClass('sr-only')
        expect(within(prazoDe('Sem SLA')).getByText('—')).toBeVisible()
    })
})
