import { useQuery } from '@tanstack/react-query'
import { Link, useNavigate } from '@tanstack/react-router'
import { useState } from 'react'
import { Tab, TabList, TabPanel, Tabs } from 'react-aria-components'
import { pode } from '@/features/casca/navegacao'
import { useFiltroClienteNaColuna } from '@/features/clientes/filtroClienteNaColuna'
import { TIPO_CONTRATO } from '@/features/solicitacoes/rotulos'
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
    ABAS_CONTRATO,
    consultaContratos,
    ESTILO_STATUS_CONTRATO,
    ORDENS_CONTRATOS,
    STATUS_CONTRATO,
    TAMANHO_PAGINA,
    exportarContratos,
    type ColunaContratos,
    type AbaContrato,
    type ContratoResumo,
    type FiltrosContratos,
} from './consultas'
import { JanelaCadastroContrato } from './JanelaCadastroContrato'
import { JanelaFechamentoLote } from './JanelaFechamentoLote'

/**
 * Contratos (F4a): lista por situação e cliente; o detalhe é página própria (decisão 2 do F4). A lista é a `Tabela` das
 * listagens (F19g): ordem e filtro de cliente pelo cabeçalho, no endereço e na lista inteira; colunas escolhidas e
 * exportação (F19h).
 */
