import { act, screen, waitFor, within } from '@testing-library/react'
import userEvent, { type UserEvent } from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { fecharAvisos } from '@/shared/avisos/avisos'
import { reiniciarParaTestes } from '@/shared/sessao/sessao'
import { abrir, abrirComoNaProducao, comPerfil, json, perfil, type Rotas } from '@/testes/app'
import { euDoToken, outraAbaTrocaPara, OUTRA, textosDosAvisos, tokenDe } from '@/testes/trocaDeEmpresa'

const problema = (status: number, tipo: string, detail: string) =>
    json({ status, type: `https://acordu.app.br/erros/${tipo}`, title: 'Recusado', detail }, status)

const contato = (id: string, nome: string, ativo = true) => ({
    id,
    nome,
    email: `${id}@bomgrao.com`,
    telefone: '14999990000' as string | null,
    cargo: 'Gerente' as string | null,
    ativo,
    temConta: false,
    acessoPortal: null as unknown,
    anonimizadoEm: null as string | null,
})

/** 01h de 31/12 em UTC ainda é dia 30 em São Paulo. */
const comRotulo = (id: string, numero = 1) => ({
    ...contato(id, `Contato removido ${numero}`, false),
    email: '',
    telefone: null,
    cargo: null,
    anonimizadoEm: '2026-12-31T01:00:00Z',
})

const padaria = {
    id: 'c1',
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
    contatos: [contato('k1', 'José Antônio'), contato('k2', 'Pedro Lima', false)],
}
type Ficha = typeof padaria

const NADA = { solicitacoesEmAberto: 0, itensNaTriagem: 0, outrosCadastros: [] as unknown[] }
const ROTA = '/api/v1/clientes/c1/contatos/k1/anonimizacao'
const TUDO = ['cliente.ver', 'cliente.gerenciar', 'solicitacao.criar']

/** A ficha com o `atual` de agora, que cada teste troca quando o servidor muda. */
function app(ficha: Partial<Ficha> = {}, rotas: Rotas = {}, permissoes = TUDO) {
    const servidor = { atual: { ...padaria, ...ficha } as Ficha }
    const chamadas = comPerfil(permissoes, {
        'GET /api/v1/equipe': () => json([]),
        'GET /api/v1/clientes/etiquetas': () => json([]),
        'GET /api/v1/clientes': () => json({ itens: [], pagina: 1, tamanhoPagina: 50, total: 0 }),
        'GET /api/v1/triagem-email/resumo': () => json({ pendentes: 0 }),
        'GET /api/v1/clientes/c1': () => json(servidor.atual),
        [`GET ${ROTA}`]: () => json(NADA),
        [`POST ${ROTA}`]: () => {
            servidor.atual = { ...servidor.atual, versao: '2', contatos: [comRotulo('k1'), padaria.contatos[1]!] }
            return json(comRotulo('k1'))
        },
        ...rotas,
    })
    const de = (metodo: string, caminho = ROTA) => chamadas.filter((c) => c.metodo === metodo && c.caminho === caminho)
    return { servidor, gravacoes: () => de('POST'), previas: () => de('GET'), de }
}

const CONFERINDO = 'Conferindo as solicitações, a triagem e os outros cadastros…'

async function abrirJanela(usuario: UserEvent, nome = 'José Antônio') {
    await usuario.click(await screen.findByRole('button', { name: `Anonimizar ${nome}` }))
    return screen.findByRole('dialog', { name: `Anonimizar ${nome}?` })
}

const conferida = (janela: HTMLElement) =>
    waitFor(() => expect(within(janela).queryByText(CONFERINDO)).not.toBeInTheDocument())
const campo = (janela: HTMLElement) => within(janela).getByLabelText('Nome do contato')
const confirmar = (janela: HTMLElement) => within(janela).getByRole('button', { name: 'Anonimizar contato' })

/** Abre, espera a prévia e digita o nome: falta só confirmar. */
async function pronta(usuario: UserEvent) {
    const janela = await abrirJanela(usuario)
    await conferida(janela)
    await usuario.type(campo(janela), 'José Antônio')
    expect(confirmar(janela)).toBeEnabled()
    return janela
}

beforeEach(() => reiniciarParaTestes())
afterEach(() => {
    act(() => fecharAvisos())
    vi.unstubAllGlobals()
})

