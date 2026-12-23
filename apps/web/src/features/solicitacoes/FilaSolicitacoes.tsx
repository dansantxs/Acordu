import { useQuery } from '@tanstack/react-query'
import { Link, useNavigate, useParams } from '@tanstack/react-router'
import { useEffect, useRef, useState } from 'react'
import { Input, SearchField, Tab, TabList, TabPanel, Tabs } from 'react-aria-components'
import { pode } from '@/features/casca/navegacao'
import { CampoCliente } from '@/features/clientes/CampoCliente'
import { mensagemDeErro } from '@/shared/api/mensagens'
import { consultaEquipe } from '@/shared/equipe/consultaEquipe'
import { prazoRelativo, dataHora } from '@/shared/format/prazo'
import { quando } from '@/shared/format/quando'
import { useAtrasado } from '@/shared/hooks/useAtrasado'
import { ordemDaTabela, ordemDoEndereco } from '@/shared/listagens/ordem'
import type { Perfil } from '@/shared/sessao/perfil'
import { useColunasEscolhidas } from '@/shared/tabela/colunasEscolhidas'
import { useExportacao } from '@/shared/tabela/exportacao'
import { Tabela, type ColunaTabela } from '@/shared/tabela/Tabela'
import { Alerta } from '@/shared/ui/Alerta'
import { Botao } from '@/shared/ui/Botao'
import { CampoSelecao } from '@/shared/ui/CampoSelecao'
import { EstadoVazio } from '@/shared/ui/EstadoVazio'
import { Icone } from '@/shared/ui/Icone'
import { Marcador } from '@/shared/ui/Marcador'
import { Pagina } from '@/shared/ui/Pagina'
import { Paginacao } from '@/shared/ui/Paginacao'
import {
    consultaCategorias,
    consultaFila,
    exportarFila,
    ORDENS_FILA,
    TAMANHO_PAGINA,
    VISOES,
    type ColunaFila,
    type FiltrosFila,
    type SolicitacaoResumo,
    type Visao,
} from './consultas'
import { JanelaNovaSolicitacao } from './JanelaNovaSolicitacao'
import {
    ESTILO_PRIORIDADE,
    ESTILO_STATUS,
    ORIGEM_NA_LISTA,
    PAUSADO,
    PRIORIDADE,
    SEM_RESPONSAVEL,
    SITUACAO_SLA,
    STATUS,
    type Prioridade,
} from './rotulos'

/** Situações do prazo que filtram a fila (as de hoje). */
const SITUACOES_FILTRO = { EM_RISCO: 'Em risco', VIOLADO: 'Violado' } as const

/**
 * Fila de solicitações (F2b; F19i): a `Tabela` das listagens. Ordena por #, Prioridade, Prazo e Aberta; Responsável,
 * Prioridade e Prazo filtram pelo cabeçalho; as visões, a busca, o cliente, a categoria e "Entrega não lida" ficam
 * acima. Tudo no endereço; as colunas escolhidas ficam no navegador e a exportação leva a fila inteira. O detalhe abre
 * em painel por cima (F2d), com a linha dele em destaque; o tempo real só invalida a lista, e ordem, filtros e página
 * continuam os do endereço (F19-52).
 */
