import AxeBuilder from '@axe-core/playwright'
import { expect, type BrowserContext, type Page } from '@playwright/test'

/**
 * Conferência no navegador (design do F19, D7; convenções §6): a fumaça e a bancada rodam sobre o `vite preview` com a
 * CSP de produção (`public/_headers`) e falham em qualquer `securitypolicyviolation` e em violação séria ou crítica do
 * axe (WCAG 2 A e AA).
 */

declare global {
    interface Window {
        relatarViolacaoCsp?: (violacao: string) => void
    }
}

/**
 * Escuta as violações da CSP em toda página do alvo (no contexto, também nas abas abertas depois), desde o primeiro
 * script de cada carga, e as junta na lista devolvida: recarregar ou navegar não as perde.
 */
export async function vigiarCsp(alvo: Page | BrowserContext): Promise<string[]> {
    const violacoes: string[] = []
    await alvo.exposeBinding('relatarViolacaoCsp', ({ page }, violacao: string) => {
        violacoes.push(`${new URL(page.url()).pathname}: ${violacao}`)
    })
    await alvo.addInitScript(() => {
        document.addEventListener('securitypolicyviolation', (e) =>
            window.relatarViolacaoCsp?.(`${e.violatedDirective} ${e.blockedURI} ${e.sample}`),
        )
    })
    return violacoes
}

/** Nenhuma violação da CSP até aqui (os eventos chegam por tarefa; espera um instante para os últimos). */
export async function semViolacaoCsp(violacoes: string[], page?: Page) {
    if (page && !page.isClosed()) await page.evaluate(() => new Promise((r) => setTimeout(r, 50)))
    expect(violacoes).toEqual([])
}

/**
 * Nenhuma violação séria ou crítica do axe (WCAG 2 A e AA) no estado atual da página.
 *
 * Fora da conta só o aviso que o anunciador do React Aria deixa por 7 s na região viva escondida dele: o botão com
 * `isPending` anuncia o próprio nome por um `role="img"` com `aria-labelledby` para o botão; se a ação leva a outra
 * tela, o botão sai e o aviso fica sem nome até o anunciador o tirar (`role-img-alt`). Não é conteúdo da tela (o leitor
 * já leu o aviso quando o botão existia), e a região viva em si continua conferida (notas do desenvolvedor do F19b).
 */
export async function semViolacaoSeria(page: Page) {
    const { violations } = await new AxeBuilder({ page })
        .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'])
        .exclude('[data-live-announcer] [role="img"]')
        .analyze()
    const graves = violations
        .filter((v) => v.impact === 'serious' || v.impact === 'critical')
        // Com a página e a mensagem do axe (no contraste, as cores e a razão): a falha diz onde e por quê.
        .map(
            (v) =>
                `${v.id} em ${new URL(page.url()).pathname}: ${v.nodes
                    .map((n) => `${n.target.join(' ')} (${n.any[0]?.message ?? n.failureSummary ?? ''})`)
                    .join(' | ')}`,
        )
    expect(graves).toEqual([])
}
