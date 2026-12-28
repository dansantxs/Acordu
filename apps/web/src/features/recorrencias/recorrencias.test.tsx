import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { SECOES_AJUDA } from '@/features/ajuda/conteudo'
import { NOTAS } from '@/features/novidades/notas'
import { FORNECEDOR, NOME_PADRAO_FORNECEDOR } from '@/shared/config/fornecedor'
import { reiniciarParaTestes } from '@/shared/sessao/sessao'
import { abrir, comPerfil, json, perfil, servidor, type Rotas } from '@/testes/app'
import { comRelogioEm } from '@/testes/relogio'

// As datas daqui são de 2026 e aparecem sem o ano.
comRelogioEm('2026-10-20T15:00:00Z')

const C = '0199f0a0-0000-7000-8000-0000000000c1'
const R = '0199f0a0-0000-7000-8000-0000000000f1'
const pagina = (itens: unknown[]) => json({ itens, pagina: 1, tamanhoPagina: 50, total: itens.length })
const recorrencia = (mudancas: Record<string, unknown> = {}) => ({
    id: R,
    clienteId: C,
    clienteNome: 'Contábil Silva',
    contratoId: null,
    modelo: {
        titulo: 'Fechamento mensal',
        descricao: null,
        responsavelId: 'u1',
        estimativaMinutos: 240,
        visivelCliente: true,
        checklist: ['Conciliar extratos', 'Emitir guias'],
    },
    regra: { periodicidade: 'MENSAL', diaReferencia: 31, antecedenciaDias: 3, inicio: '2026-10-01', fim: null },
    proximaData: '2026-10-31',
    status: 'ATIVA',
    versao: '4',
    ...mudancas,
})

const app = (permissoes: string[], rotas: Rotas = {}) =>
    comPerfil(permissoes, {
        'GET /api/v1/equipe': () => json([{ id: 'u1', nome: 'Ana Prado' }]),
        'GET /api/v1/recorrencias': () =>
            pagina([
                {
                    id: R,
                    clienteId: C,
                    clienteNome: 'Contábil Silva',
                    contratoId: null,
                    titulo: 'Fechamento mensal',
                    responsavelId: 'u1',
                    periodicidade: 'MENSAL',
                    proximaData: '2026-10-31',
                    status: 'ATIVA',
                },
            ]),
        [`GET /api/v1/recorrencias/${R}`]: () => json(recorrencia()),
        [`GET /api/v1/recorrencias/${R}/previa`]: () => json(['2026-10-31', '2026-11-30', '2026-12-31']),
        ...rotas,
    })

const GESTAO = ['recorrencia.ver', 'recorrencia.gerenciar', 'cliente.ver']

describe('recorrências', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    it('lista as ativas e cria com a prévia das datas calculada pela API', async () => {
        const chamadas = app(GESTAO, {
            'GET /api/v1/clientes': (_, url) =>
                pagina(url.searchParams.get('busca') === 'cont' ? [{ id: C, nome: 'Contábil Silva' }] : []),
            [`GET /api/v1/clientes/${C}`]: () => json({ id: C, nome: 'Contábil Silva', contatos: [] }),
            'GET /api/v1/contratos': () => pagina([]),
            'POST /api/v1/recorrencias/previa': (corpo) =>
                (corpo as { regra: { diaReferencia: number } }).regra.diaReferencia === 31
                    ? json(['2026-10-31', '2026-11-30', '2027-02-28'])
                    : json(['2026-11-05']),
            'POST /api/v1/recorrencias': () => json(recorrencia(), 201),
        })
        const roteador = await abrir('/recorrencias')
        expect(await screen.findByRole('link', { name: 'Fechamento mensal' })).toBeInTheDocument()
        expect(screen.getByRole('gridcell', { name: 'Ana Prado' })).toBeInTheDocument()
        expect(chamadas.find((c) => c.caminho === '/api/v1/recorrencias')?.consulta.get('status')).toBe('ATIVA')
        const usuario = userEvent.setup()

        await usuario.click(screen.getByRole('button', { name: 'Nova recorrência' }))
        const janela = await screen.findByRole('dialog', { name: 'Nova recorrência' })
        await usuario.type(within(janela).getByRole('combobox', { name: 'Cliente' }), 'cont')
        await usuario.click(await screen.findByRole('option', { name: 'Contábil Silva' }))
        await usuario.type(await within(janela).findByRole('textbox', { name: /Título/ }), 'Fechamento mensal')
        await usuario.type(
            within(janela).getByRole('textbox', { name: /Checklist/ }),
            'Conciliar extratos{Enter}Emitir guias',
        )
        const dia = within(janela).getByLabelText('Dia do mês')
        await usuario.clear(dia)
        await usuario.type(dia, '31')
        expect(
            await within(janela).findByText(
                'Todo mês, no dia 31 (ou no último dia). A tarefa aparece 3 dias antes, com prazo na data.',
            ),
        ).toBeInTheDocument()
        expect(await within(janela).findByText(/28\/02\/27/)).toBeInTheDocument()

        await usuario.click(within(janela).getByRole('button', { name: 'Criar recorrência' }))
        await vi.waitFor(() => expect(roteador.state.location.pathname).toBe(`/recorrencias/${R}`))
        expect(chamadas.find((c) => c.metodo === 'POST' && c.caminho === '/api/v1/recorrencias')?.corpo).toEqual({
            clienteId: C,
            contratoId: null,
            modelo: {
                titulo: 'Fechamento mensal',
                descricao: null,
                responsavelId: null,
                estimativaMinutos: null,
                visivelCliente: false,
                checklist: ['Conciliar extratos', 'Emitir guias'],
            },
            regra: { periodicidade: 'MENSAL', diaReferencia: 31, antecedenciaDias: 3, inicio: null, fim: null },
        })
    })

    it('semanal escolhe o dia da semana e mostra o erro da regra que a API devolve', async () => {
        app(GESTAO, {
            'POST /api/v1/recorrencias/previa': (corpo) =>
                (corpo as { regra: { fim: string | null } }).regra.fim
                    ? json(
                          {
                              status: 400,
                              title: 'Dados inválidos',
                              errors: { 'regra.fim': ['O fim não pode ser antes do início.'] },
                          },
                          400,
                      )
                    : json(['2026-10-26', '2026-11-02']),
        })
        await abrir('/recorrencias?nova=1')
        const janela = await screen.findByRole('dialog', { name: 'Nova recorrência' })
        const usuario = userEvent.setup()
        await usuario.click(within(janela).getByRole('radio', { name: 'Toda semana' }))
        expect(within(janela).getByRole('combobox', { name: /Dia da semana/ })).toHaveValue('segunda-feira')
        expect(await within(janela).findByText(/26\/10/)).toBeInTheDocument()

        await usuario.type(within(janela).getByLabelText('Termina em'), '2020-01-01')
        expect(await within(janela).findByText('O fim não pode ser antes do início.')).toBeInTheDocument()
    })

    it('painel mostra a regra e as próximas datas, pausa e encerra com confirmação', async () => {
        let atual = recorrencia()
        const chamadas = app(GESTAO, {
            [`GET /api/v1/recorrencias/${R}`]: () => json(atual),
            [`POST /api/v1/recorrencias/${R}/pausa`]: () => {
                atual = recorrencia({ status: 'PAUSADA', versao: '5' })
                return json(atual)
            },
            [`DELETE /api/v1/recorrencias/${R}`]: () => {
                atual = recorrencia({ status: 'ENCERRADA', versao: '6', proximaData: null })
                return new Response(null, { status: 204 })
            },
        })
        await abrir(`/recorrencias/${R}`)
        const painel = await screen.findByRole('complementary', { name: 'Fechamento mensal' })
        const usuario = userEvent.setup()
        expect(within(painel).getByText('Todo mês, no dia 31 (ou no último dia)')).toBeInTheDocument()
        expect(await within(painel).findByText(/30\/11/)).toBeInTheDocument()
        expect(within(painel).getByText('Conciliar extratos')).toBeInTheDocument()
        expect(within(painel).getByText('4h')).toBeInTheDocument()

        await usuario.click(within(painel).getByRole('button', { name: 'Pausar' }))
        expect(await screen.findByText('Recorrência pausada: nenhuma tarefa nova até retomar.')).toBeInTheDocument()
        expect(chamadas.find((c) => c.caminho.endsWith('/pausa'))?.ifMatch).toBe('"4"')
        expect(await within(painel).findByText('Datas se retomar hoje')).toBeInTheDocument()

        await usuario.click(within(painel).getByRole('button', { name: 'Encerrar' }))
        const confirmacao = await screen.findByRole('dialog', { name: 'Encerrar a recorrência?' })
        await usuario.click(within(confirmacao).getByRole('button', { name: 'Encerrar recorrência' }))
        expect(await screen.findByText('Recorrência encerrada.')).toBeInTheDocument()
        expect(chamadas.find((c) => c.metodo === 'DELETE')?.ifMatch).toBe('"5"')
        expect(await within(painel).findByText('Encerrada: não gera mais tarefas.')).toBeInTheDocument()
        expect(within(painel).queryByRole('button', { name: 'Editar' })).not.toBeInTheDocument()
    })

    it('quem só vê não cria nem pausa', async () => {
        app(['recorrencia.ver'])
        await abrir(`/recorrencias/${R}`)
        const painel = await screen.findByRole('complementary', { name: 'Fechamento mensal' })
        expect(screen.queryByRole('button', { name: 'Nova recorrência' })).not.toBeInTheDocument()
        expect(within(painel).queryByRole('button', { name: 'Pausar' })).not.toBeInTheDocument()
    })
})

