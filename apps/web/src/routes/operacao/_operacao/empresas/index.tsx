import { createFileRoute } from '@tanstack/react-router'
import type { FiltrosEmpresas } from '@/areaOperacao/consultas'
import { ListaEmpresas } from '@/areaOperacao/ListaEmpresas'
import { SITUACOES } from '@/areaOperacao/situacao'
import type { SituacaoEmpresa } from '@/areaOperacao/api'

export const Route = createFileRoute('/operacao/_operacao/empresas/')({
    validateSearch: (busca: Record<string, unknown>): FiltrosEmpresas => ({
        fase: SITUACOES.includes(busca.fase as SituacaoEmpresa) ? (busca.fase as SituacaoEmpresa) : undefined,
        pagina: Number.isInteger(Number(busca.pagina)) && Number(busca.pagina) > 1 ? Number(busca.pagina) : undefined,
    }),
    component: Empresas,
})

function Empresas() {
    return <ListaEmpresas filtros={Route.useSearch()} />
}
