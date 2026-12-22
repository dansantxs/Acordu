import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate } from '@tanstack/react-router'
import { useCallback, useEffect, useRef, useState } from 'react'
import { pode } from '@/features/casca/navegacao'
import { consultaContrato } from '@/features/contratos/consultas'
import { TIPO_CONTRATO } from '@/features/solicitacoes/rotulos'
import { ESTILO_STATUS_TAREFA, STATUS_TAREFA } from '@/features/tarefas/rotulos'
import { mensagemDeErro } from '@/shared/api/mensagens'
import { ErroApi } from '@/shared/api/problema'
import { avisar, avisarErro } from '@/shared/avisos/avisos'
import { consultaEquipe } from '@/shared/equipe/consultaEquipe'
import { dataCurta, diaPorExtenso, hojeNoFuso } from '@/shared/format/datas'
import { formatarDuracao } from '@/shared/format/duracao'
import type { Perfil } from '@/shared/sessao/perfil'
import { Alerta } from '@/shared/ui/Alerta'
import { Botao } from '@/shared/ui/Botao'
import { CampoSelecao } from '@/shared/ui/CampoSelecao'
import { Confirmacao } from '@/shared/ui/Confirmacao'
import { Dado, PainelLateral } from '@/shared/ui/PainelLateral'
import {
    consultaClientesNoAlvo,
    consultaHistoricoRecorrencia,
    consultaPrevia,
    consultaRecorrencia,
    descreverAntecedencia,
    descreverContratoNoAlvo,
    descreverRegra,
    encerrarRecorrencia,
    ESTILO_STATUS_RECORRENCIA,
    pausarOuRetomar,
    STATUS_RECORRENCIA,
    type FiltrosRecorrencias,
    type Recorrencia,
    type TarefaDaRecorrencia,
} from './consultas'
import { JanelaRecorrencia } from './JanelaRecorrencia'

const ID_TITULO = 'titulo-recorrencia'

/**
 * Detalhe da recorrência em painel (F4c): regra em frase, próximas datas, modelo da tarefa e as transições. A por
 * etiqueta (F18i) mostra também a etiqueta, o tipo de contrato, os clientes no alvo hoje e o histórico das ocorrências.
 */
export function PainelRecorrencia({ perfil, id }: { perfil: Perfil; id: string }) {
    const navegar = useNavigate()
    const titulo = useRef<HTMLHeadingElement>(null)
    const consulta = useQuery(consultaRecorrencia(id))
    const fechar = useCallback(() => {
        void navegar({ to: '/recorrencias', search: (atual: FiltrosRecorrencias) => atual }).then(() => {
            // O foco volta à linha da grade de onde a pessoa veio (convenções §4, como o painel da fila, F19-51): focar o
            // link pelo teclado não muda a célula focada da grade, que devolveria o foco ao último cabeçalho usado.
            const link = document.querySelector<HTMLElement>(`[data-recorrencia="${id}"]`)
            ;(link?.closest<HTMLElement>('[role="row"]') ?? link)?.focus()
        })
    }, [id, navegar])
    const carregado = consulta.isSuccess
    useEffect(() => {
        if (carregado) titulo.current?.focus()
    }, [carregado])

    return (
        <PainelLateral
            idTitulo={ID_TITULO}
            fechar={fechar}
            cabecalho={
                <>
                    <span className="text-sm text-suave">Recorrência</span>
                    {consulta.data && (
                        <span
                            className={`rounded-couro px-2 py-0.5 text-xs ${ESTILO_STATUS_RECORRENCIA[consulta.data.status]}`}
                        >
                            {STATUS_RECORRENCIA[consulta.data.status]}
                        </span>
                    )}
                </>
            }
        >
            {consulta.isPending ? (
                <p className="text-sm text-suave">Carregando…</p>
            ) : consulta.isError ? (
                <Alerta>
                    {consulta.error instanceof ErroApi && consulta.error.status === 404
                        ? 'Não encontramos esta recorrência.'
                        : mensagemDeErro(consulta.error)}
                </Alerta>
            ) : (
                <Detalhe recorrencia={consulta.data} perfil={perfil} refTitulo={titulo} />
            )}
        </PainelLateral>
    )
}