const porEtiqueta = (mudancas: Record<string, unknown> = {}) =>
    recorrencia({
        tipoAlvo: 'ETIQUETA',
        clienteId: null,
        clienteNome: null,
        etiqueta: 'condomínio',
        quantidadeClientes: 2,
        contratoId: null,
        tipoContrato: 'MENSAL_FIXO',
        ...mudancas,
    })

const ALVO = {
    quantidade: 2,
    itens: [
        {
            cliente: { id: 'c2', nome: 'Condomínio Aurora' },
            temContrato: true,
            contrato: { id: 'k2', tipo: 'MENSAL_FIXO', inicio: '2026-01-01', fim: null },
            responsavel: { id: 'u2', nome: 'Bruno Lima' },
        },
        {
            cliente: { id: 'c3', nome: 'Condomínio Bela Vista' },
            temContrato: false,
            contrato: null,
            responsavel: { id: 'u1', nome: 'Ana Prado' },
        },
    ],
}

describe('recorrência por etiqueta (F18h)', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    it('nova recorrência: escolhe o alvo, sugere as etiquetas em uso, pede o tipo de contrato e explica o responsável (F18-60)', async () => {
        const chamadas = app(GESTAO, {
            'GET /api/v1/clientes/etiquetas': () => json(['condomínio', 'academia']),
            'GET /api/v1/recorrencias/alvo': () => json(ALVO),
            'POST /api/v1/recorrencias/previa': () => json(['2026-10-31']),
            'POST /api/v1/recorrencias': () => json(porEtiqueta(), 201),
        })
        const roteador = await abrir('/recorrencias?nova=1')
        const janela = await screen.findByRole('dialog', { name: 'Nova recorrência' })
        const usuario = userEvent.setup()
        const alvo = within(janela).getByRole('radiogroup', { name: 'Para quem' })
        expect(within(alvo).getByRole('radio', { name: 'Um cliente' })).toBeChecked()
        expect(within(janela).getByRole('combobox', { name: 'Cliente' })).toBeInTheDocument()

        await usuario.click(within(alvo).getByRole('radio', { name: 'Clientes com uma etiqueta' }))
        expect(within(janela).queryByRole('combobox', { name: 'Cliente' })).not.toBeInTheDocument()
        expect(within(janela).queryByRole('combobox', { name: 'Contrato' })).not.toBeInTheDocument()
        expect(within(janela).getByRole('combobox', { name: 'Tipo de contrato' })).toBeInTheDocument()
        expect(
            within(janela).getByText(
                'Cada tarefa fica com o responsável do cliente; o cliente sem responsável fica com esta pessoa.',
            ),
        ).toBeInTheDocument()

        await usuario.type(within(janela).getByRole('combobox', { name: 'Etiqueta' }), 'cond')
        await usuario.click(await screen.findByRole('option', { name: 'condomínio' }))
        expect(screen.queryByRole('option', { name: 'academia' })).not.toBeInTheDocument()
        expect(within(janela).getByRole('combobox', { name: 'Etiqueta' })).toHaveValue('condomínio')

        await usuario.click(within(janela).getByRole('combobox', { name: 'Tipo de contrato' }))
        await usuario.click(await screen.findByRole('option', { name: 'Mensal fixo' }))
        await usuario.type(within(janela).getByRole('textbox', { name: /Título/ }), 'Balancete')
        await usuario.click(within(janela).getByRole('button', { name: 'Criar recorrência' }))

        await vi.waitFor(() => expect(roteador.state.location.pathname).toBe(`/recorrencias/${R}`))
        expect(chamadas.find((c) => c.metodo === 'POST' && c.caminho === '/api/v1/recorrencias')?.corpo).toEqual({
            etiqueta: 'condomínio',
            tipoContrato: 'MENSAL_FIXO',
            modelo: {
                titulo: 'Balancete',
                descricao: null,
                responsavelId: null,
                estimativaMinutos: null,
                visivelCliente: false,
                checklist: null,
            },
            regra: expect.objectContaining({ periodicidade: 'MENSAL', antecedenciaDias: 3 }) as unknown,
        })
    })

    it('mostra quantos clientes ativos estão no alvo depois da digitação e abre a lista deles (F18-61)', async () => {
        const chamadas = app(GESTAO, {
            'GET /api/v1/clientes/etiquetas': () => json([]),
            'GET /api/v1/recorrencias/alvo': (_, url) =>
                url.searchParams.get('etiqueta') === 'nada'
                    ? json({ quantidade: 0, itens: [] })
                    : url.searchParams.get('etiqueta') === 'ruim'
                      ? json(
                            {
                                status: 400,
                                title: 'Dados inválidos',
                                errors: { etiqueta: ['Etiqueta recusada.'] },
                            },
                            400,
                        )
                      : json(ALVO),
            'POST /api/v1/recorrencias/previa': () => json(['2026-10-31']),
        })
        await abrir('/recorrencias?nova=1')
        const janela = await screen.findByRole('dialog', { name: 'Nova recorrência' })
        const usuario = userEvent.setup()
        await usuario.click(within(janela).getByRole('radio', { name: 'Clientes com uma etiqueta' }))
        const previa = within(janela).getByRole('region', { name: 'Clientes no alvo hoje' })
        expect(
            within(previa).getByText('Digite a etiqueta para ver quantos clientes ativos a têm.'),
        ).toBeInTheDocument()

        await usuario.type(within(janela).getByRole('combobox', { name: 'Etiqueta' }), '  condomínio ')
        expect(await within(previa).findByText('2 clientes ativos têm esta etiqueta hoje.')).toBeInTheDocument()
        const pedidos = chamadas.filter((c) => c.caminho === '/api/v1/recorrencias/alvo')
        // A espera depois da digitação: uma consulta só, com a etiqueta inteira e aparada.
        expect(pedidos).toHaveLength(1)
        expect(pedidos[0]?.consulta.get('etiqueta')).toBe('condomínio')
        expect(pedidos[0]?.consulta.has('tipoContrato')).toBe(false)

        const abrirLista = within(previa).getByRole('button', { name: 'Ver os clientes' })
        expect(abrirLista).toHaveAttribute('aria-expanded', 'false')
        await usuario.click(abrirLista)
        const lista = within(previa).getByRole('list', { name: 'Clientes no alvo' })
        const linhas = within(lista).getAllByRole('listitem')
        expect(linhas).toHaveLength(2)
        expect(linhas[0]).toHaveTextContent('Condomínio Aurora')
        expect(linhas[0]).toHaveTextContent('Mensal fixo desde 01/01')
        expect(linhas[0]).toHaveTextContent('Bruno Lima')
        expect(linhas[1]).toHaveTextContent('Condomínio Bela Vista')
        expect(linhas[1]).toHaveTextContent('Horas avulsas')

        // O tipo de contrato e o responsável vão na prévia: o contrato e o responsável de cada um dependem deles.
        await usuario.click(within(janela).getByRole('combobox', { name: 'Tipo de contrato' }))
        await usuario.click(await screen.findByRole('option', { name: 'Banco de horas' }))
        await vi.waitFor(() =>
            expect(
                chamadas.some(
                    (c) =>
                        c.caminho === '/api/v1/recorrencias/alvo' && c.consulta.get('tipoContrato') === 'BANCO_HORAS',
                ),
            ).toBe(true),
        )

        const campo = within(janela).getByRole('combobox', { name: 'Etiqueta' })
        await usuario.clear(campo)
        await usuario.type(campo, 'nada')
        expect(await within(previa).findByText(/Nenhum cliente ativo tem esta etiqueta hoje/)).toBeInTheDocument()

        // O erro de campo da prévia sai no campo da etiqueta.
        await usuario.clear(campo)
        await usuario.type(campo, 'ruim')
        expect(await within(janela).findByText('Etiqueta recusada.')).toBeInTheDocument()
        expect(campo).toHaveAttribute('aria-invalid', 'true')

        // O campo corta nos 30 caracteres da etiqueta do cliente; a API confere de novo.
        await usuario.clear(campo)
        await usuario.type(campo, 'x'.repeat(31))
        expect(campo).toHaveValue('x'.repeat(30))
    })

    it('sem cliente.ver digita a etiqueta sem sugestões e o resto funciona (F18-62)', async () => {
        const chamadas = app(['recorrencia.ver', 'recorrencia.gerenciar'], {
            'GET /api/v1/recorrencias/alvo': () => json(ALVO),
            'POST /api/v1/recorrencias/previa': () => json(['2026-10-31']),
            'POST /api/v1/recorrencias': () => json(porEtiqueta(), 201),
        })
        const roteador = await abrir('/recorrencias?nova=1')
        const janela = await screen.findByRole('dialog', { name: 'Nova recorrência' })
        const usuario = userEvent.setup()
        await usuario.click(within(janela).getByRole('radio', { name: 'Clientes com uma etiqueta' }))
        expect(within(janela).queryByRole('combobox', { name: 'Etiqueta' })).not.toBeInTheDocument()
        await usuario.type(within(janela).getByRole('textbox', { name: /Título/ }), 'Balancete')
        await usuario.click(within(janela).getByRole('button', { name: 'Criar recorrência' }))
        expect(await within(janela).findByText('Digite a etiqueta.')).toBeInTheDocument()
        expect(chamadas.some((c) => c.metodo === 'POST' && c.caminho === '/api/v1/recorrencias')).toBe(false)

        await usuario.type(within(janela).getByRole('textbox', { name: 'Etiqueta' }), 'condomínio')
        expect(within(janela).queryByText('Digite a etiqueta.')).not.toBeInTheDocument()
        expect(await within(janela).findByText('2 clientes ativos têm esta etiqueta hoje.')).toBeInTheDocument()
        await usuario.click(within(janela).getByRole('button', { name: 'Criar recorrência' }))

        await vi.waitFor(() => expect(roteador.state.location.pathname).toBe(`/recorrencias/${R}`))
        expect(chamadas.some((c) => c.caminho === '/api/v1/clientes/etiquetas')).toBe(false)
        expect(chamadas.find((c) => c.metodo === 'POST' && c.caminho === '/api/v1/recorrencias')?.corpo).toMatchObject({
            etiqueta: 'condomínio',
            tipoContrato: null,
        })
    })

    it('editar a por etiqueta mostra o alvo como texto e edita a etiqueta, o tipo e o modelo, com os erros no campo (F18-63)', async () => {
        let tentativa = 0
        const chamadas = app(GESTAO, {
            [`GET /api/v1/recorrencias/${R}`]: () => json(porEtiqueta()),
            'GET /api/v1/clientes/etiquetas': () => json(['condomínio', 'condomínio sul']),
            'GET /api/v1/recorrencias/alvo': () => json(ALVO),
            'POST /api/v1/recorrencias/previa': () => json(['2026-10-31']),
            [`PATCH /api/v1/recorrencias/${R}`]: () =>
                ++tentativa === 1
                    ? json(
                          {
                              status: 400,
                              title: 'Dados inválidos',
                              errors: {
                                  etiqueta: ['A etiqueta tem no máximo 30 caracteres.'],
                                  contratoId: ['Na recorrência por etiqueta, escolha o tipo de contrato.'],
                                  alvo: ['O tipo do alvo não muda depois de criada.'],
                              },
                          },
                          400,
                      )
                    : json(porEtiqueta({ etiqueta: 'condomínio sul', tipoContrato: 'BANCO_HORAS', versao: '5' })),
        })
        await abrir(`/recorrencias/${R}`)
        const painel = await screen.findByRole('complementary', { name: 'Fechamento mensal' })
        const usuario = userEvent.setup()
        await usuario.click(within(painel).getByRole('button', { name: 'Editar' }))
        const janela = await screen.findByRole('dialog', { name: 'Editar recorrência' })

        expect(within(janela).getByText(/^Para os clientes com uma etiqueta\./)).toBeInTheDocument()
        expect(within(janela).queryByRole('radiogroup', { name: 'Para quem' })).not.toBeInTheDocument()
        expect(within(janela).queryByRole('radio', { name: 'Um cliente' })).not.toBeInTheDocument()
        expect(within(janela).queryByRole('combobox', { name: 'Cliente' })).not.toBeInTheDocument()
        const etiqueta = within(janela).getByRole('combobox', { name: 'Etiqueta' })
        expect(etiqueta).toHaveValue('condomínio')
        expect(within(janela).getByRole('combobox', { name: 'Tipo de contrato' })).toHaveValue('Mensal fixo')
        expect(await within(janela).findByText('2 clientes ativos têm esta etiqueta hoje.')).toBeInTheDocument()

        await usuario.type(etiqueta, ' sul')
        // Esc fecha as sugestões e guarda o texto digitado.
        await usuario.keyboard('{Escape}')
        expect(etiqueta).toHaveValue('condomínio sul')
        const titulo = within(janela).getByRole('textbox', { name: /Título/ })
        await usuario.clear(titulo)
        await usuario.type(titulo, 'Balancete')

        await usuario.click(within(janela).getByRole('button', { name: 'Salvar' }))
        expect(await within(janela).findByText('A etiqueta tem no máximo 30 caracteres.')).toBeInTheDocument()
        expect(within(janela).getByText('Na recorrência por etiqueta, escolha o tipo de contrato.')).toBeInTheDocument()
        expect(within(janela).getByText('O tipo do alvo não muda depois de criada.')).toBeInTheDocument()

        // Trocar o tipo tira o erro do campo, como nos outros formulários.
        await usuario.click(within(janela).getByRole('combobox', { name: 'Tipo de contrato' }))
        await usuario.click(await screen.findByRole('option', { name: 'Banco de horas' }))

        await usuario.click(within(janela).getByRole('button', { name: 'Salvar' }))
        expect(await screen.findByText('Recorrência atualizada. Vale para as próximas tarefas.')).toBeInTheDocument()
        const edicao = chamadas.filter((c) => c.metodo === 'PATCH').at(-1)
        expect(edicao?.ifMatch).toBe('"4"')
        expect(edicao?.corpo).toEqual({
            etiqueta: 'condomínio sul',
            tipoContrato: 'BANCO_HORAS',
            modelo: expect.objectContaining({ titulo: 'Balancete', responsavelId: 'u1' }) as unknown,
            regra: { periodicidade: 'MENSAL', diaReferencia: 31, antecedenciaDias: 3, inicio: '2026-10-01', fim: null },
        })
    })
})

