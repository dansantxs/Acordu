import { createFileRoute } from '@tanstack/react-router'
import { TelaImportacao } from '@/features/clientes/importacao/TelaImportacao'

/** Importação de clientes e contatos por CSV (F21f). O arquivo e a prévia vivem só na tela: nada vai no endereço. */
export const Route = createFileRoute('/_app/clientes/importar')({ component: Importar })

function Importar() {
    const { perfil } = Route.useRouteContext()
    return <TelaImportacao perfil={perfil} />
}
