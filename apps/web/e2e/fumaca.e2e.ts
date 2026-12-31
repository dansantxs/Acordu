import { readFileSync } from 'node:fs'
import { expect, test, type Page } from '@playwright/test'
import { semViolacaoCsp, semViolacaoSeria, vigiarCsp } from './conferencias'
import { criarDadosDaFumaca, type DadosDaFumaca } from './dadosDaFumaca'
import { cnpjNovo } from './documentoDeTeste'
import { codigoDoAplicativo } from './totp'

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

test('MinhaConta_SessoesAbertasNaEquipeENoPortal_SemViolacaoDeCspNemDeAxe', async ({ page, request }) => {
    // Uma segunda sessão da mesma conta (outro "navegador", pela API), para a lista ter o que encerrar (F20b).
    const outroNavegador = await request.post('/api/v1/auth/login', {
        data: { email: conta.email, senha: conta.senha },
    })
    expect(outroNavegador.ok(), await outroNavegador.text()).toBe(true)
    await page.goto('/entrar?voltar=%2Fconta')
    await page.getByLabel('E-mail').fill(conta.email)
    await page.getByLabel('Senha', { exact: true }).fill(conta.senha)
    await page.getByRole('button', { name: 'Entrar' }).click()
    const lista = page.getByRole('list', { name: 'Sessões abertas' })
    await expect(lista.getByText('esta sessão')).toBeVisible()
    await conferirTela(page)

    // A confirmação recebe o foco e o devolve a quem a abriu; encerrar de verdade deixa só esta.
    const todas = page.getByRole('button', { name: 'Encerrar todas as outras' })
    await todas.click()
    const janela = page.getByRole('dialog', { name: 'Encerrar todas as outras sessões?' })
    await expect(janela).toBeVisible()
    await conferirTela(page)
    await page.keyboard.press('Escape')
    await expect(todas).toBeFocused()
    await todas.click()
    await janela.getByRole('button', { name: 'Encerrar as outras' }).click()
    await expect(lista.getByRole('listitem')).toHaveCount(1)
    await expect(page.getByRole('heading', { name: 'Sessões abertas' })).toBeFocused()
    await conferirTela(page)

    // No portal, com a API simulada (um contato com conta exigiria o convite por e-mail): a tela e a janela.
    const sessao = (id: string, atual: boolean) => ({
        id,
        navegador: 'Firefox 133',
        sistema: 'Windows',
        superficie: 'PORTAL',
        empresa: 'Estúdio Traço',
        abertaEm: '2026-12-01T12:00:00Z',
        ultimoUsoEm: '2026-12-22T13:05:00Z',
        atual,
    })
    // O perfil é da pessoa e da empresa do token de verdade: com outras, a tela esperaria o perfil certo (#403).
    const contato = (autorizacao: string) => {
        const { sub, tenant_id } = JSON.parse(
            Buffer.from(autorizacao.split('.')[1]!, 'base64url').toString(),
        ) as Record<string, string>
        return {
            usuarioId: sub,
            nome: 'Marta Souza',
            email: 'marta@exemplo.com',
            emailConfirmado: true,
            tenant: { id: tenant_id, nome: 'Estúdio Traço', fusoHorario: 'America/Sao_Paulo', situacao: 'ATIVA' },
            papel: 'Cliente',
            permissoes: ['portal.solicitacao.ver'],
            clienteId: 'c1',
            escopoPortal: 'PROPRIAS',
            tenants: [],
            textosPendentes: [],
        }
    }
    const respostas: Record<string, unknown> = {
        '/api/v1/portal/eu': {
            contato: { id: 'k1', nome: 'Marta Souza', email: 'marta@exemplo.com' },
            cliente: { id: 'c1', nome: 'Padaria Bom Grão' },
            prestador: { nome: 'Estúdio Traço', logoUrl: null },
            escopoPortal: 'PROPRIAS',
            veContratos: false,
            envioDisponivel: true,
            solicitacaoId: null,
        },
        '/api/v1/auth/conta/sessoes': [sessao('s-1', true), sessao('s-2', false)],
    }
    await page.route('**/api/v1/**', (rota) => {
        const caminho = new URL(rota.request().url()).pathname
        if (caminho === '/api/v1/auth/eu')
            return rota.fulfill({ json: contato(rota.request().headers()['authorization']!) })
        if (caminho in respostas) return rota.fulfill({ json: respostas[caminho] })
        return caminho === '/api/v1/eventos' ? rota.fulfill({ status: 204 }) : rota.fallback()
    })
    await page.goto('/portal/conta')
    await expect(page.getByRole('heading', { level: 1, name: 'Minha conta' })).toBeVisible()
    await expect(lista.getByRole('listitem')).toHaveCount(2)
    await conferirTela(page)
    await page.getByRole('button', { name: /^Encerrar a sessão do / }).click()
    await expect(page.getByRole('dialog')).toBeVisible()
    await conferirTela(page)
    await page.keyboard.press('Escape')
    await page.setViewportSize({ width: 375, height: 800 })
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(375)
    await conferirTela(page)
    await page.unrouteAll({ behavior: 'ignoreErrors' })
})

/** Segura cada pedido da rota por um instante, para dar tempo de um segundo Enter, e devolve quantos saíram. */
async function comEsperaNoEnvio(page: Page, rota: string) {
    let pedidos = 0
    await page.route(rota, async (chamada) => {
        pedidos++
        await new Promise((resolver) => setTimeout(resolver, 400))
        await chamada.continue()
    })
    return () => pedidos
}

