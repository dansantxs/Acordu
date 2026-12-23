import { useQuery } from '@tanstack/react-query'
import { Link, useNavigate, useParams } from '@tanstack/react-router'
import { Tab, TabList, TabPanel, Tabs } from 'react-aria-components'
import { pode } from '@/features/casca/navegacao'
import { useFiltroClienteNaColuna } from '@/features/clientes/filtroClienteNaColuna'
import { mensagemDeErro } from '@/shared/api/mensagens'
import { dataCurta, hojeNoFuso } from '@/shared/format/datas'
import { formatarDuracao } from '@/shared/format/duracao'
import type { Perfil } from '@/shared/sessao/perfil'
import { Alerta } from '@/shared/ui/Alerta'
import { Botao } from '@/shared/ui/Botao'
import { ordemDaTabela, ordemDoEndereco } from '@/shared/listagens/ordem'
import { useColunasEscolhidas } from '@/shared/tabela/colunasEscolhidas'
import { useExportacao } from '@/shared/tabela/exportacao'
import { Tabela, type ColunaTabela } from '@/shared/tabela/Tabela'
import { EstadoVazio } from '@/shared/ui/EstadoVazio'
import { Icone } from '@/shared/ui/Icone'
import { Pagina } from '@/shared/ui/Pagina'
import { Paginacao } from '@/shared/ui/Paginacao'
import {
    ABAS_PROJETO,
    consultaProjetos,
    ESTILO_STATUS_PROJETO,
    ORDENS_PROJETOS,
    STATUS_PROJETO,
    TAMANHO_PAGINA,
    exportarProjetos,
    type ColunaProjetos,
    type AbaProjeto,
    type FiltrosProjetos,
    type ProjetoResumo,
} from './consultas'
import { JanelaProjeto } from './JanelaProjeto'

/**
 * Projetos (RF-PRJ-01/02, F3e): lista por situação e cliente; o detalhe com progresso e tarefas abre em painel. A lista
 * é a `Tabela` das listagens (F19g): ordem e filtro de cliente pelo cabeçalho, no endereço e na lista inteira; colunas
 * escolhidas e exportação (F19h).
 */
