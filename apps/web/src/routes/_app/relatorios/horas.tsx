import { createFileRoute } from '@tanstack/react-router'
import type { AgrupamentoNoEndereco, FiltrosRelatorio } from '@/features/relatorios/consultas'
import { TelaRelatorioHoras } from '@/features/relatorios/TelaRelatorioHoras'

const data = (v: unknown) => (typeof v === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(v) ? v : undefined)
const id = (v: unknown) => (typeof v === 'string' && /^[0-9a-f-]{36}$/i.test(v) ? v : undefined)
const AGRUPAMENTOS: AgrupamentoNoEndereco[] = ['cliente', 'contrato']

export const Route = createFileRoute('/_app/relatorios/horas')({
    validateSearch: (busca: Record<string, unknown>): FiltrosRelatorio => ({
        de: data(busca.de),
        ate: data(busca.ate),
        // `pessoa` é o padrão e fica fora do endereço.
        agrupamento: AGRUPAMENTOS.find((a) => a === busca.agrupamento),
        cliente: id(busca.cliente),
        etiqueta: typeof busca.etiqueta === 'string' && busca.etiqueta.trim() ? busca.etiqueta.trim() : undefined,
        responsavel: id(busca.responsavel),
    }),
    component: RelatorioHoras,
})

function RelatorioHoras() {
    const { perfil } = Route.useRouteContext()
    return <TelaRelatorioHoras perfil={perfil} filtros={Route.useSearch()} />
}