test('SegundoFator_LigarEntrarComOCodigoEDesligar_SoPeloTecladoSemViolacaoDeCspNemDeAxe', async ({ page }) => {
    // Na conta da fumaça, que termina com o segundo fator desligado (F20g): os testes seguintes entram só com a senha.
    const entrarNaConta = async () => {
        await page.goto('/entrar?voltar=%2Fconta')
        await page.getByLabel('E-mail').fill(conta.email)
        await page.getByLabel('Senha', { exact: true }).fill(conta.senha)
        await page.keyboard.press('Enter')
    }
    const secao = page.getByRole('region', { name: 'Segundo fator' })
    const campo = page.getByLabel('Código do aplicativo autenticador')
    const codigos = secao.getByRole('list', { name: 'Códigos de recuperação' }).getByRole('listitem')

    // Ligar, só pelo teclado: senha, QR (com a chave em texto), código e códigos de recuperação.
    await entrarNaConta()
    const ligar = secao.getByRole('button', { name: 'Ligar o segundo fator' })
    await expect(ligar).toBeVisible()
    await conferirTela(page)
    await ligar.focus()
    await page.keyboard.press('Enter')
    await expect(secao.getByLabel('Senha da conta')).toBeFocused()
    await page.keyboard.type(conta.senha)
    await page.keyboard.press('Enter')
    await expect(secao.getByRole('heading', { name: 'Cadastre a conta no aplicativo' })).toBeFocused()
    await expect(secao.getByRole('img', { name: /^QR code/ })).toBeVisible()
    await conferirTela(page)
    const chave = (await secao.locator('code').innerText()).replace(/\s/g, '')
    await page.keyboard.press('Tab')
    await page.keyboard.press('Tab')
    // Código errado: o erro no campo focado; digitar por cima e Enter manda de novo.
    const passo = Math.floor(Date.now() / 30_000)
    const certo = codigoDoAplicativo(chave, passo)
    await page.keyboard.type(certo === '000000' ? '111111' : '000000')
    await page.keyboard.press('Enter')
    await expect(campo).toHaveAccessibleDescription(/Código incorreto\./)
    await expect(campo).toBeFocused()
    await conferirTela(page)
    await page.keyboard.type(certo)
    // Enter duas vezes com o envio no ar: vai uma vez só, e os códigos, que não se repetem, ficam na tela.
    const confirmacoes = await comEsperaNoEnvio(page, '**/auth/conta/segundo-fator/confirmacao')
    await page.keyboard.press('Enter')
    await page.keyboard.press('Enter')
    await expect(secao.getByRole('heading', { name: 'Guarde os códigos de recuperação' })).toBeFocused()
    expect(confirmacoes()).toBe(1)
    await expect(codigos).toHaveCount(10)
    const [primeiro] = await codigos.allInnerTexts()
    await conferirTela(page)
    const baixado = page.waitForEvent('download')
    await secao.getByRole('button', { name: 'Baixar .txt' }).press('Enter')
    expect((await baixado).suggestedFilename()).toBe('acordu-codigos-de-recuperacao.txt')
    await secao.getByRole('button', { name: 'Já guardei os códigos' }).press('Enter')
    await expect(secao.getByText('Restam 10 códigos de recuperação.')).toBeVisible()
    await conferirTela(page)

    // Entrar de novo: a etapa do código, com um de recuperação, leva ao destino pedido.
    await page.getByRole('button', { name: new RegExp(conta.nome) }).click()
    await page.getByRole('menuitem', { name: 'Sair' }).click()
    await expect(page).toHaveURL(/\/entrar/)
    await entrarNaConta()
    await expect(campo).toBeFocused()
    await conferirTela(page)
    await page.keyboard.press('Tab')
    await page.keyboard.press('Enter')
    await expect(page.getByLabel('Código de recuperação')).toBeFocused()
    await conferirTela(page)
    await page.keyboard.type(primeiro!)
    const entradas = await comEsperaNoEnvio(page, '**/auth/login/codigo')
    await page.keyboard.press('Enter')
    await page.keyboard.press('Enter')
    await expect(page).toHaveURL(/\/conta$/)
    expect(entradas()).toBe(1)
    await expect(secao.getByText('Restam 9 códigos de recuperação.')).toBeVisible()

    // Desligar, com a senha e o código do passo seguinte (o do anterior já foi gasto).
    await secao.getByRole('button', { name: 'Desligar o segundo fator' }).press('Enter')
    await page.keyboard.type(conta.senha)
    await conferirTela(page)
    const daSecao = secao.getByLabel('Código do aplicativo autenticador')
    await daSecao.fill(codigoDoAplicativo(chave, Math.max(passo + 1, Math.floor(Date.now() / 30_000))))
    await daSecao.press('Enter')
    await expect(secao.getByText('Desligado: você entra só com a senha.')).toBeVisible()
    await expect(secao.getByRole('heading', { name: 'Segundo fator' })).toBeFocused()
})

test('LinksDaTrocaDeEmail_LinkQueNaoVale_PedemCliqueESemViolacaoDeCspNemDeAxe', async ({ page }) => {
    // Os dois links da troca de e-mail (F20d), públicos, com um token que não existe: a página tira o token da URL, só
    // chama a API depois do clique e mostra a mesma recusa (F20-16).
    for (const { link, rota, acao, recusa } of [
        {
            link: '/conta/email/token-que-nao-existe',
            rota: '/conta/email',
            acao: 'Confirmar o novo e-mail',
            recusa: /^Este link de confirmação não vale mais/,
        },
        {
            link: '/conta/email/nao-fui-eu/token-que-nao-existe',
            rota: '/conta/email/nao-fui-eu',
            acao: 'Cancelar a troca',
            recusa: /^Este link não vale mais/,
        },
    ]) {
        await page.goto(link)
        const botao = page.getByRole('button', { name: acao })
        await expect(botao).toBeVisible()
        await expect(page).toHaveURL(new RegExp(`${rota}/?$`))
        await conferirTela(page)

        await botao.click()

        await expect(page.getByRole('alert')).toContainText(recusa)
        await conferirTela(page)
    }
})

// ---- Conferências do conjunto (F19n) ---------------------------------------------------------------------------------
// O passeio completo com dados de verdade (F19-83, F19-94): as seis listagens com linhas, a troca de aba e a exportação;
// as telas com abas e escolhas fora das listagens; a página do contrato e o Panorama com os gráficos; os dois temas e os
// três couros; e o que cada tela baixa (F19-96 a F19-98). Sempre com a CSP de produção e o axe.

