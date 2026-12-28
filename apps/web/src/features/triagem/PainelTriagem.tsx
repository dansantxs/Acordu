import { useMutation, useQuery, useQueryClient, type QueryClient } from '@tanstack/react-query'
import { Link, useNavigate } from '@tanstack/react-router'
import { useCallback, useEffect, useRef, useState } from 'react'
import { Form } from 'react-aria-components'
import { pode } from '@/features/casca/navegacao'
import { CampoCliente } from '@/features/clientes/CampoCliente'
import { consultaCliente } from '@/features/clientes/consultas'
import { consultaSolicitacao } from '@/features/solicitacoes/consultas'
import { FINAIS, STATUS } from '@/features/solicitacoes/rotulos'
import { errosDeCampo, mensagemDeErro } from '@/shared/api/mensagens'
import { ErroApi } from '@/shared/api/problema'
import { avisar } from '@/shared/avisos/avisos'
import { dataHora } from '@/shared/format/prazo'
import { AnexosParaBaixar } from '@/shared/mensagens/Mensagens'
import type { Perfil } from '@/shared/sessao/perfil'
import { Alerta } from '@/shared/ui/Alerta'
import { Botao, BotaoTexto } from '@/shared/ui/Botao'
import { CampoSelecao, type Opcao } from '@/shared/ui/CampoSelecao'
import { Confirmacao } from '@/shared/ui/Confirmacao'
import { Janela } from '@/shared/ui/Janela'
import { Dado, PainelLateral } from '@/shared/ui/PainelLateral'
import { LegendaObrigatorios } from '@/shared/ui/Rotulo'
import { useEnvioUnico } from '@/shared/ui/useEnvioUnico'
import { CampoSolicitacaoAberta, type SolicitacaoEscolhida } from './CampoSolicitacaoAberta'
import {
    baixarAnexoTriagem,
    CHAVE_TRIAGEM,
    consultaItemTriagem,
    converterItemTriagem,
    descartarItemTriagem,
    juntarItemTriagem,
    MOTIVO_RECUSA_ANEXO,
    MOTIVO_TRIAGEM,
    type FiltrosTriagem,
    type ItemTriagem,
} from './consultas'

const ID_TITULO = 'titulo-triagem'

/** Opção do campo de contato que pede para cadastrar o remetente (F15-74). */
const CADASTRAR = '__cadastrar__'

/**
 * Detalhe de um e-mail da triagem em painel sobre a lista (F15o; design do F15, D10): quem mandou, o texto, os anexos e
 * as três saídas (converter em solicitação, juntar a uma solicitação, descartar), pelas rotas do F15k ao F15m.
 */
export function PainelTriagem({ perfil, id }: { perfil: Perfil; id: string }) {
    const navegar = useNavigate()
    const titulo = useRef<HTMLHeadingElement>(null)
    const consulta = useQuery(consultaItemTriagem(id))

    const fechar = useCallback(() => {
        void navegar({ to: '/triagem', search: (atual: FiltrosTriagem) => atual }).then(() =>
            document.querySelector<HTMLElement>(`[data-triagem="${id}"]`)?.focus(),
        )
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
                    <span className="text-sm text-suave">E-mail na triagem</span>
                    {consulta.data && (
                        <span className="rounded-couro bg-trilho px-2 py-0.5 text-xs">
                            {MOTIVO_TRIAGEM[consulta.data.motivo]}
                        </span>
                    )}
                </>
            }
        >
            {consulta.isPending ? (
                <p className="text-sm text-suave">Carregando…</p>
            ) : consulta.isError ? (
                <Alerta tom={consulta.error instanceof ErroApi && consulta.error.status === 404 ? 'aviso' : 'erro'}>
                    {consulta.error instanceof ErroApi && consulta.error.status === 404
                        ? 'Este e-mail já foi tratado (convertido, juntado ou descartado) ou não existe mais.'
                        : mensagemDeErro(consulta.error)}
                </Alerta>
            ) : (
                <Detalhe item={consulta.data} perfil={perfil} refTitulo={titulo} />
            )}
        </PainelLateral>
    )
}

type Acao = 'converter' | 'juntar' | 'descartar'

