import { useMutation, useQuery } from '@tanstack/react-query'
import { useNavigate } from '@tanstack/react-router'
import { Fragment, type ReactNode } from 'react'
import { Tab, TabList, TabPanel, Tabs } from 'react-aria-components'
import { pode } from '@/features/casca/navegacao'
import { CampoCliente } from '@/features/clientes/CampoCliente'
import { consultaEtiquetas } from '@/features/clientes/consultas'
import { TIPO_CONTRATO } from '@/features/solicitacoes/rotulos'
import { mensagemDeErro } from '@/shared/api/mensagens'
import { ErroApi } from '@/shared/api/problema'
import { avisarErro } from '@/shared/avisos/avisos'
import { consultaEquipe } from '@/shared/equipe/consultaEquipe'
import { dataCurta, fimDoMes, hojeNoFuso, mesAtual } from '@/shared/format/datas'
import { formatarDuracao } from '@/shared/format/duracao'
import type { Perfil } from '@/shared/sessao/perfil'
import { Alerta } from '@/shared/ui/Alerta'
import { Botao } from '@/shared/ui/Botao'
import { CampoSelecao } from '@/shared/ui/CampoSelecao'
import { EstadoVazio } from '@/shared/ui/EstadoVazio'
import { Pagina } from '@/shared/ui/Pagina'
import {
    baixarRelatorioHorasCsv,
    consultaRelatorioHoras,
    parametros,
    type AgrupamentoNoEndereco,
    type Comparacao,
    type FiltrosRelatorio,
    type LinhaRelatorio,
    type RelatorioHoras,
} from './consultas'

const ROTULO_AGRUPAMENTO: Record<AgrupamentoNoEndereco, string> = {
    pessoa: 'Pessoa',
    cliente: 'Cliente',
    contrato: 'Contrato',
}

const MESES = ['jan', 'fev', 'mar', 'abr', 'mai', 'jun', 'jul', 'ago', 'set', 'out', 'nov', 'dez']

/** "2026-10" → "out/26". */
function mesCurto(mes: string): string {
    const [ano, m] = mes.split('-')
    return `${MESES[Number(m) - 1]}/${ano!.slice(2)}`
}

const minutos = (v: number | string) => formatarDuracao(Number(v))

/**
 * Relatório de horas (F16, RF-REL-01 e RF-REL-02): as horas do período agrupadas por pessoa, cliente ou contrato, com
 * o faturável e o não faturável; no agrupamento por contrato, a comparação com o contratado e o destaque do que
 * passou (design D3 e D4). Tudo no endereço; a exportação baixa o mesmo relatório em CSV.
 */