describe('erros do alvo da recorrência por etiqueta (F18h)', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    const DESCRICAO = /^Vale para cada cliente ativo com esta etiqueta/

    it('Formulario_ErroDoEnvioNaEtiqueta_AnunciaOAlvoLigaOErroAoCampoELimpaAoMudar', async () => {
        app(GESTAO, {
            [`GET /api/v1/recorrencias/${R}`]: () => json(porEtiqueta()),
            'GET /api/v1/clientes/etiquetas': () => json(['condomínio']),
            'GET /api/v1/recorrencias/alvo': () => json(ALVO),
            'POST /api/v1/recorrencias/previa': () => json(['2026-10-31']),
            [`PATCH /api/v1/recorrencias/${R}`]: () =>
                json(
                    {
                        status: 400,
                        title: 'Dados inválidos',
                        errors: {
                            etiqueta: ['Etiqueta recusada no envio.'],
                            alvo: ['O tipo do alvo não muda depois de criada.'],
                        },
                    },
                    400,
                ),
        })
        await abrir(`/recorrencias/${R}`)
        const painel = await screen.findByRole('complementary', { name: 'Fechamento mensal' })
        const usuario = userEvent.setup()
        await usuario.click(within(painel).getByRole('button', { name: 'Editar' }))
        const janela = await screen.findByRole('dialog', { name: 'Editar recorrência' })
        const etiqueta = within(janela).getByRole('combobox', { name: 'Etiqueta' })
        expect(etiqueta).toHaveAccessibleDescription(DESCRICAO)

        await usuario.click(within(janela).getByRole('button', { name: 'Salvar' }))
        // O erro do alvo é anunciado; o da etiqueta fica no aria-describedby do campo, com a descrição.
        expect(await within(janela).findByRole('alert')).toHaveTextContent('O tipo do alvo não muda depois de criada.')
        expect(etiqueta).toHaveAttribute('aria-invalid', 'true')
        expect(etiqueta).toHaveAccessibleDescription(/Vale para cada cliente.*Etiqueta recusada no envio\./)

        // Mudar a etiqueta tira o erro do envio dela, como nos outros campos; o dos outros continua.
        await usuario.type(etiqueta, ' sul')
        expect(within(janela).queryByText('Etiqueta recusada no envio.')).not.toBeInTheDocument()
        expect(etiqueta).not.toHaveAttribute('aria-invalid')
        expect(etiqueta).toHaveAccessibleDescription(DESCRICAO)
        expect(within(janela).getByRole('alert')).toHaveTextContent('O tipo do alvo não muda depois de criada.')

        // O envio seguinte não fica travado e mostra o erro de novo.
        await usuario.click(within(janela).getByRole('button', { name: 'Salvar' }))
        expect(await within(janela).findByText('Etiqueta recusada no envio.')).toBeInTheDocument()
    })

    it('Formulario_SemClienteVerEtiquetaVazia_LigaODescricaoEOErroAoCampoDeTexto', async () => {
        app(['recorrencia.ver', 'recorrencia.gerenciar'], {
            'GET /api/v1/recorrencias/alvo': () => json(ALVO),
            'POST /api/v1/recorrencias/previa': () => json(['2026-10-31']),
        })
        await abrir('/recorrencias?nova=1')
        const janela = await screen.findByRole('dialog', { name: 'Nova recorrência' })
        const usuario = userEvent.setup()
        await usuario.click(within(janela).getByRole('radio', { name: 'Clientes com uma etiqueta' }))
        const etiqueta = within(janela).getByRole('textbox', { name: 'Etiqueta' })
        expect(etiqueta).toHaveAccessibleDescription(DESCRICAO)

        await usuario.type(within(janela).getByRole('textbox', { name: /Título/ }), 'Balancete')
        await usuario.click(within(janela).getByRole('button', { name: 'Criar recorrência' }))
        expect(await within(janela).findByText('Digite a etiqueta.')).toBeInTheDocument()
        expect(etiqueta).toHaveAttribute('aria-invalid', 'true')
        expect(etiqueta).toHaveAccessibleDescription(/Vale para cada cliente.*Digite a etiqueta\./)
    })
})

