import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import { mensagemDeErro } from '@/shared/api/mensagens'
import { ErroApi } from '@/shared/api/problema'
import { avisar } from '@/shared/avisos/avisos'
import { dataHoraComAno } from '@/shared/format/prazo'
import { Alerta } from '@/shared/ui/Alerta'
import { Botao } from '@/shared/ui/Botao'
import { Confirmacao } from '@/shared/ui/Confirmacao'
import {
    consultaSessoes,
    descricaoDaSessao,
    emOrdemDeUso,
    encerrarOutrasSessoes,
    encerrarSessao,
    ondeEstaASessao,
    type SessaoDaConta,
} from './sessoes'

/** A sessão que terminou antes da confirmação (outra aba, a senha trocada): `404`, igual a uma que não existe. */
const JA_TERMINADA = 'Essa sessão já não está aberta. A lista foi atualizada.'

type Pedido = { tipo: 'uma'; sessao: SessaoDaConta } | { tipo: 'outras' }

/**
 * "Sessões abertas" de Minha conta (F20b; F20-25, F20-27 a F20-29; D13 do F20): na equipe (`TelaConta`) e no portal
 * (`ContaPortal`). Cada linha diz o navegador e o sistema, onde a sessão está, quando abriu e o último uso; a deste navegador
 * vem marcada e sem "Encerrar" (sair é pelo menu). Encerrar pede confirmação, porque quem está do outro lado sai.
 * Não grava dado da empresa: funciona também com a empresa só leitura ou o envio do portal indisponível (F20-32).
 */
export function SessoesAbertas({ fuso }: { fuso: string }) {
    const consultas = useQueryClient()
    const sessoes = useQuery(consultaSessoes)
    const [pedido, setPedido] = useState<Pedido | null>(null)
    const [erro, setErro] = useState<string | null>(null)
    const titulo = useRef<HTMLHeadingElement>(null)

    // O botão que abriu a confirmação sai da lista junto com a sessão (encerrada agora ou já terminada, o `404`): o
    // foco vai para o título da seção, e não se perde no corpo da página.
    const focarTitulo = () => setTimeout(() => titulo.current?.focus(), 0)
    const fechar = () => {
        if (erro === JA_TERMINADA) focarTitulo()
        setPedido(null)
        setErro(null)
    }
    const concluir = async (texto: string) => {
        await consultas.invalidateQueries({ queryKey: consultaSessoes.queryKey })
        setPedido(null)
        setErro(null)
        avisar(texto)
        focarTitulo()
    }
    const falhar = (e: unknown) => {
        if (e instanceof ErroApi && e.status === 404) {
            setErro(JA_TERMINADA)
            void consultas.invalidateQueries({ queryKey: consultaSessoes.queryKey })
        } else setErro(mensagemDeErro(e) ?? 'Não deu para encerrar. Tente de novo.')
    }
    const uma = useMutation({
        mutationFn: (s: SessaoDaConta) => encerrarSessao(s.id),
        onSuccess: (_, s) => concluir(`Sessão encerrada: ${descricaoDaSessao(s)}.`),
        onError: falhar,
    })
    const outras = useMutation({
        mutationFn: encerrarOutrasSessoes,
        onSuccess: () => concluir('As outras sessões foram encerradas. Só esta continua aberta.'),
        onError: falhar,
    })

    const lista = sessoes.data ? emOrdemDeUso(sessoes.data) : []
    const haOutras = lista.some((s) => !s.atual)

    return (
        <section aria-labelledby="conta-sessoes" className="flex flex-col gap-3">
            <h2
                id="conta-sessoes"
                ref={titulo}
                tabIndex={-1}
                className="rounded-couro font-titulo text-2xl font-semibold tracking-tight outline-none focus-visible:ring-2 focus-visible:ring-acento"
            >
                Sessões abertas
            </h2>
            <p className="text-sm text-suave">
                Os navegadores em que a sua conta está aberta, em qualquer empresa ou portal. Se não reconhecer uma
                sessão, encerre: ela para de funcionar na hora, e quem estiver nela precisa da senha para entrar de
                novo. Para sair desta, use Sair no menu.
            </p>
            {sessoes.isPending ? (
                <p className="text-sm text-suave">Carregando…</p>
            ) : sessoes.isError ? (
                <Alerta>{mensagemDeErro(sessoes.error)}</Alerta>
            ) : (
                <>
                    <ul aria-label="Sessões abertas" className="flex flex-col divide-y divide-linha">
                        {lista.map((s) => (
                            <LinhaSessao
                                key={s.id}
                                sessao={s}
                                fuso={fuso}
                                aoEncerrar={() => setPedido({ tipo: 'uma', sessao: s })}
                            />
                        ))}
                    </ul>
                    {haOutras && (
                        <div>
                            <Botao variante="secundario" onPress={() => setPedido({ tipo: 'outras' })}>
                                Encerrar todas as outras
                            </Botao>
                        </div>
                    )}
                </>
            )}
            <Confirmacao
                titulo={
                    pedido?.tipo === 'uma'
                        ? `Encerrar a sessão do ${descricaoDaSessao(pedido.sessao)}?`
                        : 'Encerrar todas as outras sessões?'
                }
                acao={pedido?.tipo === 'uma' ? 'Encerrar sessão' : 'Encerrar as outras'}
                aberta={pedido !== null}
                aoMudar={(a) => !a && fechar()}
                aoConfirmar={() => {
                    setErro(null)
                    if (pedido?.tipo === 'uma') uma.mutate(pedido.sessao)
                    else if (pedido) outras.mutate()
                }}
                ocupada={uma.isPending || outras.isPending}
                erro={erro}
            >
                <p>
                    {pedido?.tipo === 'uma'
                        ? `Quem estiver usando a sua conta nesse navegador (${ondeEstaASessao(pedido.sessao)}) sai na próxima ação e precisa da senha para entrar de novo.`
                        : 'Todas as sessões da sua conta, menos esta, saem na próxima ação, em qualquer empresa ou portal, e precisam da senha para entrar de novo. Esta continua aberta.'}
                </p>
            </Confirmacao>
        </section>
    )
}