function Detalhe({
    recorrencia: r,
    perfil,
    refTitulo,
}: {
    recorrencia: Recorrencia
    perfil: Perfil
    refTitulo: React.RefObject<HTMLHeadingElement | null>
}) {
    const consultas = useQueryClient()
    const fuso = perfil.tenant.fusoHorario
    const hoje = hojeNoFuso(fuso)
    const [editando, setEditando] = useState(false)
    const [encerrando, setEncerrando] = useState(false)
    const gerencia = pode(perfil, 'recorrencia.gerenciar')
    const encerrada = r.status === 'ENCERRADA'
    const porEtiqueta = r.tipoAlvo === 'ETIQUETA'
    const equipe = useQuery(consultaEquipe)
    const previa = useQuery({ ...consultaPrevia(r.id, r.versao), enabled: !encerrada })
    const contrato = useQuery({
        ...consultaContrato(r.contratoId ?? ''),
        enabled: r.contratoId !== null && pode(perfil, 'contrato.ver'),
    })
    const responsavel = r.modelo.responsavelId
        ? (equipe.data?.find((p) => p.id === r.modelo.responsavelId)?.nome ?? 'Pessoa que saiu da equipe')
        : null

    const transicao = useMutation({
        mutationFn: (acao: 'pausa' | 'retomada') => pausarOuRetomar(r, acao),
        onSuccess: async (nova) => {
            consultas.setQueryData(consultaRecorrencia(r.id).queryKey, nova)
            await consultas.invalidateQueries({ queryKey: ['recorrencias', 'lista'] })
            avisar(
                nova.status === 'PAUSADA'
                    ? 'Recorrência pausada: nenhuma tarefa nova até retomar.'
                    : 'Recorrência retomada.',
            )
        },
        onError: (erro) => {
            avisarErro(erro)
            void consultas.invalidateQueries({ queryKey: consultaRecorrencia(r.id).queryKey })
        },
    })
    const encerramento = useMutation({
        mutationFn: () => encerrarRecorrencia(r),
        onSuccess: async () => {
            await consultas.invalidateQueries({ queryKey: ['recorrencias'] })
            setEncerrando(false)
            avisar('Recorrência encerrada.')
        },
    })

    return (
        <div className="flex flex-col gap-6">
            <header className="flex flex-col gap-1">
                <div className="flex items-start gap-3">
                    <h2
                        id={ID_TITULO}
                        ref={refTitulo}
                        tabIndex={-1}
                        className="mr-auto font-titulo text-2xl font-semibold tracking-tight outline-none"
                    >
                        {r.modelo.titulo}
                    </h2>
                    {gerencia && !encerrada && (
                        <Botao grava variante="discreto" onPress={() => setEditando(true)} className="!px-0">
                            Editar
                        </Botao>
                    )}
                </div>
                <p className="text-sm text-suave">
                    {porEtiqueta ? (
                        `Clientes com a etiqueta "${r.etiqueta ?? ''}"`
                    ) : pode(perfil, 'cliente.ver') && r.clienteId ? (
                        <Link to="/clientes/$id" params={{ id: r.clienteId }} className="hover:underline">
                            {r.clienteNome}
                        </Link>
                    ) : (
                        r.clienteNome
                    )}
                </p>
            </header>

            {gerencia && !encerrada && (
                <div className="flex flex-wrap items-center gap-2">
                    {r.status === 'ATIVA' ? (
                        <Botao
                            grava
                            variante="secundario"
                            isPending={transicao.isPending}
                            onPress={() => transicao.mutate('pausa')}
                        >
                            Pausar
                        </Botao>
                    ) : (
                        <Botao grava isPending={transicao.isPending} onPress={() => transicao.mutate('retomada')}>
                            Retomar
                        </Botao>
                    )}
                    <Botao
                        grava
                        variante="discreto"
                        onPress={() => setEncerrando(true)}
                        className="ml-auto !text-suave hover:!text-vermelho"
                    >
                        Encerrar
                    </Botao>
                </div>
            )}

            <section
                aria-labelledby="regra-recorrencia"
                className="flex flex-col gap-3 rounded-couro border border-linha bg-superficie p-4 text-sm"
            >
                <h3 id="regra-recorrencia" className="font-semibold">
                    {descreverRegra(r.regra, hoje)}
                </h3>
                <p className="text-suave">
                    {descreverAntecedencia(Number(r.regra.antecedenciaDias))}
                    {r.regra.inicio && ` Desde ${dataCurta(r.regra.inicio, hoje)}.`}
                    {r.regra.fim && ` Até ${dataCurta(r.regra.fim, hoje)}.`}
                </p>
                {encerrada ? (
                    <p className="text-suave">Encerrada: não gera mais tarefas.</p>
                ) : (
                    <div className="flex flex-col gap-1">
                        <span className="text-xs font-semibold text-suave">
                            {r.status === 'PAUSADA' ? 'Datas se retomar hoje' : 'Próximas datas'}
                        </span>
                        {previa.isPending ? (
                            <span className="text-suave">Carregando…</span>
                        ) : previa.isError ? (
                            <Alerta>{mensagemDeErro(previa.error)}</Alerta>
                        ) : previa.data.length === 0 ? (
                            <span className="text-suave">Nenhuma: a regra já terminou.</span>
                        ) : (
                            <ol className="flex flex-wrap gap-2">
                                {previa.data.map((d) => (
                                    <li key={d} className="rounded-couro bg-trilho px-2 py-1 tabular-nums">
                                        {diaPorExtenso(d)}
                                        {d.slice(0, 4) !== hoje.slice(0, 4) && `/${d.slice(2, 4)}`}
                                    </li>
                                ))}
                            </ol>
                        )}
                    </div>
                )}
            </section>

            {porEtiqueta && <ClientesNoAlvo recorrencia={r} perfil={perfil} />}

            <section aria-label="Modelo da tarefa" className="grid gap-4 sm:grid-cols-2">
                {porEtiqueta ? (
                    <Dado rotulo="Responsável">
                        O responsável de cada cliente.
                        <span className="block text-suave">
                            {responsavel
                                ? `Cliente sem responsável: ${responsavel}.`
                                : 'Cliente sem responsável: a tarefa fica sem responsável.'}
                        </span>
                    </Dado>
                ) : (
                    <Dado rotulo="Responsável">
                        {responsavel ?? <span className="text-suave">Sem responsável</span>}
                    </Dado>
                )}
                <Dado rotulo="Estimativa">
                    {r.modelo.estimativaMinutos != null ? (
                        formatarDuracao(Number(r.modelo.estimativaMinutos))
                    ) : (
                        <span className="text-suave">Sem estimativa</span>
                    )}
                </Dado>
                {porEtiqueta ? (
                    <Dado rotulo="Tipo de contrato">
                        {r.tipoContrato ? (
                            <>
                                {TIPO_CONTRATO[r.tipoContrato]}
                                <span className="block text-suave">
                                    As horas consomem o contrato deste tipo de cada cliente; sem ele, ficam avulsas.
                                </span>
                            </>
                        ) : (
                            <span className="text-suave">Sem contrato (horas avulsas)</span>
                        )}
                    </Dado>
                ) : (
                    <Dado rotulo="Contrato">
                        {!r.contratoId ? (
                            <span className="text-suave">Sem contrato (horas avulsas)</span>
                        ) : contrato.data ? (
                            <Link to="/contratos/$id" params={{ id: r.contratoId }} className="hover:underline">
                                {TIPO_CONTRATO[contrato.data.tipo]}
                            </Link>
                        ) : (
                            'Com contrato'
                        )}
                    </Dado>
                )}
                <Dado rotulo="No portal">{r.modelo.visivelCliente ? 'O cliente vê as tarefas' : 'Só a equipe'}</Dado>
                {r.modelo.descricao && (
                    <div className="sm:col-span-2">
                        <Dado rotulo="Descrição">
                            <span className="whitespace-pre-line">{r.modelo.descricao}</span>
                        </Dado>
                    </div>
                )}
                {r.modelo.checklist && r.modelo.checklist.length > 0 && (
                    <div className="sm:col-span-2">
                        <Dado rotulo="Checklist">
                            <ul className="list-inside list-disc">
                                {r.modelo.checklist.map((item, i) => (
                                    <li key={i}>{item}</li>
                                ))}
                            </ul>
                        </Dado>
                    </div>
                )}
            </section>

            {porEtiqueta && pode(perfil, 'tarefa.ver') && <Historico recorrencia={r} perfil={perfil} />}

            <JanelaRecorrencia
                perfil={perfil}
                aberta={editando}
                aoMudar={setEditando}
                recorrencia={r}
                aoSalvar={(nova) => consultas.setQueryData(consultaRecorrencia(r.id).queryKey, nova)}
            />
            <Confirmacao
                titulo="Encerrar a recorrência?"
                acao="Encerrar recorrência"
                aberta={encerrando}
                aoMudar={(a) => {
                    if (!a) {
                        encerramento.reset()
                        setEncerrando(false)
                    }
                }}
                aoConfirmar={() => encerramento.mutate()}
                ocupada={encerramento.isPending}
                erro={encerramento.isError ? mensagemDeErro(encerramento.error) : null}
            >
                {porEtiqueta ? (
                    <p>
                        Encerrada, nenhum cliente com a etiqueta "{r.etiqueta}" recebe mais tarefas dela, e ela não
                        volta a valer. Para só dar um tempo, use Pausar.
                    </p>
                ) : (
                    <p>Encerrada, ela não gera mais tarefas e não volta a valer. Para só dar um tempo, use Pausar.</p>
                )}
                <p>As tarefas já criadas continuam como estão.</p>
            </Confirmacao>
        </div>
    )
}

