import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { Tenant } from '@/shared/sessao/gravacao'
import { reiniciarParaTestes } from '@/shared/sessao/sessao'
import { abrir, comSessao, json, perfil, servidor, type Rotas } from '@/testes/app'

/** Recebimento por e-mail em Configurações › Empresa (spec do F15, F15-02 e F15-08; design D2 e D9). */

const sla = ['BAIXA', 'MEDIA', 'ALTA', 'URGENTE'].map((prioridade) => ({
    prioridade,
    primeiraRespostaMinutos: 240,
    resolucaoMinutos: 960,
}))
const ENDERECO = 'k7m2p9qa@entrada.acordu.app.br'
const empresa = (extras: Record<string, unknown> = {}) => ({
    nome: 'Prado Consultoria',
    responderPara: null,
    slaPadrao: sla,
    slaPersonalizado: false,
    enderecoEntrada: ENDERECO,
    recebimentoEmail: false,
    ...extras,
})

const GERENCIA = ['configuracao.gerenciar']
/** Um Leitor: nenhuma permissão de configuração. */
const LEITOR = ['solicitacao.ver', 'tarefa.ver']

function app(permissoes: string[], rotas: Rotas = {}, tenant: Partial<Tenant> = {}) {
    return servidor({
        '/api/v1/auth/refresh': comSessao,
        '/api/v1/auth/eu': () => json({ ...perfil, permissoes, tenant: { ...perfil.tenant, ...tenant } }),
        '/api/v1/notificacoes': () => json({ itens: [], pagina: 1, tamanhoPagina: 10, total: 0, naoLidas: 0 }),
        'GET /api/v1/configuracoes/empresa': () => json(empresa()),
        ...rotas,
    })
}

async function recebimento() {
    await abrir('/configuracoes/empresa')
    return screen.findByRole('region', { name: 'Recebimento por e-mail' })
}