describe('ação Anonimizar na lista de contatos (F22-53, F22-59, F22-61)', () => {
    it.each([true, false])('Contatos_ClienteAtivo%s_AnonimizarNoAtivoENoInativo', async (ativo) => {
        app({ ativo, contatos: [...padaria.contatos, comRotulo('k3')] })
        await abrir('/clientes/c1?secao=contatos')
        expect(await screen.findByRole('button', { name: 'Anonimizar José Antônio' })).toBeEnabled()
        await userEvent.setup().click(screen.getByRole('button', { name: 'Ver contatos inativos (2)' }))
        expect(screen.getByRole('button', { name: 'Anonimizar Pedro Lima' })).toBeEnabled()
        expect(screen.queryByRole('button', { name: /Contato removido/ })).not.toBeInTheDocument()
        expect(Boolean(screen.queryByRole('button', { name: 'Editar José Antônio' }))).toBe(ativo)
    })

    it('Contatos_SemClienteGerenciar_SemAnonimizar', async () => {
        app({}, {}, ['cliente.ver', 'portal.gerenciar_acessos'])
        await abrir('/clientes/c1?secao=contatos')
        await userEvent.setup().click(await screen.findByRole('button', { name: 'Ver contatos inativos (1)' }))
        expect(screen.getByRole('button', { name: 'Convidar para o portal: José Antônio' })).toBeInTheDocument()
        expect(screen.queryByRole('button', { name: /^Anonimizar/ })).not.toBeInTheDocument()
    })

    it('Contatos_Anonimizado_RotuloEDataNoFusoDaEmpresaSemContatoNemAcao', async () => {
        app({ contatos: [comRotulo('k1', 3)] })
        await abrir('/clientes/c1?secao=contatos')
        await userEvent.setup().click(await screen.findByRole('button', { name: 'Ver contatos inativos (1)' }))
        const linha = screen.getByText('Contato removido 3 · Anonimizado em 30/12/2026').closest('li')!
        expect(linha).toHaveTextContent(/^Contato removido 3 · Anonimizado em 30\/12\/2026$/)
        expect(within(linha).queryByRole('button')).not.toBeInTheDocument()
        expect(within(linha).queryByRole('link')).not.toBeInTheDocument()
    })

    it.each(['VENCIDA', 'CANCELADA'])('Contatos_Empresa%s_AnonimizarDesabilitadoComAExplicacao', async (situacao) => {
        const tenant = { ...perfil.tenant, situacao, somenteLeituraDesde: '2026-12-20T09:00:00Z' }
        app({}, { '/api/v1/auth/eu': () => json({ ...perfil, permissoes: TUDO, tenant }) })
        await abrir('/clientes/c1?secao=contatos')
        const editar = await screen.findByRole('button', { name: 'Editar José Antônio' })
        const botao = screen.getByRole('button', { name: 'Anonimizar José Antônio' })
        expect(botao).toBeDisabled()
        expect(botao.getAttribute('aria-describedby')).toBe(editar.getAttribute('aria-describedby'))
        expect(botao).toHaveAccessibleDescription(/\S/)
        await userEvent.setup().click(screen.getByRole('button', { name: 'Ver contatos inativos (1)' }))
        expect(screen.getByRole('button', { name: 'Anonimizar Pedro Lima' })).toBeDisabled()
    })
})

describe('confirmação: textos e nome digitado (F22-54, F22-55)', () => {
    it('Janela_Aberta_DizOQueSaiEOQueFicaESemDizerSeAContaTemOutroUso', async () => {
        app({
            contatos: [
                { ...contato('k1', 'José Antônio'), temConta: true, acessoPortal: { situacao: 'ATIVO' } },
                padaria.contatos[1]!,
            ],
        })
        await abrir('/clientes/c1?secao=contatos')
        const janela = await abrirJanela(userEvent.setup())
        for (const trecho of [
            /Não tem volta/,
            /nome, o e-mail, o telefone e o cargo são apagados/,
            /“Contato removido” e um número/,
            /acesso ao portal e os links param de funcionar/,
            /conta dele no portal também é apagada, se não tiver outro uso/,
            /escrito nas solicitações e nas mensagens, os anexos e os dados do cliente/,
            /registro de auditoria, com o IP, fica por até 12 meses/,
            /cópias de segurança, por até 14 dias/,
        ])
            // É a descrição da janela: o leitor de tela a diz ao abrir (F22-62).
            expect(janela).toHaveAccessibleDescription(trecho)
        expect(janela).not.toHaveTextContent(/outra empresa|continua ativa|tem outro uso/i)
        expect(janela).toHaveFocus()
    })

    it.each([
        ['', false],
        ['   ', false],
        ['José', false],
        ['José Antônio Lima', false],
        ['José Antônio', true],
        ['  JOSE antonio ', true],
        ['jose\u0301  anto\u0302nio', true],
    ])('Janela_NomeDigitado"%s"_Libera%s', async (texto, libera) => {
        const { gravacoes } = app()
        await abrir('/clientes/c1?secao=contatos')
        const usuario = userEvent.setup()
        const janela = await abrirJanela(usuario)
        await conferida(janela)
        await usuario.click(campo(janela))
        if (texto) await usuario.paste(texto)
        expect(confirmar(janela).hasAttribute('disabled')).toBe(!libera)
        await usuario.keyboard('{Enter}')
        expect(gravacoes()).toHaveLength(libera ? 1 : 0)
    })

    it.each([
        ['Joana  D’Ávila', "joana d'avila"],
        ['\u202AMaria\u202C Luz', 'Maria Luz'],
    ])('Janela_Nome"%s"QueNaoSeDigitaIgual_AindaDaParaConfirmar', async (nome, texto) => {
        app({ contatos: [contato('k1', nome)] })
        await abrir('/clientes/c1?secao=contatos')
        const usuario = userEvent.setup()
        await usuario.click(await screen.findByRole('button', { name: /^Anonimizar/ }))
        const janela = await screen.findByRole('dialog')
        await conferida(janela)
        await usuario.type(campo(janela), texto)
        expect(confirmar(janela)).toBeEnabled()
    })
})

