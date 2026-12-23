import { useQuery } from '@tanstack/react-query'
import { Link, useNavigate } from '@tanstack/react-router'
import { lazy, Suspense, useMemo, type ReactNode } from 'react'
import { Tab, TabList, TabPanel, Tabs } from 'react-aria-components'
import { pode } from '@/features/casca/navegacao'
import { TIPO_CONTRATO } from '@/features/solicitacoes/rotulos'
import type { components } from '@/shared/api/interno'
import { mensagemDeErro } from '@/shared/api/mensagens'
import { ErroApi } from '@/shared/api/problema'
import type { MarcaGrafico, PropsGrafico, TomBarra } from '@/shared/graficos/Grafico'
import { dataCurta, hojeNoFuso } from '@/shared/format/datas'
import { formatarDuracao } from '@/shared/format/duracao'
import type { Perfil } from '@/shared/sessao/perfil'
import { Alerta } from '@/shared/ui/Alerta'
import { Pagina } from '@/shared/ui/Pagina'
import { consultaPanorama, intervalo, modoDe, type FiltrosPanorama, type ModoPeriodo } from './consultas'

const ROTULO_MODO: Record<ModoPeriodo, string> = { atual: 'Este mês', anterior: 'Mês passado', intervalo: 'Intervalo' }

// O Chart.js só baixa quando um gráfico aparece (convenções §4, "Gráficos": tela que não é só de gráfico o carrega
// com `lazy()`); o resto do Panorama não espera por ele.
const Grafico = lazy(() => import('@/shared/graficos/Grafico').then((m) => ({ default: m.Grafico })))

function GraficoSobDemanda(props: PropsGrafico) {
    return (
        <Suspense fallback={<p className="text-sm text-suave">Carregando o gráfico…</p>}>
            <Grafico {...props} />
        </Suspense>
    )
}

/**
 * Panorama (F6b, contrato §11): fila e SLA do momento, horas e cumprimento do SLA no período, consumo dos contratos e
 * tarefas. Horas e contratos em gráficos pelo invólucro `Grafico` (F19k; ADR 0019, que substitui as barras desenhadas
 * à mão da decisão 6 do F6), com os números e a ordem do `GET /dashboard`; fila, SLA e tarefas continuam números com
 * link. Bloco sem permissão vem nulo e some.
 */