describe('recorrência por etiqueta na empresa só leitura (F18h)', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    it('Formulario_EmpresaVencida_SoOEnvioFicaIndisponivelEEscolherDigitarEAbrirAListaFuncionam', async () => {
        const chamadas = servidor({
            '/api/v1/auth/refresh': () =>
                json({ accessToken: 'a', expiraEm: new Date(Date.now() + 3_600_000).toISOString() }),
            '/api/v1/auth/eu': () =>
                json({
                    ...perfil,
                    permissoes: GESTAO,
                    tenant: {
                        ...perfil.tenant,
                        situacao: 'VENCIDA',
                        fimDoTeste: '2026-11-09T15:00:00Z',
                        somenteLeituraDesde: '2026-11-10T09:00:00Z',
                        expurgoPrevistoEm: '2026-12-10T09:00:00Z',
                    },
                }),
            '/api/v1/notificacoes': () => json({ itens: [], pagina: 1, tamanhoPagina: 10, total: 0, naoLidas: 0 }),
            'GET /api/v1/equipe': () => json([{ id: 'u1', nome: 'Ana Prado' }]),
            'GET /api/v1/clientes/etiquetas': () => json(['condomínio']),
            'GET /api/v1/recorrencias/alvo': () => json(ALVO),
            'POST /api/v1/recorrencias/previa': () => json(['2026-10-31']),
        })
        await abrir('/recorrencias?nova=1')
        const janela = await screen.findByRole('dialog', { name: 'Nova recorrência' })
        const usuario = userEvent.setup()
        await usuario.click(within(janela).getByRole('radio', { name: 'Clientes com uma etiqueta' }))
        await usuario.type(within(janela).getByRole('combobox', { name: 'Etiqueta' }), 'condomínio')
        await usuario.keyboard('{Escape}')
        await usuario.type(within(janela).getByRole('textbox', { name: /Título/ }), 'Balancete')
        const previa = within(janela).getByRole('region', { name: 'Clientes no alvo hoje' })
        expect(await within(previa).findByText('2 clientes ativos têm esta etiqueta hoje.')).toBeInTheDocument()
        await usuario.click(within(previa).getByRole('button', { name: 'Ver os clientes' }))
        expect(within(previa).getByRole('list', { name: 'Clientes no alvo' })).toBeInTheDocument()

        const criar = within(janela).getByRole('button', { name: 'Criar recorrência' })
        expect(criar).toBeDisabled()
        await usuario.click(criar)
        expect(chamadas.some((c) => c.metodo === 'POST' && c.caminho === '/api/v1/recorrencias')).toBe(false)
    })
})

