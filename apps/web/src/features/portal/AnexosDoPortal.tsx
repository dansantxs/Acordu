import { useId } from 'react'
import { Button } from 'react-aria-components'
import { tamanhoLegivel } from '@/shared/anexos/anexos'
import { avisarErro } from '@/shared/avisos/avisos'
import { Icone } from '@/shared/ui/Icone'
import { baixarAnexoPortal, type InteracaoPortal } from './consultas'

export type AnexoPortal = InteracaoPortal['anexos'][number]

/**
 * O aviso da entrega formal no portal (F17-44; pergunta 6 do F17): quem atende fica sabendo da abertura. `prestador` é o
 * nome que o portal mostra (o do portal configurado ou, sem ele, o da empresa; `GET /portal/eu`), nunca o do fornecedor
 * (ADR 0017).
 */
export const avisoDaEntrega = (prestador: string) => `Ao abrir este arquivo, ${prestador} fica sabendo.`

/**
 * Anexos de uma mensagem no portal (conta e link): o arquivo para baixar e, na entrega formal (F17-44), o selo "Entrega"
 * com o aviso de que a abertura fica registrada. O contato nunca vê quem abriu nem quando (F17-45): a API não manda.
 */
export function AnexosDoPortal({
    anexos,
    prestador,
    rotulo = 'Anexos',
}: {
    anexos: AnexoPortal[]
    prestador: string
    rotulo?: string
}) {
    if (anexos.length === 0) return null
    return (
        <ul aria-label={rotulo} className="flex flex-wrap gap-2">
            {anexos.map((a) => (
                <ArquivoDoPortal key={a.id} anexo={a} prestador={prestador} />
            ))}
        </ul>
    )
}

function ArquivoDoPortal({ anexo: a, prestador }: { anexo: AnexoPortal; prestador: string }) {
    const idAviso = useId()
    return (
        <li className={a.entrega ? 'flex basis-full flex-col gap-1' : undefined}>
            <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
                <Button
                    onPress={() => void baixarAnexoPortal(a.id).catch(avisarErro)}
                    aria-describedby={a.entrega ? idAviso : undefined}
                    className="group flex items-center gap-2 rounded-couro border border-linha bg-superficie px-2 py-1 text-xs hover:bg-trilho"
                >
                    <Icone nome="clipe" className="size-3.5" />
                    <span className="max-w-56 truncate">{a.nomeArquivo}</span>
                    <span className="text-suave group-hover:text-tinta/80">
                        {tamanhoLegivel(Number(a.tamanhoBytes))}
                    </span>
                </Button>
                {a.entrega && (
                    <span className="rounded-full border border-acento px-1.5 text-xs leading-4 font-semibold text-acento-texto">
                        Entrega
                    </span>
                )}
            </div>
            {a.entrega && (
                <p id={idAviso} className="text-xs text-suave">
                    {avisoDaEntrega(prestador)}
                </p>
            )}
        </li>
    )
}