export function TelaProjetos({ perfil, filtros }: { perfil: Perfil; filtros: FiltrosProjetos }) {
    const navegar = useNavigate()
    const aberto = useParams({ strict: false }).id
    const lista = useQuery(consultaProjetos(filtros))
    const hoje = hojeNoFuso(perfil.tenant.fusoHorario)
    const filtrar = (mudanca: Partial<FiltrosProjetos>) =>
        void navegar({ to: '.', search: (atual: FiltrosProjetos) => ({ ...atual, ...mudanca, pagina: undefined }) })
    const filtroCliente = useFiltroClienteNaColuna({
        valor: filtros.cliente,
        aoMudar: (cliente) => filtrar({ cliente }),
        rotulo: 'Projeto por cliente',
    })
    // Colunas de hoje (design do F19, §1.2): ordena por Projeto e Prazo; o cliente filtra no cabeçalho de Projeto, para
    // quem vê clientes (como o filtro de cima de antes).
    const colunas: ColunaTabela<ProjetoResumo>[] = [
        {
            id: 'nome',
            rotulo: 'Projeto',
            fixa: true,
            ordenavel: true,
            filtro: pode(perfil, 'cliente.ver') ? filtroCliente : undefined,
            celula: (p) => (
                <>
                    <Link
                        to="/projetos/$id"
                        params={{ id: p.id }}
                        search={(atual: FiltrosProjetos) => atual}
                        data-projeto={p.id}
                        className="block font-semibold hover:underline"
                    >
                        {p.nome}
                    </Link>
                    <span className="text-xs text-suave">{p.cliente.nome}</span>
                </>
            ),
        },
        {
            id: 'status',
            rotulo: 'Status',
            largura: 'md',
            celula: (p) => (
                <span
                    className={`rounded-couro px-2 py-0.5 text-xs whitespace-nowrap ${ESTILO_STATUS_PROJETO[p.status]}`}
                >
                    {STATUS_PROJETO[p.status]}
                </span>
            ),
        },
        {
            id: 'prazo',
            rotulo: 'Prazo',
            ordenavel: true,
            celula: (p) => {
                const atrasado = p.status === 'EM_ANDAMENTO' && p.prazo !== null && p.prazo < hoje
                return (
                    <span className={`whitespace-nowrap ${atrasado ? 'text-vermelho' : ''}`}>
                        {p.inicio && <span className="text-suave">{dataCurta(p.inicio, hoje)} – </span>}
                        {p.prazo ? dataCurta(p.prazo, hoje) : '—'}
                        {atrasado && <span className="sr-only"> (atrasado)</span>}
                    </span>
                )
            },
        },
        {
            id: 'estimativa',
            rotulo: 'Estimativa',
            largura: 'lg',
            celula: (p) => (
                <span className="text-suave">
                    {p.estimativaMinutos != null ? formatarDuracao(Number(p.estimativaMinutos)) : '—'}
                </span>
            ),
        },
    ]
    const escolha = useColunasEscolhidas('projetos', perfil.usuarioId, colunas)
    const exportacao = useExportacao('projetos', perfil.tenant.fusoHorario, () =>
        exportarProjetos(filtros, escolha.noArquivo as ColunaProjetos[]),
    )
    const mudarNovo = (aberta: boolean) =>
        void navegar({
            to: '.',
            search: (atual: FiltrosProjetos) => ({ ...atual, novo: aberta || undefined }),
            replace: !aberta,
        })

    return (
        <Pagina
            ajuda="projetos"
            titulo="Projetos"
            acoes={
                pode(perfil, 'projeto.gerenciar') && (
                    <Botao grava onPress={() => mudarNovo(true)}>
                        <Icone nome="mais" />
                        Novo projeto
                    </Botao>
                )
            }
        >
            {/* As abas filtram a lista: a tabela e a paginação ficam no painel da aba (o `aria-controls` da aba aponta
                para ele). */}
            <Tabs
                className="flex flex-col gap-6"
                selectedKey={filtros.situacao ?? 'andamento'}
                onSelectionChange={(v) => filtrar({ situacao: v === 'andamento' ? undefined : (v as AbaProjeto) })}
            >
                <TabList aria-label="Situação" className="flex w-fit flex-wrap gap-1 rounded-couro bg-trilho p-1">
                    {(Object.keys(ABAS_PROJETO) as AbaProjeto[]).map((aba) => (
                        <Tab
                            key={aba}
                            id={aba}
                            className="cursor-default rounded-couro px-3 py-1.5 text-sm text-tinta/80 outline-none data-[focus-visible]:ring-2 data-[focus-visible]:ring-acento data-[selected]:bg-superficie data-[selected]:font-semibold data-[selected]:text-tinta data-[selected]:shadow-sm"
                        >
                            {ABAS_PROJETO[aba].rotulo}
                        </Tab>
                    ))}
                </TabList>
                {/* `key`: um painel por aba, para o `aria-controls` da aba escolhida ter alvo (como no Panorama). */}
                <TabPanel
                    key={filtros.situacao ?? 'andamento'}
                    id={filtros.situacao ?? 'andamento'}
                    className="flex flex-col gap-6 rounded-couro outline-none data-[focus-visible]:ring-2 data-[focus-visible]:ring-acento"
                >
                    {lista.isPending ? (
                        <p className="text-sm text-suave">Carregando…</p>
                    ) : lista.isError ? (
                        <Alerta>{mensagemDeErro(lista.error)}</Alerta>
                    ) : (
                        <Tabela
                            nome="Projetos"
                            colunas={colunas}
                            linhas={lista.data.itens}
                            chave="id"
                            ordem={ordemDaTabela(filtros.ordem, ORDENS_PROJETOS)}
                            aoOrdenar={(o) => filtrar({ ordem: ordemDoEndereco(o, ORDENS_PROJETOS) })}
                            total={`${Number(lista.data.total)} ${Number(lista.data.total) === 1 ? 'projeto' : 'projetos'}`}
                            pagina={{
                                atual: filtros.pagina ?? 1,
                                de: Math.ceil(Number(lista.data.total) / TAMANHO_PAGINA),
                            }}
                            limparFiltros={filtros.cliente ? () => filtrar({ cliente: undefined }) : undefined}
                            ocultas={escolha.ocultas}
                            mostradas={escolha.mostradas}
                            aoMudarOcultas={escolha.aoMudarOcultas}
                            restaurarColunas={escolha.restaurarColunas}
                            exportar={exportacao}
                            linhaAtual={aberto}
                            vazio={
                                filtros.cliente ? (
                                    <EstadoVazio titulo="Nenhum projeto deste cliente aqui" />
                                ) : (filtros.situacao ?? 'andamento') === 'andamento' ? (
                                    <EstadoVazio titulo="Nenhum projeto em andamento">
                                        Projeto agrupa as tarefas de uma entrega maior, com prazo e estimativa de horas.
                                    </EstadoVazio>
                                ) : (
                                    <EstadoVazio titulo="Nenhum projeto aqui" />
                                )
                            }
                        />
                    )}

                    {lista.data && (
                        <Paginacao
                            pagina={filtros.pagina ?? 1}
                            tamanhoPagina={TAMANHO_PAGINA}
                            total={Number(lista.data.total)}
                        />
                    )}
                </TabPanel>
            </Tabs>

            <JanelaProjeto
                aberta={Boolean(filtros.novo) && pode(perfil, 'projeto.gerenciar')}
                aoMudar={mudarNovo}
                aoSalvar={(p) =>
                    void navegar({
                        to: '/projetos/$id',
                        params: { id: p.id },
                        search: (atual: FiltrosProjetos) => ({ ...atual, novo: undefined }),
                    })
                }
            />
        </Pagina>
    )
}