export function TelaRelatorioHoras({ perfil, filtros }: { perfil: Perfil; filtros: FiltrosRelatorio }) {
    const navegar = useNavigate()
    const fuso = perfil.tenant.fusoHorario
    const hoje = hojeNoFuso(fuso)
    const podeVer = pode(perfil, 'apontamento.ver')
    const filtrosDeCliente = pode(perfil, 'cliente.ver')
    const p = parametros(filtros, fuso, filtrosDeCliente)
    const relatorio = useQuery({ ...consultaRelatorioHoras(p), enabled: podeVer })
    const etiquetas = useQuery({ ...consultaEtiquetas, enabled: podeVer && filtrosDeCliente })
    const equipe = useQuery({ ...consultaEquipe, enabled: podeVer && filtrosDeCliente })
    const exportar = useMutation({ mutationFn: () => baixarRelatorioHorasCsv(p), onError: avisarErro })

    const filtrar = (mudanca: Partial<FiltrosRelatorio>) =>
        void navegar({
            to: '/relatorios/horas',
            search: (atual: FiltrosRelatorio) => ({ ...atual, ...mudanca }),
        })
    const mes = mesAtual(fuso)
    const esteMes = p.de === `${mes}-01` && p.ate === fimDoMes(mes)
    const agrupamento = filtros.agrupamento ?? 'pessoa'

    const erro = relatorio.error instanceof ErroApi ? relatorio.error : undefined
    const erroDe = erro?.doCampo('de')
    const erroAte = erro?.doCampo('ate')
    const erroNoCampo = Boolean(erroDe || erroAte || erro?.doCampo('agrupamento'))
    const filtrando = Boolean(p.clienteId || p.etiqueta || p.responsavelId)
    const r = relatorio.data

    return (
        <Pagina
            ajuda="relatorio-horas"
            titulo="Relatório de horas"
            contexto={`${dataCurta(p.de, hoje)} a ${dataCurta(p.ate, hoje)}`}
            acoes={
                podeVer && (
                    <Botao variante="secundario" isPending={exportar.isPending} onPress={() => exportar.mutate()}>
                        Exportar CSV
                    </Botao>
                )
            }
        >
            {/* "Agrupar por" troca a tabela: ela fica no painel da aba (o `aria-controls` da aba aponta para ele; `key`, um
                painel por agrupamento). */}
            <Tabs
                className="flex flex-col gap-6"
                selectedKey={agrupamento}
                onSelectionChange={(v) =>
                    filtrar({ agrupamento: v === 'pessoa' ? undefined : (v as AgrupamentoNoEndereco) })
                }
            >
                <div className="flex flex-wrap items-end gap-3">
                    <CampoData
                        id="rel-de"
                        rotulo="De"
                        valor={p.de}
                        erro={erroDe}
                        aoMudar={(v) => filtrar({ de: v, ate: p.ate })}
                    />
                    <CampoData
                        id="rel-ate"
                        rotulo="Até"
                        valor={p.ate}
                        erro={erroAte}
                        aoMudar={(v) => filtrar({ de: p.de, ate: v })}
                    />
                    {!esteMes && (
                        <Botao variante="discreto" onPress={() => filtrar({ de: undefined, ate: undefined })}>
                            Este mês
                        </Botao>
                    )}
                    <div className="flex flex-col gap-1">
                        <span id="rel-agrupar" className="text-sm font-semibold">
                            Agrupar por
                        </span>
                        <TabList aria-labelledby="rel-agrupar" className="flex w-fit gap-1 rounded-couro bg-trilho p-1">
                            {(Object.keys(ROTULO_AGRUPAMENTO) as AgrupamentoNoEndereco[]).map((a) => (
                                <Tab
                                    key={a}
                                    id={a}
                                    className="cursor-default rounded-couro px-3 py-1.5 text-sm text-tinta/80 outline-none data-[focus-visible]:ring-2 data-[focus-visible]:ring-acento data-[selected]:bg-superficie data-[selected]:font-semibold data-[selected]:text-tinta data-[selected]:shadow-sm"
                                >
                                    {ROTULO_AGRUPAMENTO[a]}
                                </Tab>
                            ))}
                        </TabList>
                    </div>
                </div>

                {podeVer && filtrosDeCliente && (
                    <div className="flex flex-wrap items-end gap-3">
                        <CampoCliente
                            rotulo="Cliente"
                            rotuloOculto
                            valor={filtros.cliente ?? null}
                            aoMudar={(v) => filtrar({ cliente: v ?? undefined })}
                            vazio="Todos os clientes"
                            dica="Cliente"
                            className="sm:w-52"
                        />
                        <CampoSelecao
                            rotulo="Etiqueta"
                            rotuloOculto
                            opcoes={(etiquetas.data ?? []).map((e) => ({ id: e, rotulo: e }))}
                            valor={filtros.etiqueta ?? null}
                            aoMudar={(e) => filtrar({ etiqueta: e ?? undefined })}
                            vazio="Todas as etiquetas"
                            dica="Etiqueta"
                            className="sm:w-44"
                        />
                        <CampoSelecao
                            rotulo="Responsável"
                            rotuloOculto
                            opcoes={(equipe.data ?? []).map((pessoa) => ({ id: pessoa.id, rotulo: pessoa.nome }))}
                            valor={filtros.responsavel ?? null}
                            aoMudar={(v) => filtrar({ responsavel: v ?? undefined })}
                            vazio="Qualquer responsável"
                            dica="Responsável"
                            className="sm:w-48"
                        />
                    </div>
                )}
                <TabPanel
                    key={agrupamento}
                    id={agrupamento}
                    className="rounded-couro outline-none data-[focus-visible]:ring-2 data-[focus-visible]:ring-acento"
                >
                    {!podeVer ? (
                        <EstadoVazio titulo="Sem acesso às horas">Seu papel não permite ver apontamentos.</EstadoVazio>
                    ) : relatorio.isPending ? (
                        <p className="text-sm text-suave">Carregando…</p>
                    ) : relatorio.isError ? (
                        erroNoCampo ? (
                            <p className="text-sm text-vermelho">
                                {erro?.doCampo('agrupamento') ?? 'Confira o período.'}
                            </p>
                        ) : (
                            <Alerta>{mensagemDeErro(relatorio.error)}</Alerta>
                        )
                    ) : r && r.linhas.length === 0 ? (
                        <EstadoVazio titulo="Nenhuma hora no período">
                            Não há horas apontadas de {dataCurta(r.de, hoje)} a {dataCurta(r.ate, hoje)}
                            {filtrando && ' com estes filtros'}. A exportação continua disponível, com os totais em
                            zero.
                        </EstadoVazio>
                    ) : r ? (
                        <Tabela relatorio={r} hoje={hoje} esmaecido={relatorio.isPlaceholderData} />
                    ) : null}
                </TabPanel>
            </Tabs>
        </Pagina>
    )
}