let dados: DadosDaFumaca | undefined

const LISTAGENS = [
    { rota: '/solicitacoes', nome: 'Solicitações', listagem: 'solicitacoes', linha: 'Forno não liga' },
    { rota: '/clientes', nome: 'Clientes', listagem: 'clientes', linha: 'Padaria Bom Grão' },
    { rota: '/contratos', nome: 'Contratos', listagem: 'contratos', linha: 'Padaria Bom Grão' },
    { rota: '/projetos', nome: 'Projetos', listagem: 'projetos', linha: 'Cardápio novo' },
    { rota: '/recorrencias', nome: 'Recorrências', listagem: 'recorrencias', linha: 'Revisão mensal do forno' },
    { rota: '/configuracoes/auditoria', nome: 'Registros da auditoria', listagem: 'auditoria', linha: null },
] as const

const GRAFICOS_DO_PANORAMA = [
    'Horas faturáveis e não faturáveis no período',
    'Horas faturáveis por cliente no período',
    'Consumo dos contratos este mês',
]

async function entrar(page: Page, voltar = '/') {
    await page.goto(`/entrar?voltar=${encodeURIComponent(voltar)}`)
    await page.getByLabel('E-mail').fill(conta.email)
    await page.getByLabel('Senha', { exact: true }).fill(conta.senha)
    await page.getByRole('button', { name: 'Entrar' }).click()
    await expect(page).toHaveURL(new RegExp(`${voltar === '/' ? '/$' : voltar.replace(/[?]/g, '\\?')}`))
}

/** Tab (só o teclado) até o elemento receber o foco; falha se não chegar em `maximo` toques. */
async function tabAte(page: Page, alvo: ReturnType<Page['locator']>, maximo = 120) {
    for (let i = 0; i < maximo; i++) {
        if (await alvo.evaluate((e) => e === document.activeElement)) return
        await page.keyboard.press('Tab')
    }
    await expect(alvo).toBeFocused()
}

/** As alternativas em texto abertas (cada "Ver os números"), com a tabela do mesmo nome do gráfico. */
async function abrirAlternativas(page: Page, nomes: string[]) {
    for (const nome of nomes) {
        const grafico = page.getByRole('img', { name: nome })
        await expect(grafico).toBeVisible()
        const figura = page.locator('figure', { has: grafico })
        if (!(await figura.locator('details').evaluate((d) => (d as HTMLDetailsElement).open)))
            await figura.getByText('Ver os números').click()
        await expect(page.getByRole('table', { name: nome })).toBeVisible()
    }
}

