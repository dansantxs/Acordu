import { expect, test, type Page } from '@playwright/test'
import { semViolacaoCsp, semViolacaoSeria, vigiarCsp } from './conferencias'

/**
 * Bancada dos invólucros de tabela e gráfico (design do F19, D1 e D7; convenções §6, "Conferência no navegador"),
 * servida com a CSP de produção (`public/_headers`). Cada teste falha em qualquer `securitypolicyviolation`, em aviso
 * ou erro no console e em violação séria ou crítica do axe (WCAG 2 A e AA).
 */

let avisos: string[] = []
let violacoes: string[] = []

test.beforeEach(async ({ page }) => {
    avisos = []
    page.on('console', (m) => {
        if (m.type() === 'warning' || m.type() === 'error') avisos.push(`${m.type()}: ${m.text()}`)
    })
    page.on('pageerror', (e) => avisos.push(`pageerror: ${e.message}`))
    // Sem transição de cor (estilos.css): o axe mede o contraste das cores finais logo depois de trocar tema e couro.
    await page.emulateMedia({ reducedMotion: 'reduce' })
    violacoes = await vigiarCsp(page)
    await page.goto('/bancada.html')
    await expect(page.getByRole('heading', { level: 1, name: 'Bancada dos componentes' })).toBeVisible()
})

test.afterEach(async ({ page }) => {
    await semViolacaoCsp(violacoes, page)
    expect(avisos).toEqual([])
})

const secao = (page: Page) => page.getByRole('region', { name: 'Tabela', exact: true })
const tabela = (page: Page) => page.getByRole('grid', { name: 'Projetos', exact: true })
const cabecalho = (page: Page, nome: string) => tabela(page).getByRole('columnheader', { name: new RegExp(`^${nome}`) })

test('Bancada_StylesCriadosNaPagina_TemHashNaCspDeProducaoEIguaisEmDuasCargas', async ({ page }) => {
    const resposta = await page.goto('/bancada.html')
    const csp = resposta?.headers()['content-security-policy'] ?? ''
    const estiloSrc = csp.split(';').find((d) => d.trim().startsWith('style-src')) ?? ''
    expect(estiloSrc).not.toContain('unsafe-inline')
    expect(csp).not.toContain('unsafe-eval')

    const hashes = () =>
        page.evaluate(async () => {
            const textos = [...new Set(Array.from(document.querySelectorAll('style'), (s) => s.textContent ?? ''))]
            return Promise.all(
                textos.map(async (t) => {
                    const bytes = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(t))
                    return `'sha256-${btoa(String.fromCharCode(...new Uint8Array(bytes)))}'`
                }),
            )
        })
    // Abre o que cria estilo: filtro, "Colunas", linha aberta e os gráficos.
    await tabela(page).getByRole('button', { name: 'Filtrar Prioridade' }).click()
    await page.keyboard.press('Escape')
    await secao(page).getByRole('button', { name: 'Colunas' }).click()
    await page.keyboard.press('Escape')
    const primeira = (await hashes()).sort()
    for (const h of primeira) expect(estiloSrc, `hash ${h} fora do style-src`).toContain(h)

    await page.reload()
    await tabela(page).getByRole('button', { name: 'Filtrar Prioridade' }).click()
    await page.keyboard.press('Escape')
    await secao(page).getByRole('button', { name: 'Colunas' }).click()
    await page.keyboard.press('Escape')
    expect((await hashes()).sort()).toEqual(primeira)
})

test('Bancada_CargaDaPagina_NaoBaixaFolhaDeTemaDeBiblioteca', async ({ page }) => {
    const folhas: string[] = []
    page.on('response', (r) => {
        if (r.request().resourceType() === 'stylesheet') folhas.push(new URL(r.url()).pathname)
    })
    await page.reload()
    await expect(tabela(page)).toBeVisible()
    expect(folhas.every((f) => /^\/assets\/bancada-[\w-]+\.css$/.test(f))).toBe(true)
    const links = await page
        .locator('link[rel="stylesheet"]')
        .evaluateAll((ls) => ls.map((l) => l.getAttribute('href')))
    expect(links.every((h) => !/theme|chart|react-aria/i.test(h ?? ''))).toBe(true)
})

