import { Link } from '@tanstack/react-router'

const estilo =
    'rounded-couro border border-linha bg-superficie px-3 py-1.5 text-sm hover:bg-trilho hover:text-tinta aria-disabled:pointer-events-none aria-disabled:opacity-50'

const numero = (n: number) => n.toLocaleString('pt-BR')

/**
 * "Anterior / Próxima" com a página no endereço (`?pagina=`), para voltar ao mesmo ponto. Com `aoMudar`, a página fica
 * com quem chama, em botões: só para o que não dá para reabrir pelo endereço (a prévia da importação, F21).
 */
export function Paginacao({
    pagina,
    tamanhoPagina,
    total,
    aoMudar,
}: {
    pagina: number
    tamanhoPagina: number
    total: number
    aoMudar?: (pagina: number) => void
}) {
    const paginas = Math.max(1, Math.ceil(total / tamanhoPagina))
    if (paginas <= 1) return null
    return (
        <nav aria-label="Páginas" className="flex items-center justify-between gap-3 text-sm text-suave">
            <span>
                Página {numero(pagina)} de {numero(paginas)} · {numero(total)} no total
            </span>
            {aoMudar ? (
                <span className="flex gap-2">
                    <BotaoDePagina indisponivel={pagina <= 1} aoClicar={() => aoMudar(pagina - 1)}>
                        Anterior
                    </BotaoDePagina>
                    <BotaoDePagina indisponivel={pagina >= paginas} aoClicar={() => aoMudar(pagina + 1)}>
                        Próxima
                    </BotaoDePagina>
                </span>
            ) : (
                <span className="flex gap-2">
                    <Link
                        to="."
                        search={(atual: Record<string, unknown>) => ({
                            ...atual,
                            pagina: pagina - 1 > 1 ? pagina - 1 : undefined,
                        })}
                        aria-disabled={pagina <= 1}
                        className={estilo}
                    >
                        Anterior
                    </Link>
                    <Link
                        to="."
                        search={(atual: Record<string, unknown>) => ({ ...atual, pagina: pagina + 1 })}
                        aria-disabled={pagina >= paginas}
                        className={estilo}
                    >
                        Próxima
                    </Link>
                </span>
            )}
        </nav>
    )
}

/** Na primeira e na última página o botão continua com o foco (`aria-disabled`, como os links), em vez de perdê-lo. */
function BotaoDePagina({
    indisponivel,
    aoClicar,
    children,
}: {
    indisponivel: boolean
    aoClicar: () => void
    children: string
}) {
    return (
        <button
            type="button"
            aria-disabled={indisponivel}
            onClick={() => {
                if (!indisponivel) aoClicar()
            }}
            className={estilo}
        >
            {children}
        </button>
    )
}