/** "^^" some na comparação (são sinais de acento): sem digitar nada, ainda assim não confirma. */
it('Janela_NomeQueSomeNaComparacao_SoLiberaComAlgoDigitado (F22-55)', async () => {
    const { gravacoes } = app({ contatos: [contato('k1', '^^')] })
    await abrir('/clientes/c1?secao=contatos')
    const usuario = userEvent.setup()
    const janela = await abrirJanela(usuario, '^^')
    await conferida(janela)
    expect(confirmar(janela)).toBeDisabled()
    await usuario.type(campo(janela), '   {Enter}')
    expect(confirmar(janela)).toBeDisabled()
    expect(gravacoes()).toHaveLength(0)
    await usuario.clear(campo(janela))
    await usuario.type(campo(janela), '^^')
    expect(confirmar(janela)).toBeEnabled()
})

describe('confirmação: a prévia (F22-56 a F22-58)', () => {
    const comPrevia = async (previa: object, permissoes = TUDO) => {
        app({}, { [`GET ${ROTA}`]: () => json({ ...NADA, ...previa }) }, permissoes)
        await abrir('/clientes/c1?secao=contatos')
        const janela = await abrirJanela(userEvent.setup())
        await conferida(janela)
        return janela
    }

    it.each([
        [1, /Ele é o contato de 1 solicitação em aberto\. .* deixa de receber os avisos dela/],
        [3, /Ele é o contato de 3 solicitações em aberto\. .* deixa de receber os avisos delas/],
    ])('Previa_%sSolicitacoesEmAberto_DizQuantasEOsAvisos', async (solicitacoesEmAberto, texto) => {
        const janela = await comPrevia({ solicitacoesEmAberto })
        expect(within(janela).getByRole('status')).toHaveTextContent(texto)
        expect(within(janela).getByRole('status')).not.toHaveTextContent(/triagem|mesmo e-mail/)
    })

    it.each([
        [1, /Há 1 e-mail na triagem mandado pelo endereço dele\..* por até 30 dias/],
        [2, /Há 2 e-mails na triagem mandados pelo endereço dele\..* por até 30 dias/],
    ])('Previa_%sItensNaTriagem_DizQuantosELevaATriagem', async (itensNaTriagem, texto) => {
        const janela = await comPrevia({ itensNaTriagem })
        expect(within(janela).getByRole('status')).toHaveTextContent(texto)
        expect(within(janela).getByRole('link', { name: 'Abrir a triagem' })).toHaveAttribute('href', '/triagem')
    })

    it('Previa_ItensNaTriagemSemSolicitacaoCriar_ContaSemOLink', async () => {
        const janela = await comPrevia({ itensNaTriagem: 2 }, ['cliente.ver', 'cliente.gerenciar'])
        expect(within(janela).getByRole('status')).toHaveTextContent(/Há 2 e-mails na triagem/)
        expect(within(janela).queryByRole('link')).not.toBeInTheDocument()
    })

    it('Previa_OutrosCadastros_DizEmQueClientesECadaUmAParte', async () => {
        const janela = await comPrevia({
            outrosCadastros: [
                { cliente: { id: 'c2', nome: 'Academia Vigor' }, ativo: true },
                { cliente: { id: 'c3', nome: 'Bar do Porto' }, ativo: false },
                { cliente: { id: 'c1', nome: 'Padaria Bom Grão' }, ativo: false },
            ],
        })
        const aviso = within(janela).getByRole('status')
        expect(aviso).toHaveTextContent(/outros 3 cadastros da sua empresa, que não mudam\. Anonimize cada um à parte/)
        expect(aviso).toHaveTextContent(/Bar do Porto \(contato inativo\)/)
        expect(aviso).toHaveTextContent(/neste mesmo cliente \(contato inativo\)/)
        expect(within(aviso).getByRole('link', { name: 'Academia Vigor' })).toHaveAttribute(
            'href',
            '/clientes/c2?secao=contatos',
        )
    })

    it('Previa_NadaEncontrado_DizQueConferiu', async () => {
        const janela = await comPrevia({})
        expect(within(janela).getByRole('status')).toHaveTextContent(
            'Ele não tem solicitação em aberto, e-mail na triagem nem outro cadastro na sua empresa com o mesmo e-mail.',
        )
    })

    it('Previa_AindaCarregando_NomeDigitadoNaoLibera', async () => {
        let soltar = () => {}
        const espera = new Promise<void>((r) => (soltar = r))
        const { gravacoes } = app(
            {},
            { [`GET ${ROTA}`]: async () => (await espera, json({ ...NADA, solicitacoesEmAberto: 2 })) },
        )
        await abrir('/clientes/c1?secao=contatos')
        const usuario = userEvent.setup()
        const janela = await abrirJanela(usuario)
        await usuario.type(campo(janela), 'José Antônio{Enter}')
        expect(within(janela).getByRole('status')).toHaveTextContent(CONFERINDO)
        expect(confirmar(janela)).toBeDisabled()
        expect(gravacoes()).toHaveLength(0)

        soltar()
        expect(await within(janela).findByText(/2 solicitações em aberto/)).toBeInTheDocument()
        expect(confirmar(janela)).toBeEnabled()
    })

    it.each([
        ['500', () => problema(500, 'erro-interno', 'x')],
        ['SemRede', () => Promise.reject(new TypeError('Failed to fetch'))],
    ])('Previa_Falha%s_NaoLiberaETentarDeNovoConfere', async (_, falha) => {
        let falhar = true
        const { gravacoes, previas } = app({}, { [`GET ${ROTA}`]: () => (falhar ? falha() : json(NADA)) })
        await abrir('/clientes/c1?secao=contatos')
        const usuario = userEvent.setup()
        const janela = await abrirJanela(usuario)
        expect(await within(janela).findByRole('alert')).toHaveTextContent(
            /Não deu para conferir as solicitações, a triagem e os outros cadastros, e sem isso não dá para anonimizar/,
        )
        await usuario.type(campo(janela), 'José Antônio{Enter}')
        expect(confirmar(janela)).toBeDisabled()
        expect(gravacoes()).toHaveLength(0)

        falhar = false
        await usuario.click(within(janela).getByRole('button', { name: 'Tentar de novo' }))
        expect(campo(janela)).toHaveFocus()
        await waitFor(() => expect(confirmar(janela)).toBeEnabled())
        expect(within(janela).queryByRole('alert')).not.toBeInTheDocument()
        expect(previas()).toHaveLength(2)
    })

    it('Previa_JanelaReaberta_ConfereDeNovo', async () => {
        const { previas } = app()
        await abrir('/clientes/c1?secao=contatos')
        const usuario = userEvent.setup()
        const janela = await abrirJanela(usuario)
        await conferida(janela)
        await usuario.click(within(janela).getByRole('button', { name: 'Voltar' }))
        await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
        // O React Aria devolve o foco no quadro seguinte.
        await waitFor(() => expect(screen.getByRole('button', { name: 'Anonimizar José Antônio' })).toHaveFocus())

        const outra = await abrirJanela(usuario)
        await conferida(outra)
        expect(previas()).toHaveLength(2)
        expect(campo(outra)).toHaveValue('')
    })
})

