import { useQuery } from '@tanstack/react-query'
import { Link, useNavigate } from '@tanstack/react-router'
import { useId } from 'react'
import { Button } from 'react-aria-components'
import {
    AREAS_ACAO,
    diferencas,
    PESSOA_REMOVIDA,
    rotuloAcao,
    rotuloAlvo,
    SISTEMA,
    valor,
    type Registro,
} from '@/features/auditoria/acoes'
import {
    consultaAuditoria,
    exportarAuditoria,
    TAMANHO_PAGINA,
    type ColunaAuditoria,
    type FiltrosAuditoria,
} from '@/features/auditoria/consultas'
import { ORDENS_AUDITORIA } from '@/features/auditoria/ordens'
import { mensagemDeErro } from '@/shared/api/mensagens'
import { consultaEquipe } from '@/shared/equipe/consultaEquipe'
import { dataCurta, hojeNoFuso } from '@/shared/format/datas'
import { dataHoraComAno } from '@/shared/format/prazo'
import { ordemDaTabela, ordemDoEndereco } from '@/shared/listagens/ordem'
import type { Perfil } from '@/shared/sessao/perfil'
import { useColunasEscolhidas } from '@/shared/tabela/colunasEscolhidas'
import { useExportacao } from '@/shared/tabela/exportacao'
import { Tabela, type ColunaTabela, type LinhaAberta } from '@/shared/tabela/Tabela'
import { Alerta } from '@/shared/ui/Alerta'
import { CampoSelecao } from '@/shared/ui/CampoSelecao'
import { EstadoVazio } from '@/shared/ui/EstadoVazio'
import { Paginacao } from '@/shared/ui/Paginacao'
import { CabecalhoSecao } from './TelaConfiguracoes'

const LINK = 'rounded-couro text-acento-texto hover:underline'

/** Campos do filtro de Quando na API, os que o `400` do período cita. */
const CAMPOS_DO_PERIODO = ['de', 'ate'] as const

/**
 * Auditoria (F5d, contrato §11a): quem fez o quê, do mais recente. Desde o F19j, a `Tabela` das listagens (design do
 * F19, §1.2): Quando (ordena e filtra pelo período), Quem (filtra pela pessoa), O que (a frase da API, D5; filtra pela
 * ação) e Item (o link para o que foi mexido e "Histórico deste item"). "Detalhes" abre o que mudou e o IP numa linha
 * logo abaixo; "Colunas" e "Exportar CSV" como nas outras listas (o arquivo sai sem o IP e sem os Detalhes, F19-63). A
 * trilha guarda 12 meses.
 */