export function TelaPanorama({ perfil, filtros }: { perfil: Perfil; filtros: FiltrosPanorama }) {
    const navegar = useNavigate()
    const fuso = perfil.tenant.fusoHorario
    const hoje = hojeNoFuso(fuso)
    const { de, ate } = intervalo(filtros, fuso)
    const painel = useQuery(consultaPanorama(de, ate))
    const modo = modoDe(filtros)
    const ir = (f: FiltrosPanorama) => void navegar({ to: '/panorama', search: f, replace: true })
    const erroAte = painel.error instanceof ErroApi ? painel.error.doCampo('ate') : undefined
    const d = painel.data

    return (
        <Pagina ajuda="panorama" titulo="Panorama" contexto={`${dataCurta(de, hoje)} a ${dataCurta(ate, hoje)}`}>
            {/* As abas trocam o período: o erro e os blocos ficam no painel da aba (o `aria-controls` da aba aponta para
                ele). */}
            <Tabs
                className="flex flex-col gap-6"
                selectedKey={modo}
                onSelectionChange={(v) =>
                    ir(v === 'anterior' ? { periodo: 'anterior' } : v === 'intervalo' ? { de, ate } : {})
                }
            >
                <div className="flex flex-wrap items-end gap-3">
                    <TabList aria-label="Período" className="flex w-fit gap-1 rounded-couro bg-trilho p-1">
                        {(Object.keys(ROTULO_MODO) as ModoPeriodo[]).map((m) => (
                            <Tab
                                key={m}
                                id={m}
                                className="cursor-default rounded-couro px-3 py-1.5 text-sm text-tinta/80 outline-none data-[focus-visible]:ring-2 data-[focus-visible]:ring-acento data-[selected]:bg-superficie data-[selected]:font-semibold data-[selected]:text-tinta data-[selected]:shadow-sm"
                            >
                                {ROTULO_MODO[m]}
                            </Tab>
                        ))}
                    </TabList>
                    {modo === 'intervalo' && (
                        <>
                            <CampoData id="pan-de" rotulo="De" valor={de} aoMudar={(v) => ir({ de: v, ate })} />
                            <CampoData id="pan-ate" rotulo="Até" valor={ate} aoMudar={(v) => ir({ de, ate: v })} />
                        </>
                    )}
                </div>
                {/* `key`: trocar o `id` de um painel já montado deixa o id velho no DOM e o `aria-controls` da aba sem par
                    (o axe acusa); um painel por período resolve. */}
                <TabPanel
                    key={modo}
                    id={modo}
                    className="flex flex-col gap-6 rounded-couro outline-none data-[focus-visible]:ring-2 data-[focus-visible]:ring-acento"
                >
                    {erroAte && <p className="text-sm text-vermelho">{erroAte}</p>}
                    {painel.isPending ? (
                        <p className="text-sm text-suave">Carregando…</p>
                    ) : painel.isError && !erroAte ? (
                        <Alerta>{mensagemDeErro(painel.error)}</Alerta>
                    ) : d ? (
                        <div className={`grid gap-6 lg:grid-cols-2 ${painel.isPlaceholderData ? 'opacity-60' : ''}`}>
                            {d.fila && (
                                <Bloco titulo="Fila agora">
                                    <div className="grid grid-cols-2 gap-3 sm:grid-cols-3">
                                        <Numero
                                            valor={d.fila.abertas}
                                            rotulo="Abertas"
                                            para={{ to: '/solicitacoes' }}
                                        />
                                        <Numero
                                            valor={d.fila.emAndamento}
                                            rotulo="Em andamento"
                                            para={{ to: '/solicitacoes' }}
                                        />
                                        <Numero
                                            valor={d.fila.aguardandoCliente}
                                            rotulo="Aguardando cliente"
                                            para={{ to: '/solicitacoes', search: { visao: 'aguardando-cliente' } }}
                                        />
                                        <Numero valor={d.fila.aguardandoTerceiro} rotulo="Aguardando terceiro" />
                                        <Numero
                                            valor={d.fila.semResponsavel}
                                            rotulo="Sem responsável"
                                            alerta
                                            para={{ to: '/solicitacoes', search: { responsavel: 'ninguem' } }}
                                        />
                                    </div>
                                </Bloco>
                            )}
                            {d.sla && (
                                <Bloco titulo="SLA">
                                    <div className="grid grid-cols-3 gap-3">
                                        <Numero
                                            valor={d.sla.emRisco}
                                            rotulo="Em risco agora"
                                            alerta
                                            para={{ to: '/solicitacoes', search: { sla: 'EM_RISCO' } }}
                                        />
                                        <Numero
                                            valor={d.sla.violadas}
                                            rotulo="Violadas agora"
                                            alerta
                                            para={{ to: '/solicitacoes', search: { sla: 'VIOLADO' } }}
                                        />
                                        <Numero
                                            valor={
                                                d.sla.cumprimentoPeriodo == null
                                                    ? '—'
                                                    : `${Number(d.sla.cumprimentoPeriodo)}%`
                                            }
                                            rotulo="Cumprido no período"
                                        />
                                    </div>
                                    <p className="text-xs text-suave">
                                        Cumprido: das resolvidas no período com SLA, quantas dentro do prazo.
                                    </p>
                                </Bloco>
                            )}
                            {d.horas && (
                                <Horas
                                    horas={d.horas}
                                    relatorio={pode(perfil, 'apontamento.ver') ? { de, ate } : undefined}
                                />
                            )}
                            {d.contratos && (
                                <Bloco titulo="Contratos este mês">
                                    {d.contratos.length === 0 ? (
                                        <p className="text-sm text-suave">Nenhum contrato ativo.</p>
                                    ) : (
                                        <ConsumoDosContratos contratos={d.contratos} />
                                    )}
                                </Bloco>
                            )}
                            {d.tarefas && (
                                <Bloco titulo="Tarefas">
                                    <div className="grid grid-cols-2 gap-3">
                                        <Numero
                                            valor={d.tarefas.vencidas}
                                            rotulo="Vencidas"
                                            alerta
                                            para={{ to: '/tarefas' }}
                                        />
                                    </div>
                                    {d.tarefas.proximasRecorrentes && d.tarefas.proximasRecorrentes.length > 0 && (
                                        <div className="flex flex-col gap-1">
                                            <h3 className="text-xs font-semibold text-suave">Próximas recorrentes</h3>
                                            <ul className="divide-y divide-linha rounded-couro border border-linha text-sm">
                                                {d.tarefas.proximasRecorrentes.map((r) => (
                                                    <li
                                                        key={`${r.recorrenciaId}-${r.data}`}
                                                        className="flex items-baseline justify-between gap-3 px-3 py-2"
                                                    >
                                                        <Link
                                                            to="/recorrencias/$id"
                                                            params={{ id: r.recorrenciaId }}
                                                            className="min-w-0 truncate hover:underline"
                                                        >
                                                            {r.titulo}{' '}
                                                            <span className="text-xs text-suave">
                                                                {/* Por etiqueta (F18, D6): a etiqueta no lugar do cliente. */}
                                                                {r.cliente ??
                                                                    (r.etiqueta != null
                                                                        ? `Etiqueta ${r.etiqueta}`
                                                                        : null)}
                                                            </span>
                                                        </Link>
                                                        <span className="text-xs text-suave tabular-nums">
                                                            {dataCurta(r.data, hoje)}
                                                        </span>
                                                    </li>
                                                ))}
                                            </ul>
                                        </div>
                                    )}
                                </Bloco>
                            )}
                        </div>
                    ) : null}
                </TabPanel>
            </Tabs>
        </Pagina>
    )
}

