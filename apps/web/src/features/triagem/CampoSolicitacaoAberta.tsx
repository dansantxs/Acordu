import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { Button, ComboBox, FieldError, Input, ListBox, ListBoxItem, Popover, type Key } from 'react-aria-components'
import { EM_ABERTO, type Status } from '@/features/solicitacoes/rotulos'
import { api } from '@/shared/api/cliente'
import { useAtrasado } from '@/shared/hooks/useAtrasado'
import { Icone } from '@/shared/ui/Icone'
import { Rotulo } from '@/shared/ui/Rotulo'

const LIMITE = 20

/** Abertas à conversa: as em aberto e a resolvida, que recebe mensagem sem reabrir (F15-32); fechada e cancelada não. */
export const ABERTAS_A_CONVERSA: Status[] = [...EM_ABERTO, 'RESOLVIDA']

export interface SolicitacaoEscolhida {
    id: string
    numero: number | string
    titulo: string
}

const rotuloDe = (s: SolicitacaoEscolhida) => `#${s.numero} · ${s.titulo}`

/**
 * Escolha da solicitação a que o e-mail da triagem vai ser juntado (F15-75), buscando na API enquanto se digita
 * (número ou título): as 20 primeiras abertas à conversa. Mesmo comportamento do `CampoCliente`.
 */
export function CampoSolicitacaoAberta({
    valor,
    aoMudar,
}: {
    valor: SolicitacaoEscolhida | null
    aoMudar: (escolhida: SolicitacaoEscolhida) => void
}) {
    const [texto, setTexto] = useState('')
    const [digitando, setDigitando] = useState(false)
    const busca = useAtrasado(digitando ? texto.trim() : '')

    const resultados = useQuery({
        queryKey: ['solicitacoes', 'escolha-juncao', busca],
        queryFn: async () =>
            (
                await api.GET('/api/v1/solicitacoes', {
                    params: {
                        query: {
                            busca: busca || undefined,
                            status: ABERTAS_A_CONVERSA.join(','),
                            tamanhoPagina: LIMITE,
                        },
                    },
                })
            ).data!.itens,
        placeholderData: keepPreviousData,
        staleTime: 30_000,
    })

    const itens = (resultados.data ?? []).map((s) => ({
        id: s.id,
        numero: s.numero,
        titulo: s.titulo,
        cliente: s.cliente.nome,
    }))

    return (
        <ComboBox
            name="solicitacaoId"
            items={itens}
            selectedKey={valor?.id ?? null}
            inputValue={digitando ? texto : valor ? rotuloDe(valor) : ''}
            onInputChange={(novo) => {
                setTexto(novo)
                setDigitando(true)
            }}
            onSelectionChange={(chave: Key | null) => {
                setDigitando(false)
                const escolhida = itens.find((s) => s.id === chave)
                if (escolhida) aoMudar(escolhida)
            }}
            onOpenChange={(aberta) => {
                if (!aberta) setDigitando(false)
            }}
            menuTrigger="focus"
            isRequired
            className="flex flex-col gap-1"
        >
            <Rotulo texto="Solicitação" obrigatorio />
            <div className="flex items-center rounded-couro border border-linha bg-superficie focus-within:outline-2 focus-within:outline-acento">
                <Input
                    placeholder="Buscar pelo número ou pelo título"
                    onFocus={(e) => e.currentTarget.select()}
                    className="w-full min-w-0 bg-transparent px-3 py-2 text-tinta outline-none placeholder:text-suave"
                />
                <Button aria-label="Abrir Solicitação" className="px-2 py-2 text-suave">
                    <Icone nome="seta" className="size-3.5 rotate-90" />
                </Button>
            </div>
            <FieldError className="text-sm text-vermelho" />
            <Popover className="max-h-72 min-w-[--trigger-width] overflow-y-auto rounded-couro border border-linha bg-superficie p-1 shadow-lg">
                <ListBox
                    className="outline-none"
                    renderEmptyState={() => (
                        <p className="px-3 py-2 text-sm text-suave">
                            {resultados.isFetching ? 'Buscando…' : 'Nenhuma solicitação aberta encontrada.'}
                        </p>
                    )}
                >
                    {(item: (typeof itens)[number]) => (
                        <ListBoxItem
                            id={item.id}
                            textValue={rotuloDe(item)}
                            className="group cursor-default rounded-couro px-3 py-2 text-sm outline-none data-[focused]:bg-trilho data-[selected]:font-semibold"
                        >
                            <span className="block">{rotuloDe(item)}</span>
                            <span className="block text-xs text-suave group-data-[focused]:text-tinta/80">
                                {item.cliente}
                            </span>
                        </ListBoxItem>
                    )}
                </ListBox>
            </Popover>
        </ComboBox>
    )
}