describe('confirmação: envio (F22-59, F22-60, F22-62)', () => {
    it('Confirmar_SoComOTeclado_FichaMostraORotuloFocoNoTituloEAvisoSemONome', async () => {
        const { gravacoes } = app()
        await abrir('/clientes/c1?secao=contatos')
        const usuario = userEvent.setup()
        ;(await screen.findByRole('button', { name: 'Anonimizar José Antônio' })).focus()
        await usuario.keyboard('{Enter}')
        const janela = await screen.findByRole('dialog', { name: 'Anonimizar José Antônio?' })
        await conferida(janela)
        await usuario.tab()
        expect(campo(janela)).toHaveFocus()
        await usuario.keyboard('José Antônio')
        await usuario.tab()
        await usuario.tab()
        expect(confirmar(janela)).toHaveFocus()
        await usuario.keyboard('{Enter}')

        expect(
            await screen.findByText('Contato removido 1 · Anonimizado em 30/12/2026', undefined, { timeout: 3000 }),
        ).toBeInTheDocument()
        await waitFor(() => expect(screen.getByRole('heading', { level: 2, name: 'Contatos' })).toHaveFocus())
        expect(screen.queryByRole('dialog', { name: /Anonimizar/ })).not.toBeInTheDocument()
        expect(textosDosAvisos()).toEqual(['Contato anonimizado.'])
        expect(document.body).not.toHaveTextContent('José Antônio')
        expect(document.body).not.toHaveTextContent(/k1@bomgrao\.com|99999-0000|Gerente/)
        expect(gravacoes().map((c) => c.ifMatch)).toEqual(['"1"'])
    })

    it('Confirmar_EnterECliqueComOPedidoNoAr_UmEnvioSoEAJanelaNaoFecha', async () => {
        let soltar = () => {}
        const espera = new Promise<void>((r) => (soltar = r))
        const { servidor, gravacoes } = app(
            {},
            {
                [`POST ${ROTA}`]: async () => {
                    await espera
                    servidor.atual = { ...servidor.atual, contatos: [comRotulo('k1')] }
                    return json(comRotulo('k1'))
                },
            },
        )
        await abrir('/clientes/c1?secao=contatos')
        const usuario = userEvent.setup()
        const janela = await pronta(usuario)
        await usuario.type(campo(janela), '{Enter}{Enter}')
        await usuario.click(confirmar(janela))
        await usuario.keyboard('{Escape}')
        expect(gravacoes()).toHaveLength(1)
        expect(within(janela).getByRole('button', { name: 'Voltar' })).toBeDisabled()
        expect(screen.getByRole('dialog')).toBe(janela)

        soltar()
        await waitFor(() => expect(textosDosAvisos()).toEqual(['Contato anonimizado.']))
        expect(gravacoes()).toHaveLength(1)
    })

    /** O `409` da primeira vez: a ficha muda para `agora`, na versão 2, e a segunda vale. */
    const comConflito = (agora: Partial<Ficha>) => {
        let vez = 0
        const estado = app(
            {},
            {
                [`POST ${ROTA}`]: () => {
                    const { servidor } = estado
                    if (vez++ === 0) {
                        servidor.atual = { ...servidor.atual, versao: '2', ...agora }
                        return problema(409, 'conflito-versao', 'O recurso foi alterado por outra requisição.')
                    }
                    servidor.atual = { ...servidor.atual, versao: '3', contatos: [comRotulo('k1')] }
                    return json(comRotulo('k1'))
                },
            },
        )
        return estado
    }

    it('Confirmar_409_ReleAFichaEAPreviaEDeNovoPassaComAVersaoNova', async () => {
        const { gravacoes, previas } = comConflito({ contatos: [padaria.contatos[0]!, comRotulo('k2')] })
        await abrir('/clientes/c1?secao=contatos')
        const usuario = userEvent.setup()
        const janela = await pronta(usuario)
        await usuario.click(confirmar(janela))
        expect(await within(janela).findByRole('alert')).toHaveTextContent(/mudou desde que você abriu a tela/)
        expect(previas()).toHaveLength(2)
        expect(textosDosAvisos()).toEqual([])
        expect(campo(janela)).toHaveValue('José Antônio')

        await usuario.click(confirmar(janela))
        await waitFor(() => expect(textosDosAvisos()).toEqual(['Contato anonimizado.']))
        expect(gravacoes().map((c) => c.ifMatch)).toEqual(['"1"', '"2"'])
    })

    it('Confirmar_409ComONomeMudado_PedeONomeNovo', async () => {
        const { gravacoes } = comConflito({ contatos: [{ ...contato('k1', 'Rita Alves') }] })
        await abrir('/clientes/c1?secao=contatos')
        const usuario = userEvent.setup()
        const janela = await pronta(usuario)
        await usuario.click(confirmar(janela))
        expect(await screen.findByRole('dialog', { name: 'Anonimizar Rita Alves?' })).toBeInTheDocument()
        expect(confirmar(janela)).toBeDisabled()
        await usuario.clear(campo(janela))
        await usuario.type(campo(janela), 'Rita Alves')
        await usuario.click(confirmar(janela))
        await waitFor(() => expect(gravacoes()).toHaveLength(2))
    })

    it('Confirmar_409PorqueOutraPessoaJaAnonimizou_DizENaoPedeDeNovo', async () => {
        const { gravacoes, previas } = comConflito({ contatos: [comRotulo('k1')] })
        await abrir('/clientes/c1?secao=contatos')
        const usuario = userEvent.setup()
        const janela = await pronta(usuario)
        await usuario.click(confirmar(janela))
        const fechar = await screen.findByRole('button', { name: 'Fechar' })
        expect(fechar).toHaveFocus()
        expect(fechar).toHaveAccessibleDescription(/já está anonimizado/)
        expect(screen.queryByLabelText('Nome do contato')).not.toBeInTheDocument()
        await usuario.click(fechar)
        await waitFor(() => expect(screen.getByRole('heading', { level: 2, name: 'Contatos' })).toHaveFocus())
        expect(screen.getByText(/^Contato removido 1/)).toBeInTheDocument()
        expect(textosDosAvisos()).toEqual([])
        expect(gravacoes()).toHaveLength(1)
        expect(previas()).toHaveLength(1)
    })

    it.each([
        ['SemRede', () => Promise.reject(new TypeError('Failed to fetch')), /não dá para saber se o contato foi/],
        ['500', () => problema(500, 'erro-interno', 'x'), /não dá para saber se o contato foi/],
        ['502', () => new Response(null, { status: 502 }), /não dá para saber se o contato foi/],
        ['422', () => problema(422, 'regra-negocio', 'Recusado agora.'), /Recusado agora\./],
        [
            '400NoIfMatch',
            () => json({ status: 400, errors: { 'If-Match': ['Versão inválida.'] } }, 400),
            /Algo deu errado\. Tente de novo\./,
        ],
    ])('Confirmar_Falha%s_MostraOErroEDeNovoPassa', async (_, falha, texto) => {
        let falhar = true
        const estado = app(
            {},
            {
                [`POST ${ROTA}`]: () => {
                    if (falhar) return falha()
                    estado.servidor.atual = { ...estado.servidor.atual, contatos: [comRotulo('k1')] }
                    return json(comRotulo('k1'))
                },
            },
        )
        await abrir('/clientes/c1?secao=contatos')
        const usuario = userEvent.setup()
        const janela = await pronta(usuario)
        await usuario.click(confirmar(janela))
        expect(await within(janela).findByRole('alert')).toHaveTextContent(texto)
        expect(textosDosAvisos()).toEqual([])
        expect(document.body).not.toHaveTextContent('Anonimizado em')

        falhar = false
        await waitFor(() => expect(confirmar(janela)).toBeEnabled())
        await usuario.click(confirmar(janela))
        await waitFor(() => expect(textosDosAvisos()).toEqual(['Contato anonimizado.']))
        expect(estado.gravacoes()).toHaveLength(2)
    })

    it('Confirmar_GravouMasARespostaSePerdeu_AFichaRelidaMostraQueJaFoi', async () => {
        const estado = app(
            {},
            {
                [`POST ${ROTA}`]: () => {
                    estado.servidor.atual = { ...estado.servidor.atual, contatos: [comRotulo('k1')] }
                    return Promise.reject(new TypeError('Failed to fetch'))
                },
            },
        )
        await abrir('/clientes/c1?secao=contatos')
        const usuario = userEvent.setup()
        const janela = await pronta(usuario)
        const sino = () => estado.de('GET', '/api/v1/notificacoes').length
        await waitFor(() => expect(sino()).toBeGreaterThan(0))
        const antes = sino()
        await usuario.click(confirmar(janela))
        expect(await screen.findByText(/Este contato já está anonimizado/)).toBeInTheDocument()
        expect(textosDosAvisos()).toEqual([])
        await waitFor(() => expect(sino()).toBeGreaterThan(antes))
    })
})

