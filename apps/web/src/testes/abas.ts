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