test('Tabela_CliqueEnterEEspacoNoCabecalho_OrdenamEmTresEstados', async ({ page }) => {
    const projeto = cabecalho(page, 'Projeto')
    await expect(projeto).toHaveAttribute('aria-sort', 'none')
    await projeto.click()
    await expect(projeto).toHaveAttribute('aria-sort', 'ascending')
    await projeto.click()
    await expect(projeto).toHaveAttribute('aria-sort', 'descending')
    await projeto.click()
    await expect(projeto).toHaveAttribute('aria-sort', 'none')

    await projeto.focus()
    await page.keyboard.press('Enter')
    await expect(projeto).toHaveAttribute('aria-sort', 'ascending')
    await page.keyboard.press('Space')
    await expect(projeto).toHaveAttribute('aria-sort', 'descending')
    await page.keyboard.press('Enter')
    await expect(projeto).toHaveAttribute('aria-sort', 'none')
    await semViolacaoSeria(page)
})

test('Tabela_TecladoEmGrade_TabEntraESaiNumaParadaESetasAndamPelasCelulas', async ({ page }) => {
    await secao(page).getByRole('button', { name: 'Colunas' }).focus()
    await page.keyboard.press('Tab')
    const primeira = tabela(page).getByRole('row').nth(1)
    await expect(primeira).toBeFocused()
    await page.keyboard.press('ArrowUp')
    await expect(cabecalho(page, 'Projeto')).toBeFocused()
    await page.keyboard.press('Enter')
    await expect(cabecalho(page, 'Projeto')).toHaveAttribute('aria-sort', 'ascending')
    await page.keyboard.press('ArrowRight')
    await expect(cabecalho(page, 'Prioridade')).toBeFocused()
    await page.keyboard.press('ArrowRight')
    const filtro = tabela(page).getByRole('button', { name: 'Filtrar Prioridade' })
    await expect(filtro).toBeFocused()
    await page.keyboard.press('Enter')
    await expect(page.getByRole('dialog', { name: 'Filtrar Prioridade' })).toBeVisible()
    await page.keyboard.press('Escape')
    await expect(filtro).toBeFocused()
    await expect(cabecalho(page, 'Prioridade')).toHaveAttribute('aria-sort', 'none')
    await page.keyboard.press('ArrowDown')
    await expect(tabela(page).getByRole('gridcell').first()).toBeFocused()
    await semViolacaoSeria(page)
    // Uma parada só: Tab sai da tabela para o próximo controle da página ("Anterior" está desligado na página 1).
    await page.keyboard.press('Tab')
    await expect(page.getByRole('button', { name: 'Próxima' })).toBeFocused()
})

test('Tabela_FiltroNoCabecalho_AbreSemOrdenarEEscVoltaAoBotao', async ({ page }) => {
    const prioridade = cabecalho(page, 'Prioridade')
    const filtro = tabela(page).getByRole('button', { name: 'Filtrar Prioridade' })
    await filtro.click()
    await expect(page.getByRole('dialog', { name: 'Filtrar Prioridade' })).toBeVisible()
    await expect(prioridade).toHaveAttribute('aria-sort', 'none')
    await semViolacaoSeria(page)
    await page.keyboard.press('Escape')
    await expect(page.getByRole('dialog')).toBeHidden()
    await expect(filtro).toBeFocused()

    await page.keyboard.press('Enter')
    await expect(page.getByRole('dialog', { name: 'Filtrar Prioridade' })).toBeVisible()
    await page.getByRole('button', { name: 'Alta' }).click()
    await expect(prioridade).toHaveAttribute('aria-sort', 'none')
    await expect(tabela(page).getByRole('button', { name: 'Filtrar Prioridade, filtrado: Alta' })).toBeVisible()
    await expect(secao(page).getByText('8 projetos')).toBeVisible()
})