/** A janela aberta enquanto outra pessoa mexe na ficha: o sinal do tempo real relê o cliente (ADR 0009). */
describe('confirmação aberta e a ficha relida pelo tempo real (F22-55, F22-59)', () => {
    async function comSinal(previa: () => Response = () => json(NADA)) {
        let sinais: ReadableStreamDefaultController<Uint8Array> | undefined
        const estado = app(
            {},
            {
                [`GET ${ROTA}`]: () => previa(),
                'GET /api/v1/eventos': () =>
                    new Response(
                        new ReadableStream<Uint8Array>({
                            start(controle) {
                                sinais = controle
                            },
                        }),
                        { status: 200, headers: { 'content-type': 'text/event-stream' } },
                    ),
            },
        )
        const roteador = await abrir('/clientes/c1?secao=contatos')
        const usuario = userEvent.setup()
        const janela = await pronta(usuario)
        await vi.waitFor(() => expect(sinais).toBeDefined())
        const mudar = (contatos: Ficha['contatos']) => {
            estado.servidor.atual = { ...estado.servidor.atual, versao: '2', contatos }
            sinais!.enqueue(new TextEncoder().encode('event: mudanca\ndata: {"tipo":"cliente","id":"c1"}\n\n'))
        }
        return { ...estado, usuario, janela, mudar, consultas: roteador.options.context.consultas }
    }

    it('Janela_OContatoMudaDeNome_BloqueiaONomeJaDigitadoENadaVai', async () => {
        const { gravacoes, usuario, janela, mudar } = await comSinal()
        mudar([contato('k1', 'Rita Alves'), padaria.contatos[1]!])
        expect(
            await screen.findByRole('dialog', { name: 'Anonimizar Rita Alves?' }, { timeout: 3000 }),
        ).toBeInTheDocument()
        expect(confirmar(janela)).toBeDisabled()
        await usuario.type(campo(janela), '{Enter}')
        expect(gravacoes()).toHaveLength(0)
    })

    it('Janela_OContatoMudaDeEmail_ConfereDeNovoAntesDeLiberar', async () => {
        let itensNaTriagem = 0
        const { previas, janela, mudar } = await comSinal(() => json({ ...NADA, itensNaTriagem }))
        expect(previas()).toHaveLength(1)
        itensNaTriagem = 4
        mudar([{ ...contato('k1', 'José Antônio'), email: 'novo@bomgrao.com' }, padaria.contatos[1]!])
        expect(await within(janela).findByText(/Há 4 e-mails na triagem/, undefined, { timeout: 3000 })).toBeVisible()
        expect(janela).toHaveAccessibleDescription(/novo@bomgrao\.com/)
        expect(previas()).toHaveLength(2)
        expect(confirmar(janela)).toBeEnabled()
    })

    it('Janela_OutraPessoaAnonimiza_ReleOSinoEEsqueceOQueFicouGuardado', async () => {
        const { de, mudar, consultas } = await comSinal()
        consultas.setQueryData(['solicitacoes', 's1'], { contato: 'José Antônio' })
        const sino = () => de('GET', '/api/v1/notificacoes').length
        await waitFor(() => expect(sino()).toBeGreaterThan(0))
        const antes = sino()
        mudar([comRotulo('k1'), padaria.contatos[1]!])
        await screen.findByText(/já está anonimizado/, undefined, { timeout: 3000 })
        await waitFor(() => expect(sino()).toBeGreaterThan(antes))
        expect(consultas.getQueryData(['solicitacoes', 's1'])).toBeUndefined()
    })

    it('Janela_OutraPessoaAnonimiza_DizQueJaFoiSemPedido', async () => {
        const { gravacoes, mudar } = await comSinal()
        mudar([comRotulo('k1'), padaria.contatos[1]!])
        expect(await screen.findByText(/já está anonimizado/, undefined, { timeout: 3000 })).toBeInTheDocument()
        expect(screen.queryByLabelText('Nome do contato')).not.toBeInTheDocument()
        expect(screen.queryByRole('button', { name: 'Anonimizar contato' })).not.toBeInTheDocument()
        expect(screen.queryByRole('dialog', { name: /José Antônio/ })).not.toBeInTheDocument()
        expect(gravacoes()).toHaveLength(0)
    })
})