test('Passeio_ListagensComLinhasAbasJanelasEGraficos_SemViolacaoDeCspNemDeAxeESoComOTeclado', async ({
    page,
    request,
}) => {
    test.setTimeout(240_000)
    dados = await criarDadosDaFumaca(request, conta)
    await entrar(page)

    // As seis listagens com linhas: cada aba aponta para o painel que existe (axe: aria-controls com alvo) e "Exportar
    // CSV" baixa o arquivo da lista com a data no nome, sem violação de CSP.
    for (const l of LISTAGENS) {
        await page.goto(l.rota)
        const grade = page.getByRole('grid', { name: l.nome })
        await expect(grade).toBeVisible()
        if (l.linha) await expect(grade.getByRole('link', { name: l.linha })).toBeVisible()
        else await expect(grade.getByRole('rowheader').first()).toBeVisible()
        const abas = page.getByRole('tab')
        if ((await abas.count()) > 1) {
            await abas.nth(1).click()
            await expect(abas.nth(1)).toHaveAttribute('aria-selected', 'true')
            await expect(page.getByRole('tabpanel')).toBeVisible()
            await conferirTela(page)
            await abas.nth(0).click()
            await expect(grade).toBeVisible()
        }
        const baixando = page.waitForEvent('download')
        await page.getByRole('button', { name: 'Exportar CSV' }).click()
        const arquivo = await baixando
        expect(arquivo.suggestedFilename()).toMatch(new RegExp(`^${l.listagem}-\\d{4}-\\d{2}-\\d{2}\\.csv$`))
        await conferirTela(page)
    }

    // Escolher um valor no menu de filtro (não só abri-lo), com a CSP e o axe (F19-83).
    await page.goto('/solicitacoes')
    await page.getByRole('button', { name: /^Filtrar Prioridade/ }).click()
    await page.getByRole('dialog', { name: 'Filtrar Prioridade' }).getByRole('combobox').fill('Alta')
    await page.getByRole('option', { name: 'Alta', exact: true }).click()
    await expect(page).toHaveURL(/[?&]prioridade=/)
    await expect(page.getByRole('button', { name: 'Filtrar Prioridade, filtrado: Alta' })).toBeVisible()
    await conferirTela(page)

    // Abas e escolhas das outras telas (o mesmo par de cores e o mesmo painel das listagens).
    await page.goto('/tarefas')
    await page.getByRole('tab', { name: 'Concluídas' }).click()
    await expect(page.getByRole('tabpanel', { name: 'Concluídas' })).toBeVisible()
    await conferirTela(page)
    await page.goto('/agenda')
    // O rádio do React Aria fica sob o rótulo: clica-se no rótulo, como a pessoa.
    await page.locator('label', { hasText: 'Por cliente' }).click()
    await expect(page.getByRole('radio', { name: 'Por cliente' })).toBeChecked()
    await conferirTela(page)
    await page.getByRole('tab', { name: 'Plano da semana' }).click()
    await expect(page.getByRole('tabpanel', { name: 'Plano da semana' })).toBeVisible()
    await conferirTela(page)
    await page.goto('/relatorios/horas')
    await page.getByRole('tab', { name: 'Contrato' }).click()
    await expect(page.getByRole('tabpanel', { name: 'Contrato' })).toBeVisible()
    await conferirTela(page)
    await page.goto(`/clientes/${dados.clienteId}`)
    await page.getByRole('tab', { name: 'Contratos' }).click()
    await expect(page.getByRole('tabpanel', { name: 'Contratos' })).toBeVisible()
    await conferirTela(page)
    await page.goto(`/solicitacoes/${dados.solicitacaoId}`)
    await expect(page.getByRole('radiogroup', { name: 'Tipo de mensagem' })).toBeVisible()
    await conferirTela(page)
    await page.goto('/recorrencias?nova=1')
    await expect(page.getByRole('dialog', { name: 'Nova recorrência' })).toBeVisible()
    await conferirTela(page)

    // Página do contrato (F19m): o gráfico com nome e a alternativa em texto; só o teclado chega a "Ver os números" e ao
    // link de um mês (F19-92, F19-93); a janela de ajuste (com a escolha do sentido) também passa.
    await page.goto(`/contratos/${dados.contratoId}`)
    const evolucao = page.getByRole('img', { name: 'Evolução do consumo' })
    await expect(evolucao).toBeVisible()
    expect(await evolucao.evaluate((e) => e.tagName)).toBe('CANVAS')
    await conferirTela(page)
    const verOsNumeros = page.locator('figure', { has: evolucao }).locator('summary')
    await page.getByRole('heading', { level: 1 }).click()
    await tabAte(page, verOsNumeros)
    await page.keyboard.press('Enter')
    const numeros = page.getByRole('table', { name: 'Evolução do consumo' })
    await expect(numeros).toBeVisible()
    await expect(numeros.getByRole('rowheader').first()).toBeVisible()
    await conferirTela(page)
    const primeiroMes = numeros.getByRole('link').first()
    await page.keyboard.press('Tab')
    await expect(primeiroMes).toBeFocused()
    await page.keyboard.press('Enter')
    await expect(page).toHaveURL(/[?&]mes=\d{4}-\d{2}/)
    await page.getByRole('button', { name: 'Ajustar saldo' }).click()
    await expect(page.getByRole('dialog', { name: 'Ajustar saldo' })).toBeVisible()
    await conferirTela(page)
    await page.keyboard.press('Escape')

    // Panorama com os números de verdade (F19k): os três gráficos e as alternativas; só o teclado chega ao link do
    // cliente na alternativa das horas por cliente e abre a ficha (F19-93).
    await page.goto('/panorama')
    for (const nome of GRAFICOS_DO_PANORAMA) await expect(page.getByRole('img', { name: nome })).toBeVisible()
    await abrirAlternativas(page, GRAFICOS_DO_PANORAMA)
    await conferirTela(page)
    await page.reload()
    const porCliente = page.getByRole('img', { name: 'Horas faturáveis por cliente no período' })
    await expect(porCliente).toBeVisible()
    await page.getByRole('heading', { level: 1 }).click()
    await tabAte(page, page.locator('figure', { has: porCliente }).locator('summary'))
    await page.keyboard.press('Enter')
    const cliente = page.getByRole('table', { name: 'Horas faturáveis por cliente no período' }).getByRole('link', {
        name: 'Padaria Bom Grão',
    })
    await tabAte(page, cliente, 5)
    await page.keyboard.press('Enter')
    await expect(page).toHaveURL(new RegExp(`/clientes/${dados.clienteId}$`))

    // E ao link do contrato, na alternativa do consumo (o terceiro dos links do F19-93).
    await page.goto('/panorama')
    const consumo = page.getByRole('img', { name: 'Consumo dos contratos este mês' })
    await expect(consumo).toBeVisible()
    await page.getByRole('heading', { level: 1 }).click()
    await tabAte(page, page.locator('figure', { has: consumo }).locator('summary'))
    await page.keyboard.press('Enter')
    const contrato = page.getByRole('table', { name: 'Consumo dos contratos este mês' }).getByRole('link').first()
    await tabAte(page, contrato, 5)
    await page.keyboard.press('Enter')
    await expect(page).toHaveURL(new RegExp(`/contratos/${dados.contratoId}$`))
})

test('TemasECouros_ListagensEGraficosNasSeisCombinacoes_SemViolacaoDeCspNemDeAxeEOGraficoMudaSemRecarregar', async ({
    page,
}) => {
    test.setTimeout(420_000)
    expect(dados, 'o passeio anterior cria os dados').toBeDefined()
    // Sem transição de cor (estilos.css): o axe mede o contraste das cores finais logo depois de trocar.
    await page.emulateMedia({ reducedMotion: 'reduce' })
    await entrar(page, `/contratos/${dados!.contratoId}`)
    const evolucao = page.getByRole('img', { name: 'Evolução do consumo' })
    await expect(evolucao).toBeVisible()

    const menu = async () => {
        await page.getByRole('button', { name: new RegExp(conta.nome) }).click()
        await expect(page.getByRole('menu')).toBeVisible()
    }
    const escolher = async (tema: 'claro' | 'escuro', couro: 'Café' | 'Conhaque' | 'Bordô') => {
        const atual = await page.locator('html').getAttribute('data-tema')
        if ((atual ?? 'claro') !== tema) {
            await menu()
            await page.getByRole('menuitem', { name: /^Tema escuro/ }).click()
            await expect(page.locator('html')).toHaveAttribute('data-tema', tema)
        }
        await menu()
        await page.getByRole('menuitem', { name: new RegExp(`^Couro ${couro}`) }).click()
        await expect(page.getByRole('menu')).toBeHidden()
        const valor = { Café: null, Conhaque: 'conhaque', Bordô: 'bordo' }[couro]
        if (valor) await expect(page.locator('html')).toHaveAttribute('data-couro', valor)
        else await expect(page.locator('html')).not.toHaveAttribute('data-couro')
    }

    // A tabela e o gráfico mudam junto com o tema e o couro, sem recarregar (F19-86): a marca na página continua, e o
    // desenho do gráfico muda.
    await page.evaluate(() => Object.assign(window, { semRecarregar: true }))
    let antes = await evolucao.screenshot()
    for (const [tema, couro] of [
        ['escuro', 'Café'],
        ['escuro', 'Bordô'],
        ['claro', 'Conhaque'],
    ] as const) {
        await escolher(tema, couro)
        await expect.poll(async () => (await evolucao.screenshot()).equals(antes)).toBe(false)
        antes = await evolucao.screenshot()
    }
    expect(await page.evaluate(() => (window as { semRecarregar?: boolean }).semRecarregar)).toBe(true)

    for (const tema of ['claro', 'escuro'] as const)
        for (const couro of ['Café', 'Conhaque', 'Bordô'] as const) {
            await escolher(tema, couro)
            for (const l of LISTAGENS) {
                await page.goto(l.rota)
                await expect(page.getByRole('grid', { name: l.nome })).toBeVisible()
                await conferirTela(page)
            }
            // Um menu de filtro e "Colunas" abertos em cada combinação (a fila).
            await page.goto('/solicitacoes')
            await page.getByRole('button', { name: /^Filtrar Prioridade/ }).click()
            await expect(page.getByRole('dialog', { name: /^Filtrar Prioridade/ })).toBeVisible()
            await conferirTela(page)
            await page.keyboard.press('Escape')
            await page.keyboard.press('Escape')
            await page.getByRole('button', { name: 'Colunas' }).click()
            await expect(page.getByRole('dialog', { name: 'Colunas' })).toBeVisible()
            await conferirTela(page)
            await page.keyboard.press('Escape')

            await page.goto('/panorama')
            await abrirAlternativas(page, GRAFICOS_DO_PANORAMA)
            await conferirTela(page)
            await page.goto(`/contratos/${dados!.contratoId}`)
            await abrirAlternativas(page, ['Evolução do consumo'])
            await conferirTela(page)
        }
})

