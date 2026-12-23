import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { hojeNoFuso, segundaDaSemana, somarDias } from '@/shared/format/datas'
import { reiniciarParaTestes } from '@/shared/sessao/sessao'
import { abrir, comPerfil, json } from '@/testes/app'
import { conferirPainelDeCadaAba } from '@/testes/abas'
import type { Agenda, ItemAgenda } from './consultas'
import { alvoDoItem, colunasDaJanela, montarFaixas } from './LinhaDoTempo'

const seg = segundaDaSemana(hojeNoFuso('America/Sao_Paulo'))
const dia = (n: number) => somarDias(seg, n)
const item = (mudancas: Partial<ItemAgenda>): ItemAgenda => ({
    tipo: 'TAREFA',
    id: Math.random().toString(36).slice(2),
    titulo: 'Item',
    inicio: dia(1),
    fim: dia(1),
    situacao: 'NO_PRAZO',
    responsavel: null,
    cliente: null,
    ...mudancas,
})
const ANA = { id: 'u1', nome: 'Ana Prado' }
const RAFAEL = { id: 'u2', nome: 'Rafael Moura' }
const PADARIA = { id: 'c1', nome: 'Padaria Bom Grão' }
const agenda = (itens: ItemAgenda[]): Agenda => ({
    de: seg,
    ate: dia(13),
    hoje: dia(2),
    dias: Array.from({ length: 14 }, (_, i) => ({ data: dia(i), util: i % 7 < 5 && i !== 3, feriado: i === 3 })),
    equipe: [ANA, RAFAEL],
    itens,
})

const itens = [
    item({
        tipo: 'SOLICITACAO',
        titulo: 'Banner',
        numero: 128,
        situacao: 'EM_RISCO',
        responsavel: ANA,
        cliente: PADARIA,
    }),
    item({
        titulo: 'Arte do cardápio',
        inicio: dia(2),
        fim: dia(2),
        responsavel: RAFAEL,
        cliente: PADARIA,
        estimativaMinutos: 120,
    }),
    item({
        titulo: 'Revisão atrasada',
        inicio: somarDias(seg, -3),
        fim: somarDias(seg, -3),
        situacao: 'VENCIDO',
        responsavel: ANA,
    }),
    item({ tipo: 'PROJETO', titulo: 'Site novo', inicio: dia(1), fim: dia(8), cliente: PADARIA }),
    item({
        tipo: 'RECORRENCIA',
        titulo: 'Fechamento',
        inicio: dia(5),
        fim: dia(5),
        situacao: 'PREVISTO',
        responsavel: RAFAEL,
    }),
    item({
        tipo: 'CONTRATO',
        titulo: 'Contrato',
        marco: 'CONSUMO_ALTO',
        percentual: 86,
        situacao: 'EM_RISCO',
        cliente: PADARIA,
    }),
]