/** Quantos clientes a lista mostra antes de "Ver todos". */
const CLIENTES_VISIVEIS = 10

/**
 * Clientes no alvo hoje (F18-64, `GET /recorrencias/{id}/clientes`): cada um com o contrato (sem `contrato.ver`, só se
 * tem contrato do tipo, F18-75) e o responsável que a tarefa teria; a ligação à ficha só com `cliente.ver`. Sem
 * nenhum, o aviso de que nada é gerado (F18-56).
 */
function ClientesNoAlvo({ recorrencia: r, perfil }: { recorrencia: Recorrencia; perfil: Perfil }) {
    const [todos, setTodos] = useState(false)
    const clientes = useQuery(consultaClientesNoAlvo(r.id, r.versao))
    const fichas = pode(perfil, 'cliente.ver')
    const quantidade = clientes.data ? Number(clientes.data.quantidade) : 0
    const itens = clientes.data ? (todos ? clientes.data.itens : clientes.data.itens.slice(0, CLIENTES_VISIVEIS)) : []
    return (
        <section aria-labelledby="clientes-alvo" className="flex flex-col gap-2 text-sm">
            <h3 id="clientes-alvo" className="font-semibold">
                Clientes no alvo hoje
            </h3>
            {clientes.isPending ? (
                <p className="text-suave">Carregando…</p>
            ) : clientes.isError ? (
                <Alerta>{mensagemDeErro(clientes.error)}</Alerta>
            ) : quantidade === 0 ? (
                r.status === 'ENCERRADA' ? (
                    <p className="text-suave">Nenhum cliente ativo tem esta etiqueta hoje.</p>
                ) : (
                    <Alerta tom="aviso">
                        Nenhum cliente ativo tem a etiqueta "{r.etiqueta}" hoje: assim, nenhuma tarefa é gerada. Confira
                        a etiqueta nos clientes ou edite a recorrência.
                    </Alerta>
                )
            ) : (
                <>
                    <p className="text-suave">
                        {quantidade === 1 ? '1 cliente ativo tem' : `${quantidade} clientes ativos têm`} esta etiqueta
                        hoje. Cada um recebe a sua tarefa em cada data.
                    </p>
                    <ul
                        id="clientes-alvo-lista"
                        aria-label="Clientes no alvo"
                        className="divide-y divide-linha rounded-couro border border-linha bg-superficie"
                    >
                        {itens.map((item) => (
                            <li
                                key={item.cliente.id}
                                className="flex flex-wrap items-baseline gap-x-3 gap-y-0.5 px-3 py-2"
                            >
                                {fichas ? (
                                    <Link
                                        to="/clientes/$id"
                                        params={{ id: item.cliente.id }}
                                        className="font-semibold hover:underline"
                                    >
                                        {item.cliente.nome}
                                    </Link>
                                ) : (
                                    <span className="font-semibold">{item.cliente.nome}</span>
                                )}
                                <span className="text-suave">{descreverContratoNoAlvo(item)}</span>
                                <span className="ml-auto text-suave">
                                    {item.responsavel?.nome ?? 'Sem responsável'}
                                </span>
                            </li>
                        ))}
                    </ul>
                    {clientes.data.itens.length > CLIENTES_VISIVEIS && (
                        <Botao
                            variante="discreto"
                            aria-expanded={todos}
                            aria-controls="clientes-alvo-lista"
                            onPress={() => setTodos((t) => !t)}
                            className="w-fit !px-0 !py-0"
                        >
                            {todos ? 'Mostrar menos' : `Ver todos os ${clientes.data.itens.length}`}
                        </Botao>
                    )}
                </>
            )}
        </section>
    )
}