/** Arquivos `tabela` e `graficos` pedidos pela página (o agrupamento do build, ADR 0019, item 6). */
function vigiarArquivos(page: Page) {
    const pedidos: string[] = []
    page.on('request', (r) => {
        const nome = /\/assets\/(tabela|graficos)-[\w-]+\.js$/.exec(new URL(r.url()).pathname)?.[1]
        if (nome) pedidos.push(nome)
    })
    return pedidos
}

test('Tamanho_TelasSemTabelaNemGraficosListagensComUmaTabelaSoEGraficosSoOndeHa_ArquivosBaixadosNaTela', async ({
    page,
    browser,
}) => {
    expect(dados, 'o passeio cria o contrato com horas, para o Panorama ter gráfico').toBeDefined()
    const pedidos = vigiarArquivos(page)
    await entrar(page)
    const lateral = page.getByRole('navigation', { name: 'Principal' })

    // Hoje e Tarefas não baixam a tabela nem os gráficos (F19-96).
    await expect(saudacao(page)).toBeVisible()
    await lateral.getByRole('link', { name: 'Tarefas' }).click()
    // A tela já montou: o que ela importa (estático ou sob demanda ao abrir) já foi pedido. Sem `networkidle`: a
    // conexão do tempo real fica aberta.
    await expect(page.getByRole('heading', { level: 1, name: 'Tarefas' })).toBeVisible()
    expect(pedidos).toEqual([])

    // As listagens baixam a tabela uma vez só, a mesma para todas, e nenhuma baixa os gráficos (F19-97).
    for (const [item, nome] of [
        ['Clientes', 'Clientes'],
        ['Contratos', 'Contratos'],
        ['Solicitações', 'Solicitações'],
        ['Projetos', 'Projetos'],
        ['Recorrências', 'Recorrências'],
    ] as const) {
        await lateral.getByRole('link', { name: item }).click()
        await expect(page.getByRole('grid', { name: nome })).toBeVisible()
    }
    await lateral.getByRole('link', { name: 'Configurações' }).click()
    await page.getByRole('navigation', { name: 'Seções' }).getByRole('link', { name: 'Auditoria' }).click()
    await expect(page.getByRole('grid', { name: 'Registros da auditoria' })).toBeVisible()
    expect(pedidos).toEqual(['tabela'])

    // Os gráficos só no Panorama (e na página do contrato).
    await lateral.getByRole('link', { name: 'Panorama' }).click()
    await expect(page.getByRole('img', { name: 'Consumo dos contratos este mês' })).toBeVisible()
    expect(pedidos).toEqual(['tabela', 'graficos'])

    // O portal e a área de operação, sem sessão da equipe, não baixam nenhum dos dois (F19-98).
    for (const rota of ['/portal', '/operacao']) {
        const contexto = await browser.newContext()
        const outra = await contexto.newPage()
        const deles = vigiarArquivos(outra)
        await outra.goto(rota)
        await expect(outra.getByRole('heading', { level: 1 }).first()).toBeVisible()
        expect(deles, rota).toEqual([])
        await contexto.close()
    }
})

/** A área de operação com a API simulada (a fumaça não tem operador: `Operacao__Operadores` fica vazio na CI). */
const empresaSimulada = (id: string, nome: string, situacao: string) => ({
    id,
    nome,
    documento: null,
    situacao,
    demonstracao: false,
    criadaEm: '2026-10-06T13:00:00Z',
    fimDoTeste: null,
    somenteLeituraDesde: null,
    canceladaEm: null,
    expurgoPrevistoEm: null,
    criador: { nome: 'Ana Prado', email: 'ana@exemplo.com' },
    pessoasNaEquipe: 3,
})