function Tabela({ relatorio: r, hoje, esmaecido }: { relatorio: RelatorioHoras; hoje: string; esmaecido: boolean }) {
    const comparacao = r.agrupamento === 'CONTRATO' && r.comparacaoVisivel
    const grupo = r.agrupamento === 'PESSOA' ? 'Pessoa' : r.agrupamento === 'CLIENTE' ? 'Cliente' : 'Contrato'
    const th = 'px-3 py-2.5 font-semibold'
    const num = 'px-3 py-2.5 text-right tabular-nums'
    return (
        <div
            className={`overflow-x-auto rounded-couro border border-linha bg-superficie ${esmaecido ? 'opacity-60' : ''}`}
        >
            <table className="w-full text-sm">
                <caption className="sr-only">
                    Horas de {dataCurta(r.de, hoje)} a {dataCurta(r.ate, hoje)} por {grupo.toLowerCase()}
                </caption>
                <thead className="border-b border-linha text-left text-xs text-suave">
                    <tr>
                        <th scope="col" className={th}>
                            {grupo}
                        </th>
                        <th scope="col" className={`${th} text-right`}>
                            Total
                        </th>
                        <th scope="col" className={`${th} text-right`}>
                            Faturável
                        </th>
                        <th scope="col" className={`${th} text-right`}>
                            Não faturável
                        </th>
                        {comparacao && (
                            <>
                                <th scope="col" className={th}>
                                    Comparação
                                </th>
                                <th scope="col" className={`${th} text-right`}>
                                    Contratado
                                </th>
                                <th scope="col" className={`${th} text-right`}>
                                    Consumido
                                </th>
                                <th scope="col" className={`${th} text-right`}>
                                    Saldo
                                </th>
                                <th scope="col" className={`${th} text-right`}>
                                    Uso
                                </th>
                                <th scope="col" className={th}>
                                    Situação
                                </th>
                            </>
                        )}
                    </tr>
                </thead>
                <tbody>
                    {r.linhas.map((linha, i) => {
                        const comps = comparacao ? (linha.comparacoes ?? null) : null
                        const umaSo = comps?.length === 1 ? comps[0]! : null
                        const sublinhas = comps && comps.length > 1 ? comps : []
                        const passou = comparacao && linha.passou === true
                        return (
                            <Fragment key={chave(linha, i)}>
                                <tr
                                    data-passou={passou || undefined}
                                    className={`border-b border-linha last:border-0 ${passou ? 'border-l-4 border-l-vermelho bg-vermelho-suave' : ''}`}
                                >
                                    <th scope="row" className="px-3 py-2.5 text-left font-normal">
                                        {rotuloDaLinha(linha, r.agrupamento, hoje)}
                                    </th>
                                    <td className={`${num} font-semibold`}>{minutos(linha.totalMinutos)}</td>
                                    <td className={num}>{minutos(linha.faturavelMinutos)}</td>
                                    <td className={num}>{minutos(linha.naoFaturavelMinutos)}</td>
                                    {comparacao &&
                                        (umaSo ? (
                                            <CelulasComparacao c={umaSo} hoje={hoje} />
                                        ) : (
                                            <>
                                                <td className="px-3 py-2.5 text-suave">
                                                    {sublinhas.length > 0 ? 'por mês, abaixo' : '—'}
                                                </td>
                                                <td className={num} />
                                                <td className={num} />
                                                <td className={num} />
                                                <td className={num} />
                                                <td className="px-3 py-2.5">
                                                    <SituacaoDaLinha linha={linha} />
                                                </td>
                                            </>
                                        ))}
                                </tr>
                                {sublinhas.map((c) => (
                                    <tr
                                        key={c.mes ?? c.ate ?? ''}
                                        data-passou={c.passou || undefined}
                                        className={`border-b border-linha text-xs last:border-0 ${c.passou ? 'border-l-4 border-l-vermelho bg-vermelho-suave' : ''}`}
                                    >
                                        <th scope="row" className="py-2 pr-3 pl-8 text-left font-normal text-suave">
                                            {referencia(c, hoje)}
                                        </th>
                                        <td className={num} />
                                        <td className={num} />
                                        <td className={num} />
                                        <CelulasComparacao c={c} hoje={hoje} sublinha />
                                    </tr>
                                ))}
                            </Fragment>
                        )
                    })}
                </tbody>
                <tfoot className="border-t-2 border-linha font-semibold">
                    <tr>
                        <th scope="row" className="px-3 py-2.5 text-left">
                            Total
                        </th>
                        <td className={num}>{minutos(r.total.totalMinutos)}</td>
                        <td className={num}>{minutos(r.total.faturavelMinutos)}</td>
                        <td className={num}>{minutos(r.total.naoFaturavelMinutos)}</td>
                        {comparacao && <td colSpan={6} />}
                    </tr>
                </tfoot>
            </table>
        </div>
    )
}