describe('agenda: linha do tempo', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    it('faixas por pessoa com projetos e contratos no topo; por cliente agrupa pelo cliente', () => {
        const porPessoa = montarFaixas(agenda(itens), 'pessoa')
        expect(porPessoa.map((f) => f.nome)).toEqual(['Projetos e contratos', 'Ana Prado', 'Rafael Moura'])
        expect(porPessoa[1]!.itens.map((i) => i.titulo)).toEqual(['Banner', 'Revisão atrasada'])
        const porCliente = montarFaixas(agenda(itens), 'cliente')
        expect(porCliente.map((f) => f.nome)).toEqual(['Padaria Bom Grão', 'Sem cliente'])
        expect(colunasDaJanela(agenda(itens))).toHaveLength(10)
    })

    it('mostra a janela com atrasados, feriado e links; navega e troca o agrupamento pelo endereço', async () => {
        const chamadas = comPerfil(['tarefa.ver', 'solicitacao.ver'], {
            'GET /api/v1/agenda': () => json(agenda(itens)),
            'GET /api/v1/capacidade': (_, url) =>
                json({
                    semana: url.searchParams.get('semana'),
                    ate: url.searchParams.get('semana'),
                    pessoas: [
                        {
                            pessoa: ANA,
                            capacidadeMinutos: 2400,
                            percentual: url.searchParams.get('semana') === seg ? 77 : 40,
                            carga: {
                                planejadoMinutos: 0,
                                tarefas: 0,
                                tarefasSemEstimativa: 0,
                                solicitacoes: 0,
                                porDia: [],
                            },
                        },
                    ],
                    semResponsavel: {
                        planejadoMinutos: 0,
                        tarefas: 0,
                        tarefasSemEstimativa: 0,
                        solicitacoes: 0,
                        porDia: [],
                    },
                }),
        })
        const roteador = await abrir('/agenda')
        const tabela = await screen.findByRole('table', { name: 'Linha do tempo' })
        const ana = within(tabela).getByRole('row', { name: 'Ana Prado' })
        expect(within(ana).getByText('77% · 40% da capacidade')).toBeInTheDocument()
        expect(within(ana).getByRole('link', { name: /#128 Banner/ })).toHaveAttribute(
            'href',
            expect.stringContaining('/solicitacoes/'),
        )
        expect(within(ana).getByRole('link', { name: /Revisão atrasada/ })).toBeInTheDocument()
        expect(within(tabela).getByRole('link', { name: /Site novo/ })).toHaveAttribute(
            'href',
            expect.stringContaining('/projetos/'),
        )
        expect(within(tabela).getByText('feriado')).toBeInTheDocument()
        // O cabeçalho do feriado tem fundo `bg-trilho`: texto em tinta, não `text-suave` (#359).
        const feriado = within(tabela).getByText('feriado').closest('[role="columnheader"]')
        expect(feriado).toHaveClass('bg-trilho', 'text-tinta/80')
        expect(feriado).not.toHaveClass('text-suave')
        expect(chamadas.find((c) => c.caminho === '/api/v1/agenda')?.consulta.get('ate')).toBe(dia(13))

        const usuario = userEvent.setup()
        await usuario.click(screen.getByRole('button', { name: 'Semana seguinte' }))
        await vi.waitFor(() => expect(roteador.state.location.search).toEqual({ inicio: dia(7) }))
        await usuario.click(screen.getByRole('radio', { name: 'Por cliente' }))
        await vi.waitFor(() => expect(roteador.state.location.search).toEqual({ inicio: dia(7), faixas: 'cliente' }))
        expect(
            await within(screen.getByRole('table', { name: 'Linha do tempo' })).findByRole('row', {
                name: 'Padaria Bom Grão',
            }),
        ).toBeInTheDocument()
        await usuario.click(screen.getByRole('button', { name: 'Hoje' }))
        await vi.waitFor(() => expect(roteador.state.location.search).toEqual({ faixas: 'cliente' }))
    })

    it('a lista por dia (celular) traz os atrasados primeiro e o dia de hoje marcado', async () => {
        comPerfil(['solicitacao.ver'], { 'GET /api/v1/agenda': () => json(agenda(itens)) })
        await abrir('/agenda')
        const lista = await screen.findByRole('list', { name: 'Agenda por dia' })
        const titulos = within(lista)
            .getAllByRole('heading')
            .map((h) => h.textContent)
        expect(titulos[0]).toBe('Atrasados')
        expect(titulos.some((t) => t?.includes('(hoje)'))).toBe(true)
    })

    it('ChipItem_ConcluidoOuPausado_SemOpacidadeNoChipEComMarcaVisivelDaSituacao', async () => {
        // #362: a opacidade no chip inteiro baixava o texto abaixo de 4,5:1; o estado passa a uma marca visível.
        const concluida = item({ titulo: 'Layout pronto', situacao: 'CONCLUIDO', responsavel: ANA })
        const pausada = item({
            tipo: 'SOLICITACAO',
            titulo: 'Esperando o cliente',
            numero: 77,
            situacao: 'PAUSADO',
            responsavel: ANA,
        })
        const noPrazo = item({ titulo: 'Em dia', responsavel: ANA })
        comPerfil(['solicitacao.ver'], { 'GET /api/v1/agenda': () => json(agenda([concluida, pausada, noPrazo])) })
        await abrir('/agenda')
        const lista = await screen.findByRole('list', { name: 'Agenda por dia' })

        const chipConcluido = within(lista).getByRole('link', { name: /Layout pronto/ })
        expect(chipConcluido.className).not.toMatch(/(^|\s)opacity-/)
        expect(chipConcluido).toHaveClass('border-verde', 'bg-superficie')
        const marcaConcluido = chipConcluido.querySelector('[data-marca-situacao="concluido"]')
        expect(marcaConcluido).toHaveTextContent('✓')
        expect(marcaConcluido).toHaveAttribute('aria-hidden', 'true')
        expect(chipConcluido).toHaveAccessibleName(/Layout pronto.*, concluído$/)

        const chipPausado = within(lista).getByRole('link', { name: /Esperando o cliente/ })
        expect(chipPausado.className).not.toMatch(/(^|\s)opacity-/)
        const marcaPausado = chipPausado.querySelector('[data-marca-situacao="pausado"]')
        expect(marcaPausado).toHaveTextContent('pausado ·')
        expect(marcaPausado).toHaveClass('text-suave', 'group-hover:text-tinta/80')
        expect(marcaPausado).toHaveAttribute('aria-hidden', 'true')
        expect(chipPausado).toHaveAccessibleName(/#77 Esperando o cliente.*, pausado$/)

        // O chip sem situação especial não ganha marca.
        const chipNoPrazo = within(lista).getByRole('link', { name: /Em dia/ })
        expect(chipNoPrazo.querySelector('[data-marca-situacao]')).toBeNull()
    })

    /** O chip pausado ou concluído com o sinal de estado, sem opacidade e com o `group` do próprio chip (#362). */
    const conferirChipPausado = (container: HTMLElement) => {
        const pausado = within(container).getByRole('link', { name: /Esperando o cliente.*, pausado$/ })
        conferirChipSemOpacidade(pausado)
        const marca = pausado.querySelector('[data-marca-situacao]')!
        expect(marca).toHaveTextContent('pausado ·')
        expect(marca).toHaveClass('text-suave', 'group-hover:text-tinta/80')
        expect(marca.closest('.group')).toBe(pausado)
        // A marca é texto corrido no começo do chip: não vira bloco nem quebra o `truncate`.
        expect(marca).not.toHaveClass('block')
        expect(pausado.firstElementChild).toBe(marca)
    }
    const conferirChipSemOpacidade = (chip: HTMLElement) => {
        expect(chip.className).not.toMatch(/(^|\s)opacity-/)
        expect(chip).toHaveClass('group', 'block', 'truncate', 'bg-superficie', 'hover:bg-trilho')
        // `group-hover:` responde a qualquer ancestral `.group`: só o chip pode ser um.
        expect(chip.parentElement!.closest('.group')).toBeNull()
    }
    // Como a API produz: pausado só em solicitação, concluído só em tarefa (no plano, a tarefa não é chip).
    const pausadoEmSolicitacao = () =>
        item({ tipo: 'SOLICITACAO', titulo: 'Esperando o cliente', numero: 77, situacao: 'PAUSADO', responsavel: ANA })
    const doEstado = () => [
        pausadoEmSolicitacao(),
        item({ tipo: 'TAREFA', titulo: 'Entregue ao cliente', situacao: 'CONCLUIDO', responsavel: ANA }),
    ]

    it('LinhaDoTempo_ChipConcluidoOuPausado_MarcaVisivelSemOpacidade', async () => {
        comPerfil(['tarefa.ver', 'solicitacao.ver'], { 'GET /api/v1/agenda': () => json(agenda(doEstado())) })
        await abrir('/agenda')
        const tabela = await screen.findByRole('table', { name: 'Linha do tempo' })
        conferirChipPausado(tabela)
        const concluido = within(tabela).getByRole('link', { name: /Entregue ao cliente.*, concluído$/ })
        conferirChipSemOpacidade(concluido)
        expect(concluido).toHaveClass('border-verde')
        expect(concluido.querySelector('[data-marca-situacao]')).toHaveTextContent('✓')
    })

    it('LinhaDoTempo_Legenda_ExplicaConcluidoEPausado', async () => {
        comPerfil(['tarefa.ver', 'solicitacao.ver'], { 'GET /api/v1/agenda': () => json(agenda(doEstado())) })
        await abrir('/agenda')
        await screen.findByRole('table', { name: 'Linha do tempo' })
        const legenda = screen.getByText(/^Borda vermelha:/)
        expect(legenda).toHaveTextContent(
            'Borda vermelha: vencido ou violado; âmbar: em risco; verde com ✓: concluído; tracejada: previsto (recorrência ou fim de contrato). “pausado” no começo: aguardando o cliente, com o prazo parado. Fim de semana aparece na sexta.',
        )
    })

    it('PlanoDaSemana_ChipPausado_MarcaVisivelSemOpacidade', async () => {
        comPerfil(['solicitacao.ver'], { 'GET /api/v1/agenda': () => json(agenda([pausadoEmSolicitacao()])) })
        await abrir('/agenda?vista=plano')
        conferirChipPausado(await screen.findByRole('table', { name: 'Plano da semana' }))
    })

    it.each([
        ['NO_PRAZO', ['border-linha'], ''],
        ['EM_RISCO', ['border-ambar'], ', em risco'],
        ['VIOLADO', ['border-vermelho'], ', violado'],
        ['VENCIDO', ['border-vermelho'], ', vencido'],
        ['PREVISTO', ['border-dashed', 'border-linha'], ', previsto'],
    ] as const)('ChipItem_Situacao%s_BordaENomeInalteradosSemMarca', async (situacao, bordas, fim) => {
        comPerfil(['solicitacao.ver'], {
            'GET /api/v1/agenda': () => json(agenda([item({ titulo: 'Qualquer', situacao })])),
        })
        await abrir('/agenda')
        const tabela = await screen.findByRole('table', { name: 'Linha do tempo' })
        const chip = within(tabela).getByRole('link', { name: /Qualquer/ })
        expect(chip).toHaveClass(...bordas)
        expect(chip.className).not.toMatch(/(^|\s)opacity-/)
        expect(chip.querySelector('[data-marca-situacao]')).toBeNull()
        expect(chip).toHaveAccessibleName(new RegExp(`^Qualquer\\s*· Tarefa${fim}$`))
    })

    it('plano da semana: "Mover para" troca a pessoa, manda o formulário inteiro e desfaz', async () => {
        const arte = itens[1]!
        const detalhe = {
            id: arte.id,
            titulo: 'Arte do cardápio',
            descricao: 'Três versões',
            prazo: dia(4),
            estimativaMinutos: 120,
            visivelCliente: true,
            planejadaPara: null,
            responsavel: RAFAEL,
            versao: '7',
        }
        const chamadas = comPerfil(['tarefa.ver', 'tarefa.editar', 'solicitacao.ver'], {
            'GET /api/v1/agenda': () => json(agenda(itens)),
            [`GET /api/v1/tarefas/${arte.id}`]: () => json(detalhe),
            [`PATCH /api/v1/tarefas/${arte.id}`]: (corpo) => json({ ...detalhe, ...(corpo as object) }),
        })
        const roteador = await abrir('/agenda')
        const usuario = userEvent.setup()
        await usuario.click(await screen.findByRole('tab', { name: 'Plano da semana' }))
        await vi.waitFor(() => expect(roteador.state.location.search).toEqual({ vista: 'plano' }))
        const plano = await screen.findByRole('table', { name: 'Plano da semana' })
        // A solicitação aparece, mas não se arrasta.
        expect(within(plano).getByRole('link', { name: /#128 Banner/ })).toBeInTheDocument()
        expect(within(plano).queryByRole('button', { name: 'Arrastar Banner' })).not.toBeInTheDocument()

        await usuario.click(within(plano).getByRole('button', { name: 'Mover Arte do cardápio' }))
        await usuario.click(await screen.findByRole('menuitem', { name: 'Ana Prado' }))
        expect(await screen.findByText(/"Arte do cardápio" planejada para .* \(Ana Prado\)\./)).toBeInTheDocument()
        const patch = chamadas.filter((c) => c.metodo === 'PATCH')
        expect(patch[0]).toMatchObject({
            ifMatch: '"7"',
            corpo: {
                titulo: 'Arte do cardápio',
                descricao: 'Três versões',
                prazo: dia(4),
                estimativaMinutos: 120,
                visivelCliente: true,
                planejadaPara: dia(2),
                responsavelId: 'u1',
            },
        })

        await usuario.click(screen.getByRole('button', { name: 'Desfazer' }))
        await vi.waitFor(() => expect(chamadas.filter((c) => c.metodo === 'PATCH')).toHaveLength(2))
        expect(chamadas.filter((c) => c.metodo === 'PATCH')[1]?.corpo).toMatchObject({
            planejadaPara: null,
            responsavelId: 'u2',
        })
    })

    it('PlanoDaSemana_ArrastarTarefaPeloTeclado_PlanejaNoDestino', async () => {
        const arte = itens[1]!
        const detalhe = { id: arte.id, titulo: arte.titulo, responsavel: RAFAEL, planejadaPara: null, versao: '7' }
        const chamadas = comPerfil(['tarefa.ver', 'tarefa.editar'], {
            'GET /api/v1/agenda': () => json(agenda([arte, ...doEstado()])),
            [`GET /api/v1/tarefas/${arte.id}`]: () => json(detalhe),
            [`PATCH /api/v1/tarefas/${arte.id}`]: (corpo) => json({ ...detalhe, ...(corpo as object) }),
        })
        await abrir('/agenda?vista=plano')
        const plano = await screen.findByRole('table', { name: 'Plano da semana' })
        const alca = await within(plano).findByRole('button', { name: 'Arrastar Arte do cardápio' })
        const usuario = userEvent.setup()
        alca.focus()
        await usuario.keyboard('{Enter}')
        // O foco vai para o primeiro destino; Enter solta lá.
        await vi.waitFor(() => expect(document.activeElement).not.toBe(alca))
        await usuario.keyboard('{Enter}')
        await vi.waitFor(() => expect(chamadas.filter((c) => c.metodo === 'PATCH')).toHaveLength(1))
        expect(chamadas.find((c) => c.metodo === 'PATCH')?.corpo).toMatchObject({
            planejadaPara: expect.stringMatching(/^\d{4}-\d{2}-\d{2}$/),
        })
    })

    // F19-94 (axe, `aria-valid-attr-value`): o painel da aba acompanha a aba escolhida.
    it('Abas_TrocarVistaEAgrupamento_AriaControlsComPainelEAgrupamentoComoEscolha', async () => {
        comPerfil(['tarefa.ver'], { 'GET /api/v1/agenda': () => json(agenda(itens)) })
        await abrir('/agenda')
        const usuario = userEvent.setup()
        await screen.findByRole('table', { name: 'Linha do tempo' })
        // "Agrupar por" não troca de conteúdo: é rádio, não aba sem painel.
        expect(screen.getByRole('radiogroup', { name: 'Agrupar por' })).toBeInTheDocument()
        expect(screen.queryByRole('tab', { name: 'Por cliente' })).not.toBeInTheDocument()
        await conferirPainelDeCadaAba(usuario, ['Plano da semana', 'Linha do tempo'])
    })

    it('plano da semana sem tarefa.editar: só leitura', async () => {
        comPerfil(['tarefa.ver'], { 'GET /api/v1/agenda': () => json(agenda(itens)) })
        await abrir('/agenda?vista=plano')
        const plano = await screen.findByRole('table', { name: 'Plano da semana' })
        expect(await within(plano).findByText('Arte do cardápio')).toBeInTheDocument()
        expect(within(plano).queryByRole('button', { name: /Arrastar|Mover/ })).not.toBeInTheDocument()
    })

    describe('recorrência por etiqueta (F18-58)', () => {
        const porEtiqueta = (mudancas: Partial<ItemAgenda> = {}) =>
            item({
                tipo: 'RECORRENCIA',
                id: 'r-etiqueta',
                titulo: 'Vistoria',
                inicio: dia(4),
                fim: dia(4),
                situacao: 'PREVISTO',
                etiqueta: 'condomínio',
                quantidadeClientes: 12,
                responsaveis: [ANA, RAFAEL],
                ...mudancas,
            })

        it('etiqueta e quantidade no lugar do cliente; uma faixa por pessoa responsável e uma por etiqueta', () => {
            expect(alvoDoItem(porEtiqueta())).toBe('Etiqueta condomínio · 12 clientes')
            expect(alvoDoItem(porEtiqueta({ quantidadeClientes: 1 }))).toBe('Etiqueta condomínio · 1 cliente')
            expect(alvoDoItem(porEtiqueta({ quantidadeClientes: 0 }))).toBe('Etiqueta condomínio · nenhum cliente')
            const porPessoa = montarFaixas(agenda([porEtiqueta()]), 'pessoa')
            expect(porPessoa.map((f) => [f.nome, f.itens.length])).toEqual([
                ['Ana Prado', 1],
                ['Rafael Moura', 1],
            ])
            const semNinguem = montarFaixas(agenda([porEtiqueta({ responsaveis: [] })]), 'pessoa')
            expect(semNinguem.find((f) => f.itens.length)?.nome).toBe('Sem responsável')
            const porCliente = montarFaixas(agenda([...itens, porEtiqueta()]), 'cliente')
            expect(porCliente.map((f) => f.nome)).toEqual([
                'Etiqueta condomínio · 12 clientes',
                'Padaria Bom Grão',
                'Sem cliente',
            ])
        })

        it('linha do tempo e plano da semana mostram a etiqueta e a quantidade na faixa de cada responsável', async () => {
            comPerfil(['recorrencia.ver', 'tarefa.ver'], {
                'GET /api/v1/agenda': () => json(agenda([porEtiqueta()])),
            })
            const roteador = await abrir('/agenda')
            const tabela = await screen.findByRole('table', { name: 'Linha do tempo' })
            for (const pessoa of ['Ana Prado', 'Rafael Moura']) {
                const faixa = within(tabela).getByRole('row', { name: pessoa })
                const chip = within(faixa).getByRole('link', { name: /Vistoria/ })
                expect(chip).toHaveTextContent('Etiqueta condomínio · 12 clientes')
                expect(chip).toHaveAttribute('href', expect.stringContaining('/recorrencias/r-etiqueta'))
            }
            // Na lista por dia o chip não mostra o alvo, mas o leitor de tela o ouve.
            const lista = screen.getByRole('list', { name: 'Agenda por dia' })
            expect(
                within(lista).getByRole('link', {
                    name: /^Vistoria\s*· Etiqueta condomínio · 12 clientes · Tarefa recorrente, previsto$/,
                }),
            ).toBeInTheDocument()

            await userEvent.setup().click(screen.getByRole('tab', { name: 'Plano da semana' }))
            await vi.waitFor(() => expect(roteador.state.location.search).toEqual({ vista: 'plano' }))
            const plano = await screen.findByRole('table', { name: 'Plano da semana' })
            const chips = within(plano).getAllByRole('link', { name: /Vistoria/ })
            expect(chips).toHaveLength(2)
            for (const chip of chips) expect(chip).toHaveTextContent('Etiqueta condomínio · 12 clientes')
        })

        it('etiqueta sem ninguém para responder cai em "Sem responsável" na linha do tempo e no plano da semana', async () => {
            comPerfil(['recorrencia.ver', 'tarefa.ver'], {
                'GET /api/v1/agenda': () => json(agenda([porEtiqueta({ quantidadeClientes: 0, responsaveis: [] })])),
            })
            const roteador = await abrir('/agenda')
            const tabela = await screen.findByRole('table', { name: 'Linha do tempo' })
            const faixa = within(tabela).getByRole('row', { name: 'Sem responsável' })
            expect(within(faixa).getByRole('link', { name: /Vistoria/ })).toHaveTextContent(
                'Etiqueta condomínio · nenhum cliente',
            )
            for (const pessoa of ['Ana Prado', 'Rafael Moura'])
                expect(
                    within(within(tabela).getByRole('row', { name: pessoa })).queryByRole('link', { name: /Vistoria/ }),
                ).toBeNull()

            await userEvent.setup().click(screen.getByRole('tab', { name: 'Plano da semana' }))
            await vi.waitFor(() => expect(roteador.state.location.search).toEqual({ vista: 'plano' }))
            const plano = await screen.findByRole('table', { name: 'Plano da semana' })
            expect(within(plano).getAllByRole('link', { name: /Vistoria/ })).toHaveLength(1)
        })

        it('agrupada por cliente, a etiqueta tem a própria faixa, com o mesmo texto do item', async () => {
            comPerfil(['recorrencia.ver', 'tarefa.ver'], {
                'GET /api/v1/agenda': () => json(agenda([porEtiqueta()])),
            })
            await abrir('/agenda?faixas=cliente')
            const tabela = await screen.findByRole('table', { name: 'Linha do tempo' })
            const faixa = within(tabela).getByRole('row', { name: 'Etiqueta condomínio · 12 clientes' })
            expect(within(faixa).getByRole('link', { name: /Vistoria/ })).toBeInTheDocument()
        })
    })
})