test('AreaDeOperacao_AbasDasEmpresas_SemViolacaoDeCspNemDeAxeESemTabelaNemGraficos', async ({ page }) => {
    const pedidos = vigiarArquivos(page)
    await page.route('**/api/v1/operacao/**', (rota) => {
        const url = new URL(rota.request().url())
        if (url.pathname.endsWith('/operacao/sessao'))
            return rota.fulfill({
                json: { desafio: 'desafio-de-teste', expiraEm: new Date(Date.now() + 5 * 60_000).toISOString() },
            })
        if (url.pathname.endsWith('/operacao/sessao/codigo'))
            return rota.fulfill({
                json: {
                    accessToken: 'token-de-teste',
                    expiraEm: new Date(Date.now() + 30 * 60_000).toISOString(),
                    tipo: 'OPERACAO',
                },
            })
        if (url.pathname.endsWith('/segundo-fator/desligamento'))
            return rota.request().postDataJSON().email === 'sem-fator@exemplo.com'
                ? rota.fulfill({
                      status: 400,
                      contentType: 'application/problem+json',
                      json: {
                          type: 'https://acordu.app.br/erros/validacao',
                          status: 400,
                          errors: { email: ['Esta conta não tem o segundo fator ligado.'] },
                      },
                  })
                : rota.fulfill({ status: 204 })
        if (url.pathname.endsWith('/operacao/empresas')) {
            const fase = url.searchParams.get('situacao') ?? url.searchParams.get('fase')
            const itens = [
                empresaSimulada('0193a1b2-0000-7000-8000-000000000001', 'Estúdio Traço', 'ATIVA'),
                empresaSimulada('0193a1b2-0000-7000-8000-000000000002', 'Oficina Roda Viva', 'VENCIDA'),
            ].filter((e) => !fase || e.situacao === fase)
            return rota.fulfill({ json: { itens, pagina: 1, tamanhoPagina: 25, total: itens.length } })
        }
        return rota.fulfill({ json: { itens: [], pagina: 1, tamanhoPagina: 25, total: 0 } })
    })
    await page.goto('/operacao')
    await page.getByLabel('E-mail').fill('operacao@exemplo.com')
    await page.getByLabel('Senha', { exact: true }).fill('umasenhaboa')
    await conferirTela(page)
    await page.getByRole('button', { name: 'Entrar' }).click()
    // A etapa do código (F20-62), com o foco no campo.
    const codigo = page.getByLabel('Código do aplicativo autenticador')
    await expect(codigo).toBeFocused()
    await conferirTela(page)
    await codigo.fill('123456')
    await page.getByRole('button', { name: 'Entrar' }).click()
    await expect(page.getByRole('link', { name: 'Estúdio Traço' })).toBeVisible()
    await conferirTela(page)
    const abas = page.getByRole('tab')
    await abas.nth(1).click()
    await expect(abas.nth(1)).toHaveAttribute('aria-selected', 'true')
    await expect(page.getByRole('tabpanel')).toBeVisible()
    await conferirTela(page)

    // Desligar o segundo fator de uma conta (F20-65, F20-66): a confirmação, a recusa no campo e o foco de volta a ele.
    await page.getByRole('link', { name: 'Segundo fator' }).click()
    const email = page.getByLabel('E-mail da conta')
    await email.fill('sem-fator@exemplo.com')
    await email.press('Enter')
    await expect(page.getByRole('dialog')).toContainText('Confira fora do sistema')
    await conferirTela(page)
    await page.getByRole('button', { name: 'Conferi, desligar' }).click()
    await expect(page.getByText('Esta conta não tem o segundo fator ligado.')).toBeVisible()
    await expect(page.getByRole('dialog')).toHaveCount(0)
    await expect(email).toBeFocused()
    await conferirTela(page)
    await email.fill('ana@exemplo.com')
    await page.getByRole('button', { name: 'Desligar o segundo fator' }).click()
    await page.getByRole('button', { name: 'Conferi, desligar' }).click()
    await expect(page.getByText('Segundo fator de ana@exemplo.com desligado.')).toBeVisible()
    await expect(email).toHaveValue('')
    await expect(email).toBeFocused()
    await conferirTela(page)
    expect(pedidos).toEqual([])
})