it('Confirmar_DoisContatosComOMesmoNome_VaiParaOEscolhido (F22-55)', async () => {
    const outra = '/api/v1/clientes/c1/contatos/k2/anonimizacao'
    const { de } = app(
        { contatos: [contato('k1', 'José Antônio'), contato('k2', 'José Antônio', false)] },
        { [`GET ${outra}`]: () => json(NADA), [`POST ${outra}`]: () => json(comRotulo('k2')) },
    )
    await abrir('/clientes/c1?secao=contatos')
    const usuario = userEvent.setup()
    await usuario.click(await screen.findByRole('button', { name: 'Ver contatos inativos (1)' }))
    // O primeiro da tela é o ativo; o segundo, o inativo.
    await usuario.click(screen.getAllByRole('button', { name: 'Anonimizar José Antônio' })[1]!)
    const janela = await screen.findByRole('dialog', { name: 'Anonimizar José Antônio?' })
    await conferida(janela)
    await usuario.type(campo(janela), 'José Antônio{Enter}')
    await waitFor(() => expect(de('POST', outra)).toHaveLength(1))
    expect(de('POST')).toHaveLength(0)
    expect(de('GET')).toHaveLength(0)
})

// F22-59: o nome também está fora da ficha (sino, conversas, busca): o que o navegador guardou é lido de novo.
it('Confirmar_Sucesso_ReleTambemOQueEstaForaDaFicha', async () => {
    const { de } = app()
    const { consultas } = (await abrir('/clientes/c1?secao=contatos')).options.context
    // Uma conversa vista antes e já fechada.
    consultas.setQueryData(['solicitacoes', 's1'], { contato: 'José Antônio' })
    const usuario = userEvent.setup()
    const janela = await pronta(usuario)
    const sino = () => de('GET', '/api/v1/notificacoes').length
    await waitFor(() => expect(sino()).toBeGreaterThan(0))
    const antes = sino()
    await usuario.click(confirmar(janela))
    await waitFor(() => expect(sino()).toBeGreaterThan(antes))
    expect(consultas.getQueryData(['solicitacoes', 's1'])).toBeUndefined()
})

