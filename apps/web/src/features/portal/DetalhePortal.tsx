import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link } from '@tanstack/react-router'
import { useState } from 'react'
import { Form } from 'react-aria-components'
import { mensagemDeErro } from '@/shared/api/mensagens'
import { ErroApi } from '@/shared/api/problema'
import { avisar, avisarErro } from '@/shared/avisos/avisos'
import { formatarDuracao } from '@/shared/format/duracao'
import { dataHora } from '@/shared/format/prazo'
import { quando } from '@/shared/format/quando'
import { CaixaMensagem, CanalDaMensagem } from '@/shared/mensagens/Mensagens'
import { Alerta } from '@/shared/ui/Alerta'
import { Botao } from '@/shared/ui/Botao'
import { CampoTexto } from '@/shared/ui/CampoTexto'
import { Janela } from '@/shared/ui/Janela'
import { useEnvioUnico } from '@/shared/ui/useEnvioUnico'
import { AnexosDoPortal } from './AnexosDoPortal'
import {
    aprovarEntrega,
    consultaInteracoesPortal,
    consultaSolicitacaoPortal,
    ESTILO_STATUS_EXTERNO,
    pedirAjuste,
    responderNoPortal,
    STATUS_EXTERNO,
    type SolicitacaoPortal,
} from './consultas'
import { BotaoNovaSolicitacao } from './BotaoNovaSolicitacao'
import { TituloPortal } from './CascaPortal'

const STATUS_TAREFA = {
    A_FAZER: 'A fazer',
    FAZENDO: 'Fazendo',
    CONCLUIDA: 'Concluída',
    CANCELADA: 'Cancelada',
} as const

/**
 * Detalhe da solicitação no portal (F7b): a entrega para aprovar em destaque, o andamento (prazo, responsável, tempo e
 * tarefas que a equipe deixou visíveis) e a conversa só com as mensagens externas. Responder em "Esperando você"
 * retoma o atendimento (contrato §12). Os arquivos de entrega formal levam o selo e o aviso (F17-44), e a aprovação
 * lista as entregas da solicitação (F17-46).
 */
export function DetalhePortal({
    id,
    fuso,
    prestador,
    voltar = true,
    podeAbrirNova = false,
}: {
    id: string
    fuso: string
    /** O nome do prestador no portal (`GET /portal/eu`: o do portal configurado ou o da empresa), para o aviso da entrega. */
    prestador: string
    voltar?: boolean
    /** `portal.solicitacao.criar`, e só na sessão com conta (o link vê uma solicitação só). */
    podeAbrirNova?: boolean
}) {
    const consulta = useQuery(consultaSolicitacaoPortal(id))
    if (consulta.isPending) return <p className="text-sm text-suave">Carregando…</p>
    if (consulta.isError)
        return (
            <Alerta>
                {consulta.error instanceof ErroApi && consulta.error.status === 404
                    ? 'Não encontramos esta solicitação.'
                    : mensagemDeErro(consulta.error)}
            </Alerta>
        )
    const s = consulta.data
    // FECHADA ou CANCELADA (F11-08), pela API: RESOLVIDA aparece como CONCLUIDA para quem não aprova, mas a conversa
    // segue aberta até fechar (F11-10), e só o status externo não separa os dois.
    const encerrada = s.encerrada
    return (
        <>
            {voltar && (
                <Link to="/portal" className="text-sm text-acento-texto hover:underline">
                    ← Solicitações
                </Link>
            )}
            <TituloPortal
                titulo={s.titulo}
                contexto={`#${s.numero} · aberta ${quando(s.abertaEm, fuso)}`}
                acoes={
                    <span className={`rounded-couro px-2 py-1 text-sm ${ESTILO_STATUS_EXTERNO[s.statusExterno]}`}>
                        {STATUS_EXTERNO[s.statusExterno]}
                    </span>
                }
            />
            {s.podeAprovar && <Aprovacao solicitacao={s} prestador={prestador} />}
            <Andamento solicitacao={s} fuso={fuso} />
            {s.descricao && (
                <section aria-labelledby="portal-descricao" className="flex flex-col gap-1">
                    <h2 id="portal-descricao" className="text-sm font-semibold">
                        O que foi pedido
                    </h2>
                    <p className="text-sm whitespace-pre-line">{s.descricao}</p>
                </section>
            )}
            <Conversa
                solicitacao={s}
                fuso={fuso}
                prestador={prestador}
                encerrada={encerrada}
                podeAbrirNova={podeAbrirNova}
            />
        </>
    )
}