test('Importacao_ClientesEContatosSoPeloTecladoNosDoisTemasEEm375px_SemViolacaoDeCspNemDeAxe', async ({ page }) => {
    // F21f (F21-56, F21-65 a F21-69), com a API de verdade: o arquivo escolhido, a prévia, o resultado e as recusadas.
    test.setTimeout(120_000)
    const nome = (n: number) => `Importado ${String(n).padStart(2, '0')} ${sufixo}`
    const comHtml = `<img src=x onerror=alert(1)> ${sufixo}`
    const linhas = [
        'Nome;Documento;E-mail;Coluna minha',
        `${comHtml};;;`,
        ...Array.from({ length: 55 }, (_, i) => `${nome(i + 1)};;;`),
        `Com erro ${sufixo};123;sem-arroba;`,
        `${nome(1)};;;`,
    ]
    const escolher = async (rotulo: string, conteudo: string) => {
        const abrindo = page.waitForEvent('filechooser')
        await tabAte(page, page.getByRole('button', { name: rotulo }), 40)
        await page.keyboard.press('Enter')
        const arquivo = { name: 'planilha.csv', mimeType: 'text/csv', buffer: Buffer.from(`\uFEFF${conteudo}`) }
        await (await abrindo).setFiles(arquivo)
    }
    const estreita = async () => {
        await page.setViewportSize({ width: 375, height: 800 })
        // A tabela rola dentro da própria caixa, e a página não rola de lado (F21-69).
        expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(375)
        const caixa = grade.locator('xpath=..')
        expect(await caixa.evaluate((e) => e.scrollWidth > e.clientWidth)).toBe(true)
        await conferirTela(page)
        await page.setViewportSize({ width: 1280, height: 720 })
    }
    const mudarTema = async (tema: 'claro' | 'escuro') => {
        await page.getByRole('button', { name: new RegExp(conta.nome) }).click()
        await page.getByRole('menuitem', { name: /^Tema escuro/ }).click()
        await expect(page.locator('html')).toHaveAttribute('data-tema', tema)
        await page.keyboard.press('Escape')
        await expect(page.getByRole('menu')).toHaveCount(0)
    }
    const grade = page.getByRole('grid', { name: 'Linhas do arquivo' })
    // O elemento com o foco, alcançado pelo teclado, tem contorno ou anel (F21-66).
    const focoVisivel = async () =>
        expect(
            await page.evaluate(() => {
                const e = getComputedStyle(document.activeElement!)
                return (e.outlineStyle !== 'none' && parseFloat(e.outlineWidth) > 0) || e.boxShadow !== 'none'
            }),
        ).toBe(true)

    await page.emulateMedia({ reducedMotion: 'reduce' })
    await entrar(page, '/clientes')
    await expect(page.getByRole('grid', { name: 'Clientes' })).toBeVisible()
    await tabAte(page, page.getByRole('link', { name: 'Importar', exact: true }))
    await page.keyboard.press('Enter')
    await expect(page).toHaveURL(/\/clientes\/importar$/)
    await expect(page.getByRole('radiogroup', { name: 'O que importar' })).toBeVisible()
    await conferirTela(page)
    // Também a tela antes da prévia e o erro do arquivo nos dois temas (F21-68).
    await mudarTema('escuro')
    await conferirTela(page)

    const modelo = page.waitForEvent('download')
    await tabAte(page, page.getByRole('button', { name: 'Baixar o modelo de clientes' }))
    await focoVisivel()
    await page.keyboard.press('Enter')
    expect((await modelo).suggestedFilename()).toBe('modelo-clientes.csv')

    // Erro do arquivo inteiro: anunciado, e o mesmo botão escolhe outro.
    await escolher('Escolher o arquivo', 'Coluna\nvalor\n')
    await expect(page.getByRole('alert')).toContainText('Nome')
    await conferirTela(page)
    await mudarTema('claro')
    await conferirTela(page)

    await escolher('Escolher outro arquivo', linhas.join('\r\n'))
    await expect(page.getByText('58 linhas no arquivo: 56 clientes novos, 0 já existem e 2 com erro.')).toBeVisible()
    await expect(page.getByText(/Colunas que não entram na importação: Coluna minha/)).toBeVisible()
    await expect(grade.getByText(comHtml)).toBeVisible()
    await expect(grade.locator('img')).toHaveCount(0)
    await conferirTela(page)
    await estreita()
    await mudarTema('escuro')
    await conferirTela(page)
    await estreita()

    // Percorre a prévia: página 2, filtro das com erro e a grade pelas setas.
    await tabAte(page, page.getByRole('button', { name: 'Próxima' }))
    await focoVisivel()
    await page.keyboard.press('Enter')
    await expect(page.getByText('Página 2 de 2 · 58 no total')).toBeVisible()
    await expect(grade.getByText(`Com erro ${sufixo}`)).toBeVisible()
    await conferirTela(page)
    await page.getByRole('radio', { name: 'Todas (58)' }).focus()
    for (let i = 0; i < 3; i++) await page.keyboard.press('ArrowRight')
    await expect(page.getByRole('radio', { name: 'Com erro (2)' })).toBeChecked()
    await expect(grade.getByRole('row')).toHaveCount(3)
    await conferirTela(page)

    // Dois Enter com o pedido no ar: uma importação só, e o foco vai ao título do resultado.
    const confirmacoes = await comEsperaNoEnvio(page, '**/importacoes/clientes')
    await page.getByRole('heading', { name: 'Arquivo' }).focus()
    await tabAte(page, page.getByRole('button', { name: 'Importar 56 clientes' }), 40)
    await focoVisivel()
    await page.keyboard.press('Enter')
    await page.keyboard.press('Enter')
    await expect(page.getByRole('heading', { name: 'Importação terminada' })).toBeFocused()
    await focoVisivel()
    expect(confirmacoes()).toBe(1)
    await expect(page.getByText('56 clientes importados, 0 já existiam e 2 linhas recusadas.')).toBeVisible()
    await conferirTela(page)
    await estreita()
    await mudarTema('claro')
    await conferirTela(page)

    const baixando = page.waitForEvent('download')
    await page.getByRole('heading', { name: 'Importação terminada' }).focus()
    await tabAte(page, page.getByRole('button', { name: 'Baixar as linhas com erro' }), 40)
    await focoVisivel()
    await page.keyboard.press('Enter')
    const recusadas = await baixando
    expect(recusadas.suggestedFilename()).toBe('clientes-recusados.csv')
    const csv = readFileSync(await recusadas.path(), 'utf8')
    expect(csv).toMatch(/^\uFEFFNome;/)
    expect(csv).toContain(`Com erro ${sufixo};`)
    expect(csv.trim().split('\r\n')).toHaveLength(3)

    // Contatos, na mesma visita: um entra no cliente que acabou de ser importado, o outro não acha o cliente.
    await tabAte(page, page.getByRole('button', { name: 'Importar outro arquivo' }), 40)
    await page.keyboard.press('Enter')
    await expect(page.getByRole('heading', { name: 'Arquivo' })).toBeFocused()
    await page.keyboard.press('Tab')
    await page.keyboard.press('ArrowRight')
    await expect(page.getByRole('radio', { name: 'Contatos' })).toBeChecked()
    await escolher(
        'Escolher o arquivo',
        ['Cliente;Nome do contato;E-mail', `${nome(1)};Rui;rui@exemplo.com`, 'Ninguém;Lia;lia@exemplo.com'].join('\n'),
    )
    await expect(page.getByText('2 linhas no arquivo: 1 contato novo, 0 já existem e 1 com erro.')).toBeVisible()
    await conferirTela(page)
    await tabAte(page, page.getByRole('button', { name: 'Importar 1 contato' }), 40)
    await page.keyboard.press('Enter')
    await expect(page.getByRole('heading', { name: 'Importação terminada' })).toBeFocused()
    await conferirTela(page)

    // A lista já traz os novos, sem recarregar (F21-65).
    await tabAte(page, page.getByRole('link', { name: 'Ver os clientes' }), 40)
    await page.keyboard.press('Enter')
    await expect(page.getByRole('grid', { name: 'Clientes' }).getByRole('link', { name: nome(1) })).toBeVisible()
    await page.unrouteAll({ behavior: 'ignoreErrors' })
})