export function SecaoAuditoria({ perfil, filtros }: { perfil: Perfil; filtros: FiltrosAuditoria }) {
    const navegar = useNavigate()
    const trilha = useQuery(consultaAuditoria(filtros))
    const equipe = useQuery(consultaEquipe)
    const fuso = perfil.tenant.fusoHorario
    const hoje = hojeNoFuso(fuso)
    const filtrar = (mudanca: Partial<FiltrosAuditoria>) =>
        void navegar({ to: '.', search: (atual: FiltrosAuditoria) => ({ ...atual, ...mudanca, pagina: undefined }) })
    const comFiltro = Boolean(filtros.de || filtros.ate || filtros.acao || filtros.quem || filtros.alvo)
    // "Limpar filtros" tira o período, a pessoa, a ação e o item; a ordem fica (F19-14).
    const limparFiltros = () =>
        filtrar({ de: undefined, ate: undefined, acao: undefined, quem: undefined, alvo: undefined })
    const erroDoPeriodo = trilha.data?.erroDoPeriodo

    const pessoas = (equipe.data ?? []).map((p) => ({ id: p.id, rotulo: p.nome }))
    const resumoQuem = filtros.quem
        ? (pessoas.find((p) => p.id === filtros.quem)?.rotulo ?? 'pessoa escolhida')
        : undefined
    const data = (d: string) => dataCurta(d, hoje)
    const resumoPeriodo =
        filtros.de && filtros.ate
            ? `${data(filtros.de)} a ${data(filtros.ate)}`
            : filtros.de
              ? `desde ${data(filtros.de)}`
              : filtros.ate
                ? `até ${data(filtros.ate)}`
                : undefined

    // Colunas (design do F19, §1.2): O que identifica a linha; Quando ordena; Quando, Quem e O que filtram no cabeçalho,
    // com os filtros de antes (período, pessoa e ação).
    const colunas: ColunaTabela<Registro>[] = [
        {
            id: 'ocorridoEm',
            rotulo: 'Quando',
            ordenavel: true,
            classe: 'whitespace-nowrap text-suave tabular-nums',
            filtro: {
                rotulo: 'Período',
                resumo: resumoPeriodo,
                conteudo: () => (
                    <FiltroPeriodo
                        de={filtros.de}
                        ate={filtros.ate}
                        erroDe={erroDoPeriodo?.de}
                        erroAte={erroDoPeriodo?.ate}
                        aoMudar={filtrar}
                    />
                ),
            },
            celula: (r) => <time dateTime={r.ocorridoEm}>{dataHoraComAno(r.ocorridoEm, fuso)}</time>,
        },
        {
            id: 'quem',
            rotulo: 'Quem',
            classe: 'font-semibold',
            filtro: {
                resumo: resumoQuem,
                conteudo: (fechar) => (
                    <CampoSelecao
                        rotulo="Quem"
                        opcoes={pessoas}
                        valor={filtros.quem ?? null}
                        aoMudar={(v) => {
                            filtrar({ quem: v ?? undefined })
                            fechar()
                        }}
                        vazio="Todas as pessoas"
                        autoFocus
                    />
                ),
            },
            celula: (r) => (r.usuario ? r.usuario.nome || PESSOA_REMOVIDA : SISTEMA),
        },
        {
            id: 'oQue',
            rotulo: 'O que',
            fixa: true,
            filtro: {
                rotulo: 'Ação',
                resumo: filtros.acao ? rotuloAcao(filtros.acao) : undefined,
                conteudo: (fechar) => (
                    <CampoSelecao
                        rotulo="Ação"
                        opcoes={AREAS_ACAO.flatMap((a) =>
                            a.acoes.map(([id, rotulo]) => ({ id, rotulo, detalhe: a.area })),
                        )}
                        valor={filtros.acao ?? null}
                        aoMudar={(v) => {
                            filtrar({ acao: v ?? undefined })
                            fechar()
                        }}
                        vazio="Todas as ações"
                        autoFocus
                        className="sm:w-72"
                    />
                ),
            },
            celula: (r, linha) => <OQue registro={r} linha={linha} />,
        },
        {
            id: 'item',
            rotulo: 'Item',
            largura: 'md',
            classe: 'text-suave',
            celula: (r) => <Item registro={r} aoFiltrarAlvo={(alvo) => filtrar({ alvo })} />,
        },
    ]
    const escolha = useColunasEscolhidas('auditoria', perfil.usuarioId, colunas)
    // O período recusado (F19-64) avisa a mensagem do campo; os outros erros, o aviso de sempre.
    const exportacao = useExportacao(
        'auditoria',
        fuso,
        () => exportarAuditoria(filtros, escolha.noArquivo as ColunaAuditoria[]),
        CAMPOS_DO_PERIODO,
    )

    return (
        <>
            <CabecalhoSecao titulo="Auditoria">
                Quem fez o quê: entradas, equipe, portal, contratos, horas e solicitações. Os registros ficam 12 meses.
            </CabecalhoSecao>
            {filtros.alvo && (
                <p className="mb-3 text-sm text-suave">
                    Só o histórico de um item.{' '}
                    <Button onPress={() => filtrar({ alvo: undefined })} className={LINK}>
                        Ver tudo
                    </Button>
                </p>
            )}

            {trilha.isPending ? (
                <p className="text-sm text-suave">Carregando…</p>
            ) : trilha.isError ? (
                <Alerta>{mensagemDeErro(trilha.error)}</Alerta>
            ) : (
                <div className={trilha.isPlaceholderData ? 'opacity-60' : undefined}>
                    <Tabela
                        nome="Registros da auditoria"
                        colunas={colunas}
                        linhas={trilha.data.itens}
                        chave="id"
                        ordem={ordemDaTabela(filtros.ordem, ORDENS_AUDITORIA)}
                        aoOrdenar={(o) => filtrar({ ordem: ordemDoEndereco(o, ORDENS_AUDITORIA) })}
                        total={`${trilha.data.total} ${trilha.data.total === 1 ? 'registro' : 'registros'}`}
                        pagina={{ atual: filtros.pagina ?? 1, de: Math.ceil(trilha.data.total / TAMANHO_PAGINA) }}
                        limparFiltros={comFiltro ? limparFiltros : undefined}
                        ocultas={escolha.ocultas}
                        mostradas={escolha.mostradas}
                        aoMudarOcultas={escolha.aoMudarOcultas}
                        restaurarColunas={escolha.restaurarColunas}
                        exportar={exportacao}
                        detalhes={(r) => <Detalhes registro={r} />}
                        vazio={
                            erroDoPeriodo ? (
                                // O período recusado (F19-64): o erro também fica no campo, dentro do filtro de Quando.
                                <span className="text-vermelho">{erroDoPeriodo.ate ?? erroDoPeriodo.de}</span>
                            ) : (
                                <EstadoVazio titulo={comFiltro ? 'Nada com esses filtros' : 'Nenhum registro ainda'} />
                            )
                        }
                    />
                </div>
            )}
            {trilha.data && (
                <div className="mt-4">
                    <Paginacao pagina={filtros.pagina ?? 1} tamanhoPagina={TAMANHO_PAGINA} total={trilha.data.total} />
                </div>
            )}
        </>
    )
}

/** Campos alterados, os outros dados e o IP do registro (o que a linha aberta mostra). */
function camposDoRegistro(r: Registro) {
    const mudancas = diferencas(r.dados)
    const outros =
        r.dados && typeof r.dados === 'object' && mudancas.length === 0
            ? Object.entries(r.dados as Record<string, unknown>)
            : []
    return { mudancas, outros, temDetalhes: mudancas.length > 0 || outros.length > 0 || Boolean(r.ip) }
}

