import { useQuery } from '@tanstack/react-query'
import type { ColunaTabela } from '@/shared/tabela/Tabela'
import { CampoCliente } from './CampoCliente'
import { consultaCliente } from './consultas'

/**
 * Filtro por cliente no cabeçalho de uma coluna da tabela (design do F19, §1.2: contratos, na coluna Cliente; projetos
 * e recorrências, na coluna que identifica a linha). O campo é o `CampoCliente` de hoje, num *popover*; escolher fecha o
 * *popover* e o foco volta ao botão do filtro (F19-88). O resumo é o nome do cliente (F19-11, F19-91).
 */
export function useFiltroClienteNaColuna({
    valor,
    aoMudar,
    rotulo,
}: {
    valor: string | undefined
    aoMudar: (cliente: string | undefined) => void
    /** O que o botão diz depois de "Filtrar", quando a coluna não se chama Cliente ("Projeto por cliente"). */
    rotulo?: string
}): NonNullable<ColunaTabela<never>['filtro']> {
    const escolhido = useQuery({ ...consultaCliente(valor ?? ''), enabled: Boolean(valor) })
    return {
        rotulo,
        resumo: valor ? (escolhido.data?.nome ?? 'cliente escolhido') : undefined,
        conteudo: (fechar) => (
            <CampoCliente
                rotulo="Cliente"
                valor={valor ?? null}
                aoMudar={(v) => {
                    aoMudar(v ?? undefined)
                    fechar()
                }}
                vazio="Todos os clientes"
                dica="Buscar cliente"
                autoFocus
            />
        ),
    }
}