function Detalhe({
    item,
    perfil,
    refTitulo,
}: {
    item: ItemTriagem
    perfil: Perfil
    refTitulo: React.RefObject<HTMLHeadingElement | null>
}) {
    const fuso = perfil.tenant.fusoHorario
    const [aberta, setAberta] = useState<Acao | null>(null)
    const conclusao = useConclusao(item.id)
    // Converter escolhe o cliente na lista de clientes; juntar busca a solicitação na fila (as duas leituras pedem ver).
    const podeConverter = pode(perfil, 'cliente.ver')
    const podeJuntar = pode(perfil, 'solicitacao.comentar') && pode(perfil, 'solicitacao.ver')
    const descarte = useMutation({
        mutationFn: () => descartarItemTriagem(item.id),
        onSuccess: () => conclusao.concluir({ aviso: 'E-mail descartado.' }),
        onError: (erro) => recarregarSeSaiu(conclusao.consultas, erro),
    })

    return (
        <div className="flex flex-col gap-6">
            <header className="flex flex-col gap-1">
                <h2
                    id={ID_TITULO}
                    ref={refTitulo}
                    tabIndex={-1}
                    className="font-titulo text-2xl font-semibold tracking-tight outline-none"
                >
                    {item.assunto ?? '(sem assunto)'}
                </h2>
                <p className="text-sm text-suave">
                    Nada foi respondido a quem mandou. Sem tratamento, o e-mail é apagado com os anexos 30 dias depois
                    de chegar.
                </p>
            </header>

            <div className="flex flex-wrap gap-3">
                {podeConverter && (
                    <Botao grava onPress={() => setAberta('converter')}>
                        Converter em solicitação
                    </Botao>
                )}
                {podeJuntar && (
                    <Botao grava variante="secundario" onPress={() => setAberta('juntar')}>
                        Juntar a uma solicitação
                    </Botao>
                )}
                <Botao grava variante="secundario" onPress={() => setAberta('descartar')}>
                    Descartar
                </Botao>
            </div>

            <div className="grid gap-x-6 gap-y-2 sm:grid-cols-2">
                <Dado rotulo="De">
                    {item.remetenteNome && <span className="block">{item.remetenteNome}</span>}
                    <span className={item.remetenteNome ? 'text-suave' : undefined}>
                        {item.remetenteEmail ?? 'Remetente sem endereço'}
                    </span>
                </Dado>
                <Dado rotulo="Chegou">{dataHora(item.recebidoEm, fuso)}</Dado>
                <Dado rotulo="Motivo">{MOTIVO_TRIAGEM[item.motivo]}</Dado>
                {item.clientesPossiveis.length > 0 && (
                    <Dado rotulo="Clientes com este e-mail">
                        {item.clientesPossiveis.map((c) => c.nome).join(', ')}
                    </Dado>
                )}
                {item.solicitacaoRespondida && (
                    <Dado rotulo="Em resposta a">
                        {pode(perfil, 'solicitacao.ver') ? (
                            <Link
                                to="/solicitacoes/$id"
                                params={{ id: item.solicitacaoRespondida.id }}
                                className="text-acento-texto underline-offset-4 hover:underline"
                            >
                                #{item.solicitacaoRespondida.numero} · {item.solicitacaoRespondida.titulo}
                            </Link>
                        ) : (
                            `#${item.solicitacaoRespondida.numero} · ${item.solicitacaoRespondida.titulo}`
                        )}
                    </Dado>
                )}
            </div>

            <section aria-labelledby="texto-triagem" className="flex flex-col gap-2">
                <h3 id="texto-triagem" className="text-sm font-semibold">
                    Texto
                </h3>
                {item.texto ? (
                    <p className="rounded-couro border border-linha bg-superficie px-4 py-3 text-sm whitespace-pre-wrap">
                        {item.texto}
                    </p>
                ) : (
                    <p className="text-sm text-suave">O e-mail chegou sem texto.</p>
                )}
                <AnexosParaBaixar anexos={item.anexos} baixar={(anexoId) => baixarAnexoTriagem(item.id, anexoId)} />
                {item.recusados.length > 0 && (
                    <div className="text-xs text-suave">
                        <p>Ficaram de fora:</p>
                        <ul aria-label="Anexos recusados" className="list-disc pl-5">
                            {item.recusados.map((r, i) => (
                                <li key={`${r.nomeArquivo}-${i}`}>
                                    {r.nomeArquivo} ({MOTIVO_RECUSA_ANEXO[r.motivo]})
                                </li>
                            ))}
                        </ul>
                    </div>
                )}
            </section>

            <JanelaConverter
                item={item}
                perfil={perfil}
                aberta={aberta === 'converter'}
                aoMudar={(sim) => setAberta(sim ? 'converter' : null)}
                conclusao={conclusao}
            />
            <JanelaJuntar
                item={item}
                perfil={perfil}
                aberta={aberta === 'juntar'}
                aoMudar={(sim) => setAberta(sim ? 'juntar' : null)}
                conclusao={conclusao}
            />
            <Confirmacao
                titulo="Descartar e-mail"
                acao="Descartar"
                aberta={aberta === 'descartar'}
                aoMudar={(sim) => {
                    if (!sim) descarte.reset()
                    setAberta(sim ? 'descartar' : null)
                }}
                aoConfirmar={() => descarte.mutate()}
                ocupada={descarte.isPending}
                erro={descarte.isError ? mensagemDaAcao(descarte.error) : null}
            >
                <p>O e-mail e os anexos dele são apagados, e nada é respondido a quem mandou. Não dá para desfazer.</p>
            </Confirmacao>
        </div>
    )
}