test('Tabela_ColunaEscondidaComFiltro_AvisaOFiltroEAFixaNaoSeEsconde', async ({ page }) => {
    await tabela(page).getByRole('button', { name: 'Filtrar Prioridade' }).click()
    await page.getByRole('button', { name: 'Baixa' }).click()
    await secao(page).getByRole('button', { name: 'Colunas' }).click()
    const menu = page.getByRole('dialog', { name: 'Colunas' })
    await expect(menu.getByRole('checkbox', { name: 'Projeto (sempre visível)' })).toBeDisabled()
    await menu.getByText('Prioridade').click()
    await semViolacaoSeria(page)
    await page.keyboard.press('Escape')
    await expect(cabecalho(page, 'Prioridade')).toHaveCount(0)
    await expect(secao(page).getByText('Filtros em colunas escondidas: Prioridade (Baixa)')).toBeVisible()
})

test('Tabela_DetalhesListaVaziaEPaginas_FuncionamSemViolacao', async ({ page }) => {
    const detalhes = tabela(page)
        .getByRole('button', { name: /^Detalhes de / })
        .first()
    await expect(detalhes).toHaveAttribute('aria-expanded', 'false')
    await detalhes.click()
    await expect(detalhes).toHaveAttribute('aria-expanded', 'true')
    await expect(tabela(page).getByText('Horas apontadas')).toBeVisible()
    await semViolacaoSeria(page)
    await detalhes.click()
    await expect(tabela(page).getByText('Horas apontadas')).toBeHidden()

    await page.getByRole('button', { name: 'Próxima' }).click()
    await expect(page.getByText('Página 2 de 3')).toBeVisible()

    await page.getByRole('button', { name: 'Mostrar a lista vazia' }).click()
    await expect(tabela(page).getByText('Nenhum projeto aqui')).toBeVisible()
    await expect(secao(page).getByText('0 projetos')).toBeVisible()
    await semViolacaoSeria(page)
})

test('Grafico_MouseCliqueTemaECouro_DesenhaRespondeETrocaAsCores', async ({ page }) => {
    const consumo = page.getByRole('img', { name: 'Consumo do contrato nos últimos 12 meses' })
    await expect(consumo).toBeVisible()
    await expect(page.getByRole('img', { name: 'Horas por cliente no mês' })).toBeVisible()
    await consumo.scrollIntoViewIfNeeded()
    const caixa = (await consumo.boundingBox())!
    // O meio da barra de julho (sétima de doze), logo acima do eixo: a área do gráfico começa depois dos rótulos do eixo y.
    const posicao = { x: 35 + ((caixa.width - 35) * 6.5) / 12, y: caixa.height - 40 }
    await consumo.hover({ position: posicao })
    await consumo.click({ position: posicao })
    await expect(page.getByText('Mês escolhido: jul')).toBeVisible()

    await page.getByText('Ver os números').first().click()
    await expect(page.getByText('(passou da franquia)')).toBeVisible()
    await page.getByRole('button', { name: 'Ver jan' }).click()
    await expect(page.getByText('Mês escolhido: jan')).toBeVisible()
    await semViolacaoSeria(page)

    const antes = await consumo.screenshot()
    await page.getByRole('button', { name: 'Tema escuro' }).click()
    await expect(page.locator('html')).toHaveAttribute('data-tema', 'escuro')
    await expect.poll(async () => (await consumo.screenshot()).equals(antes)).toBe(false)
    for (const couro of ['Conhaque', 'Bordô', 'Café']) {
        await page.getByRole('button', { name: `Couro ${couro}` }).click()
        await semViolacaoSeria(page)
    }
    await page.getByRole('button', { name: 'Tema claro' }).click()
    await semViolacaoSeria(page)
})

test('ConferenciaAxe_ImagemSemNomeForaDoAnunciador_AcusaRoleImgAlt', async ({ page }) => {
    await page.evaluate(() => {
        const imagem = document.createElement('div')
        imagem.setAttribute('role', 'img')
        document.body.append(imagem)
    })
    await expect(semViolacaoSeria(page)).rejects.toThrow(/role-img-alt/)
})

test('ConferenciaAxe_ImagemSemNomeDentroDoAnunciador_NaoAcusa', async ({ page }) => {
    await page.evaluate(() => {
        const regiao = document.createElement('div')
        regiao.setAttribute('data-live-announcer', 'true')
        const imagem = document.createElement('div')
        imagem.setAttribute('role', 'img')
        regiao.append(imagem)
        document.body.append(regiao)
    })
    await semViolacaoSeria(page)
})
