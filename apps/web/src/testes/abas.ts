import { screen, waitFor } from '@testing-library/react'
import type { UserEvent } from '@testing-library/user-event'
import { expect } from 'vitest'

/**
 * Troca para cada aba e confere o que o axe exige (F19-94; convenções §4, abas em qualquer tela): a aba escolhida
 * aponta, pelo `aria-controls`, para um `tabpanel` que existe na tela.
 */
export async function conferirPainelDeCadaAba(usuario: UserEvent, nomes: (string | RegExp)[]) {
    for (const nome of nomes) {
        await usuario.click(screen.getByRole('tab', { name: nome }))
        await waitFor(() => expect(screen.getByRole('tab', { name: nome })).toHaveAttribute('aria-selected', 'true'))
        await waitFor(() => {
            const alvo = document.getElementById(
                screen.getByRole('tab', { name: nome }).getAttribute('aria-controls') ?? '',
            )
            expect(alvo, `painel da aba ${String(nome)}`).not.toBeNull()
            expect(alvo).toHaveAttribute('role', 'tabpanel')
        })
    }
}

/** As classes do anel de foco do painel (convenções §4, abas: o painel tem foco visível pelo teclado; #353). */
export const FOCO_DO_PAINEL = ['outline-none', 'data-[focus-visible]:ring-2', 'data-[focus-visible]:ring-acento']

/**
 * Com o painel da aba escolhida sem nada focável (carregando, erro, lista vazia), o React Aria o põe na ordem do Tab
 * (`tabIndex=0`): pelo teclado ele ganha `data-focus-visible` e o anel; no clique, recebe o foco sem o anel (WCAG 2.4.7).
 */
export async function conferirFocoVisivelDoPainelVazio(usuario: UserEvent) {
    const painel = await screen.findByRole('tabpanel')
    await waitFor(() => expect(painel).toHaveAttribute('tabindex', '0'))
    for (const classe of FOCO_DO_PAINEL) expect(painel.className.split(/\s+/), classe).toContain(classe)

    await usuario.click(painel)
    expect(painel).toHaveFocus()
    expect(painel).not.toHaveAttribute('data-focus-visible')

    // Volta à aba escolhida e segue pelo teclado: do Tab da aba o foco vai ao painel.
    await usuario.tab({ shift: true })
    expect(document.activeElement).toHaveAttribute('role', 'tab')
    expect(document.activeElement).toHaveAttribute('aria-selected', 'true')
    await usuario.tab()
    expect(painel).toHaveFocus()
    expect(painel).toHaveAttribute('data-focus-visible', 'true')
}
