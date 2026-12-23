import { useQuery } from '@tanstack/react-query'
import { Link, useNavigate, useParams } from '@tanstack/react-router'
import { Tab, TabList, TabPanel, Tabs } from 'react-aria-components'
import { pode } from '@/features/casca/navegacao'
import { useFiltroClienteNaColuna } from '@/features/clientes/filtroClienteNaColuna'
import { mensagemDeErro } from '@/shared/api/mensagens'
import { consultaEquipe } from '@/shared/equipe/consultaEquipe'
import { dataCurta, hojeNoFuso } from '@/shared/format/datas'
import { ordemDaTabela, ordemDoEndereco } from '@/shared/listagens/ordem'
import type { Perfil } from '@/shared/sessao/perfil'
import { useColunasEscolhidas } from '@/shared/tabela/colunasEscolhidas'
import { useExportacao } from '@/shared/tabela/exportacao'
import { Tabela, type ColunaTabela } from '@/shared/tabela/Tabela'
import { Alerta } from '@/shared/ui/Alerta'
import { Botao } from '@/shared/ui/Botao'
import { EstadoVazio } from '@/shared/ui/EstadoVazio'
import { Icone } from '@/shared/ui/Icone'
import { Pagina } from '@/shared/ui/Pagina'
import { Paginacao } from '@/shared/ui/Paginacao'
import {
    ABAS_RECORRENCIA,
    consultaRecorrencias,
    ESTILO_STATUS_RECORRENCIA,
    exportarRecorrencias,
    ORDENS_RECORRENCIAS,
    PERIODICIDADE,
    PESSOA_QUE_SAIU,
    RESPONSAVEL_DE_CADA_CLIENTE,
    SEM_RESPONSAVEL,
    STATUS_RECORRENCIA,
    TAMANHO_PAGINA,
    type AbaRecorrencia,
    type ColunaRecorrencias,
    type FiltrosRecorrencias,
    type RecorrenciaResumo,
} from './consultas'
import { JanelaRecorrencia } from './JanelaRecorrencia'

/**
 * Recorrências (RF-REC-01..04, F4c): lista por situação e cliente, pela próxima data; o detalhe abre em painel. A por
 * etiqueta mostra a etiqueta e a quantidade de clientes no alvo no lugar do cliente (F18-55), com o aviso de alvo
 * vazio (F18-56). A lista é a `Tabela` das listagens (F19h): ordem por Próxima e filtro de cliente no cabeçalho de
 * Tarefa, no endereço e na lista inteira; colunas escolhidas e exportação.
 */