function Aprovacao({ solicitacao: s, prestador }: { solicitacao: SolicitacaoPortal; prestador: string }) {
    const consultas = useQueryClient()
    const [ajuste, setAjuste] = useState(false)
    // As entregas vêm da mesma consulta da conversa, sem rota nova (design do F17, §1.2). Aprovar não depende de
    // abrir os arquivos (pergunta 8): a lista só os deixa à mão.
    const interacoes = useQuery(consultaInteracoesPortal(s.id))
    const entregas = interacoes.data?.flatMap((i) => i.anexos.filter((a) => a.entrega)) ?? []
    const atualizar = async (nova: SolicitacaoPortal) => {
        consultas.setQueryData(consultaSolicitacaoPortal(s.id).queryKey, nova)
        await consultas.invalidateQueries({ queryKey: ['portal'] })
    }
    const aprovacao = useMutation({
        mutationFn: () => aprovarEntrega(s.id),
        onSuccess: async (nova) => {
            await atualizar(nova)
            avisar('Entrega aprovada. Obrigado!')
        },
        onError: avisarErro,
    })
    return (
        <section
            aria-labelledby="portal-aprovacao"
            className="flex flex-col gap-3 rounded-couro border-2 border-ambar bg-ambar-suave p-4"
        >
            <h2 id="portal-aprovacao" className="font-semibold">
                A entrega está pronta. Está tudo certo?
            </h2>
            <p className="text-sm">
                Aprovar encerra a solicitação. Se algo não ficou como combinado, peça um ajuste e conte o que falta.
            </p>
            {entregas.length > 0 && (
                <div className="flex flex-col gap-2">
                    <h3 className="text-sm font-semibold">Entregas desta solicitação</h3>
                    <p className="text-sm">Abra para conferir. Não é preciso abrir os arquivos para aprovar.</p>
                    <AnexosDoPortal anexos={entregas} prestador={prestador} rotulo="Entregas desta solicitação" />
                </div>
            )}
            <div className="flex flex-wrap gap-2">
                <Botao grava isPending={aprovacao.isPending} onPress={() => aprovacao.mutate()}>
                    Aprovar entrega
                </Botao>
                <Botao grava variante="secundario" onPress={() => setAjuste(true)}>
                    Pedir ajuste
                </Botao>
            </div>
            {ajuste && <JanelaAjuste solicitacao={s} aoFechar={() => setAjuste(false)} aoSalvar={atualizar} />}
        </section>
    )
}

function JanelaAjuste({
    solicitacao: s,
    aoFechar,
    aoSalvar,
}: {
    solicitacao: SolicitacaoPortal
    aoFechar: () => void
    aoSalvar: (nova: SolicitacaoPortal) => Promise<void>
}) {
    const envio = useMutation({
        mutationFn: (motivo: string) => pedirAjuste(s.id, motivo),
        onSuccess: async (nova) => {
            await aoSalvar(nova)
            avisar('Pedido de ajuste enviado. A equipe retoma o atendimento.')
            aoFechar()
        },
    })
    const { enviar } = useEnvioUnico(envio)
    return (
        <Janela titulo="Pedir ajuste" aberta aoMudar={(a) => !a && aoFechar()} ocupada={envio.isPending}>
            <Form
                className="flex flex-col gap-4"
                onSubmit={(evento) => {
                    evento.preventDefault()
                    const motivo = String(new FormData(evento.currentTarget).get('motivo') ?? '').trim()
                    if (motivo) enviar(motivo)
                }}
            >
                {envio.isError && <Alerta>{mensagemDeErro(envio.error) ?? 'Conte o que falta.'}</Alerta>}
                <CampoTexto
                    name="motivo"
                    rotulo="O que precisa ser ajustado?"
                    multilinha
                    isRequired
                    autoFocus
                    descricao="A equipe recebe isso junto com a solicitação reaberta."
                />
                <div className="flex justify-end gap-2">
                    <Botao variante="secundario" onPress={aoFechar} isDisabled={envio.isPending}>
                        Cancelar
                    </Botao>
                    <Botao grava type="submit" isPending={envio.isPending}>
                        Enviar pedido
                    </Botao>
                </div>
            </Form>
        </Janela>
    )
}

