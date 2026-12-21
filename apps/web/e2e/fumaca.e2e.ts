import { expect, test, type Page } from '@playwright/test'
import { semViolacaoCsp, semViolacaoSeria, vigiarCsp } from './conferencias'
import { cnpjNovo } from './documentoDeTeste'

// Cada execução cria a própria conta: o banco da CI é novo, mas localmente o teste pode rodar várias vezes.
const sufixo = `${Date.now()}`
const conta = {
    nome: 'Ana Fumaça',
    email: `ana.${sufixo}@exemplo.com`,
    senha: 'senha-de-teste-1',
    empresa: `Estúdio ${sufixo}`,
    documento: cnpjNovo(),
}

/** O `GET /dashboard` de uma empresa com horas e contratos (o Panorama em gráficos, F19k), só na tela. */
const painelSimulado = (de: string, ate: string) => ({
    de,
    ate,
    fila: { abertas: 4, emAndamento: 2, aguardandoCliente: 1, aguardandoTerceiro: 0, semResponsavel: 1 },
    sla: { emRisco: 1, violadas: 0, cumprimentoPeriodo: 90 },
    horas: {
        faturavelMinutos: 2400,
        naoFaturavelMinutos: 300,
        porCliente: [
            { clienteId: '0199f0a0-0000-7000-8000-0000000000c1', nome: 'Padaria Bom Grão', minutos: 1500 },
            { clienteId: '0199f0a0-0000-7000-8000-0000000000c2', nome: 'Oficina Roda Viva', minutos: 900 },
        ],
    },
    contratos: [
        {
            contratoId: '0199f0a0-0000-7000-8000-0000000000e2',
            cliente: 'Oficina Roda Viva',
            tipo: 'BANCO_HORAS',
            franquiaMinutos: 600,
            consumidoMinutos: 780,
            percentual: 130,
        },
        {
            contratoId: '0199f0a0-0000-7000-8000-0000000000e1',
            cliente: 'Padaria Bom Grão',
            tipo: 'MENSAL_FIXO',
            franquiaMinutos: 1200,
            consumidoMinutos: 1035,
            percentual: 86,
        },
        {
            contratoId: '0199f0a0-0000-7000-8000-0000000000e4',
            cliente: 'Clínica Sorriso',
            tipo: 'AVULSO',
            franquiaMinutos: null,
            consumidoMinutos: 150,
            percentual: null,
        },
    ],
    tarefas: { vencidas: 0, proximasRecorrentes: [] },
})

const saudacao = (pagina: Page) => pagina.getByRole('heading', { level: 1, name: /, Ana$/ })

test.describe.configure({ mode: 'serial' })

// Conferência no navegador (design do F19, D7; convenções §6): o `vite preview` serve a CSP de produção do
// `public/_headers`; cada teste falha em qualquer `securitypolicyviolation` (em todas as abas e cargas) e cada tela e
// estado do passeio passa pelo axe sem violação séria ou crítica.
let violacoes: string[] = []

test.beforeEach(async ({ context }) => {
    violacoes = await vigiarCsp(context)
})

test.afterEach(async ({ page }) => {
    await semViolacaoCsp(violacoes, page)
})

async function conferirTela(page: Page) {
    await semViolacaoCsp(violacoes, page)
    await semViolacaoSeria(page)
}