function chave(l: LinhaRelatorio, i: number): string {
    return `${l.pessoa?.id ?? ''}-${l.cliente?.id ?? 'sem-cliente'}-${l.contrato?.id ?? 'sem-contrato'}-${i}`
}

/** Rótulo do grupo: os textos "Sem cliente" e "Sem contrato" são do front (contrato §11g). */
function rotuloDaLinha(l: LinhaRelatorio, agrupamento: RelatorioHoras['agrupamento'], hoje: string): ReactNode {
    if (agrupamento === 'PESSOA') return l.pessoa?.nome ?? '—'
    if (!l.cliente) return 'Sem cliente'
    if (agrupamento === 'CLIENTE') return l.cliente.nome
    return (
        <>
            {l.cliente.nome}{' '}
            <span className="text-xs text-suave">
                {l.contrato
                    ? `${TIPO_CONTRATO[l.contrato.tipo]}, desde ${dataCurta(l.contrato.inicio, hoje)}`
                    : 'Sem contrato'}
            </span>
        </>
    )
}

/** O que a comparação compara (F16-22): o mês inteiro do MENSAL_FIXO ou o saldo acumulado até o corte. */
function referencia(c: Comparacao, hoje: string): string {
    return c.referencia === 'MES' && c.mes ? `Mês de ${mesCurto(c.mes)}` : `Saldo até ${dataCurta(c.ate ?? '', hoje)}`
}

function CelulasComparacao({ c, hoje, sublinha = false }: { c: Comparacao; hoje: string; sublinha?: boolean }) {
    const num = 'px-3 py-2.5 text-right tabular-nums'
    const saldo = Number(c.saldoMinutos)
    return (
        <>
            {!sublinha && <td className="px-3 py-2.5 text-suave">{referencia(c, hoje)}</td>}
            <td className={num}>{minutos(c.contratadoMinutos)}</td>
            <td className={num}>{minutos(c.consumidoMinutos)}</td>
            <td className={`${num} ${saldo < 0 ? 'font-semibold text-vermelho' : ''}`}>{minutos(saldo)}</td>
            <td className={num}>{c.percentual == null ? '—' : `${Number(c.percentual)}%`}</td>
            <td className="px-3 py-2.5">
                <Situacao passou={c.passou} />
            </td>
        </>
    )
}

/** Linha com vários meses: diz em quais passou, ou que ficou dentro (D4). */
function SituacaoDaLinha({ linha }: { linha: LinhaRelatorio }) {
    if (linha.passou == null) return <span className="text-suave">—</span>
    const meses = (linha.comparacoes ?? []).filter((c) => c.passou && c.mes).map((c) => mesCurto(c.mes!))
    if (linha.passou) return <Situacao passou texto={`Passou em ${meses.join(', ')}`} />
    return <Situacao passou={false} />
}

/** Destaque que não depende só da cor: o texto diz "Passou" (F16-54). */
function Situacao({ passou, texto }: { passou: boolean; texto?: string }) {
    return passou ? (
        <span className="text-xs font-semibold text-vermelho">{texto ?? 'Passou'}</span>
    ) : (
        <span className="text-xs text-suave">{texto ?? 'Dentro'}</span>
    )
}

function CampoData({
    id,
    rotulo,
    valor,
    erro,
    aoMudar,
}: {
    id: string
    rotulo: string
    valor: string
    erro?: string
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
                aria-invalid={erro ? true : undefined}
                aria-describedby={erro ? `${id}-erro` : undefined}
                onChange={(e) => e.target.value && aoMudar(e.target.value)}
                className="rounded-couro border border-linha bg-superficie px-3 py-2 text-sm text-tinta"
            />
            {erro && (
                <span id={`${id}-erro`} className="text-sm text-vermelho">
                    {erro}
                </span>
            )}
        </div>
    )
}