const HISTORICO = [
    {
        tarefaId: 't2',
        dataReferencia: '2026-10-31',
        titulo: 'Fechamento mensal',
        status: 'A_FAZER',
        cliente: { id: 'c2', nome: 'Condomínio Aurora' },
    },
    {
        tarefaId: 't3',
        dataReferencia: '2026-10-31',
        titulo: 'Fechamento mensal',
        status: 'FAZENDO',
        cliente: { id: 'c3', nome: 'Condomínio Bela Vista' },
    },
    {
        tarefaId: 't1',
        dataReferencia: '2026-09-30',
        titulo: 'Fechamento mensal',
        status: 'CONCLUIDA',
        cliente: { id: 'c9', nome: 'Condomínio Antigo' },
    },
]

/** Detalhe da por etiqueta com os clientes no alvo e o histórico (filtrado pelo `clienteId` da consulta). */
const rotasDoDetalhe = (mudancas: Record<string, unknown> = {}, alvo: unknown = ALVO): Rotas => ({
    [`GET /api/v1/recorrencias/${R}`]: () => json(porEtiqueta(mudancas)),
    [`GET /api/v1/recorrencias/${R}/clientes`]: () => json(alvo),
    [`GET /api/v1/recorrencias/${R}/tarefas`]: (_, url) => {
        const cliente = url.searchParams.get('clienteId')
        return pagina(cliente ? HISTORICO.filter((t) => t.cliente.id === cliente) : HISTORICO)
    },
})

const TUDO = ['recorrencia.ver', 'recorrencia.gerenciar', 'cliente.ver', 'contrato.ver', 'tarefa.ver']