/**
 * Histórico das ocorrências (F18-52, só com `tarefa.ver`): por data de referência, da mais recente, cada cliente com a
 * tarefa gerada (ligação) e a situação dela; filtro por cliente. O filtro fica no painel, não no endereço: o `cliente`
 * do endereço é o filtro da lista ao lado.
 */
function Historico({ recorrencia: r, perfil }: { recorrencia: Recorrencia; perfil: Perfil }) {
    const [cliente, setCliente] = useState<{ id: string; nome: string } | null>(null)
    const historico = useInfiniteQuery(consultaHistoricoRecorrencia(r.id, cliente?.id ?? null))
    const alvo = useQuery(consultaClientesNoAlvo(r.id, r.versao))
    // Os clientes já vistos no histórico (podem ter perdido a etiqueta) ficam guardados: filtrar por um deles traz só as
    // tarefas dele, e as opções não podem encolher. Acumula a cada resposta nova, durante o render (sem efeito).
    const [vistos, setVistos] = useState<{ dados: typeof historico.data; nomes: ReadonlyMap<string, string> }>({
        dados: undefined,
        nomes: new Map(),
    })
    if (historico.data && historico.data !== vistos.dados) {
        const juntos = new Map(vistos.nomes)
        for (const pagina of historico.data.pages)
            for (const t of pagina.itens) juntos.set(t.cliente.id, t.cliente.nome)
        setVistos({ dados: historico.data, nomes: juntos })
    }
    // Os clientes do filtro: os do alvo hoje, os já vistos no histórico e o escolhido.
    const nomes = new Map<string, string>()
    for (const item of alvo.data?.itens ?? []) nomes.set(item.cliente.id, item.cliente.nome)
    for (const [id, nome] of vistos.nomes) nomes.set(id, nome)
    if (cliente) nomes.set(cliente.id, cliente.nome)
    const opcoes = [...nomes]
        .map(([id, nome]) => ({ id, rotulo: nome }))
        .sort((a, b) => a.rotulo.localeCompare(b.rotulo, 'pt-BR'))
    const tarefas = historico.data?.pages.flatMap((p) => p.itens) ?? []
    const hoje = hojeNoFuso(perfil.tenant.fusoHorario)

    return (
        <section aria-labelledby="historico-recorrencia" className="flex flex-col gap-3 text-sm">
            <h3 id="historico-recorrencia" className="font-semibold">
                Tarefas geradas
            </h3>
            <CampoSelecao
                rotulo="Cliente do histórico"
                rotuloOculto
                opcoes={opcoes}
                valor={cliente?.id ?? null}
                aoMudar={(id) => setCliente(id ? { id, nome: nomes.get(id) ?? '' } : null)}
                vazio="Todos os clientes"
                className="sm:w-64"
            />
            {historico.isPending ? (
                <p className="text-suave">Carregando…</p>
            ) : historico.isError ? (
                <Alerta>{mensagemDeErro(historico.error)}</Alerta>
            ) : tarefas.length === 0 ? (
                <p className="text-suave">
                    {cliente ? 'Nenhuma tarefa gerada para este cliente.' : 'Nenhuma tarefa gerada ainda.'}
                </p>
            ) : (
                <>
                    <ol aria-label="Ocorrências" className="flex flex-col gap-3">
                        {porData(tarefas).map(([data, doDia]) => (
                            <li key={data} className="flex flex-col gap-1">
                                <span className="text-xs font-semibold text-suave">{dataCurta(data, hoje)}</span>
                                <ul
                                    aria-label={`Tarefas de ${dataCurta(data, hoje)}`}
                                    className="divide-y divide-linha rounded-couro border border-linha bg-superficie"
                                >
                                    {doDia.map((t) => (
                                        <li
                                            key={t.tarefaId}
                                            className="flex flex-wrap items-center gap-x-3 gap-y-0.5 px-3 py-2"
                                        >
                                            <span className="font-semibold">{t.cliente.nome}</span>
                                            <Link
                                                to="/tarefas/$id"
                                                params={{ id: t.tarefaId }}
                                                className={`hover:underline ${t.status === 'CANCELADA' ? 'text-suave line-through' : ''}`}
                                            >
                                                {t.titulo}
                                            </Link>
                                            <span
                                                className={`ml-auto rounded-couro px-2 py-0.5 text-xs ${ESTILO_STATUS_TAREFA[t.status]}`}
                                            >
                                                {STATUS_TAREFA[t.status]}
                                            </span>
                                        </li>
                                    ))}
                                </ul>
                            </li>
                        ))}
                    </ol>
                    {historico.hasNextPage && (
                        <Botao
                            variante="secundario"
                            isPending={historico.isFetchingNextPage}
                            onPress={() => void historico.fetchNextPage()}
                            className="w-fit"
                        >
                            Ver mais
                        </Botao>
                    )}
                </>
            )}
        </section>
    )
}

/** As tarefas agrupadas pela data de referência, na ordem em que vêm (da data mais recente). */
function porData(tarefas: TarefaDaRecorrencia[]): [string, TarefaDaRecorrencia[]][] {
    const grupos = new Map<string, TarefaDaRecorrencia[]>()
    for (const t of tarefas) grupos.set(t.dataReferencia, [...(grupos.get(t.dataReferencia) ?? []), t])
    return [...grupos]
}