test('cria a conta, mantém a sessão, navega e sai', async ({ page }) => {
    // O SPA vem com a CSP de produção, sem afrouxar (sem ela, "nenhuma violação" não diria nada).
    const resposta = await page.goto('/cadastro')
    const csp = resposta?.headers()['content-security-policy'] ?? ''
    expect(csp).toContain("style-src 'self' 'sha256-")
    expect(csp).not.toContain('unsafe-inline')
    await expect(page.getByLabel('Seu nome')).toBeVisible()
    await conferirTela(page)

    await page.getByLabel('Seu nome').fill(conta.nome)
    await page.getByLabel('E-mail').fill(conta.email)
    await page.getByLabel('Senha', { exact: true }).fill(conta.senha)
    await page.getByLabel('Nome da empresa').fill(conta.empresa)
    await page.getByLabel('CPF ou CNPJ').fill(conta.documento)
    // O tempo real abre assim que a casca aparece: confere que o SSE passa pelo proxy com o Bearer.
    const eventos = page.waitForResponse((r) => r.url().endsWith('/api/v1/eventos') && r.status() === 200)
    await page.getByRole('button', { name: 'Criar conta' }).click()

    await expect(saudacao(page)).toBeVisible()
    // Conta nova: a empresa ainda não envia a terceiros, e a casca explica (RF-AUT-06, F9-42).
    await expect(
        page.getByText(
            `Confirme seu e-mail para liberar convites, links do portal e avisos por e-mail aos clientes. Mandamos o link para ${conta.email}.`,
        ),
    ).toBeVisible()
    await eventos
    await conferirTela(page)

    // Recarregar recupera a sessão pelo cookie HttpOnly (ADR 0007).
    await page.reload()
    await expect(saudacao(page)).toBeVisible()

    // Ctrl+K leva a uma tela pelo nome.
    await page.keyboard.press('Control+k')
    await page.getByRole('searchbox', { name: 'Buscar' }).fill('clien')
    await expect(page.getByRole('menuitem', { name: 'Clientes' })).toBeVisible()
    await conferirTela(page)
    await page.getByRole('menuitem', { name: 'Clientes' }).click()
    await expect(page).toHaveURL(/\/clientes$/)
    await expect(page.getByRole('heading', { level: 1, name: 'Clientes' })).toBeVisible()

    await expect(page.getByRole('button', { name: /^Avisos/ })).toBeVisible()
    await conferirTela(page)

    // Listagens na tabela (F19g, F19h, F19i, F19j): ordem pelo cabeçalho, filtro de coluna e "Colunas" abertos, com a
    // CSP e o axe.
    for (const [rota, nome, filtro, ordenavel] of [
        ['/solicitacoes', 'Solicitações', 'Filtrar Responsável', '#'],
        ['/projetos', 'Projetos', 'Filtrar Projeto por cliente', 'Prazo'],
        ['/contratos', 'Contratos', 'Filtrar Cliente', 'Vigência'],
        ['/clientes', 'Clientes', 'Filtrar Responsável', 'Nome'],
        ['/recorrencias', 'Recorrências', 'Filtrar Tarefa por cliente', 'Próxima'],
        ['/configuracoes/auditoria', 'Registros da auditoria', 'Filtrar Período', 'Quando'],
    ] as const) {
        await page.goto(rota)
        const grade = page.getByRole('grid', { name: nome })
        await expect(grade).toBeVisible()
        await grade.getByRole('columnheader', { name: new RegExp(`^${ordenavel}`) }).click()
        await expect(page).toHaveURL(/ordem=/)
        await expect(grade.getByRole('columnheader', { name: new RegExp(`^${ordenavel}`) })).toHaveAttribute(
            'aria-sort',
            'ascending',
        )
        await conferirTela(page)
        await page.getByRole('button', { name: filtro }).click()
        await expect(page.getByRole('dialog', { name: filtro })).toBeVisible()
        await conferirTela(page)
        await page.keyboard.press('Escape')
        await page.keyboard.press('Escape')
        await expect(page.getByRole('dialog', { name: filtro })).toBeHidden()
        await expect(page.getByRole('button', { name: filtro })).toBeFocused()
        await page.getByRole('button', { name: 'Colunas' }).click()
        await expect(page.getByRole('dialog', { name: 'Colunas' })).toBeVisible()
        await conferirTela(page)
        await page.keyboard.press('Escape')
        await expect(page.getByRole('dialog', { name: 'Colunas' })).toBeHidden()
        await expect(page.getByRole('button', { name: 'Colunas' })).toBeFocused()
    }

    // Tela estreita (F19-26): a tabela rola dentro da própria caixa e a página não rola de lado.
    await page.setViewportSize({ width: 375, height: 800 })
    for (const [rota, nome] of [
        ['/solicitacoes', 'Solicitações'],
        ['/clientes', 'Clientes'],
        ['/recorrencias', 'Recorrências'],
        ['/configuracoes/auditoria', 'Registros da auditoria'],
    ] as const) {
        await page.goto(rota)
        await expect(page.getByRole('grid', { name: nome })).toBeVisible()
        expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(375)
        await conferirTela(page)
    }
    await page.setViewportSize({ width: 1280, height: 720 })

    await page.getByRole('button', { name: new RegExp(conta.nome) }).click()
    await expect(page.getByRole('menuitem', { name: 'Sair' })).toBeVisible()
    await conferirTela(page)
    await page.getByRole('menuitem', { name: 'Sair' }).click()
    await expect(page.getByRole('heading', { name: 'Entrar' })).toBeVisible()
    await conferirTela(page)

    // Sem sessão, o app manda para o login e volta para onde se queria ir.
    await page.goto('/clientes')
    await expect(page).toHaveURL(/\/entrar\?voltar=%2Fclientes/)
})