describe('detalhe, lista e encerrar da recorrência por etiqueta (F18i)', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    it('detalhe mostra a etiqueta, o tipo de contrato, as próximas datas e os clientes no alvo com contrato, responsável e ficha (F18-64)', async () => {
        const chamadas = app(TUDO, rotasDoDetalhe())
        await abrir(`/recorrencias/${R}`)
        const painel = await screen.findByRole('complementary', { name: 'Fechamento mensal' })
        expect(within(painel).getByText('Clientes com a etiqueta "condomínio"')).toBeInTheDocument()
        expect(within(painel).getByText('Mensal fixo')).toBeInTheDocument()
        expect(within(painel).getByText('Cliente sem responsável: Ana Prado.')).toBeInTheDocument()
        expect(await within(painel).findByText(/30\/11/)).toBeInTheDocument()

        const alvo = within(painel).getByRole('region', { name: 'Clientes no alvo hoje' })
        expect(await within(alvo).findByText(/2 clientes ativos têm esta etiqueta hoje/)).toBeInTheDocument()
        const linhas = within(within(alvo).getByRole('list', { name: 'Clientes no alvo' })).getAllByRole('listitem')
        expect(linhas).toHaveLength(2)
        expect(within(linhas[0]!).getByRole('link', { name: 'Condomínio Aurora' })).toHaveAttribute(
            'href',
            '/clientes/c2',
        )
        expect(linhas[0]).toHaveTextContent('Mensal fixo desde 01/01')
        expect(linhas[0]).toHaveTextContent('Bruno Lima')
        expect(linhas[1]).toHaveTextContent('Condomínio Bela Vista')
        expect(linhas[1]).toHaveTextContent('Horas avulsas')
        expect(linhas[1]).toHaveTextContent('Ana Prado')
        // A por etiqueta não tem contrato próprio: não pede o contrato pelo id.
        expect(chamadas.some((c) => c.caminho.startsWith('/api/v1/contratos/'))).toBe(false)
    })

    it('sem contrato.ver o detalhe diz só se tem contrato do tipo, e sem cliente.ver não liga à ficha (F18-64, F18-75)', async () => {
        app(['recorrencia.ver', 'tarefa.ver'], {
            ...rotasDoDetalhe(
                {},
                {
                    quantidade: 2,
                    itens: [
                        { ...ALVO.itens[0], contrato: null },
                        { ...ALVO.itens[1], contrato: null },
                    ],
                },
            ),
        })
        await abrir(`/recorrencias/${R}`)
        const painel = await screen.findByRole('complementary', { name: 'Fechamento mensal' })
        const lista = await within(painel).findByRole('list', { name: 'Clientes no alvo' })
        const linhas = within(lista).getAllByRole('listitem')
        expect(linhas[0]).toHaveTextContent('Tem contrato do tipo')
        expect(linhas[0]).not.toHaveTextContent('desde')
        expect(linhas[1]).toHaveTextContent('Horas avulsas')
        expect(within(lista).queryByRole('link')).not.toBeInTheDocument()
        expect(within(lista).getByText('Condomínio Aurora')).toBeInTheDocument()
    })

    it('histórico mostra as ocorrências por data com cada cliente, a tarefa e a situação, e filtra por cliente (F18-64, F18-52)', async () => {
        const chamadas = app(TUDO, rotasDoDetalhe())
        await abrir(`/recorrencias/${R}`)
        const painel = await screen.findByRole('complementary', { name: 'Fechamento mensal' })
        const historico = within(painel).getByRole('region', { name: 'Tarefas geradas' })
        const ocorrencias = await within(historico).findByRole('list', { name: 'Ocorrências' })
        const datas = within(ocorrencias).getAllByRole('list')
        expect(datas.map((d) => d.getAttribute('aria-label'))).toEqual(['Tarefas de 31/10', 'Tarefas de 30/09'])
        const [aurora, belaVista] = within(datas[0]!).getAllByRole('listitem')
        expect(aurora).toHaveTextContent('Condomínio Aurora')
        expect(aurora).toHaveTextContent('A fazer')
        expect(within(aurora!).getByRole('link', { name: 'Fechamento mensal' })).toHaveAttribute('href', '/tarefas/t2')
        expect(belaVista).toHaveTextContent('Fazendo')
        // Quem perdeu a etiqueta continua no histórico.
        expect(datas[1]).toHaveTextContent('Condomínio Antigo')
        expect(datas[1]).toHaveTextContent('Concluída')

        const usuario = userEvent.setup()
        await usuario.click(within(historico).getByRole('combobox', { name: 'Cliente do histórico' }))
        await usuario.click(await screen.findByRole('option', { name: 'Condomínio Antigo' }))
        await vi.waitFor(() =>
            expect(
                chamadas.some(
                    (c) => c.caminho === `/api/v1/recorrencias/${R}/tarefas` && c.consulta.get('clienteId') === 'c9',
                ),
            ).toBe(true),
        )
        await vi.waitFor(() => expect(within(historico).queryByText('Condomínio Aurora')).not.toBeInTheDocument())
        expect(within(historico).getByText('Condomínio Antigo')).toBeInTheDocument()
    })

    it('filtrar o histórico por um ex-cliente mantém nas opções os outros clientes já vistos (F18-52)', async () => {
        const comOutroExCliente = [
            ...HISTORICO,
            {
                tarefaId: 't0',
                dataReferencia: '2026-08-31',
                titulo: 'Fechamento mensal',
                status: 'CONCLUIDA',
                cliente: { id: 'c8', nome: 'Condomínio Velho' },
            },
        ]
        app(TUDO, {
            ...rotasDoDetalhe(),
            [`GET /api/v1/recorrencias/${R}/tarefas`]: (_, url) => {
                const cliente = url.searchParams.get('clienteId')
                return pagina(cliente ? comOutroExCliente.filter((t) => t.cliente.id === cliente) : comOutroExCliente)
            },
        })
        await abrir(`/recorrencias/${R}`)
        const painel = await screen.findByRole('complementary', { name: 'Fechamento mensal' })
        const historico = within(painel).getByRole('region', { name: 'Tarefas geradas' })
        expect(await within(historico).findByText('Condomínio Velho')).toBeInTheDocument()

        const usuario = userEvent.setup()
        await usuario.click(within(historico).getByRole('combobox', { name: 'Cliente do histórico' }))
        await usuario.click(await screen.findByRole('option', { name: 'Condomínio Antigo' }))
        await vi.waitFor(() => expect(within(historico).queryByText('Condomínio Velho')).not.toBeInTheDocument())

        // O outro ex-cliente só aparece no histórico sem filtro, e continua nas opções.
        // Com o foco ainda no campo, a seta para baixo abre a lista inteira.
        within(historico).getByRole('combobox', { name: 'Cliente do histórico' }).focus()
        await usuario.keyboard('{ArrowDown}')
        const opcoes = (await screen.findAllByRole('option')).map((o) => o.textContent)
        expect(opcoes).toEqual(
            expect.arrayContaining([
                'Condomínio Antigo',
                'Condomínio Aurora',
                'Condomínio Bela Vista',
                'Condomínio Velho',
            ]),
        )
        await usuario.click(screen.getByRole('option', { name: 'Condomínio Velho' }))
        expect(await within(historico).findByText('Condomínio Velho')).toBeInTheDocument()
        expect(within(historico).queryByText('Condomínio Antigo', { selector: 'span' })).not.toBeInTheDocument()
    })

    it('com mais de 10 clientes no alvo o detalhe mostra 10 e o botão de ver todos abre e fecha a lista com aria-expanded (F18-64)', async () => {
        const muitos = Array.from({ length: 12 }, (_, i) => ({
            cliente: { id: `m${i + 1}`, nome: `Cliente ${String(i + 1).padStart(2, '0')}` },
            temContrato: false,
            contrato: null,
            responsavel: null,
        }))
        app(TUDO, rotasDoDetalhe({}, { quantidade: 12, itens: muitos }))
        await abrir(`/recorrencias/${R}`)
        const painel = await screen.findByRole('complementary', { name: 'Fechamento mensal' })
        const lista = await within(painel).findByRole('list', { name: 'Clientes no alvo' })
        expect(within(lista).getAllByRole('listitem')).toHaveLength(10)

        const alvo = within(painel).getByRole('region', { name: 'Clientes no alvo hoje' })
        const botao = within(alvo).getByRole('button', { name: 'Ver todos os 12' })
        expect(botao).toHaveAttribute('aria-expanded', 'false')
        expect(botao).toHaveAttribute('aria-controls', lista.id)

        const usuario = userEvent.setup()
        await usuario.click(botao)
        expect(within(lista).getAllByRole('listitem')).toHaveLength(12)
        const menos = within(alvo).getByRole('button', { name: 'Mostrar menos' })
        expect(menos).toHaveAttribute('aria-expanded', 'true')
        expect(menos).toHaveAttribute('aria-controls', lista.id)

        await usuario.click(menos)
        expect(within(lista).getAllByRole('listitem')).toHaveLength(10)
        expect(within(alvo).getByRole('button', { name: 'Ver todos os 12' })).toHaveAttribute('aria-expanded', 'false')
    })

    it('sem tarefa.ver o detalhe não pede nem mostra o histórico', async () => {
        const chamadas = app(['recorrencia.ver'], rotasDoDetalhe())
        await abrir(`/recorrencias/${R}`)
        const painel = await screen.findByRole('complementary', { name: 'Fechamento mensal' })
        expect(await within(painel).findByRole('list', { name: 'Clientes no alvo' })).toBeInTheDocument()
        expect(within(painel).queryByRole('region', { name: 'Tarefas geradas' })).not.toBeInTheDocument()
        expect(chamadas.some((c) => c.caminho.endsWith('/tarefas'))).toBe(false)
    })

    it('quem só vê vê tudo, sem editar, pausar, retomar nem encerrar (F18-65)', async () => {
        app(['recorrencia.ver', 'cliente.ver', 'tarefa.ver'], rotasDoDetalhe())
        await abrir(`/recorrencias/${R}`)
        const painel = await screen.findByRole('complementary', { name: 'Fechamento mensal' })
        expect(await within(painel).findByRole('list', { name: 'Clientes no alvo' })).toBeInTheDocument()
        expect(await within(painel).findByRole('list', { name: 'Ocorrências' })).toBeInTheDocument()
        expect(within(painel).getByText('Mensal fixo')).toBeInTheDocument()
        for (const botao of ['Editar', 'Pausar', 'Retomar', 'Encerrar'])
            expect(within(painel).queryByRole('button', { name: botao })).not.toBeInTheDocument()
        expect(screen.queryByRole('button', { name: 'Nova recorrência' })).not.toBeInTheDocument()
    })

    it('quem só vê a pausada também não tem retomar nem encerrar (F18-65)', async () => {
        app(['recorrencia.ver'], rotasDoDetalhe({ status: 'PAUSADA' }))
        await abrir(`/recorrencias/${R}`)
        const painel = await screen.findByRole('complementary', { name: 'Fechamento mensal' })
        expect(await within(painel).findByText('Datas se retomar hoje')).toBeInTheDocument()
        expect(within(painel).queryByRole('button', { name: 'Retomar' })).not.toBeInTheDocument()
        expect(within(painel).queryByRole('button', { name: 'Encerrar' })).not.toBeInTheDocument()
    })

    it('a confirmação de encerrar diz que nenhum cliente da etiqueta recebe mais tarefas e que as criadas continuam (F18-66)', async () => {
        const chamadas = app(TUDO, {
            ...rotasDoDetalhe(),
            [`DELETE /api/v1/recorrencias/${R}`]: () => new Response(null, { status: 204 }),
        })
        await abrir(`/recorrencias/${R}`)
        const painel = await screen.findByRole('complementary', { name: 'Fechamento mensal' })
        const usuario = userEvent.setup()
        await usuario.click(within(painel).getByRole('button', { name: 'Encerrar' }))
        const confirmacao = await screen.findByRole('dialog', { name: 'Encerrar a recorrência?' })
        expect(
            within(confirmacao).getByText(/nenhum cliente com a etiqueta "condomínio" recebe mais tarefas dela/),
        ).toBeInTheDocument()
        expect(within(confirmacao).getByText('As tarefas já criadas continuam como estão.')).toBeInTheDocument()
        await usuario.click(within(confirmacao).getByRole('button', { name: 'Encerrar recorrência' }))
        expect(await screen.findByText('Recorrência encerrada.')).toBeInTheDocument()
        expect(chamadas.find((c) => c.metodo === 'DELETE')?.ifMatch).toBe('"4"')
    })

    it('a por cliente continua com a confirmação de antes', async () => {
        app(GESTAO)
        await abrir(`/recorrencias/${R}`)
        const painel = await screen.findByRole('complementary', { name: 'Fechamento mensal' })
        await userEvent.setup().click(within(painel).getByRole('button', { name: 'Encerrar' }))
        const confirmacao = await screen.findByRole('dialog', { name: 'Encerrar a recorrência?' })
        expect(within(confirmacao).getByText(/Encerrada, ela não gera mais tarefas/)).toBeInTheDocument()
        expect(within(confirmacao).queryByText(/etiqueta/)).not.toBeInTheDocument()
        expect(within(painel).queryByRole('region', { name: 'Clientes no alvo hoje' })).not.toBeInTheDocument()
    })

    it('sem clientes no alvo, o detalhe e a lista avisam que nenhuma tarefa é gerada (F18-56)', async () => {
        app(TUDO, {
            ...rotasDoDetalhe({ etiqueta: 'condominio', quantidadeClientes: 0 }, { quantidade: 0, itens: [] }),
            [`GET /api/v1/recorrencias/${R}/tarefas`]: () => pagina([]),
            'GET /api/v1/recorrencias': () =>
                pagina([
                    {
                        id: R,
                        tipoAlvo: 'ETIQUETA',
                        clienteId: null,
                        clienteNome: null,
                        etiqueta: 'condominio',
                        quantidadeClientes: 0,
                        contratoId: null,
                        tipoContrato: null,
                        titulo: 'Fechamento mensal',
                        responsavelId: 'u1',
                        periodicidade: 'MENSAL',
                        proximaData: '2026-10-31',
                        status: 'ATIVA',
                    },
                ]),
        })
        await abrir(`/recorrencias/${R}`)
        const painel = await screen.findByRole('complementary', { name: 'Fechamento mensal' })
        const alvo = within(painel).getByRole('region', { name: 'Clientes no alvo hoje' })
        expect(
            await within(alvo).findByText(
                /Nenhum cliente ativo tem a etiqueta "condominio" hoje: assim, nenhuma tarefa é gerada/,
            ),
        ).toBeInTheDocument()
        expect(within(painel).getByText('Nenhuma tarefa gerada ainda.')).toBeInTheDocument()

        const linha = (await screen.findByRole('link', { name: 'Fechamento mensal' })).closest('tr')!
        expect(linha).toHaveTextContent('Etiqueta "condominio" · 0 clientes')
        expect(linha).toHaveTextContent('Nenhum cliente ativo tem a etiqueta: nenhuma tarefa é gerada.')
    })

    it('a lista mostra a etiqueta e a quantidade no lugar do cliente, e a encerrada sem alvo não avisa (F18-55, F18-56)', async () => {
        const item = {
            tipoAlvo: 'ETIQUETA',
            clienteId: null,
            clienteNome: null,
            contratoId: null,
            tipoContrato: 'MENSAL_FIXO',
            titulo: 'Balancete',
            responsavelId: 'u1',
            periodicidade: 'MENSAL',
            proximaData: '2026-10-31',
        }
        app(TUDO, {
            'GET /api/v1/recorrencias': () =>
                pagina([
                    { ...item, id: 'r1', etiqueta: 'condomínio', quantidadeClientes: 2, status: 'ATIVA' },
                    {
                        ...item,
                        id: 'r2',
                        titulo: 'Revisão antiga',
                        etiqueta: 'sumida',
                        quantidadeClientes: 0,
                        status: 'ENCERRADA',
                    },
                ]),
        })
        await abrir('/recorrencias?status=todas')
        const ativa = (await screen.findByRole('link', { name: 'Balancete' })).closest('tr')!
        expect(ativa).toHaveTextContent('Etiqueta "condomínio" · 2 clientes')
        expect(ativa).toHaveTextContent('O de cada cliente')
        expect(ativa).not.toHaveTextContent('Nenhum cliente ativo')
        const encerrada = screen.getByRole('link', { name: 'Revisão antiga' }).closest('tr')!
        expect(encerrada).toHaveTextContent('Etiqueta "sumida" · 0 clientes')
        expect(encerrada).not.toHaveTextContent('Nenhum cliente ativo')
    })

    it('os textos novos do detalhe, da lista, da confirmação, da ajuda e das Novidades não escrevem o nome do fornecedor (F18-67)', async () => {
        const semFornecedor = (texto: string | null) => {
            expect(texto).not.toContain(FORNECEDOR.nome)
            expect(texto).not.toContain(NOME_PADRAO_FORNECEDOR)
            expect(texto).not.toMatch(/\{\{.*fornecedor\}\}/)
        }
        app(TUDO, {
            ...rotasDoDetalhe({ quantidadeClientes: 0 }, { quantidade: 0, itens: [] }),
            'GET /api/v1/recorrencias': () =>
                pagina([
                    {
                        id: R,
                        tipoAlvo: 'ETIQUETA',
                        clienteId: null,
                        clienteNome: null,
                        etiqueta: 'condomínio',
                        quantidadeClientes: 0,
                        contratoId: null,
                        tipoContrato: 'MENSAL_FIXO',
                        titulo: 'Fechamento mensal',
                        responsavelId: 'u1',
                        periodicidade: 'MENSAL',
                        proximaData: '2026-10-31',
                        status: 'ATIVA',
                    },
                ]),
        })
        await abrir(`/recorrencias/${R}`)
        const painel = await screen.findByRole('complementary', { name: 'Fechamento mensal' })
        await within(painel).findByText(/nenhuma tarefa é gerada/)
        await within(painel).findByRole('list', { name: 'Ocorrências' })
        semFornecedor(painel.textContent)
        semFornecedor(screen.getByRole('grid', { name: 'Recorrências' }).textContent)

        await userEvent.setup().click(within(painel).getByRole('button', { name: 'Encerrar' }))
        semFornecedor((await screen.findByRole('dialog', { name: 'Encerrar a recorrência?' })).textContent)

        const ajuda = SECOES_AJUDA.find((s) => s.id === 'recorrencias')!
        semFornecedor(
            [
                ajuda.resumo,
                ...(ajuda.passos ?? []),
                ...(ajuda.dicas ?? []),
                ...(ajuda.imagens ?? []).map((i) => i.legenda),
            ].join(' '),
        )
        const nota = NOTAS.find((n) => n.titulo === 'Recorrência por etiqueta')!
        semFornecedor([nota.titulo, ...nota.itens].join(' '))
    })
})