it.each([
    ['ComEmailECargo', {}, 'k1@bomgrao.com · Gerente'],
    ['SemCargo', { cargo: null }, 'k1@bomgrao.com'],
    ['SemEmail', { email: '' }, 'Gerente'],
    ['SemNenhum', { email: '', cargo: null }, null],
    ['Inativo', { ativo: false }, 'k1@bomgrao.com · Gerente · contato inativo'],
    ['InativoSemNenhum', { ativo: false, email: '', cargo: null }, 'contato inativo'],
])('Janela_Contato%s_MostraQuemEAntesDoTexto (F22-55)', async (_, dados, quem) => {
    app({ contatos: [{ ...contato('k1', 'José Antônio'), ...dados }, contato('k2', 'Pedro Lima', false)] })
    await abrir('/clientes/c1?secao=contatos')
    const usuario = userEvent.setup()
    await usuario.click(await screen.findByRole('button', { name: /^Ver contatos inativos/ }))
    const janela = await abrirJanela(usuario)
    const paragrafos = [...janela.querySelectorAll('p')].map((p) => p.textContent)
    expect(paragrafos).not.toContain('')
    if (quem) {
        expect(paragrafos[0]).toBe(quem)
        // Dito pelo leitor de tela logo depois do título.
        expect(janela).toHaveAccessibleDescription(new RegExp(`^${quem} Não tem volta`))
    } else expect(paragrafos[0]).toMatch(/^Não tem volta/)
})