/** Depois de uma ação que deu certo: o item sai da lista e da contagem, o painel fecha e o aviso diz o que houve. */
function useConclusao(itemId: string) {
    const consultas = useQueryClient()
    const navegar = useNavigate()
    async function concluir({ aviso, solicitacaoId }: { aviso: string; solicitacaoId?: string }) {
        consultas.removeQueries({ queryKey: consultaItemTriagem(itemId).queryKey })
        await consultas.invalidateQueries({ queryKey: CHAVE_TRIAGEM })
        if (solicitacaoId) {
            await consultas.invalidateQueries({ queryKey: ['solicitacoes'] })
            avisar(aviso)
            void navegar({ to: '/solicitacoes/$id', params: { id: solicitacaoId } })
            return
        }
        avisar(aviso)
        void navegar({ to: '/triagem', search: (atual: FiltrosTriagem) => atual })
    }
    return { concluir, consultas }
}

type Conclusao = ReturnType<typeof useConclusao>

/**
 * Item que já saiu (`404`) ou que outra pessoa tratou ao mesmo tempo (`409 triagem-ja-tratada`, F15-81, F15-83): a
 * lista, a contagem e o painel são relidos, e o painel passa a dizer que o e-mail já foi tratado.
 */
function recarregarSeSaiu(consultas: QueryClient, erro: unknown) {
    if (erro instanceof ErroApi && (erro.status === 404 || (erro.status === 409 && erro.tipo === 'triagem-ja-tratada')))
        void consultas.invalidateQueries({ queryKey: CHAVE_TRIAGEM })
}

/** A mensagem de uma ação recusada, com o `404` e a corrida em palavras de quem usa; o resto vem da API. */
function mensagemDaAcao(erro: unknown, camposDoFormulario: string[] = []): string | null {
    if (erro instanceof ErroApi) {
        if (erro.status === 409 && erro.tipo === 'triagem-ja-tratada')
            return 'Outra pessoa tratou este e-mail agora há pouco. Nada do que você escolheu foi gravado.'
        if (erro.status === 404)
            return 'Não encontramos este e-mail ou o que foi escolhido para ele. Ele pode já ter sido tratado.'
        // Erro de um campo que o formulário não mostra: vai para o alerta.
        const fora = Object.entries(erro.campos).find(([campo]) => !camposDoFormulario.includes(campo))
        if (fora) return fora[1][0] ?? null
    }
    return mensagemDeErro(erro)
}

const mesmoEmail = (a: string | null | undefined, b: string | null | undefined) =>
    Boolean(a && b && a.trim().toLowerCase() === b.trim().toLowerCase())

/**
 * Converter em solicitação (F15-73, F15-74): um cliente ativo e um contato ativo dele, ou o remetente cadastrado como
 * contato novo, só para quem tem `cliente.gerenciar` (F15-82). O contato que já tem o e-mail do remetente vem escolhido.
 */
function JanelaConverter({
    item,
    perfil,
    aberta,
    aoMudar,
    conclusao,
}: {
    item: ItemTriagem
    perfil: Perfil
    aberta: boolean
    aoMudar: (aberta: boolean) => void
    conclusao: Conclusao
}) {
    return (
        <Janela titulo="Converter em solicitação" aberta={aberta} aoMudar={aoMudar}>
            {aberta && (
                <FormularioConverter
                    item={item}
                    perfil={perfil}
                    aoFechar={() => aoMudar(false)}
                    conclusao={conclusao}
                />
            )}
        </Janela>
    )
}