describe('recebimento por e-mail em Configurações › Empresa (F15-02, F15-08)', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    it('SecaoEmpresa_PessoaSemConfiguracaoGerenciar_VeOEnderecoCopiaEOEstadoSemControle', async () => {
        app(LEITOR, { 'GET /api/v1/configuracoes/empresa': () => json(empresa({ recebimentoEmail: true })) })
        const usuario = userEvent.setup()
        const secao = await recebimento()

        const campo = within(secao).getByRole('textbox', { name: 'Endereço de entrada' })
        expect(campo).toHaveValue(ENDERECO)
        expect(campo).toHaveAttribute('readonly')
        expect(within(secao).getByText(/O recebimento está ligado/)).toBeInTheDocument()
        expect(within(secao).queryByRole('switch')).not.toBeInTheDocument()

        await usuario.click(within(secao).getByRole('button', { name: 'Copiar' }))
        expect(await within(secao).findByRole('button', { name: 'Copiado' })).toBeInTheDocument()
        expect(await navigator.clipboard.readText()).toBe(ENDERECO)
        // O resto da Empresa (situação, nome, SLA) continua de quem gerencia.
        expect(screen.queryByRole('region', { name: 'Situação da conta' })).not.toBeInTheDocument()
        expect(screen.queryByRole('textbox', { name: /Nome da empresa/ })).not.toBeInTheDocument()
    })

    it('SecaoEmpresa_PessoaSemConfiguracaoGerenciarComRecebimentoDesligado_DizQueEstaDesligado', async () => {
        app(LEITOR)
        const secao = await recebimento()
        expect(within(secao).getByText(/O recebimento está desligado/)).toBeInTheDocument()
        expect(within(secao).queryByRole('switch')).not.toBeInTheDocument()
    })

    it('Capa_PessoaSemConfiguracaoGerenciar_ConfiguracoesAbreNaEmpresa', async () => {
        app(LEITOR)
        const roteador = await abrir('/')
        const usuario = userEvent.setup()
        const capa = await screen.findByRole('navigation', { name: 'Principal' })
        await usuario.click(within(capa).getByRole('link', { name: 'Configurações' }))
        await vi.waitFor(() => expect(roteador.state.location.pathname).toBe('/configuracoes/empresa'))
        const menu = await screen.findByRole('navigation', { name: 'Seções' })
        expect(
            within(menu)
                .getAllByRole('link')
                .map((l) => l.textContent),
        ).toEqual(['Empresa'])
        expect(await screen.findByRole('textbox', { name: 'Endereço de entrada' })).toHaveValue(ENDERECO)
    })

    it('SecaoEmpresa_ComConfiguracaoGerenciar_VeOEnderecoEOInterruptorQueLiga', async () => {
        const chamadas = app(GERENCIA, {
            'PUT /api/v1/configuracoes/recebimento-email': () =>
                json({ enderecoEntrada: ENDERECO, recebimentoEmail: true }),
        })
        const usuario = userEvent.setup()
        const secao = await recebimento()

        expect(within(secao).getByRole('textbox', { name: 'Endereço de entrada' })).toHaveValue(ENDERECO)
        expect(within(secao).getByRole('button', { name: 'Copiar' })).toBeInTheDocument()
        const interruptor = within(secao).getByRole('switch', { name: 'Receber solicitações por e-mail' })
        expect(interruptor).not.toBeChecked()

        await usuario.click(interruptor)

        expect(await screen.findByText('Recebimento por e-mail ligado.')).toBeInTheDocument()
        expect(interruptor).toBeChecked()
        expect(chamadas.find((c) => c.metodo === 'PUT')).toMatchObject({
            caminho: '/api/v1/configuracoes/recebimento-email',
            corpo: { ligado: true },
        })
    })

    it('SecaoEmpresa_RecebimentoLigado_InterruptorDesliga', async () => {
        const chamadas = app(GERENCIA, {
            'GET /api/v1/configuracoes/empresa': () => json(empresa({ recebimentoEmail: true })),
            'PUT /api/v1/configuracoes/recebimento-email': () =>
                json({ enderecoEntrada: ENDERECO, recebimentoEmail: false }),
        })
        const usuario = userEvent.setup()
        const secao = await recebimento()
        const interruptor = within(secao).getByRole('switch', { name: 'Receber solicitações por e-mail' })
        expect(interruptor).toBeChecked()

        await usuario.click(interruptor)

        expect(await screen.findByText('Recebimento por e-mail desligado.')).toBeInTheDocument()
        expect(interruptor).not.toBeChecked()
        expect(chamadas.find((c) => c.metodo === 'PUT')?.corpo).toEqual({ ligado: false })
    })

    it('SecaoEmpresa_ApiRecusa_AvisaOMotivoEVoltaAoGravado', async () => {
        app(GERENCIA, {
            'PUT /api/v1/configuracoes/recebimento-email': () =>
                json(
                    {
                        type: 'https://acordu.app.br/erros/transicao-invalida',
                        title: 'Transição inválida',
                        status: 422,
                        detail: 'Recebimento por e-mail indisponível.',
                    },
                    422,
                ),
        })
        const usuario = userEvent.setup()
        const secao = await recebimento()
        const interruptor = within(secao).getByRole('switch', { name: 'Receber solicitações por e-mail' })

        await usuario.click(interruptor)

        expect(await screen.findByText('Recebimento por e-mail indisponível.')).toBeInTheDocument()
        await vi.waitFor(() => expect(interruptor).not.toBeChecked())
    })

    it('SecaoEmpresa_EmpresaSoLeitura_InterruptorIndisponivelEEnderecoContinua', async () => {
        app(GERENCIA, {}, { situacao: 'VENCIDA', somenteLeituraDesde: '2026-11-10T09:00:00Z' })
        const secao = await recebimento()
        expect(within(secao).getByRole('switch', { name: 'Receber solicitações por e-mail' })).toBeDisabled()
        expect(within(secao).getByRole('textbox', { name: 'Endereço de entrada' })).toHaveValue(ENDERECO)
        expect(within(secao).getByRole('button', { name: 'Copiar' })).toBeEnabled()
    })

    it('SecaoEmpresa_Demonstracao_SemEnderecoNemControleDeRecebimento', async () => {
        app(
            GERENCIA,
            { 'GET /api/v1/configuracoes/empresa': () => json(empresa({ enderecoEntrada: null })) },
            { demonstracao: true },
        )
        await abrir('/configuracoes/empresa')

        // O resto da seção aparece ao Dono como sempre.
        expect(await screen.findByRole('textbox', { name: /Nome da empresa/ })).toBeInTheDocument()
        expect(screen.queryByRole('region', { name: 'Recebimento por e-mail' })).not.toBeInTheDocument()
        expect(screen.queryByRole('textbox', { name: 'Endereço de entrada' })).not.toBeInTheDocument()
        expect(screen.queryByRole('switch')).not.toBeInTheDocument()
        expect(screen.queryByText(/@entrada\./)).not.toBeInTheDocument()
    })

    it('SecaoEmpresa_SemDominioDeEntrada_DizQueNaoEstaDisponivelSemControle', async () => {
        app(GERENCIA, { 'GET /api/v1/configuracoes/empresa': () => json(empresa({ enderecoEntrada: null })) })
        const secao = await recebimento()
        expect(within(secao).getByText(/não está disponível neste ambiente/)).toBeInTheDocument()
        expect(within(secao).queryByRole('switch')).not.toBeInTheDocument()
        expect(within(secao).queryByRole('textbox')).not.toBeInTheDocument()
    })
})