export function TelaContratos({ perfil, filtros }: { perfil: Perfil; filtros: FiltrosContratos }) {
    const navegar = useNavigate()
    const [fechandoLote, setFechandoLote] = useState(false)
    const lista = useQuery(consultaContratos(filtros))
    const hoje = hojeNoFuso(perfil.tenant.fusoHorario)
    const filtrar = (mudanca: Partial<FiltrosContratos>) =>
        void navegar({
            to: '/contratos',
            search: (atual: FiltrosContratos) => ({ ...atual, ...mudanca, pagina: undefined }),
        })
    const filtroCliente = useFiltroClienteNaColuna({
        valor: filtros.cliente,
        aoMudar: (cliente) => filtrar({ cliente }),
    })
    // Colunas de hoje (design do F19, §1.2): ordena por Cliente e Vigência (início); o cliente filtra no cabeçalho, para
    // quem vê clientes (como o filtro de cima de antes).
    const colunas: ColunaTabela<ContratoResumo>[] = [
        {
            id: 'cliente',
            rotulo: 'Cliente',
            fixa: true,
            ordenavel: true,
            filtro: pode(perfil, 'cliente.ver') ? filtroCliente : undefined,
            celula: (c) => (
                <Link to="/contratos/$id" params={{ id: c.id }} className="font-semibold hover:underline">
                    {c.clienteNome}
                </Link>
            ),
        },
        { id: 'tipo', rotulo: 'Tipo', celula: (c) => TIPO_CONTRATO[c.tipo] },
        {
            id: 'vigencia',
            rotulo: 'Vigência',
            ordenavel: true,
            largura: 'md',
            celula: (c) => (
                <span className="text-suave">
                    {dataCurta(c.inicio, hoje)} a {c.fim ? dataCurta(c.fim, hoje) : 'sem fim'}
                </span>
            ),
        },
        {
            id: 'horas',
            rotulo: 'Horas',
            largura: 'lg',
            celula: (c) => (
                <span className="text-suave">
                    {c.franquiaMinutos != null
                        ? `${formatarDuracao(Number(c.franquiaMinutos))}${c.tipo === 'MENSAL_FIXO' ? '/mês' : ''}`
                        : '—'}
                </span>
            ),
        },
        {
            id: 'situacao',
            rotulo: 'Situação',
            largura: 'md',
            celula: (c) => (
                <span className={`rounded-couro px-2 py-0.5 text-xs ${ESTILO_STATUS_CONTRATO[c.status]}`}>
                    {STATUS_CONTRATO[c.status]}
                </span>
            ),
        },
    ]
    const escolha = useColunasEscolhidas('contratos', perfil.usuarioId, colunas)
    const exportacao = useExportacao('contratos', perfil.tenant.fusoHorario, () =>
        exportarContratos(filtros, escolha.noArquivo as ColunaContratos[]),
    )
    const mudarNovo = (aberta: boolean) =>
        void navegar({
            to: '/contratos',
            search: (atual: FiltrosContratos) => ({ ...atual, novo: aberta || undefined }),
            replace: !aberta,
        })

    return (
        <Pagina
            ajuda="contratos"
            titulo="Contratos"
            acoes={
                <div className="flex flex-wrap gap-2">
                    {pode(perfil, 'contrato.fechar_periodo') && (
                        <Botao grava variante="secundario" onPress={() => setFechandoLote(true)}>
                            Fechar o mês
                        </Botao>
                    )}
                    {pode(perfil, 'contrato.gerenciar') && (
                        <Botao grava onPress={() => mudarNovo(true)}>
                            <Icone nome="mais" />
                            Novo contrato
                        </Botao>
                    )}
                </div>
            }
        >
            {/* As abas filtram a lista: a tabela e a paginação ficam no painel da aba (o `aria-controls` da aba aponta
                para ele). */}
            <Tabs
                className="flex flex-col gap-6"
                selectedKey={filtros.estado ?? 'ativos'}
                onSelectionChange={(v) => filtrar({ estado: v === 'ativos' ? undefined : (v as AbaContrato) })}
            >
                <TabList aria-label="Situação" className="flex w-fit flex-wrap gap-1 rounded-couro bg-trilho p-1">
                    {(Object.keys(ABAS_CONTRATO) as AbaContrato[]).map((aba) => (
                        <Tab
                            key={aba}
                            id={aba}
                            className="cursor-default rounded-couro px-3 py-1.5 text-sm text-tinta/80 outline-none data-[focus-visible]:ring-2 data-[focus-visible]:ring-acento data-[selected]:bg-superficie data-[selected]:font-semibold data-[selected]:text-tinta data-[selected]:shadow-sm"
                        >
                            {ABAS_CONTRATO[aba].rotulo}
                        </Tab>
                    ))}
                </TabList>
                {/* `key`: um painel por aba, para o `aria-controls` da aba escolhida ter alvo (como no Panorama). */}
                <TabPanel
                    key={filtros.estado ?? 'ativos'}
                    id={filtros.estado ?? 'ativos'}
                    className="flex flex-col gap-6 rounded-couro outline-none data-[focus-visible]:ring-2 data-[focus-visible]:ring-acento"
                >
                    {lista.isPending ? (
                        <p className="text-sm text-suave">Carregando…</p>
                    ) : lista.isError ? (
                        <Alerta>{mensagemDeErro(lista.error)}</Alerta>
                    ) : (
                        <Tabela
                            nome="Contratos"
                            colunas={colunas}
                            linhas={lista.data.itens}
                            chave="id"
                            ordem={ordemDaTabela(filtros.ordem, ORDENS_CONTRATOS)}
                            aoOrdenar={(o) => filtrar({ ordem: ordemDoEndereco(o, ORDENS_CONTRATOS) })}
                            total={`${Number(lista.data.total)} ${Number(lista.data.total) === 1 ? 'contrato' : 'contratos'}`}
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
                            vazio={
                                (filtros.estado ?? 'ativos') === 'ativos' && !filtros.cliente ? (
                                    <EstadoVazio titulo="Nenhum contrato ativo">
                                        Contrato define as horas do cliente (mensalidade ou banco de horas) e os prazos
                                        de atendimento.
                                    </EstadoVazio>
                                ) : (
                                    <EstadoVazio titulo="Nenhum contrato aqui" />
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

            <JanelaFechamentoLote fuso={perfil.tenant.fusoHorario} aberta={fechandoLote} aoMudar={setFechandoLote} />
            <JanelaCadastroContrato
                fuso={perfil.tenant.fusoHorario}
                aberta={Boolean(filtros.novo) && pode(perfil, 'contrato.gerenciar')}
                aoMudar={mudarNovo}
                clienteInicial={filtros.cliente}
                aoSalvar={(c) => void navegar({ to: '/contratos/$id', params: { id: c.id } })}
            />
        </Pagina>
    )
}