export function FilaSolicitacoes({ perfil, filtros }: { perfil: Perfil; filtros: FiltrosFila }) {
    const navegar = useNavigate()
    const aberta = useParams({ strict: false }).id
    const fuso = perfil.tenant.fusoHorario
    const [texto, setTexto] = useState(filtros.busca ?? '')
    const busca = useAtrasado(texto.trim())
    const fila = useQuery(consultaFila(filtros, perfil.usuarioId))
    const equipe = useQuery(consultaEquipe)
    const categorias = useQuery(consultaCategorias)

    // Pelo endereço atual (e não pelo `filtros` da renderização): duas mudanças seguidas não se atropelam.
    // `to: '.'`: com o painel aberto, filtrar, ordenar ou trocar de página não fecha a solicitação (F19-51).
    const filtrar = (mudanca: Partial<FiltrosFila>) =>
        void navegar({ to: '.', search: (atual: FiltrosFila) => ({ ...atual, ...mudanca, pagina: undefined }) })

    // A busca digitada vai para o endereço (sem empilhar no histórico). Só quando a busca digitada muda: "Limpar
    // filtros" apaga o endereço antes de o texto atrasado chegar a vazio.
    const buscaAnterior = useRef(busca)
    useEffect(() => {
        if (busca === buscaAnterior.current) return
        buscaAnterior.current = busca
        if (busca === (filtros.busca ?? '')) return
        void navegar({
            to: '.',
            search: { ...filtros, busca: busca || undefined, pagina: undefined },
            replace: true,
        })
    }, [busca, filtros, navegar])

    // A janela abre pelo endereço (`?nova=1`): o Ctrl+K e outras telas chegam aqui com ela aberta.
    const mudarNova = (aberta: boolean) =>
        void navegar({
            to: '.',
            search: (atual: FiltrosFila) => ({ ...atual, nova: aberta || undefined }),
            replace: !aberta,
        })

    const algumFiltro = Boolean(
        filtros.busca ||
        filtros.cliente ||
        filtros.responsavel ||
        filtros.prioridade ||
        filtros.categoria ||
        filtros.sla ||
        filtros.entregaNaoLida,
    )
    // "Limpar filtros" tira os filtros de coluna e os de cima; a visão e a ordem ficam (F19-14).
    const limparFiltros = () => {
        setTexto('')
        void navegar({ to: '.', search: { visao: filtros.visao, ordem: filtros.ordem } })
    }
    const pessoas = [
        { id: 'eu', rotulo: 'Comigo' },
        { id: 'ninguem', rotulo: SEM_RESPONSAVEL },
        ...(equipe.data ?? []).filter((p) => p.id !== perfil.usuarioId).map((p) => ({ id: p.id, rotulo: p.nome })),
    ]
    const resumoResponsavel = filtros.responsavel
        ? (pessoas.find((p) => p.id === filtros.responsavel)?.rotulo ?? 'pessoa escolhida')
        : undefined
    const visao = filtros.visao ?? 'abertas'

    // Colunas de hoje (design do F19, §1.2): ordena por #, Prioridade, Prazo e Aberta; Responsável (com "Comigo" e
    // "Sem responsável"), Prioridade e Prazo filtram no cabeçalho, com os campos e os valores de hoje.
    const colunas: ColunaTabela<SolicitacaoResumo>[] = [
        {
            id: 'numero',
            rotulo: '#',
            ordenavel: true,
            classe: 'w-16 text-suave tabular-nums',
            celula: (s) => s.numero,
        },
        {
            id: 'titulo',
            rotulo: 'Solicitação',
            fixa: true,
            celula: (s) => (
                <>
                    <Link
                        to="/solicitacoes/$id"
                        params={{ id: s.id }}
                        search={(atual: Record<string, unknown>) => atual}
                        data-solicitacao={s.id}
                        className="font-semibold hover:underline"
                    >
                        {s.titulo}
                    </Link>
                    <span className="flex flex-wrap items-center gap-1.5 text-xs text-suave">
                        <span>{s.cliente.nome}</span>
                        <Origem origem={s.origem} />
                    </span>
                </>
            ),
        },
        {
            id: 'status',
            rotulo: 'Status',
            largura: 'md',
            celula: (s) => (
                <span className={`rounded-couro px-2 py-0.5 text-xs whitespace-nowrap ${ESTILO_STATUS[s.status]}`}>
                    {STATUS[s.status]}
                </span>
            ),
        },
        {
            id: 'prioridade',
            rotulo: 'Prioridade',
            largura: 'lg',
            ordenavel: true,
            filtro: {
                resumo: filtros.prioridade ? PRIORIDADE[filtros.prioridade] : undefined,
                conteudo: (fechar) => (
                    <CampoSelecao
                        rotulo="Prioridade"
                        opcoes={(Object.keys(PRIORIDADE) as Prioridade[])
                            .reverse()
                            .map((p) => ({ id: p, rotulo: PRIORIDADE[p] }))}
                        valor={filtros.prioridade ?? null}
                        aoMudar={(v) => {
                            filtrar({ prioridade: (v as Prioridade | null) ?? undefined })
                            fechar()
                        }}
                        vazio="Qualquer prioridade"
                        autoFocus
                    />
                ),
            },
            celula: (s) => <span className={ESTILO_PRIORIDADE[s.prioridade]}>{PRIORIDADE[s.prioridade]}</span>,
        },
        {
            id: 'responsavel',
            rotulo: 'Responsável',
            largura: 'lg',
            classe: 'text-suave',
            filtro: {
                resumo: resumoResponsavel,
                conteudo: (fechar) => (
                    <CampoSelecao
                        rotulo="Responsável"
                        opcoes={pessoas}
                        valor={filtros.responsavel ?? null}
                        aoMudar={(v) => {
                            filtrar({ responsavel: v ?? undefined })
                            fechar()
                        }}
                        vazio="Qualquer responsável"
                        autoFocus
                    />
                ),
            },
            celula: (s) => s.responsavel?.nome ?? SEM_RESPONSAVEL,
        },
        {
            id: 'prazo',
            rotulo: 'Prazo',
            ordenavel: true,
            classe: 'whitespace-nowrap',
            filtro: {
                resumo: filtros.sla ? SITUACOES_FILTRO[filtros.sla] : undefined,
                conteudo: (fechar) => (
                    <CampoSelecao
                        rotulo="Prazo"
                        opcoes={(Object.keys(SITUACOES_FILTRO) as (keyof typeof SITUACOES_FILTRO)[]).map((id) => ({
                            id,
                            rotulo: SITUACOES_FILTRO[id],
                        }))}
                        valor={filtros.sla ?? null}
                        aoMudar={(v) => {
                            filtrar({ sla: (v as FiltrosFila['sla']) ?? undefined })
                            fechar()
                        }}
                        vazio="Qualquer prazo"
                        autoFocus
                    />
                ),
            },
            celula: (s) => <Prazo item={s} fuso={fuso} />,
        },
        {
            id: 'abertaEm',
            rotulo: 'Aberta',
            largura: 'xl',
            ordenavel: true,
            classe: 'text-suave',
            celula: (s) => quando(s.abertaEm, fuso),
        },
    ]
    const escolha = useColunasEscolhidas('solicitacoes', perfil.usuarioId, colunas)
    const exportacao = useExportacao('solicitacoes', fuso, () =>
        exportarFila(filtros, perfil.usuarioId, escolha.noArquivo as ColunaFila[]),
    )

    return (
        <Pagina
            ajuda="solicitacoes"
            titulo="Solicitações"
            acoes={
                pode(perfil, 'solicitacao.criar') && (
                    <Botao grava onPress={() => mudarNova(true)}>
                        <Icone nome="mais" />
                        Nova solicitação
                    </Botao>
                )
            }
        >
            {/* As visões filtram a fila: os filtros de cima, a tabela e a paginação ficam no painel da aba (o
                `aria-controls` da aba aponta para ele). */}
            <Tabs
                className="flex flex-col gap-6"
                selectedKey={visao}
                onSelectionChange={(v) => filtrar({ visao: v === 'abertas' ? undefined : (v as Visao) })}
            >
                <TabList aria-label="Visões" className="flex w-fit flex-wrap gap-1 rounded-couro bg-trilho p-1">
                    {(Object.keys(VISOES) as Visao[]).map((v) => (
                        <Tab
                            key={v}
                            id={v}
                            className="cursor-default rounded-couro px-3 py-1.5 text-sm text-tinta/80 outline-none data-[focus-visible]:ring-2 data-[focus-visible]:ring-acento data-[selected]:bg-superficie data-[selected]:font-semibold data-[selected]:text-tinta data-[selected]:shadow-sm"
                        >
                            {VISOES[v].rotulo}
                        </Tab>
                    ))}
                </TabList>
                {/* `key`: um painel por aba, para o `aria-controls` da aba escolhida ter alvo (como no Panorama). */}
                <TabPanel
                    key={visao}
                    id={visao}
                    className="flex flex-col gap-6 rounded-couro outline-none data-[focus-visible]:ring-2 data-[focus-visible]:ring-acento"
                >
                    <div className="grid grid-cols-2 gap-3 sm:flex sm:flex-wrap sm:items-end">
                        <SearchField
                            aria-label="Buscar solicitações"
                            value={texto}
                            onChange={setTexto}
                            className="col-span-2 flex min-w-64 flex-1 items-center gap-2 rounded-couro border border-linha bg-superficie px-3"
                        >
                            <Icone nome="busca" className="size-4 text-suave" />
                            <Input
                                placeholder="Buscar por título ou número (#42)"
                                className="w-full bg-transparent py-2 outline-none placeholder:text-suave [&::-webkit-search-cancel-button]:hidden"
                            />
                        </SearchField>
                        {pode(perfil, 'cliente.ver') && (
                            <CampoCliente
                                rotulo="Cliente"
                                rotuloOculto
                                valor={filtros.cliente ?? null}
                                aoMudar={(v) => filtrar({ cliente: v ?? undefined })}
                                vazio="Todos os clientes"
                                dica="Cliente"
                                className="sm:w-52"
                            />
                        )}
                        {(categorias.data?.length ?? 0) > 0 && (
                            <CampoSelecao
                                rotulo="Categoria"
                                rotuloOculto
                                opcoes={(categorias.data ?? []).map((c) => ({ id: c.id, rotulo: c.nome }))}
                                valor={filtros.categoria ?? null}
                                aoMudar={(v) => filtrar({ categoria: v ?? undefined })}
                                vazio="Qualquer categoria"
                                dica="Categoria"
                                className="sm:w-44"
                            />
                        )}
                        {/* F17g: entrega formal que nenhum contato abriu ainda (design do F17, D8 e pergunta 7). */}
                        <div className="col-span-2 flex items-center py-2 sm:col-span-1">
                            <Marcador
                                valor={Boolean(filtros.entregaNaoLida)}
                                aoMudar={(v) => filtrar({ entregaNaoLida: v || undefined })}
                            >
                                Entrega não lida
                            </Marcador>
                        </div>
                    </div>

                    {fila.isPending ? (
                        <p className="text-sm text-suave">Carregando…</p>
                    ) : fila.isError ? (
                        <Alerta>{mensagemDeErro(fila.error)}</Alerta>
                    ) : (
                        <Tabela
                            nome="Solicitações"
                            colunas={colunas}
                            linhas={fila.data.itens}
                            chave="id"
                            ordem={ordemDaTabela(filtros.ordem, ORDENS_FILA)}
                            aoOrdenar={(o) => filtrar({ ordem: ordemDoEndereco(o, ORDENS_FILA) })}
                            total={`${Number(fila.data.total)} ${Number(fila.data.total) === 1 ? 'solicitação' : 'solicitações'}`}
                            pagina={{
                                atual: filtros.pagina ?? 1,
                                de: Math.ceil(Number(fila.data.total) / TAMANHO_PAGINA),
                            }}
                            limparFiltros={algumFiltro ? limparFiltros : undefined}
                            linhaAtual={aberta}
                            ocultas={escolha.ocultas}
                            mostradas={escolha.mostradas}
                            aoMudarOcultas={escolha.aoMudarOcultas}
                            restaurarColunas={escolha.restaurarColunas}
                            exportar={exportacao}
                            vazio={
                                algumFiltro ? (
                                    <EstadoVazio titulo="Nenhuma solicitação com esses filtros">
                                        Confira a busca ou limpe os filtros.
                                    </EstadoVazio>
                                ) : visao === 'abertas' ? (
                                    <EstadoVazio titulo="Nada em aberto">
                                        Fila zerada. As solicitações novas, do portal ou da equipe, aparecem aqui.
                                    </EstadoVazio>
                                ) : (
                                    <EstadoVazio titulo="Nenhuma solicitação aqui" />
                                )
                            }
                        />
                    )}

                    {fila.data && (
                        <Paginacao
                            pagina={filtros.pagina ?? 1}
                            tamanhoPagina={TAMANHO_PAGINA}
                            total={Number(fila.data.total)}
                        />
                    )}
                </TabPanel>
            </Tabs>

            <JanelaNovaSolicitacao
                perfil={perfil}
                aberta={Boolean(filtros.nova) && pode(perfil, 'solicitacao.criar')}
                aoMudar={mudarNova}
                clienteInicial={filtros.cliente}
                aoAbrir={(s) =>
                    void navegar({
                        to: '/solicitacoes/$id',
                        params: { id: s.id },
                        search: (atual: FiltrosFila) => ({ ...atual, nova: undefined }),
                    })
                }
            />
        </Pagina>
    )
}