/** A frase e, quando há o que mostrar, o botão que abre os Detalhes na linha de baixo (F19-61). */
function OQue({ registro: r, linha }: { registro: Registro; linha: LinhaAberta }) {
    const { temDetalhes } = camposDoRegistro(r)
    return (
        <span className="flex flex-wrap items-baseline gap-x-3">
            <span>{r.frase}</span>
            {temDetalhes && (
                <Button
                    onPress={linha.alternar}
                    aria-expanded={linha.aberta}
                    // O painel só existe aberto (o `aria-controls` não aponta para o que não está na página).
                    aria-controls={linha.aberta ? linha.controla : undefined}
                    className={`text-xs ${LINK} data-[focus-visible]:ring-2 data-[focus-visible]:ring-acento data-[focus-visible]:outline-none`}
                >
                    Detalhes
                </Button>
            )}
        </span>
    )
}

/**
 * A linha aberta: começa por "Detalhes:" e a frase do registro (para o leitor de tela saber de qual linha é) e mostra os
 * campos que mudaram, os outros dados e o IP, como antes (design do F19, "Auditoria").
 */
function Detalhes({ registro: r }: { registro: Registro }) {
    const { mudancas, outros } = camposDoRegistro(r)
    return (
        <>
            <span className="sr-only">Detalhes: {r.frase}</span>
            <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-0.5 text-xs">
                {mudancas.map((m) => (
                    <div key={m.campo} className="contents">
                        <dt className="text-suave">{m.campo}</dt>
                        <dd className="break-all">
                            {m.antes} <span className="text-suave">→</span> {m.depois}
                        </dd>
                    </div>
                ))}
                {outros.map(([chave, v]) => (
                    <div key={chave} className="contents">
                        <dt className="text-suave">{chave}</dt>
                        <dd className="break-all">{valor(v)}</dd>
                    </div>
                ))}
                {r.ip && (
                    <div className="contents">
                        <dt className="text-suave">IP</dt>
                        <dd>{r.ip}</dd>
                    </div>
                )}
            </dl>
        </>
    )
}

/** O que foi mexido: o link para a solicitação, o contrato ou o cliente do contato; os outros tipos, pelo nome. */
function Item({ registro: r, aoFiltrarAlvo }: { registro: Registro; aoFiltrarAlvo: (alvo: string) => void }) {
    if (!r.alvoTipo) return '—'
    const d = (r.dados ?? {}) as Record<string, unknown>
    const rotulo = rotuloAlvo(r.alvoTipo)
    const link =
        r.alvoId && r.alvoTipo === 'solicitacao' ? (
            <Link to="/solicitacoes/$id" params={{ id: r.alvoId }} className={LINK}>
                {rotulo}
            </Link>
        ) : r.alvoId && r.alvoTipo === 'contrato' ? (
            <Link to="/contratos/$id" params={{ id: r.alvoId }} className={LINK}>
                {rotulo}
            </Link>
        ) : r.alvoTipo === 'contato' && typeof d.clienteId === 'string' ? (
            <Link to="/clientes/$id" params={{ id: d.clienteId }} search={{ secao: 'contatos' }} className={LINK}>
                {rotulo}
            </Link>
        ) : (
            <span>{rotulo}</span>
        )
    return (
        <span className="flex flex-col items-start gap-0.5">
            {link}
            {r.alvoId && (
                <Button onPress={() => aoFiltrarAlvo(r.alvoId!)} className="rounded-couro text-xs hover:underline">
                    Histórico deste item
                </Button>
            )}
        </span>
    )
}

/** Período no filtro de Quando: os dois campos de data de antes; o período recusado pela API aparece no campo (F19-64). */
function FiltroPeriodo({
    de,
    ate,
    erroDe,
    erroAte,
    aoMudar,
}: {
    de?: string
    ate?: string
    erroDe?: string
    erroAte?: string
    aoMudar: (mudanca: Partial<FiltrosAuditoria>) => void
}) {
    return (
        <div className="flex flex-col gap-3">
            <CampoData rotulo="De" valor={de} erro={erroDe} autoFocus aoMudar={(v) => aoMudar({ de: v })} />
            <CampoData rotulo="Até" valor={ate} erro={erroAte} aoMudar={(v) => aoMudar({ ate: v })} />
        </div>
    )
}

function CampoData({
    rotulo,
    valor: v,
    erro,
    autoFocus = false,
    aoMudar,
}: {
    rotulo: string
    valor?: string
    erro?: string
    autoFocus?: boolean
    aoMudar: (v: string | undefined) => void
}) {
    const id = useId()
    return (
        <div className="flex flex-col gap-1">
            <label htmlFor={id} className="text-sm font-semibold">
                {rotulo}
            </label>
            <input
                id={id}
                type="date"
                value={v ?? ''}
                // O filtro abre no primeiro campo (como o campo dos outros filtros de cabeçalho).
                autoFocus={autoFocus}
                aria-invalid={erro ? true : undefined}
                aria-describedby={erro ? `${id}-erro` : undefined}
                onChange={(e) => aoMudar(e.target.value || undefined)}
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
