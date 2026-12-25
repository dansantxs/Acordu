import { TituloPortal } from '@/features/portal/CascaPortal'
import type { Perfil } from '@/shared/sessao/perfil'
import { SegundoFator } from './SegundoFator'
import { SessoesAbertas } from './SessoesAbertas'
import { TrocaDeSenha } from './TrocaDeSenha'

/**
 * Minha conta no portal (D13 do F20; F20-39 a F20-41): o contato com conta controla a própria conta onde ele entra, com
 * as mesmas seções da equipe (a senha, F20c, o segundo fator, F20g, e as sessões abertas), menos a troca de e-mail (o
 * e-mail do contato é o que o prestador cadastrou). Rota `/portal/conta`, no menu do contato; a sessão por link não chega aqui.
 */
export function ContaPortal({ perfil }: { perfil: Perfil }) {
    return (
        <>
            <TituloPortal titulo="Minha conta" contexto={`${perfil.nome} · ${perfil.email}`} />
            <div className="flex flex-col gap-10">
                <TrocaDeSenha />
                <SegundoFator />
                <SessoesAbertas fuso={perfil.tenant.fusoHorario} />
            </div>
        </>
    )
}
