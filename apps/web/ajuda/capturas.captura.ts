import { mkdirSync, readdirSync, rmSync, writeFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { expect, test, type BrowserContext, type Locator, type Page } from '@playwright/test'
import { CAPTURAS, TAMANHO_CAPTURA, type CapturaAjuda } from '../src/features/ajuda/capturas'
import { CLIENTES_FICTICIOS, criarDemonstracao, type Demonstracao } from './demonstracao'

/**
 * Bot das capturas do manual (M2): cria a empresa de demonstração, entra como a Dona e fotografa cada tela listada em
 * `CAPTURAS`, gravando `public/ajuda/<nome>.webp`. Roda no workflow Ajuda (pedido por `.github/ajuda-request`); fica
 * fora da fumaça (`playwright.ajuda.config.ts`).
 */

interface Receita {
    rota: (d: Demonstracao) => string
    /** O que precisa estar na tela para a foto valer. */
    pronto: (p: Page) => Locator
    /**
     * Tela larga demais para 1440 px (a linha do tempo tem dez dias úteis): fotografa nesta largura, na mesma
     * proporção, e reduz para o tamanho padrão.
     */
    largura?: number
    /** Quem está na tela: a Dona (padrão) ou o contato da padaria no portal. */
    portal?: boolean
    /** Tela pública (cadastro, lista de espera): numa aba sem sessão, aberta só para ela. */
    anonimo?: boolean
    /**
     * Respostas simuladas antes de abrir a rota. O bot sobe a API no modo aberto e sem convite emitido: o modo convite
     * e o convite das telas de cadastro (F14q) vêm daqui, só para a foto.
     */
    simular?: (p: Page) => Promise<void>
    /** O que a foto precisa mostrar abaixo da dobra: rolado até o centro da tela antes da foto. */
    rolarAte?: (p: Page) => Locator
    /**
     * Passos na tela depois de pronta (escolher, digitar), sem gravar nada; a foto espera o sossego de novo depois
     * deles.
     */
    preparar?: (p: Page) => Promise<void>
}

/** E-mail fictício do convite na foto do cadastro por convite. */
const EMAIL_CONVIDADO = 'ana.souza@exemplo.com'

const texto = (t: string) => (p: Page) => p.getByText(t).first()
const titulo = (t: string | RegExp) => (p: Page) => p.getByRole('heading', { level: 1, name: t })

const RECEITAS: Record<CapturaAjuda, Receita> = {
    hoje: { rota: () => '/', pronto: texto('Criar a conta de e-mail e o acesso') },
    agenda: { rota: () => '/agenda', pronto: texto('Trocar a impressora do caixa 2'), largura: 1920 },
    'agenda-plano': { rota: () => '/agenda?vista=plano', pronto: texto('Trocar a impressora do caixa 2') },
    solicitacoes: { rota: () => '/solicitacoes', pronto: texto('Caixa não imprime o cupom desde ontem') },
    solicitacao: { rota: (d) => `/solicitacoes/${d.solicitacaoId}`, pronto: texto('Parece a cabeça térmica') },
    // A conversa da solicitação resolvida: uma entrega lida pelo contato e outra ainda não (F17h).
    // O painel abre no topo; a conversa fica abaixo, então a foto rola até os anexos.
    entregas: {
        rota: (d) => `/solicitacoes/${d.entregaId}`,
        pronto: texto('não lida'),
        rolarAte: (p) => p.getByRole('list', { name: 'Anexos' }).filter({ hasText: 'não lida' }),
    },
    'tarefas-quadro': { rota: () => '/tarefas?modo=quadro', pronto: texto('Catálogo de produtos') },
    horas: { rota: () => '/horas', pronto: texto('Caixa de e-mail criada') },
    cliente: { rota: (d) => `/clientes/${d.clienteId}`, pronto: titulo('Padaria Grão Dourado') },
    // A prévia da importação (F21f), sem confirmar: o arquivo sai dos dados fictícios (os contatos das empresas entram
    // como clientes novos, as empresas já existem) e tem um documento errado, para mostrar as três situações.
    'importar-clientes': {
        rota: () => '/clientes/importar',
        pronto: titulo('Importar clientes e contatos'),
        preparar: async (p) => {
            const [comErro, ...novos] = CLIENTES_FICTICIOS.map((c) => c.contato.nome)
            const linhas = [
                ...novos.map((nome) => `${nome};`),
                ...CLIENTES_FICTICIOS.map((c) => `${c.nome};`),
                `${comErro};123`,
            ]
            await p.locator('input[type="file"]').setInputFiles({
                name: 'clientes.csv',
                mimeType: 'text/csv',
                buffer: Buffer.from(['Nome;Documento', ...linhas].join('\n')),
            })
            await expect(p.getByRole('grid', { name: 'Linhas do arquivo' })).toBeVisible()
        },
    },
    // A evolução do consumo baixa sob demanda (F19m): a foto espera o gráfico.
    contrato: {
        rota: (d) => `/contratos/${d.contratoId}`,
        pronto: (p) => p.getByRole('img', { name: 'Evolução do consumo' }),
    },
    projetos: { rota: () => '/projetos', pronto: texto('Novo site da Casa Verde') },
    recorrencias: { rota: () => '/recorrencias', pronto: texto('Conferir o backup dos processos') },
    // O formulário com o alvo por etiqueta (F18i), sem salvar: a demonstração não tem recorrência por etiqueta (spec do
    // F18, fora de escopo). "varejo" é a etiqueta de dois clientes da demonstração.
    'recorrencia-etiqueta': {
        rota: () => '/recorrencias?nova=1',
        pronto: (p) => p.getByRole('dialog', { name: 'Nova recorrência' }),
        preparar: async (p) => {
            const janela = p.getByRole('dialog', { name: 'Nova recorrência' })
            await janela.getByRole('radio', { name: 'Clientes com uma etiqueta' }).check({ force: true })
            // Com as sugestões abertas, o react-aria esconde o resto da página (aria-hidden) e o Título some da árvore de
            // acessibilidade: escolher a sugestão fecha a lista (o Esc fecharia a janela). As sugestões só abrem se já
            // tiverem chegado quando o texto muda: digita de novo até a sugestão aparecer.
            const campo = janela.getByRole('combobox', { name: 'Etiqueta' })
            const sugestoes = p.getByRole('listbox', { name: /Etiqueta/ })
            await expect(async () => {
                await campo.fill('')
                await campo.fill('varejo')
                await sugestoes.getByRole('option', { name: 'varejo', exact: true }).click({ timeout: 2_000 })
            }).toPass({ timeout: 15_000 })
            await expect(sugestoes).toHaveCount(0)
            await janela.getByRole('textbox', { name: /Título/ }).fill('Conferir o fechamento do caixa')
            await expect(janela.getByText(/clientes? ativos? t[eê]m esta etiqueta hoje/)).toBeVisible()
            await janela.getByRole('button', { name: 'Ver os clientes' }).click()
            await expect(janela.getByRole('list', { name: 'Clientes no alvo' })).toBeVisible()
        },
    },
    // Os gráficos baixam sob demanda (F19k): a foto espera o do consumo dos contratos, o último da tela.
    panorama: {
        rota: () => '/panorama',
        pronto: (p) => p.getByRole('img', { name: 'Consumo dos contratos este mês' }),
    },
    // Agrupado por contrato, nos últimos 40 dias: as horas da demonstração caem no mês corrente e no anterior.
    'relatorio-horas': {
        rota: () => {
            const ate = new Date().toISOString().slice(0, 10)
            const de = new Date(Date.now() - 40 * 86_400_000).toISOString().slice(0, 10)
            return `/relatorios/horas?de=${de}&ate=${ate}&agrupamento=contrato`
        },
        pronto: (p) => p.getByRole('table', { name: /Horas de/ }),
    },
    configuracoes: { rota: () => '/configuracoes/empresa', pronto: titulo('Configurações') },
    'portal-lista': { rota: () => '/portal', pronto: texto('Caixa não imprime o cupom desde ontem'), portal: true },
    'portal-detalhe': {
        rota: (d) => `/portal/solicitacoes/${d.entregaId}`,
        pronto: (p) => p.getByRole('button', { name: 'Aprovar entrega' }),
        portal: true,
    },
    'portal-nova': { rota: () => '/portal/nova', pronto: titulo('Nova solicitação'), portal: true },
    'portal-contratos': { rota: () => '/portal/contratos', pronto: texto('Banco de horas'), portal: true },
    'cadastro-convite': {
        rota: () => '/cadastro/convite/token-da-foto',
        pronto: texto('O Acordu convidou'),
        anonimo: true,
        simular: (p) =>
            p.route('**/api/v1/auth/registro/convite/consulta', (r) =>
                r.fulfill({ json: { email: EMAIL_CONVIDADO, temConta: false } }),
            ),
    },
    'lista-espera': {
        rota: () => '/cadastro',
        pronto: titulo('Lista de espera'),
        anonimo: true,
        simular: (p) => p.route('**/api/v1/auth/cadastro', (r) => r.fulfill({ json: { modo: 'CONVITE' } })),
    },
}

const PASTA = fileURLToPath(new URL('../public/ajuda/', import.meta.url))

test.use({
    viewport: { width: TAMANHO_CAPTURA.largura, height: TAMANHO_CAPTURA.altura },
    deviceScaleFactor: 1,
    colorScheme: 'light',
    contextOptions: { reducedMotion: 'reduce' },
})

/** Espera a tela assentar: nada carregando, fontes prontas e nenhuma chamada em voo (o SSE não conta). */
async function esperarSossego(page: Page, emVoo: Set<string>) {
    await expect(page.getByText('Carregando…')).toHaveCount(0)
    await page.evaluate(() => document.fonts.ready.then(() => undefined))
    await expect.poll(() => emVoo.size, { timeout: 10_000 }).toBe(0)
    await page.waitForTimeout(400)
}

const OPCOES_CONTEXTO = {
    baseURL: 'http://localhost:5173',
    locale: 'pt-BR',
    timezoneId: 'America/Sao_Paulo',
    colorScheme: 'light',
    reducedMotion: 'reduce',
    deviceScaleFactor: 1,
} as const

/** Uma aba no tema claro, que conta as chamadas em voo para `esperarSossego`. */
async function abrirAba(contexto: BrowserContext) {
    // Tema claro fixo, qualquer que seja a escolha guardada.
    await contexto.addInitScript(() => {
        localStorage.setItem('acordu.tema', 'claro')
        // Novidades já vistas: o ponto do menu não entra nas fotos.
        localStorage.setItem('acordu.novidades.equipe', '9999-12-31')
        localStorage.setItem('acordu.novidades.cliente', '9999-12-31')
    })
    const page = await contexto.newPage()
    const emVoo = new Set<string>()
    page.on('request', (r) => {
        if (r.url().includes('/api/') && !r.url().endsWith('/eventos')) emVoo.add(r.url() + r.method())
    })
    const saiu = (r: { url: () => string; method: () => string }) => emVoo.delete(r.url() + r.method())
    page.on('requestfinished', saiu)
    page.on('requestfailed', saiu)
    return { page, emVoo }
}

/** Uma aba já logada (`abrirAba` e o login). */
async function entrar(contexto: BrowserContext, email: string, senha: string, inicio: RegExp | string) {
    const { page, emVoo } = await abrirAba(contexto)
    await page.goto('/entrar')
    await page.getByLabel('E-mail').fill(email)
    await page.getByLabel('Senha', { exact: true }).fill(senha)
    await page.getByRole('button', { name: 'Entrar' }).click()
    await expect(page.getByRole('heading', { level: 1, name: inicio })).toBeVisible()
    return { page, emVoo }
}

test('captura as telas do manual', async ({ browser, context }) => {
    test.setTimeout(300_000)
    mkdirSync(PASTA, { recursive: true })
    const demo = await criarDemonstracao()

    // Cartão de primeiros passos dispensado: as fotos mostram o Hoje do dia a dia.
    await context.addInitScript(
        (t) => localStorage.setItem(`acordu.primeiros-passos.${t}`, 'dispensado'),
        demo.tenantId,
    )
    const equipe = await entrar(context, demo.email, demo.senha, /, Marina$/)
    // O portal em outro contexto: cada um com o seu cookie de sessão.
    const portal = await entrar(
        await browser.newContext(OPCOES_CONTEXTO),
        demo.contato.email,
        demo.contato.senha,
        'Solicitações',
    )
    // As telas públicas num contexto sem cookie de sessão; cada uma numa aba nova, com as próprias simulações.
    const anonimo = await browser.newContext(OPCOES_CONTEXTO)

    // A conversão para WebP usa o próprio Chromium (canvas), sem dependência de imagem no projeto.
    const conversor = await context.newPage()
    const paraWebp = async (png: Buffer) => {
        const url = await conversor.evaluate(
            async ({ b64, largura, altura }) => {
                const img = new Image()
                img.src = `data:image/png;base64,${b64}`
                await img.decode()
                const canvas = document.createElement('canvas')
                canvas.width = largura
                canvas.height = altura
                const contexto = canvas.getContext('2d')!
                contexto.imageSmoothingQuality = 'high'
                contexto.drawImage(img, 0, 0, largura, altura)
                return canvas.toDataURL('image/webp', 0.85)
            },
            { b64: png.toString('base64'), largura: TAMANHO_CAPTURA.largura, altura: TAMANHO_CAPTURA.altura },
        )
        return Buffer.from(url.slice(url.indexOf(',') + 1), 'base64')
    }

    for (const nome of CAPTURAS) {
        const receita = RECEITAS[nome]
        await test.step(nome, async () => {
            const { page, emVoo } = receita.anonimo ? await abrirAba(anonimo) : receita.portal ? portal : equipe
            await receita.simular?.(page)
            const largura = receita.largura ?? TAMANHO_CAPTURA.largura
            await page.setViewportSize({
                width: largura,
                height: Math.round((largura * TAMANHO_CAPTURA.altura) / TAMANHO_CAPTURA.largura),
            })
            await page.goto(receita.rota(demo))
            await expect(receita.pronto(page)).toBeVisible({ timeout: 15_000 })
            await esperarSossego(page, emVoo)
            if (receita.preparar) {
                await receita.preparar(page)
                await esperarSossego(page, emVoo)
            }
            const alvo = receita.rolarAte?.(page)
            if (alvo) {
                await alvo.evaluate((el) => el.scrollIntoView({ block: 'center' }))
                await page.waitForTimeout(200)
            }
            const png = await page.screenshot({ animations: 'disabled', caret: 'hide' })
            writeFileSync(`${PASTA}${nome}.webp`, await paraWebp(png))
            if (receita.anonimo) await page.close()
        })
    }

    // Captura que saiu da lista sai da pasta também.
    for (const arquivo of readdirSync(PASTA)) {
        if (arquivo.endsWith('.webp') && !(CAPTURAS as readonly string[]).includes(arquivo.slice(0, -5)))
            rmSync(`${PASTA}${arquivo}`)
    }
})