function FormularioConverter({
    item,
    perfil,
    aoFechar,
    conclusao,
}: {
    item: ItemTriagem
    perfil: Perfil
    aoFechar: () => void
    conclusao: Conclusao
}) {
    const possiveis = item.clientesPossiveis
    const [clienteId, setClienteId] = useState<string | null>(possiveis.length === 1 ? possiveis[0]!.id : null)
    // `undefined`: ainda não mexeram, vale o contato que já tem o e-mail do remetente.
    const [contato, setContato] = useState<string | null | undefined>(undefined)
    const cliente = useQuery({ ...consultaCliente(clienteId ?? ''), enabled: clienteId !== null })
    const ativos = (cliente.data?.contatos ?? []).filter((c) => c.ativo)
    const doRemetente = ativos.find((c) => mesmoEmail(c.email, item.remetenteEmail))
    const podeCadastrar = pode(perfil, 'cliente.gerenciar') && Boolean(item.remetenteEmail) && !doRemetente
    const escolhido = contato === undefined ? (doRemetente?.id ?? null) : contato

    const opcoes: Opcao[] = [
        ...ativos.map((c) => ({ id: c.id, rotulo: c.nome, detalhe: c.email })),
        ...(podeCadastrar && cliente.data
            ? [
                  {
                      id: CADASTRAR,
                      rotulo: `Cadastrar ${item.remetenteNome ?? item.remetenteEmail} como contato`,
                      detalhe: item.remetenteEmail ?? undefined,
                  },
              ]
            : []),
    ]

    const envio = useMutation({
        mutationFn: () =>
            converterItemTriagem(
                item.id,
                escolhido === CADASTRAR
                    ? { clienteId, contatoId: null, cadastrarRemetente: true }
                    : { clienteId, contatoId: escolhido, cadastrarRemetente: false },
            ),
        onSuccess: (solicitacaoId) => {
            if (escolhido === CADASTRAR) void conclusao.consultas.invalidateQueries({ queryKey: ['clientes'] })
            return conclusao.concluir({
                aviso: 'E-mail convertido em solicitação.',
                solicitacaoId: pode(perfil, 'solicitacao.ver') ? solicitacaoId : undefined,
            })
        },
        onError: (erro) => recarregarSeSaiu(conclusao.consultas, erro),
    })
    const { enviar } = useEnvioUnico(envio)
    const campos = errosDeCampo(envio.error)
    // O pedido de cadastrar o remetente sai do campo do contato: o erro dele aparece ali.
    const erros = campos.cadastrarRemetente ? { ...campos, contatoId: campos.cadastrarRemetente } : campos
    const mensagem = envio.isError
        ? mensagemDaAcao(envio.error, ['clienteId', 'contatoId', 'cadastrarRemetente'])
        : null

    return (
        <Form
            className="flex flex-col gap-4"
            validationErrors={erros}
            onSubmit={(evento) => {
                evento.preventDefault()
                if (clienteId && escolhido) enviar()
            }}
        >
            <p className="text-sm text-suave">
                A solicitação nasce com o assunto, o texto e os anexos do e-mail, e o aviso de recebida vai ao contato
                escolhido.
            </p>
            <LegendaObrigatorios />
            {mensagem && <Alerta>{mensagem}</Alerta>}
            <CampoCliente
                name="clienteId"
                rotulo="Cliente"
                valor={clienteId}
                aoMudar={(id) => {
                    setClienteId(id)
                    setContato(undefined)
                }}
                isRequired
            />
            {possiveis.length > 1 && (
                <p className="-mt-2 flex flex-wrap gap-x-3 text-xs text-suave">
                    Clientes com este e-mail:
                    {possiveis.map((c) => (
                        <BotaoTexto
                            key={c.id}
                            onPress={() => {
                                setClienteId(c.id)
                                setContato(undefined)
                            }}
                            className="text-acento-texto underline-offset-4 hover:underline"
                        >
                            {c.nome}
                        </BotaoTexto>
                    ))}
                </p>
            )}
            <CampoSelecao
                name="contatoId"
                rotulo="Contato"
                descricao={
                    !clienteId
                        ? 'Escolha o cliente primeiro.'
                        : cliente.data && opcoes.length === 0
                          ? 'O cliente não tem contato ativo. Cadastre um na ficha do cliente.'
                          : 'Quem fica como contato da solicitação e recebe os avisos.'
                }
                opcoes={opcoes}
                valor={escolhido}
                aoMudar={setContato}
                isRequired
            />
            <div className="flex justify-end gap-3">
                <Botao variante="secundario" onPress={aoFechar} isDisabled={envio.isPending}>
                    Voltar
                </Botao>
                <Botao grava type="submit" isPending={envio.isPending}>
                    Converter
                </Botao>
            </div>
        </Form>
    )
}

/**
 * Juntar a uma solicitação aberta à conversa (F15-75): o texto e os anexos entram como mensagem do contato escolhido,
 * que é um contato ativo do cliente da solicitação. A solicitação a que o e-mail respondeu vem escolhida.
 */