function Bloco({ titulo, children }: { titulo: string; children: ReactNode }) {
    const id = `pan-${titulo.toLowerCase().replace(/\s+/g, '-')}`
    return (
        <section
            aria-labelledby={id}
            className="flex flex-col gap-3 rounded-couro border border-linha bg-superficie p-5"
        >
            <h2 id={id} className="font-titulo text-xl font-semibold">
                {titulo}
            </h2>
            {children}
        </section>
    )
}

type Destino =
    | {
          to: '/solicitacoes'
          search?: { visao?: 'aguardando-cliente'; responsavel?: 'ninguem'; sla?: 'EM_RISCO' | 'VIOLADO' }
      }
    | { to: '/tarefas' }

function Numero({
    valor,
    rotulo,
    para,
    alerta = false,
}: {
    valor: number | string
    rotulo: string
    para?: Destino
    alerta?: boolean
}) {
    const n = typeof valor === 'number' ? valor : Number(valor)
    const destaque = alerta && !Number.isNaN(n) && n > 0
    const conteudo = (
        <>
            <span
                className={`block font-titulo text-3xl font-semibold tabular-nums ${destaque ? 'text-vermelho' : ''}`}
            >
                {valor}
            </span>
            <span className="text-xs text-suave group-hover:text-tinta/80">{rotulo}</span>
        </>
    )
    return para ? (
        <Link {...para} className="group rounded-couro p-2 hover:bg-trilho">
            {conteudo}
        </Link>
    ) : (
        <div className="p-2">{conteudo}</div>
    )
}

type Contrato = components['schemas']['ContratoDashboardDto']

const horasEmTexto = (horas: number) => formatarDuracao(Math.round(horas * 60))
const MARCAS_CONSUMO: MarcaGrafico[] = [
    { valor: 80, rotulo: 'atenção', papel: 'marca80' },
    { valor: 100, rotulo: 'contratado', papel: 'marca100' },
]
const EIXO_CONSUMO = { min: 0, maxSugerido: 100 }

/** A cor do consumo de hoje (decisão 6 do F6): acento, âmbar a partir de 80%, vermelho a partir de 100%. */
const tomDoConsumo = (pct: number | null): TomBarra | undefined =>
    pct == null ? undefined : pct >= 100 ? 'passou' : pct >= 80 ? 'atencao' : undefined

/** "Passou" em texto, não só pela cor (F19-68): o percentual acima de 100. */
const consumoEmTexto = (pct: number | null) =>
    pct == null ? '—' : pct > 100 ? `${pct}% (passou do contratado)` : `${pct}%`

/**
 * Consumo de cada contrato ativo (F19-67, F19-68): o percentual do mês, na ordem do `GET /dashboard` (maior primeiro,
 * sem franquia no fim), com as marcas de 80% e 100%; o contrato sem franquia fica no eixo só com o consumido.
 */
function ConsumoDosContratos({ contratos }: { contratos: Contrato[] }) {
    const navegar = useNavigate()
    const props = useMemo(() => {
        const pcts = contratos.map((c) => (c.percentual == null ? null : Number(c.percentual)))
        return {
            rotulos: contratos.map((c) => `${c.cliente} (${TIPO_CONTRATO[c.tipo]})`),
            subrotulos: contratos.map((c, i) => {
                const consumido = formatarDuracao(Number(c.consumidoMinutos))
                const pct = pcts[i]!
                if (c.franquiaMinutos == null || pct == null) return consumido
                return `${consumido} de ${formatarDuracao(Number(c.franquiaMinutos))} · ${consumoEmTexto(pct)}`
            }),
            series: [{ nome: 'Consumo', valores: pcts, tons: pcts.map(tomDoConsumo) }],
            pcts,
        }
    }, [contratos])
    const comFranquia = props.pcts.some((p) => p != null)
    return (
        <GraficoSobDemanda
            nome="Consumo dos contratos este mês"
            orientacao="horizontal"
            rotulos={props.rotulos}
            subrotulos={props.subrotulos}
            series={props.series}
            eixo={EIXO_CONSUMO}
            marcas={comFranquia ? MARCAS_CONSUMO : undefined}
            formatar={(v) => `${v}%`}
            aoEscolher={(i) => {
                const c = contratos[i]
                if (c) void navegar({ to: '/contratos/$id', params: { id: c.contratoId } })
            }}
            nomeDosItens="Contrato"
            rotuloNaAlternativa={(i) => {
                const c = contratos[i]!
                return (
                    <Link to="/contratos/$id" params={{ id: c.contratoId }} className="hover:underline">
                        {c.cliente} <span className="text-xs text-suave">{TIPO_CONTRATO[c.tipo]}</span>
                    </Link>
                )
            }}
            colunas={[
                { nome: 'Consumido', valor: (i) => formatarDuracao(Number(contratos[i]!.consumidoMinutos)) },
                {
                    nome: 'Franquia',
                    valor: (i) => {
                        const f = contratos[i]!.franquiaMinutos
                        return f == null ? 'sem franquia' : formatarDuracao(Number(f))
                    },
                },
                { nome: 'Consumo', valor: (i) => consumoEmTexto(props.pcts[i] ?? null) },
            ]}
        />
    )
}