/**
 * Situação do prazo como hoje (F19-53): a bolinha de cor, o texto lido pelo leitor de tela ("Em risco:", "Pausado:") e
 * o prazo relativo, em vermelho ou âmbar quando violado ou em risco.
 */
function Prazo({ item, fuso }: { item: SolicitacaoResumo; fuso: string }) {
    const pausada = item.status === 'AGUARDANDO_CLIENTE'
    const situacao = SITUACAO_SLA[item.situacaoSla]
    if (!item.prazoResolucao || !situacao) return <span className="text-suave">—</span>
    const final = item.situacaoSla === 'CUMPRIDO'
    return (
        <span className="flex items-center gap-2" title={`Prazo de solução: ${dataHora(item.prazoResolucao, fuso)}`}>
            <span
                aria-hidden="true"
                className={`size-2.5 shrink-0 rounded-full ${pausada ? 'bg-suave' : situacao.estilo}`}
            />
            <span className="sr-only">{pausada ? PAUSADO : situacao.rotulo}:</span>
            <span
                className={
                    item.situacaoSla === 'VIOLADO'
                        ? 'text-vermelho'
                        : item.situacaoSla === 'EM_RISCO'
                          ? 'text-ambar-texto'
                          : ''
                }
            >
                {final ? 'cumprido' : pausada ? 'pausado' : prazoRelativo(item.prazoResolucao, fuso)}
            </span>
        </span>
    )
}

/** Rótulo discreto da origem (F15-29), como o canal das mensagens; o leitor de tela ouve "Origem: E-mail". */
function Origem({ origem }: { origem: SolicitacaoResumo['origem'] }) {
    const rotulo = ORIGEM_NA_LISTA[origem]
    if (!rotulo) return null
    return (
        <span className="rounded-full border border-linha px-1.5 leading-4">
            <span className="sr-only">Origem: </span>
            {rotulo}
        </span>
    )
}