function JanelaJuntar({
    item,
    perfil,
    aberta,
    aoMudar,
    conclusao,
}: {
    item: ItemTriagem
    perfil: Perfil
    aberta: boolean
    aoMudar: (aberta: boolean) => void
    conclusao: Conclusao
}) {
    return (
        <Janela titulo="Juntar a uma solicitação" aberta={aberta} aoMudar={aoMudar}>
            {aberta && (
                <FormularioJuntar item={item} perfil={perfil} aoFechar={() => aoMudar(false)} conclusao={conclusao} />
            )}
        </Janela>
    )
}

function FormularioJuntar({
    item,
    perfil,
    aoFechar,
    conclusao,
}: {
    item: ItemTriagem
    perfil: Perfil
    aoFechar: () => void
    conclusao: Conclusao
}) {
    const [solicitacao, setSolicitacao] = useState<SolicitacaoEscolhida | null>(item.solicitacaoRespondida ?? null)
    const [contato, setContato] = useState<string | null | undefined>(undefined)
    const detalhe = useQuery({ ...consultaSolicitacao(solicitacao?.id ?? ''), enabled: solicitacao !== null })
    const verCliente = pode(perfil, 'cliente.ver')
    const clienteId = detalhe.data?.cliente.id ?? null
    const cliente = useQuery({ ...consultaCliente(clienteId ?? ''), enabled: verCliente && clienteId !== null })
    // Sem ver os clientes, a escolha fica com o contato da própria solicitação.
    const ativos = verCliente
        ? (cliente.data?.contatos ?? [])
              .filter((c) => c.ativo)
              .map((c) => ({ id: c.id, rotulo: c.nome, email: c.email }))
        : detalhe.data?.contato
          ? [{ id: detalhe.data.contato.id, rotulo: detalhe.data.contato.nome, email: undefined }]
          : []
    const sugerido =
        ativos.find((c) => mesmoEmail(c.email, item.remetenteEmail))?.id ??
        ativos.find((c) => c.id === detalhe.data?.contato?.id)?.id ??
        null
    const escolhido = contato === undefined ? sugerido : contato
    const encerrada = detalhe.data && FINAIS.includes(detalhe.data.status) ? detalhe.data : null

    const envio = useMutation({
        mutationFn: () => juntarItemTriagem(item.id, { solicitacaoId: solicitacao!.id, contatoId: escolhido }),
        onSuccess: () => {
            void conclusao.consultas.invalidateQueries({ queryKey: ['solicitacoes'] })
            return conclusao.concluir({ aviso: `E-mail juntado à solicitação #${solicitacao!.numero}.` })
        },
        onError: (erro) => recarregarSeSaiu(conclusao.consultas, erro),
    })
    const { enviar } = useEnvioUnico(envio)
    const mensagem = envio.isError ? mensagemDaAcao(envio.error, ['solicitacaoId', 'contatoId']) : null

    return (
        <Form
            className="flex flex-col gap-4"
            validationErrors={errosDeCampo(envio.error)}
            onSubmit={(evento) => {
                evento.preventDefault()
                if (solicitacao && escolhido) enviar()
            }}
        >
            <p className="text-sm text-suave">
                O texto e os anexos entram na conversa como mensagem do contato escolhido, pelo canal E-mail. Nenhum
                aviso vai ao contato; o responsável e quem segue a solicitação são avisados.
            </p>
            <LegendaObrigatorios />
            {mensagem && <Alerta>{mensagem}</Alerta>}
            <CampoSolicitacaoAberta
                valor={solicitacao}
                aoMudar={(nova) => {
                    setSolicitacao(nova)
                    setContato(undefined)
                }}
            />
            {encerrada && (
                <Alerta tom="aviso">
                    {`A solicitação #${encerrada.numero} está ${STATUS[encerrada.status].toLowerCase()} e não recebe mensagens. Escolha outra ou converta o e-mail em solicitação nova.`}
                </Alerta>
            )}
            <CampoSelecao
                name="contatoId"
                rotulo="Contato"
                descricao={
                    !solicitacao
                        ? 'Escolha a solicitação primeiro.'
                        : 'De quem a mensagem fica sendo: um contato ativo do cliente da solicitação.'
                }
                opcoes={ativos.map((c) => ({ id: c.id, rotulo: c.rotulo, detalhe: c.email }))}
                valor={escolhido}
                aoMudar={setContato}
                isRequired
            />
            <div className="flex justify-end gap-3">
                <Botao variante="secundario" onPress={aoFechar} isDisabled={envio.isPending}>
                    Voltar
                </Botao>
                <Botao grava type="submit" isPending={envio.isPending}>
                    Juntar
                </Botao>
            </div>
        </Form>
    )
}
