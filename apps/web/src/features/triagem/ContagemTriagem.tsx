import { useQuery } from '@tanstack/react-query'
import { consultaResumoTriagem } from './consultas'

/** O número de e-mails à espera na triagem, ao lado do item da capa (F15-71); nada quando não há nenhum. */
export function ContagemTriagem() {
    const resumo = useQuery(consultaResumoTriagem)
    const pendentes = Number(resumo.data?.pendentes ?? 0)
    if (pendentes <= 0) return null
    return (
        <span className="min-w-5 rounded-full bg-dourado px-1.5 text-center text-[11px] leading-5 font-semibold text-lateral">
            <span aria-hidden="true">{pendentes > 99 ? '99+' : pendentes}</span>
            <span className="sr-only">
                , {pendentes === 1 ? '1 e-mail aguardando' : `${pendentes} e-mails aguardando`}
            </span>
        </span>
    )
}