export function TelaRecorrencias({ perfil, filtros }: { perfil: Perfil; filtros: FiltrosRecorrencias }) {
    const navegar = useNavigate()
    const aberta = useParams({ strict: false }).id
    const lista = useQuery(consultaRecorrencias(filtros))
    const equipe = useQuery(consultaEquipe)
    const nomes = new Map((equipe.data ?? []).map((p) => [p.id, p.nome]))
    const hoje = hojeNoFuso(perfil.tenant.fusoHorario)
    const gerencia = pode(perfil, 'recorrencia.gerenciar')
    const filtrar = (mudanca: Partial<FiltrosRecorrencias>) =>
        void navegar({ to: '.', search: (atual: FiltrosRecorrencias) => ({ ...atual, ...mudanca, pagina: undefined }) })
    const mudarNova = (abrir: boolean) =>
        void navegar({
            to: '.',
            search: (atual: FiltrosRecorrencias) => ({ ...atual, nova: abrir || undefined }),
            replace: !abrir,
        })
    const aba = filtros.status ?? 'ativas'
    // O filtro de cliente segue a regra de hoje (a por etiqueta entra quando o cliente tem a etiqueta, read side §8f).
    const filtroCliente = useFiltroClienteNaColuna({
        valor: filtros.cliente,
        aoMudar: (cliente) => filtrar({ cliente }),
        rotulo: 'Tarefa por cliente',
    })
    // Colunas de hoje (design do F19, §1.2): ordena por Próxima; o cliente filtra no cabeçalho de Tarefa, para quem vê
    // clientes (como o filtro de cima de antes).
    const colunas: ColunaTabela<RecorrenciaResumo>[] = [
        {
            id: 'titulo',
            rotulo: 'Tarefa',
            fixa: true,
            filtro: pode(perfil, 'cliente.ver') ? filtroCliente : undefined,
            celula: (r) => (
                <>
                    <Link
                        to="/recorrencias/$id"
                        params={{ id: r.id }}
                        search={(atual: FiltrosRecorrencias) => atual}
                        data-recorrencia={r.id}
                        className="block font-semibold hover:underline"
                    >
                        {r.titulo}
                    </Link>
                    {r.tipoAlvo === 'ETIQUETA' ? (
                        <AlvoEtiqueta
                            etiqueta={r.etiqueta ?? ''}
                            quantidade={Number(r.quantidadeClientes ?? 0)}
                            avisar={r.status !== 'ENCERRADA'}
                        />
                    ) : (
                        <span className="text-xs text-suave">{r.clienteNome}</span>
                    )}
                </>
            ),
        },
        { id: 'periodicidade', rotulo: 'Repete', largura: 'md', celula: (r) => PERIODICIDADE[r.periodicidade] },
        {
            id: 'proximaData',
            rotulo: 'Próxima',
            ordenavel: true,
            classe: 'whitespace-nowrap',
            celula: (r) => (r.status === 'ATIVA' && r.proximaData ? dataCurta(r.proximaData, hoje) : '—'),
        },
        {
            id: 'responsavel',
            rotulo: 'Responsável',
            largura: 'lg',
            classe: 'text-suave',
            celula: (r) =>
                r.tipoAlvo === 'ETIQUETA'
                    ? RESPONSAVEL_DE_CADA_CLIENTE
                    : r.responsavelId
                      ? (nomes.get(r.responsavelId) ?? PESSOA_QUE_SAIU)
                      : SEM_RESPONSAVEL,
        },
        {
            id: 'status',
            rotulo: 'Status',
            largura: 'md',
            celula: (r) => (
                <span
                    className={`rounded-couro px-2 py-0.5 text-xs whitespace-nowrap ${ESTILO_STATUS_RECORRENCIA[r.status]}`}
                >
                    {STATUS_RECORRENCIA[r.status]}
                </span>
            ),
        },
    ]
    const escolha = useColunasEscolhidas('recorrencias', perfil.usuarioId, colunas)
    const exportacao = useExportacao('recorrencias', perfil.tenant.fusoHorario, () =>
        exportarRecorrencias(filtros, escolha.noArquivo as ColunaRecorrencias[]),
    )

    return (
        <Pagina
            ajuda="recorrencias"
            titulo="Recorrências"
            acoes={
                gerencia && (
                    <Botao grava onPress={() => mudarNova(true)}>
                        <Icone nome="mais" />
                        Nova recorrência
                    </Botao>
                )
            }
        >
            {/* As abas filtram a lista: a tabela e a paginação ficam no painel da aba (o `aria-controls` da aba aponta
                para ele). */}
            <Tabs
                className="flex flex-col gap-6"
                selectedKey={aba}
                onSelectionChange={(v) => filtrar({ status: v === 'ativas' ? undefined : (v as AbaRecorrencia) })}
            >
                <TabList aria-label="Situação" className="flex w-fit flex-wrap gap-1 rounded-couro bg-trilho p-1">
                    {(Object.keys(ABAS_RECORRENCIA) as AbaRecorrencia[]).map((a) => (
                        <Tab
                            key={a}
                            id={a}
                            className="cursor-default rounded-couro px-3 py-1.5 text-sm text-tinta/80 outline-none data-[focus-visible]:ring-2 data-[focus-visible]:ring-acento data-[selected]:bg-superficie data-[selected]:font-semibold data-[selected]:text-tinta data-[selected]:shadow-sm"
                        >
                            {ABAS_RECORRENCIA[a].rotulo}
                        </Tab>
                    ))}
                </TabList>
                {/* `key`: um painel por aba, para o `aria-controls` da aba escolhida ter alvo (como no Panorama). */}
                <TabPanel
                    key={aba}
                    id={aba}
                    className="flex flex-col gap-6 rounded-couro outline-none data-[focus-visible]:ring-2 data-[focus-visible]:ring-acento"
                >
                    {lista.isPending ? (
                        <p className="text-sm text-suave">Carregando…</p>
                    ) : lista.isError ? (
                        <Alerta>{mensagemDeErro(lista.error)}</Alerta>
                    ) : (
                        <Tabela
                            nome="Recorrências"
                            colunas={colunas}
                            linhas={lista.data.itens}
                            chave="id"
                            ordem={ordemDaTabela(filtros.ordem, ORDENS_RECORRENCIAS)}
                            aoOrdenar={(o) => filtrar({ ordem: ordemDoEndereco(o, ORDENS_RECORRENCIAS) })}
                            total={`${Number(lista.data.total)} ${Number(lista.data.total) === 1 ? 'recorrência' : 'recorrências'}`}
                            pagina={{
                                atual: filtros.pagina ?? 1,
                                de: Math.ceil(Number(lista.data.total) / TAMANHO_PAGINA),
                            }}
                            limparFiltros={filtros.cliente ? () => filtrar({ cliente: undefined }) : undefined}
                            linhaAtual={aberta}
                            ocultas={escolha.ocultas}
                            mostradas={escolha.mostradas}
                            aoMudarOcultas={escolha.aoMudarOcultas}
                            restaurarColunas={escolha.restaurarColunas}
                            exportar={exportacao}
                            vazio={
                                filtros.cliente ? (
                                    <EstadoVazio titulo="Nenhuma recorrência deste cliente aqui" />
                                ) : aba === 'ativas' ? (
                                    <EstadoVazio titulo="Nenhuma recorrência ativa">
                                        Recorrência cria sozinha a tarefa que se repete (o fechamento do mês, a revisão
                                        da semana), já com responsável, checklist e prazo.
                                    </EstadoVazio>
                                ) : (
                                    <EstadoVazio titulo="Nenhuma recorrência aqui" />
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

            <JanelaRecorrencia
                perfil={perfil}
                aberta={Boolean(filtros.nova) && gerencia}
                aoMudar={mudarNova}
                aoSalvar={(r) =>
                    void navegar({
                        to: '/recorrencias/$id',
                        params: { id: r.id },
                        search: (atual: FiltrosRecorrencias) => ({ ...atual, nova: undefined }),
                    })
                }
            />
        </Pagina>
    )
}

/** A etiqueta e quantos clientes ativos a têm hoje; sem nenhum, o aviso de que nada é gerado (F18-56). */
function AlvoEtiqueta({ etiqueta, quantidade, avisar }: { etiqueta: string; quantidade: number; avisar: boolean }) {
    return (
        <span className="flex flex-col text-xs text-suave">
            <span>
                Etiqueta "{etiqueta}" · {quantidade === 1 ? '1 cliente' : `${quantidade} clientes`}
            </span>
            {quantidade === 0 && avisar && (
                <span className="text-ambar-texto">Nenhum cliente ativo tem a etiqueta: nenhuma tarefa é gerada.</span>
            )}
        </span>
    )
}