/** `relatorio`: o período do Panorama, para o atalho "Ver relatório" (F16-57); some sem `apontamento.ver`. */
function Horas({
    horas,
    relatorio,
}: {
    horas: components['schemas']['HorasDashboardDto']
    relatorio?: { de: string; ate: string }
}) {
    const navegar = useNavigate()
    const faturavel = Number(horas.faturavelMinutos)
    const nao = Number(horas.naoFaturavelMinutos)
    const total = faturavel + nao
    // Os gráficos vão em horas (o eixo fica em números redondos); a dica e a alternativa voltam aos minutos exatos.
    const divisao = useMemo(
        () => ({
            rotulos: ['Faturáveis', 'Não faturáveis'],
            series: [{ nome: 'Horas', valores: [faturavel / 60, nao / 60] }],
        }),
        [faturavel, nao],
    )
    const porCliente = useMemo(
        () => ({
            rotulos: horas.porCliente.map((c) => c.nome),
            series: [{ nome: 'Horas faturáveis', valores: horas.porCliente.map((c) => Number(c.minutos) / 60) }],
        }),
        [horas.porCliente],
    )
    return (
        <Bloco titulo="Horas no período">
            <p className="text-sm">
                <span className="font-semibold tabular-nums">{formatarDuracao(total)}</span> apontadas:{' '}
                <span className="tabular-nums">{formatarDuracao(faturavel)}</span> faturáveis e{' '}
                <span className="tabular-nums">{formatarDuracao(nao)}</span> não faturáveis
            </p>
            {/* Sem horas, só o total zero: nada de gráfico vazio (F19-69). */}
            {total > 0 && (
                <GraficoSobDemanda
                    nome="Horas faturáveis e não faturáveis no período"
                    orientacao="horizontal"
                    rotulos={divisao.rotulos}
                    series={divisao.series}
                    formatar={horasEmTexto}
                />
            )}
            {horas.porCliente.length > 0 && (
                <div className="flex flex-col gap-2">
                    <h3 className="text-xs font-semibold text-suave">Faturáveis por cliente</h3>
                    <GraficoSobDemanda
                        nome="Horas faturáveis por cliente no período"
                        orientacao="horizontal"
                        rotulos={porCliente.rotulos}
                        series={porCliente.series}
                        formatar={horasEmTexto}
                        aoEscolher={(i) => {
                            const c = horas.porCliente[i]
                            if (c) void navegar({ to: '/clientes/$id', params: { id: c.clienteId } })
                        }}
                        nomeDosItens="Cliente"
                        rotuloNaAlternativa={(i) => {
                            const c = horas.porCliente[i]!
                            return (
                                <Link to="/clientes/$id" params={{ id: c.clienteId }} className="hover:underline">
                                    {c.nome}
                                </Link>
                            )
                        }}
                    />
                </div>
            )}
            {relatorio && (
                <Link
                    to="/relatorios/horas"
                    search={relatorio}
                    className="w-fit text-sm font-semibold text-acento-texto underline-offset-4 hover:underline"
                >
                    Ver relatório
                </Link>
            )}
        </Bloco>
    )
}

function CampoData({
    id,
    rotulo,
    valor,
    aoMudar,
}: {
    id: string
    rotulo: string
    valor: string
    aoMudar: (v: string) => void
}) {
    return (
        <div className="flex flex-col gap-1">
            <label htmlFor={id} className="text-sm font-semibold">
                {rotulo}
            </label>
            <input
                id={id}
                type="date"
                value={valor}
                onChange={(e) => e.target.value && aoMudar(e.target.value)}
                className="rounded-couro border border-linha bg-superficie px-3 py-2 text-sm text-tinta"
            />
        </div>
    )
}