function LinhaSessao({ sessao, fuso, aoEncerrar }: { sessao: SessaoDaConta; fuso: string; aoEncerrar: () => void }) {
    const descricao = descricaoDaSessao(sessao)
    const abertaEm = dataHoraComAno(sessao.abertaEm, fuso)
    const ultimoUso = dataHoraComAno(sessao.ultimoUsoEm, fuso)
    return (
        <li className="flex flex-wrap items-start justify-between gap-x-4 gap-y-1 py-3">
            <div className="flex min-w-0 flex-col gap-0.5">
                <span className="flex flex-wrap items-center gap-2 text-sm font-semibold">
                    {descricao}
                    {sessao.atual && (
                        <span className="rounded-full bg-trilho px-2 py-0.5 text-xs font-normal text-tinta/80">
                            esta sessão
                        </span>
                    )}
                </span>
                <span className="text-sm">{ondeEstaASessao(sessao)}</span>
                <span className="text-xs text-suave">
                    Aberta em {abertaEm} · último uso em {ultimoUso}
                </span>
            </div>
            {!sessao.atual && (
                <Botao
                    variante="discreto"
                    // Dois navegadores iguais podem estar abertos: o nome do botão leva também onde, quando abriu e o
                    // último uso, para que dois botões não tenham o mesmo nome.
                    aria-label={`Encerrar a sessão do ${descricao}, ${ondeEstaASessao(sessao)}, aberta em ${abertaEm}, último uso em ${ultimoUso}`}
                    onPress={aoEncerrar}
                >
                    Encerrar
                </Botao>
            )}
        </li>
    )
}