test('AnonimizarContato_SoPeloTecladoNosDoisTemasEEm375px_SemViolacaoDeCspNemDeAxe', async ({ page, request }) => {
    // F22d (F22-55 a F22-59, F22-62, F22-63), com a API de verdade: a prévia, a confirmação e a ficha depois.
    test.setTimeout(120_000)
    const nome = 'José Antônio da Conceição'
    // Longo de propósito: a janela mostra o e-mail e não pode estourar em 375 px.
    const email = `jose.${sufixo}@departamento-de-compras-e-manutencao.oficina-conceicao.exemplo.com`
    const entrada = await request.post('/api/v1/auth/login', { data: { email: conta.email, senha: conta.senha } })
    expect(entrada.ok(), await entrada.text()).toBe(true)
    const { accessToken } = (await entrada.json()) as { accessToken: string }
    const criar = async (rota: string, data: unknown) => {
        const resposta = await request.post(`/api/v1${rota}`, {
            data,
            headers: { Authorization: `Bearer ${accessToken}` },
        })
        expect(resposta.ok(), await resposta.text()).toBe(true)
        return ((await resposta.json()) as { id: string }).id
    }
    const clienteId = await criar('/clientes', { nome: `Anonimizar ${sufixo}` })
    const outroCliente = await criar('/clientes', { nome: `Oficina e Funilaria Conceição e Filhos ${sufixo}` })
    const dados = { nome, email, telefone: '(14) 99999-0000', cargo: 'Gerente de compras' }
    const contatoId = await criar(`/clientes/${clienteId}/contatos`, dados)
    await criar(`/clientes/${clienteId}/contatos`, { nome: 'Rita Alves', email: `rita.alves.${sufixo}@exemplo.com` })
    await criar(`/clientes/${outroCliente}/contatos`, dados)
    await criar('/solicitacoes', { clienteId, contatoId, titulo: 'Forno não liga', prioridade: 'ALTA' })

    const mudarTema = async (tema: 'claro' | 'escuro') => {
        await page.getByRole('button', { name: new RegExp(conta.nome) }).click()
        await page.getByRole('menuitem', { name: /^Tema escuro/ }).click()
        await expect(page.locator('html')).toHaveAttribute('data-tema', tema)
        await page.keyboard.press('Escape')
        await expect(page.getByRole('menu')).toHaveCount(0)
    }
    /** Larga e em 375 px: axe, e nem a página nem a janela rolam de lado. */
    const conferirNasDuasLarguras = async () => {
        await conferirTela(page)
        await page.setViewportSize({ width: 375, height: 800 })
        const sobra = () =>
            page.evaluate(() =>
                [document.documentElement, ...Array.from(document.querySelectorAll('[role="dialog"]'))].map((e) => {
                    const caixa = e.getBoundingClientRect()
                    return Math.max(e.scrollWidth - e.clientWidth, caixa.right - innerWidth, -caixa.left)
                }),
            )
        for (const s of await sobra()) expect(s).toBeLessThanOrEqual(0)
        await conferirTela(page)
        await page.setViewportSize({ width: 1280, height: 720 })
    }
    const janela = page.getByRole('dialog', { name: `Anonimizar ${nome}?` })
    const abrir = async () => {
        await tabAte(page, page.getByRole('button', { name: `Anonimizar ${nome}` }), 60)
        await page.keyboard.press('Enter')
        await expect(janela.getByText(`${email} · Gerente de compras`)).toBeVisible()
        await expect(janela.getByText(/contato de 1 solicitação em aberto/)).toBeVisible()
        await expect(janela.getByText(/2 e-mails na triagem/)).toBeVisible()
        await expect(janela.getByRole('link', { name: /^Oficina e Funilaria/ })).toBeVisible()
    }
    // A resposta é a de verdade, só com itens na triagem, que chegariam pelo Worker de e-mail.
    await page.route('**/anonimizacao', async (rota) => {
        if (rota.request().method() !== 'GET') return rota.fallback()
        const resposta = await rota.fetch()
        return rota.fulfill({ response: resposta, json: { ...(await resposta.json()), itensNaTriagem: 2 } })
    })

    await page.emulateMedia({ reducedMotion: 'reduce' })
    await entrar(page, `/clientes/${clienteId}?secao=contatos`)
    for (const tema of ['claro', 'escuro'] as const) {
        if (tema === 'escuro') await mudarTema(tema)
        await conferirNasDuasLarguras()
        await abrir()
        // Com o botão ainda bloqueado, e depois liberado.
        await expect(janela.getByRole('button', { name: 'Anonimizar contato' })).toBeDisabled()
        await conferirNasDuasLarguras()
        await tabAte(page, janela.getByLabel('Nome do contato'))
        await page.keyboard.type('jose antonio da conceicao')
        await expect(janela.getByRole('button', { name: 'Anonimizar contato' })).toBeEnabled()
        await conferirNasDuasLarguras()
        await page.keyboard.press('Escape')
        await expect(page.getByRole('button', { name: `Anonimizar ${nome}` })).toBeFocused()
    }

    await page.keyboard.press('Enter')
    await tabAte(page, janela.getByLabel('Nome do contato'))
    await page.keyboard.type(nome)
    await tabAte(page, janela.getByRole('button', { name: 'Anonimizar contato' }))
    await page.keyboard.press('Enter')
    await expect(page.getByRole('heading', { level: 2, name: 'Contatos' })).toBeFocused()
    await expect(page.getByText('Contato anonimizado.')).toBeVisible()
    await expect(page.getByText(/^Contato removido 1 · Anonimizado em \d{2}\/\d{2}\/\d{4}$/)).toBeVisible()
    await expect(page.getByText(nome)).toHaveCount(0)
    await expect(page.getByText(email)).toHaveCount(0)
    await conferirNasDuasLarguras()
    await mudarTema('claro')
    await conferirNasDuasLarguras()
    await page.unrouteAll({ behavior: 'ignoreErrors' })
})