function Andamento({ solicitacao: s, fuso }: { solicitacao: SolicitacaoPortal; fuso: string }) {
    const tempo = Number(s.tempoVisivelMinutos)
    return (
        <section
            aria-label="Andamento"
            className="grid gap-3 rounded-couro border border-linha bg-superficie p-4 text-sm sm:grid-cols-3"
        >
            <div>
                <p className="text-xs text-suave">Previsão</p>
                <p>
                    {!s.sla
                        ? 'Sem prazo combinado'
                        : s.sla.pausado
                          ? 'Pausada, esperando você'
                          : `até ${dataHora(s.sla.prazoResolucao, fuso)}`}
                </p>
            </div>
            <div>
                <p className="text-xs text-suave">Com quem está</p>
                <p>{s.responsavel?.nome ?? 'Na fila da equipe'}</p>
            </div>
            <div>
                <p className="text-xs text-suave">Tempo dedicado</p>
                <p>{tempo > 0 ? formatarDuracao(tempo) : '—'}</p>
            </div>
            {s.tarefasVisiveis.length > 0 && (
                <div className="sm:col-span-3">
                    <p className="text-xs text-suave">Etapas</p>
                    <ul className="mt-1 flex flex-col gap-1">
                        {s.tarefasVisiveis.map((t, i) => (
                            <li key={i} className="flex items-center justify-between gap-3">
                                <span className={t.status === 'CONCLUIDA' ? 'text-suave line-through' : ''}>
                                    {t.titulo}
                                </span>
                                <span className="text-xs text-suave">{STATUS_TAREFA[t.status]}</span>
                            </li>
                        ))}
                    </ul>
                </div>
            )}
        </section>
    )
}

function Conversa({
    solicitacao: s,
    fuso,
    prestador,
    encerrada,
    podeAbrirNova,
}: {
    solicitacao: SolicitacaoPortal
    fuso: string
    prestador: string
    encerrada: boolean
    /** Sessão com conta (no link, o contato só vê esta solicitação). */
    podeAbrirNova: boolean
}) {
    const consultas = useQueryClient()
    const interacoes = useQuery(consultaInteracoesPortal(s.id))
    return (
        <section aria-labelledby="portal-conversa" className="flex flex-col gap-3">
            <h2 id="portal-conversa" className="font-titulo text-xl font-semibold">
                Conversa
            </h2>
            {interacoes.isPending ? (
                <p className="text-sm text-suave">Carregando…</p>
            ) : interacoes.isError ? (
                <Alerta>{mensagemDeErro(interacoes.error)}</Alerta>
            ) : interacoes.data.length === 0 ? (
                <p className="text-sm text-suave">Nenhuma mensagem ainda.</p>
            ) : (
                <ol className="flex flex-col gap-3">
                    {interacoes.data.map((i) => (
                        <li
                            key={i.id}
                            className={`flex flex-col gap-2 rounded-couro border p-3 text-sm ${i.daEquipe ? 'border-linha bg-superficie' : 'ml-6 border-acento/30 bg-acento-suave/40'}`}
                        >
                            <p className="flex flex-wrap items-baseline gap-x-2 text-xs text-suave">
                                <span className="text-sm font-semibold text-tinta">{i.autorNome}</span>
                                {i.daEquipe && <span>equipe</span>}
                                <time dateTime={i.registradaEm}>{dataHora(i.registradaEm, fuso)}</time>
                                <CanalDaMensagem canal={i.canal} />
                            </p>
                            {i.texto && <p className="break-words whitespace-pre-line">{i.texto}</p>}
                            <AnexosDoPortal anexos={i.anexos} prestador={prestador} />
                        </li>
                    ))}
                </ol>
            )}
            {encerrada ? (
                <div className="flex flex-wrap items-center gap-3">
                    <p className="text-sm text-suave">
                        {podeAbrirNova
                            ? 'Esta solicitação foi encerrada. Para continuar, abra uma nova.'
                            : 'Esta solicitação foi encerrada. Para outro assunto, fale com a equipe.'}
                    </p>
                    {podeAbrirNova && (
                        <BotaoNovaSolicitacao className="rounded-couro border border-linha px-3 py-1.5 text-sm font-semibold text-tinta hover:bg-trilho">
                            Nova solicitação
                        </BotaoNovaSolicitacao>
                    )}
                </div>
            ) : (
                <CaixaMensagem
                    rotulo="Mensagem para a equipe"
                    equipe={[]}
                    comMencoes={false}
                    placeholder="Escreva para a equipe…"
                    dica={
                        s.statusExterno === 'AGUARDANDO_VOCE' && !s.podeAprovar
                            ? 'A equipe está esperando sua resposta: responder retoma o atendimento.'
                            : 'A equipe recebe na hora.'
                    }
                    rotuloEnviar="Enviar"
                    enviar={async ({ texto, anexos }) => {
                        await responderNoPortal(s.id, texto, anexos)
                        await consultas.invalidateQueries({ queryKey: ['portal'] })
                    }}
                />
            )}
        </section>
    )
}