// A `key` da rota refaz a ficha a cada cliente: a janela não fica no estado à espera do contato voltar.
it('Janela_LinkParaOutroClienteEVoltar_NaoReabre (F22-58)', async () => {
    const outro = { ...padaria, id: 'c2', nome: 'Academia Vigor', contatos: [contato('k9', 'Lia Prado')] }
    const { gravacoes } = app(
        {},
        {
            'GET /api/v1/clientes/c2': () => json(outro),
            [`GET ${ROTA}`]: () =>
                json({ ...NADA, outrosCadastros: [{ cliente: { id: 'c2', nome: 'Academia Vigor' }, ativo: true }] }),
        },
    )
    // Os dois clientes já vistos: a ficha troca de um para o outro sem passar pelo "Carregando…".
    const roteador = await abrir('/clientes/c2?secao=contatos')
    const usuario = userEvent.setup()
    await screen.findByRole('button', { name: 'Anonimizar Lia Prado' })
    await act(() => roteador.navigate({ to: '/clientes/$id', params: { id: 'c1' }, search: { secao: 'contatos' } }))
    const janela = await pronta(usuario)
    await usuario.click(within(janela).getByRole('link', { name: 'Academia Vigor' }))
    expect(await screen.findByRole('button', { name: 'Anonimizar Lia Prado' })).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()

    act(() => roteador.history.back())
    expect(await screen.findByRole('button', { name: 'Anonimizar José Antônio' })).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(gravacoes()).toHaveLength(0)
})

it('Janela_OutraAbaTrocaDeEmpresa_FechaENadaVai (#403)', async () => {
    const { gravacoes } = app(
        {},
        {
            '/api/v1/auth/refresh': () => json(tokenDe('t1')),
            '/api/v1/auth/eu': euDoToken({ permissoes: TUDO }),
        },
    )
    abrirComoNaProducao('/clientes/c1?secao=contatos')
    await pronta(userEvent.setup())
    await act(() => outraAbaTrocaPara('t2'))
    await waitFor(() => expect(screen.queryAllByText(new RegExp(OUTRA)).length).toBeGreaterThan(0))
    expect(screen.queryByRole('dialog', { name: /^Anonimizar/ })).not.toBeInTheDocument()
    expect(screen.queryByDisplayValue('José Antônio')).not.toBeInTheDocument()
    expect(gravacoes()).toHaveLength(0)
})