test('Panorama_ContaNovaESimulada_GraficosEAlternativasSemViolacaoDeCspNemDeAxe', async ({ page }) => {
    await page.goto('/entrar?voltar=%2Fpanorama')
    await page.getByLabel('E-mail').fill(conta.email)
    await page.getByLabel('Senha', { exact: true }).fill(conta.senha)
    await page.getByRole('button', { name: 'Entrar' }).click()
    await expect(page).toHaveURL(/\/panorama$/)

    // Panorama em gráficos (F19k): a conta nova não tem horas nem contrato, então vem o texto sem gráfico vazio
    // (F19-69); com o painel simulado (os números de uma empresa com horas e contratos, um deles acima de 100% e um sem
    // franquia), os três gráficos e as alternativas em texto abertas passam pela CSP de produção e pelo axe, e a troca
    // de período (as abas) também.
    await page.goto('/panorama')
    const contratos = page.getByRole('region', { name: 'Contratos este mês' })
    await expect(contratos.getByText('Nenhum contrato ativo.')).toBeVisible()
    await expect(page.getByRole('img')).toHaveCount(0)
    await conferirTela(page)
    await page.route('**/api/v1/dashboard?*', (rota) => {
        const url = new URL(rota.request().url())
        return rota.fulfill({ json: painelSimulado(url.searchParams.get('de')!, url.searchParams.get('ate')!) })
    })
    await page.reload()
    for (const nome of [
        'Horas faturáveis e não faturáveis no período',
        'Horas faturáveis por cliente no período',
        'Consumo dos contratos este mês',
    ]) {
        const grafico = page.getByRole('img', { name: nome })
        await expect(grafico).toBeVisible()
        await page.locator('figure', { has: grafico }).getByText('Ver os números').click()
        await expect(page.getByRole('table', { name: nome })).toBeVisible()
    }
    await expect(page.getByRole('table', { name: 'Consumo dos contratos este mês' })).toContainText(
        '130% (passou do contratado)',
    )
    await conferirTela(page)
    await page.getByRole('tab', { name: 'Mês passado' }).click()
    await expect(page).toHaveURL(/periodo=anterior/)
    await expect(page.getByRole('tabpanel', { name: 'Mês passado' })).toBeVisible()
    await expect(page.getByRole('img', { name: 'Consumo dos contratos este mês' })).toBeVisible()
    await conferirTela(page)
    await page.unroute('**/api/v1/dashboard?*')
})

test('recusa a senha errada e entra com a certa', async ({ page }) => {
    await page.goto('/entrar?voltar=%2Fclientes')
    await page.getByLabel('E-mail').fill(conta.email)
    await page.getByLabel('Senha', { exact: true }).fill('senha-errada-123')
    // O olho mostra a senha no navegador de verdade e não envia o formulário.
    await page.getByRole('button', { name: 'Mostrar senha' }).click()
    await expect(page.getByLabel('Senha', { exact: true })).toHaveAttribute('type', 'text')
    await expect(page.getByRole('alert')).toHaveCount(0)
    await page.getByRole('button', { name: 'Entrar' }).click()
    await expect(page.getByRole('alert')).toContainText('E-mail ou senha inválidos')
    await conferirTela(page)

    await page.getByLabel('Senha', { exact: true }).fill(conta.senha)
    await page.getByRole('button', { name: 'Entrar' }).click()
    await expect(page).toHaveURL(/\/clientes$/)

    // Auditoria (F19-61): a entrada fica na trilha, com o IP; "Detalhes" abre a linha de baixo, com a CSP e o axe, e
    // fechar devolve o foco ao botão.
    await page.goto('/configuracoes/auditoria')
    await expect(page.getByRole('grid', { name: 'Registros da auditoria' })).toBeVisible()
    const detalhes = page.getByRole('button', { name: 'Detalhes' }).first()
    await expect(detalhes).toBeVisible()
    await detalhes.click()
    await expect(detalhes).toHaveAttribute('aria-expanded', 'true')
    await expect(page.getByText('IP', { exact: true }).first()).toBeVisible()
    await conferirTela(page)
    await detalhes.click()
    await expect(detalhes).toHaveAttribute('aria-expanded', 'false')
    await expect(detalhes).toBeFocused()
})

test('duas abas renovando ao mesmo tempo não derrubam a sessão', async ({ page, context }) => {
    await page.goto('/entrar')
    await page.getByLabel('E-mail').fill(conta.email)
    await page.getByLabel('Senha', { exact: true }).fill(conta.senha)
    await page.getByRole('button', { name: 'Entrar' }).click()
    await expect(saudacao(page)).toBeVisible()

    const outra = await context.newPage()
    await outra.goto('/')
    await expect(saudacao(outra)).toBeVisible()

    // As duas recarregam juntas: sem a serialização entre abas, a segunda apresentaria o refresh já consumido e a
    // API revogaria todas as sessões (reuso).
    await Promise.all([page.reload(), outra.reload()])
    await expect(saudacao(page)).toBeVisible()
    await expect(saudacao(outra)).toBeVisible()

    await page.reload()
    await expect(saudacao(page)).toBeVisible()
})