describe('lista de recorrências na tabela (F19h)', () => {
    const PADARIA = '0199f0a0-0000-7000-8000-0000000000d1'
    const base = {
        contratoId: null,
        tipoContrato: null,
        responsavelId: 'u1',
        periodicidade: 'MENSAL',
        status: 'ATIVA',
    }
    const porCliente = {
        ...base,
        id: 'r1',
        tipoAlvo: 'CLIENTE',
        clienteId: PADARIA,
        clienteNome: 'Padaria Bom Grão',
        etiqueta: null,
        quantidadeClientes: null,
        titulo: 'Fechamento da padaria',
        proximaData: '2026-11-05',
    }
    const porEtiqueta = {
        ...base,
        id: 'r2',
        tipoAlvo: 'ETIQUETA',
        clienteId: null,
        clienteNome: null,
        etiqueta: 'Varejo',
        quantidadeClientes: 3,
        tipoContrato: 'MENSAL_FIXO',
        titulo: 'Balancete do varejo',
        proximaData: '2026-10-31',
    }
    const semAlvo = { ...porEtiqueta, id: 'r3', etiqueta: 'sumida', quantidadeClientes: 0, titulo: 'Revisão sem alvo' }
    const linha = (titulo: string) => screen.getByRole('link', { name: titulo }).closest('[role="row"]') as HTMLElement
    const ultimaLista = (chamadas: ReturnType<typeof app>) =>
        chamadas.filter((c) => c.caminho === '/api/v1/recorrencias').at(-1)!.consulta

    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    // Convenções §4 ("tabela de listagem"; pendência do F19i fechada no F19n): como o painel da fila (F19-51).
    it('PainelRecorrencia_EscDepoisDeOrdenarPeloCabecalho_FocoVoltaALinhaDaGrade', async () => {
        app(GESTAO)
        const roteador = await abrir(`/recorrencias/${R}`)
        const usuario = userEvent.setup()
        await screen.findByRole('complementary', { name: 'Fechamento mensal' })
        const grade = await screen.findByRole('grid', { name: 'Recorrências' })
        const linha = () => within(grade).getByRole('link', { name: 'Fechamento mensal' }).closest('[role="row"]')!

        await usuario.click(within(grade).getByRole('columnheader', { name: /^Próxima/ }))
        await vi.waitFor(() => expect(roteador.state.location.search).toEqual({ ordem: 'proximaData' }))
        await usuario.keyboard('{Escape}')

        await vi.waitFor(() => expect(roteador.state.location.pathname).toBe('/recorrencias'))
        expect(roteador.state.location.search).toEqual({ ordem: 'proximaData' })
        await vi.waitFor(() => expect(linha()).toHaveFocus())
        expect(grade).toContainElement(document.activeElement as HTMLElement)
    })

    // F19-58
    it('TelaRecorrencias_Tabela_OrdenaPorProximaFiltraClienteNaTarefaEAPorEtiquetaComoHoje', async () => {
        const chamadas = app(TUDO, {
            // A API aplica a regra de hoje: com o cliente, a por cliente dele e a por etiqueta que ele tem (read side §8f).
            'GET /api/v1/recorrencias': (_, url) =>
                pagina(
                    url.searchParams.get('clienteId') ? [porEtiqueta, porCliente] : [porEtiqueta, semAlvo, porCliente],
                ),
            'GET /api/v1/clientes': () => pagina([{ id: PADARIA, nome: 'Padaria Bom Grão' }]),
            [`GET /api/v1/clientes/${PADARIA}`]: () => json({ id: PADARIA, nome: 'Padaria Bom Grão', contatos: [] }),
        })
        const roteador = await abrir('/recorrencias')
        await screen.findByRole('grid', { name: 'Recorrências' })
        const cabecalho = (rotulo: string) => screen.getByRole('columnheader', { name: new RegExp(`^${rotulo}`) })
        const usuario = userEvent.setup()

        // Só Próxima ordena; a ordem padrão (situação, próxima) não marca coluna.
        expect(cabecalho('Próxima')).toHaveAttribute('aria-sort', 'none')
        for (const rotulo of ['Tarefa', 'Repete', 'Responsável', 'Status'])
            expect(cabecalho(rotulo)).not.toHaveAttribute('aria-sort')
        await usuario.click(cabecalho('Próxima'))
        await vi.waitFor(() => expect(ultimaLista(chamadas).get('ordem')).toBe('proximaData'))
        expect(roteador.state.location.search).toEqual({ ordem: 'proximaData' })

        // A por etiqueta mostra a etiqueta, a quantidade de clientes e o aviso de alvo vazio, como hoje.
        expect(linha('Balancete do varejo')).toHaveTextContent('Etiqueta "Varejo" · 3 clientes')
        expect(linha('Balancete do varejo')).toHaveTextContent('O de cada cliente')
        expect(linha('Revisão sem alvo')).toHaveTextContent(
            'Nenhum cliente ativo tem a etiqueta: nenhuma tarefa é gerada.',
        )
        expect(linha('Fechamento da padaria')).toHaveTextContent('Padaria Bom Grão')

        // O cliente filtra pelo cabeçalho de Tarefa, com a regra de hoje (vai à API como antes).
        await usuario.click(within(cabecalho('Tarefa')).getByRole('button', { name: 'Filtrar Tarefa por cliente' }))
        await usuario.type(await screen.findByRole('combobox', { name: 'Cliente' }), 'pada')
        await usuario.click(await screen.findByRole('option', { name: 'Padaria Bom Grão' }))
        await vi.waitFor(() => expect(ultimaLista(chamadas).get('clienteId')).toBe(PADARIA))
        expect(ultimaLista(chamadas).get('ordem')).toBe('proximaData')
        expect(ultimaLista(chamadas).get('status')).toBe('ATIVA')
        await vi.waitFor(() => expect(screen.queryByRole('link', { name: 'Revisão sem alvo' })).not.toBeInTheDocument())
        expect(screen.getByRole('link', { name: 'Balancete do varejo' })).toBeInTheDocument()
        expect(
            screen.getByRole('button', { name: 'Filtrar Tarefa por cliente, filtrado: Padaria Bom Grão' }),
        ).toBeInTheDocument()
    })
})
