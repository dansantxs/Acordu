import { screen, within } from '@testing-library/react'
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
        await usuario.type(screen.getByRole('combobox', { name: 'Responsável' }), 'comi')
        await usuario.click(await screen.findByRole('option', { name: 'Comigo' }))
        await usuario.type(screen.getByRole('combobox', { name: 'Prazo' }), 'viol')
        await usuario.click(await screen.findByRole('option', { name: 'Violado' }))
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
        const usuario = userEvent.setup()
        await usuario.type(screen.getByRole('combobox', { name: 'Responsável' }), 'sem')
        await usuario.click(await screen.findByRole('option', { name: 'Sem responsável' }))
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
